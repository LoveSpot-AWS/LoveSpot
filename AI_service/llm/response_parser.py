"""Response Parser and Anti-Hallucination Validator for OpenRouter LLM.

Ensures LLM responses are strictly compliant with LoveSpot schemas:
- Strips markdown formatting if present.
- Discards any place_id not in the verified candidate list.
- Fallback generation from TOPSIS rankings when LLM output is unavailable or invalid.
- STRICT BR-PLC-19 & BR-PLC-21 COMPLIANCE:
  - Intercepts and sanitizes any reasons containing forbidden review-derived terms.
  - Constructs factual reasons strictly based on allowed venue attributes: category, cuisine/tags,
    price range, district/address, and opening hours.
"""
import json
import re
from typing import Dict, List, Optional, Set, Tuple
import pandas as pd

# Patterns forbidden by BR-PLC-19 and BR-PLC-21
FORBIDDEN_REASON_PATTERNS = [
    re.compile(r"đánh giá cao", re.IGNORECASE),
    re.compile(r"thực khách yêu thích", re.IGNORECASE),
    re.compile(r"được yêu thích", re.IGNORECASE),
    re.compile(r"lãng mạn", re.IGNORECASE),
    re.compile(r"view đẹp|tầm nhìn đẹp", re.IGNORECASE),
    re.compile(r"yên tĩnh", re.IGNORECASE),
    re.compile(r"phục vụ tốt|phục vụ chu đáo", re.IGNORECASE),
    re.compile(r"điểm tổng hợp", re.IGNORECASE),
    re.compile(r"\b\d+(\.\d+)?/10\b"),
]


def is_reason_compliant(reason: str) -> bool:
    """Check if reason strictly complies with BR-PLC-19 and BR-PLC-21."""
    if not reason or not reason.strip():
        return False
    for pat in FORBIDDEN_REASON_PATTERNS:
        if pat.search(reason):
            return False
    return True


def build_factual_reason_for_venue(venue_data: dict) -> str:
    """Construct a clean, factual reason strictly adhering to BR-PLC-21.

    Allowed attributes:
    - Venue category (Nhà hàng, Quán cà phê, Bar...)
    - Factual price range (if verified)
    - District / neighbor geographic proximity
    - Factual opening hours (if verified)
    - Cuisine / dish tags (if present)
    """
    name = str(venue_data.get("name", "Địa điểm")).strip()
    cat = str(venue_data.get("category", "ẩm thực")).strip()
    dist = str(venue_data.get("district", "TP.HCM")).strip()
    cuisine = str(venue_data.get("cuisine", "")).strip() if pd.notna(venue_data.get("cuisine")) else ""
    is_neighbor = bool(venue_data.get("is_neighbor_district", False))

    cat_map = {
        "restaurant": "Nhà hàng",
        "cafe": "Quán cà phê",
        "bar": "Quán bar",
        "pub": "Quán pub",
        "bakery": "Tiệm bánh",
        "fast_food": "Quán ăn nhanh",
    }
    cat_vn = cat_map.get(cat.lower(), cat if cat else "Địa điểm ẩm thực")

    p_min = venue_data.get("price_min")
    p_max = venue_data.get("price_max")
    has_price = pd.notna(p_min) and float(p_min) > 0

    hours = str(venue_data.get("opening_hours", "")).strip() if pd.notna(venue_data.get("opening_hours")) else ""
    has_hours = bool(hours and hours.lower() not in ("nan", "none", ""))

    # Clean tags / cuisine - strictly exclude subjective review terms (BR-PLC-21)
    forbidden_tag_words = (
        "lãng mạn", "view đẹp", "tầm nhìn đẹp", "yên tĩnh", "riêng tư",
        "đánh giá cao", "thực khách yêu thích", "được yêu thích", "phục vụ tốt",
        "ấm cúng", "sang trọng", "view", "romantic", "quiet", "privacy"
    )
    raw_tags = str(venue_data.get("tags", "")).strip() if pd.notna(venue_data.get("tags")) else ""
    clean_tags = [
        t.strip() for t in raw_tags.replace(";", ",").replace("|", ",").split(",")
        if t.strip() and t.strip().lower() not in ("nan", "none", cat.lower())
        and not any(f in t.strip().lower() for f in forbidden_tag_words)
    ]
    clean_cuisine = (
        cuisine if (cuisine and not any(f in cuisine.lower() for f in forbidden_tag_words)) else ""
    )
    tag_label = clean_cuisine if clean_cuisine else (clean_tags[0] if clean_tags else "")

    parts = []
    if tag_label:
        parts.append(f"{cat_vn} chuyên {tag_label} tại {dist}")
    else:
        parts.append(f"{cat_vn} tại {dist}")

    if has_price:
        p_min_val = int(p_min)
        p_max_val = int(p_max) if pd.notna(p_max) else p_min_val
        if p_max_val > p_min_val:
            parts.append(f"khoảng giá {p_min_val:,} - {p_max_val:,} đ")
        else:
            parts.append(f"mức giá từ {p_min_val:,} đ")

    if has_hours:
        parts.append(f"mở cửa {hours}")

    if len(parts) > 1:
        reason = f"{parts[0]} với {', '.join(parts[1:])}."
    else:
        reason = f"{parts[0]} phù hợp với vị trí và tiêu chí lựa chọn."

    if is_neighbor:
        reason += f" (Gợi ý mở rộng từ khu vực lân cận {dist} thuận tiện di chuyển)."

    return reason


