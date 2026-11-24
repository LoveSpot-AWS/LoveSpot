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
import logging
import re
from typing import Dict, List, Optional, Set, Tuple
import pandas as pd

logger = logging.getLogger("lovespot.ai.parser")

# Patterns forbidden by BR-PLC-19 and BR-PLC-21
FORBIDDEN_REASON_PATTERNS = [
    re.compile(r"đánh giá cao", re.IGNORECASE),
    re.compile(r"thực khách yêu thích|được (nhiều )?thực khách yêu thích|được yêu thích", re.IGNORECASE),
    re.compile(r"lãng mạn|romantic", re.IGNORECASE),
    re.compile(r"view đẹp|tầm nhìn đẹp|view đỉnh|view thoáng", re.IGNORECASE),
    re.compile(r"yên tĩnh|quiet", re.IGNORECASE),
    re.compile(r"riêng tư|privacy", re.IGNORECASE),
    re.compile(r"ấm cúng|ấm áp|cozy", re.IGNORECASE),
    re.compile(r"sang trọng|luxury", re.IGNORECASE),
    re.compile(r"phục vụ tốt|phục vụ chu đáo|phục vụ tận tình|nhân viên nhiệt tình|thân thiện", re.IGNORECASE),
    re.compile(r"chuyên hẹn hò|hợp hẹn hò|phù hợp hẹn hò|thích hợp hẹn hò|không gian hẹn hò|lý tưởng cho hẹn hò|buổi hẹn hò|chuyên về hẹn hò", re.IGNORECASE),
    re.compile(r"thưởng thức đồ uống và trò chuyện|dạo chơi và kết thúc lịch trình", re.IGNORECASE),
    re.compile(r"chill|thơ mộng|thân mật|tinh tế", re.IGNORECASE),
    re.compile(r"ngon miệng|tuyệt vời|chuẩn vị|đậm đà", re.IGNORECASE),
    re.compile(r"điểm tổng hợp", re.IGNORECASE),
    re.compile(r"\b\d+(\.\d+)?/10\b"),
    re.compile(r"\b\d+(\.\d+)?\s*(sao|star)\b", re.IGNORECASE),
]


def is_reason_compliant(reason: str, venue_name: Optional[str] = None) -> bool:
    """Check if reason strictly complies with BR-PLC-19 and BR-PLC-21.

    If venue_name is provided, its official literal brand name is masked so official names
    containing keywords (e.g. 'Cà Phê Lãng Mạn') do not trigger false rejections.
    """
    if not reason or not reason.strip():
        return False
    check_text = reason
    if venue_name and venue_name.strip():
        check_text = check_text.replace(venue_name.strip(), "[OFFICIAL_VENUE_NAME]")
    for pat in FORBIDDEN_REASON_PATTERNS:
        if pat.search(check_text):
            return False
    return True