def extract_json_from_text(text: str) -> Optional[dict]:
    """Extract valid JSON dictionary from raw model text response."""
    if not text:
        return None

    cleaned = text.strip()

    # 1. Attempt direct parse
    try:
        return json.loads(cleaned)
    except Exception:
        pass

    # 2. Extract from markdown code fence ```json ... ``` or ``` ... ```
    match = re.search(r"```(?:json)?\s*([\s\S]*?)\s*```", cleaned, re.IGNORECASE)
    if match:
        try:
            return json.loads(match.group(1).strip())
        except Exception:
            pass

    # 3. Extract between first '{' and last '}'
    first_brace = cleaned.find("{")
    last_brace = cleaned.rfind("}")
    if first_brace != -1 and last_brace != -1 and last_brace > first_brace:
        try:
            return json.loads(cleaned[first_brace:last_brace + 1])
        except Exception:
            pass

    return None


def parse_and_validate_suggestions(
    raw_response: str,
    valid_candidate_ids: Set[str],
    target_count: int = 10,
    candidate_lookup: Optional[Dict[str, dict]] = None,
) -> Tuple[List[dict], bool]:
    """Parse place suggestions from LLM, filter out hallucinated IDs, and sanitize reasons.

    Returns:
        (validated_items, is_valid_llm_result)
        Each item: {"place_id": str, "rank": int, "reason": str}
    """
    data = extract_json_from_text(raw_response)
    if not data or not isinstance(data, dict):
        return [], False

    places_raw = data.get("places")
    if not isinstance(places_raw, list):
        return [], False

    validated: List[dict] = []
    seen_ids: Set[str] = set()

    for item in places_raw:
        if not isinstance(item, dict):
            continue
        pid = str(item.get("place_id", "")).strip()
        # Strict anti-hallucination check
        if not pid or pid not in valid_candidate_ids:
            continue
        if pid in seen_ids:
            continue

        seen_ids.add(pid)
        reason = str(item.get("reason", "")).strip()

        # BR-PLC-21 & BR-PLC-19: Enforce factual compliance
        if not is_reason_compliant(reason):
            c_info = candidate_lookup.get(pid, {}) if candidate_lookup else {}
            reason = build_factual_reason_for_venue(c_info)

        validated.append({
            "place_id": pid,
            "rank": len(validated) + 1,
            "reason": reason,
        })

        if len(validated) >= target_count:
            break

    # Considered a valid LLM result if we found at least 1 verified venue
    is_valid = len(validated) > 0
    return validated, is_valid