def build_factual_reason_for_venue(venue_data: dict) -> str:
    """Construct a clean, factual reason strictly adhering to BR-PLC-21.

    Allowed attributes:
    - Venue category (Nhà hàng, Quán cà phê, Bar...)
    - Factual price range (if verified)
    - District / neighbor geographic proximity
    - Factual opening hours (if verified)
    - Cuisine / dish tags (if present and factual, strictly excluding review-derived claims)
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

    # Clean tags / cuisine - strictly exclude subjective review & couple_score terms (BR-PLC-21)
    forbidden_tag_words = (
        "hẹn hò", "lãng mạn", "view đẹp", "tầm nhìn đẹp", "yên tĩnh", "riêng tư",
        "đánh giá cao", "thực khách yêu thích", "được yêu thích", "phục vụ tốt",
        "ấm cúng", "sang trọng", "view", "romantic", "quiet", "privacy",
        "chill", "thơ mộng", "thân mật", "tinh tế", "chu đáo", "nhiệt tình",
        "thân thiện", "ngon miệng", "tuyệt vời", "đậm đà", "chuẩn vị"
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

    parts = []
    if clean_cuisine:
        if "ẩm thực" in clean_cuisine.lower() or "món" in clean_cuisine.lower():
            parts.append(f"{cat_vn} chuyên {clean_cuisine} tại {dist}")
        else:
            parts.append(f"{cat_vn} chuyên ẩm thực {clean_cuisine} tại {dist}")
    elif clean_tags:
        parts.append(f"{cat_vn} với đặc trưng {clean_tags[0]} tại {dist}")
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


_THINK_BLOCK = re.compile(r"<think>[\s\S]*?</think>", re.IGNORECASE)
_CODE_FENCE = re.compile(r"```[ \t]*(?:json|JSON)?[ \t]*\r?\n?([\s\S]*?)```")


def _strip_reasoning(text: str) -> str:
    """Remove <think>...</think> blocks emitted by reasoning models.

    A stray closing tag (opening tag cut off or never sent) keeps only what follows it; an unclosed opening tag drops
    everything after it, because that is unfinished reasoning, not the answer.
    """
    cleaned = _THINK_BLOCK.sub("", text)
    lower = cleaned.lower()
    close_idx = lower.rfind("</think>")
    if close_idx != -1:
        cleaned = cleaned[close_idx + len("</think>"):]
        lower = cleaned.lower()
    open_idx = lower.find("<think>")
    if open_idx != -1:
        cleaned = cleaned[:open_idx]
    return cleaned.strip()


def _balanced_objects(text: str):
    """Yield every top-level balanced {...} substring, left to right.

    Braces inside JSON strings (and escaped quotes) are ignored. An object that never closes (output cut mid-JSON)
    yields nothing.
    """
    depth = 0
    start = -1
    in_string = False
    escaped = False
    for i, ch in enumerate(text):
        if in_string:
            if escaped:
                escaped = False
            elif ch == "\\":
                escaped = True
            elif ch == '"':
                in_string = False
            continue
        if ch == '"':
            # Quotes only matter inside an object; prose quotes before the JSON must not hide the opening brace.
            if depth > 0:
                in_string = True
        elif ch == "{":
            if depth == 0:
                start = i
            depth += 1
        elif ch == "}" and depth > 0:
            depth -= 1
            if depth == 0:
                yield text[start:i + 1]


def _loads_dict(candidate: str) -> Optional[dict]:
    try:
        value = json.loads(candidate)
    except (ValueError, TypeError):
        return None
    return value if isinstance(value, dict) else None


def extract_json_from_text(text: str) -> Optional[dict]:
    """Extract a JSON object (dict) from a raw model response.

    Tolerates <think>...</think> reasoning blocks, ```json fences and extra prose before or after the JSON (takes the
    outermost balanced {...}). Returns None when no complete object exists, e.g. output truncated at max_tokens;
    never raises.
    """
    if not text or not isinstance(text, str):
        return None

    cleaned = _strip_reasoning(text)
    if not cleaned:
        return None

    # 1. Whole answer is JSON.
    direct = _loads_dict(cleaned)
    if direct is not None:
        return direct

    # 2. Markdown code fences ```json ... ``` (first fence that holds an object wins).
    for match in _CODE_FENCE.finditer(cleaned):
        fenced = match.group(1).strip()
        found = _loads_dict(fenced)
        if found is None:
            found = next((d for d in map(_loads_dict, _balanced_objects(fenced)) if d is not None), None)
        if found is not None:
            return found

    # 3. Outermost balanced {...} anywhere in the text (prose before/after, unclosed fence).
    for candidate in _balanced_objects(cleaned):
        found = _loads_dict(candidate)
        if found is not None:
            return found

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
        logger.warning(
            "Suggestion parser: failed to extract valid JSON dict from LLM response (raw length: %d)",
            len(raw_response) if raw_response else 0,
        )
        return [], False

    places_raw = data.get("places")
    if not isinstance(places_raw, list):
        logger.warning(
            "Suggestion parser: 'places' field is missing or not a list (found type: %s)",
            type(places_raw).__name__,
        )
        return [], False

    validated: List[dict] = []
    seen_ids: Set[str] = set()

    for item in places_raw:
        if not isinstance(item, dict):
            continue
        pid = str(item.get("place_id", "")).strip()
        # Strict anti-hallucination check
        if not pid or pid not in valid_candidate_ids:
            logger.debug("Suggestion parser: candidate id '%s' rejected (not in candidate pool)", pid)
            continue
        if pid in seen_ids:
            logger.debug("Suggestion parser: candidate id '%s' rejected (duplicate)", pid)
            continue

        seen_ids.add(pid)
        reason = str(item.get("reason", "")).strip()
        c_info = candidate_lookup.get(pid, {}) if candidate_lookup else {}
        c_name = str(c_info.get("name", "")).strip()

        # BR-PLC-21 & BR-PLC-19: Enforce factual compliance
        if not is_reason_compliant(reason, c_name):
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
    logger.info("Suggestion parser: successfully validated %d/%d places (is_valid=%s)", len(validated), target_count, is_valid)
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
        logger.warning(
            "Plan parser: failed to extract valid JSON dict from LLM response (raw length: %d)",
            len(raw_response) if raw_response else 0,
        )
        return {}, False

    title = str(data.get("title", "")).strip() or "Hành Trình Hẹn Hò Tại Sài Gòn"
    stops_raw = data.get("stops")
    if not isinstance(stops_raw, list) or len(stops_raw) == 0:
        logger.warning(
            "Plan parser: 'stops' field missing or empty in JSON output (found: %s)",
            type(stops_raw).__name__ if stops_raw is not None else "None",
        )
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
            if pid not in valid_satellite_ids:
                logger.warning("Plan parser: stop %d place_id '%s' rejected (not in valid satellite IDs)", idx + 1, pid)
                continue
            if pid in seen_ids:
                logger.warning("Plan parser: stop %d place_id '%s' rejected (duplicate stop)", idx + 1, pid)
                continue

        seen_ids.add(pid)
        reason = str(stop.get("reason", "")).strip()
        c_info = candidate_lookup.get(pid, {}) if candidate_lookup else {}
        c_name = str(c_info.get("name", "Điểm hẹn")).strip()
        c_cat = str(c_info.get("category", "ẩm thực")).strip()
        c_dist = str(c_info.get("district", "TP.HCM")).strip()

        # BR-PLC-21 & BR-PLC-19: Enforce factual compliance for stops
        if not is_reason_compliant(reason, c_name):
            if idx == 0:
                reason = f"Khởi đầu lịch trình tại {c_name} ({c_cat}) tại {c_dist}."
            else:
                reason = f"Chặng tiếp nối tại {c_name} ({c_cat}) tại {c_dist} theo lịch trình di chuyển thuận tiện."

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

    expected_stops = min(stops_count, len(valid_satellite_ids) + 1)
    is_valid = len(validated_stops) >= expected_stops and len(validated_stops) > 0
    logger.info("Plan parser: validated %d/%d stops (expected=%d, is_valid=%s)", len(validated_stops), stops_count, expected_stops, is_valid)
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

    # Additional stops from TOPSIS satellites (time slots with factual reasons per BR-PLC-21)
    time_slots = [
        ("19:50", "21:15"),
        ("21:30", "22:30"),
    ]

    needed = stops - 1
    available_satellites = satellite_candidates_df[satellite_candidates_df["venue_id"] != anchor_id].head(needed)

    for i, (_, s_row) in enumerate(available_satellites.iterrows()):
        s_id = str(s_row["venue_id"]).strip()
        s_name = str(s_row["name"]).strip()
        s_dist = str(s_row.get("district", "")).strip()
        s_cat = str(s_row.get("category", "ẩm thực")).strip()

        slot_start, slot_end = time_slots[min(i, len(time_slots) - 1)]
        stops_list.append({
            "stop_order": len(stops_list) + 1,
            "place_id": s_id,
            "scheduled_start_time": slot_start,
            "scheduled_end_time": slot_end,
            "reason": f"Chặng tiếp nối tại {s_name} ({s_cat}) tại {s_dist} theo lịch trình di chuyển thuận tiện.",
            "is_fixed": False,
        })

    return {"title": title, "stops": stops_list}