def parse_and_validate_plan(
    raw_response: str,
    anchor_id: str,
    valid_satellite_ids: Set[str],
    stops_count: int = 3,
    candidate_lookup: Optional[Dict[str, dict]] = None,
) -> Tuple[dict, bool]:
    """Parse date plan from LLM and validate stop sequence with factual reason compliance.

    Returns:
        (plan_dict, is_valid)
    """
    data = extract_json_from_text(raw_response)
    if not data or not isinstance(data, dict):
        return {}, False

    title = str(data.get("title", "")).strip() or "Hành Trình Hẹn Hò Tại Sài Gòn"
    stops_raw = data.get("stops")
    if not isinstance(stops_raw, list) or len(stops_raw) == 0:
        return {}, False

    validated_stops = []
    seen_ids = set()

    for idx, stop in enumerate(stops_raw):
        if not isinstance(stop, dict):
            continue
        pid = str(stop.get("place_id", "")).strip()

        # Stop 1 should be anchor, subsequent stops must be in valid_satellite_ids
        if idx == 0:
            if pid != anchor_id and anchor_id not in seen_ids:
                pid = anchor_id
        else:
            if pid not in valid_satellite_ids or pid in seen_ids:
                continue

        seen_ids.add(pid)
        reason = str(stop.get("reason", "")).strip()

        # BR-PLC-21 & BR-PLC-19: Enforce factual compliance for stops
        if not is_reason_compliant(reason):
            c_info = candidate_lookup.get(pid, {}) if candidate_lookup else {}
            c_name = str(c_info.get("name", "Điểm hẹn")).strip()
            c_cat = str(c_info.get("category", "ẩm thực")).strip()
            c_dist = str(c_info.get("district", "TP.HCM")).strip()
            if idx == 0:
                reason = f"Khởi đầu lịch trình tại {c_name} ({c_cat}) tại {c_dist}."
            else:
                reason = f"Chặng tiếp nối tại {c_name} ({c_cat}) tại {c_dist} theo lịch trình."

        validated_stops.append({
            "stop_order": len(validated_stops) + 1,
            "place_id": pid,
            "scheduled_start_time": str(stop.get("scheduled_start_time", "18:00")).strip(),
            "scheduled_end_time": str(stop.get("scheduled_end_time", "19:30")).strip(),
            "reason": reason,
            "is_fixed": (idx == 0),
        })

        if len(validated_stops) >= stops_count:
            break

    is_valid = len(validated_stops) >= 1
    return {"title": title, "stops": validated_stops}, is_valid


def generate_fallback_suggestion_reasons(
    ranked_candidates_df: pd.DataFrame,
    limit: int = 10,
) -> List[dict]:
    """Generate deterministic reasons strictly based on factual attributes (BR-PLC-21)."""
    results = []
    top_candidates = ranked_candidates_df.head(limit)

    for rank, (_, r) in enumerate(top_candidates.iterrows(), 1):
        pid = str(r["venue_id"]).strip()
        reason = build_factual_reason_for_venue(r.to_dict())
        results.append({
            "place_id": pid,
            "rank": rank,
            "reason": reason,
        })

    return results


def generate_fallback_plan(
    anchor_venue: dict,
    satellite_candidates_df: pd.DataFrame,
    start_time: str = "18:00",
    stops: int = 3,
) -> dict:
    """Generate clean fallback date itinerary strictly adhering to BR-PLC-21."""
    anchor_dist = str(anchor_venue.get("district", "Sài Gòn")).strip()
    title = f"Hành Trình Hẹn Hò Tại {anchor_dist}"
    stops_list = []

    # Stop 1: Anchor
    anchor_id = str(anchor_venue.get("venue_id", anchor_venue.get("id", "")))
    anchor_name = str(anchor_venue.get("name", "điểm hẹn")).strip()
    anchor_cat = str(anchor_venue.get("category", "ẩm thực")).strip()

    stops_list.append({
        "stop_order": 1,
        "place_id": anchor_id,
        "scheduled_start_time": start_time,
        "scheduled_end_time": "19:30",
        "reason": f"Khởi đầu lịch trình tại {anchor_name} ({anchor_cat}) tại {anchor_dist}.",
        "is_fixed": True,
    })

    # Additional stops from TOPSIS satellites
    time_slots = [
        ("19:50", "21:15", "thưởng thức đồ uống và trò chuyện"),
        ("21:30", "22:30", "dạo chơi và kết thúc lịch trình"),
    ]

    needed = stops - 1
    available_satellites = satellite_candidates_df[satellite_candidates_df["venue_id"] != anchor_id].head(needed)

    for i, (_, s_row) in enumerate(available_satellites.iterrows()):
        s_id = str(s_row["venue_id"]).strip()
        s_name = str(s_row["name"]).strip()
        s_dist = str(s_row.get("district", "")).strip()
        s_cat = str(s_row.get("category", "ẩm thực")).strip()

        slot_start, slot_end, action = time_slots[min(i, len(time_slots) - 1)]
        stops_list.append({
            "stop_order": len(stops_list) + 1,
            "place_id": s_id,
            "scheduled_start_time": slot_start,
            "scheduled_end_time": slot_end,
            "reason": f"Chặng tiếp nối tại {s_name} ({s_cat}) tại {s_dist} để {action}.",
            "is_fixed": False,
        })

    return {"title": title, "stops": stops_list}
