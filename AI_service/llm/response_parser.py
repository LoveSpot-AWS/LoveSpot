"""Response Parser and Anti-Hallucination Validator for Gemini LLM.

Ensures LLM responses are strictly compliant with LoveSpot schemas:
- Strips markdown formatting if present.
- Discards any place_id not in the verified candidate list.
- Fallback generation from TOPSIS rankings when LLM output is unavailable or invalid.
"""
import json
import re
from typing import Dict, List, Optional, Set, Tuple
import pandas as pd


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
    target_count: int = 10
) -> Tuple[List[dict], bool]:
    """Parse place suggestions from LLM and filter out hallucinated IDs.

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
        if not reason:
            reason = "Điểm hẹn phù hợp với tiêu chí và không gian yêu cầu."

        validated.append({
            "place_id": pid,
            "rank": len(validated) + 1,
            "reason": reason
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
    stops_count: int = 3
) -> Tuple[dict, bool]:
    """Parse date plan from LLM and validate stop sequence.

    Returns:
        (plan_dict, is_valid)
    """
    data = extract_json_from_text(raw_response)
    if not data or not isinstance(data, dict):
        return {}, False

    title = str(data.get("title", "")).strip() or "Buổi Hẹn Lãng Mạn Tại Sài Gòn"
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
        validated_stops.append({
            "stop_order": len(validated_stops) + 1,
            "place_id": pid,
            "scheduled_start_time": str(stop.get("scheduled_start_time", "18:00")).strip(),
            "scheduled_end_time": str(stop.get("scheduled_end_time", "19:30")).strip(),
            "reason": str(stop.get("reason", "Chặng tiếp nối trong lịch trình.")).strip(),
            "is_fixed": (idx == 0)
        })

        if len(validated_stops) >= stops_count:
            break

    is_valid = len(validated_stops) >= 1
    return {"title": title, "stops": validated_stops}, is_valid


def generate_fallback_suggestion_reasons(
    ranked_candidates_df: pd.DataFrame,
    limit: int = 10
) -> List[dict]:
    """Generate deterministic, human-like reasons directly from TOPSIS rankings and metadata."""
    results = []
    top_candidates = ranked_candidates_df.head(limit)

    for rank, (_, r) in enumerate(top_candidates.iterrows(), 1):
        pid = str(r["venue_id"]).strip()
        name = str(r["name"]).strip()
        district = str(r.get("district", "TP.HCM")).strip()
        cat = str(r.get("category", "ẩm thực")).strip()
        is_neighbor = bool(r.get("is_neighbor_district", False))

        # Check ABSA qualities
        romantic = float(r["romantic_pct"]) if pd.notna(r.get("romantic_pct")) else 0.0
        view = float(r["view_pct"]) if pd.notna(r.get("view_pct")) else 0.0
        quiet = float(r["quiet_pct"]) if pd.notna(r.get("quiet_pct")) else 0.0

        if romantic >= 0.70:
            reason = f"{name} sở hữu bầu không khí lãng mạn, ấm cúng lý tưởng cho buổi hẹn hò cặp đôi tại {district}."
        elif view >= 0.70:
            reason = f"{name} có tầm nhìn đẹp và thoáng đãng, mang đến trải nghiệm khó quên cho hai bạn tại {district}."
        elif quiet >= 0.70:
            reason = f"{name} ghi điểm với không gian riêng tư, yên tĩnh, rất phù hợp cho những cuộc trò chuyện sâu lắng."
        else:
            cat_desc = "ẩm thực" if cat in ["restaurant", "food"] else "thưởng thức cà phê & đồ uống"
            reason = f"Điểm hẹn {cat_desc} nổi bật tại {district} với không gian thanh lịch và đánh giá cao từ thực khách."

        if is_neighbor:
            reason += f" (Gợi ý mở rộng từ khu vực lân cận {district} thuận tiện di chuyển)."

        results.append({
            "place_id": pid,
            "rank": rank,
            "reason": reason
        })

    return results


def generate_fallback_plan(
    anchor_venue: dict,
    satellite_candidates_df: pd.DataFrame,
    start_time: str = "18:00",
    stops: int = 3
) -> dict:
    """Generate clean fallback date itinerary anchored at the selected venue."""
    title = f"Hành Trình Hẹn Hò Tinh Tế Tại {anchor_venue.get('district', 'Sài Gòn')}"
    stops_list = []

    # Stop 1: Anchor
    anchor_id = str(anchor_venue.get("venue_id", anchor_venue.get("id", "")))
    stops_list.append({
        "stop_order": 1,
        "place_id": anchor_id,
        "scheduled_start_time": start_time,
        "scheduled_end_time": "19:30",
        "reason": f"Khởi đầu trọn vẹn tại {anchor_venue.get('name', 'điểm neo')} với bữa tối và không gian ấm cúng.",
        "is_fixed": True
    })

    # Additional stops from TOPSIS satellites
    time_slots = [
        ("19:50", "21:15", "Tiếp nối buổi tối với tách cà phê hoặc cocktail nhẹ nhàng."),
        ("21:30", "22:30", "Dạo chơi thư giãn và kết thúc buổi hẹn ngọt ngào.")
    ]

    needed = stops - 1
    available_satellites = satellite_candidates_df[satellite_candidates_df["venue_id"] != anchor_id].head(needed)

    for i, (_, s_row) in enumerate(available_satellites.iterrows()):
        s_id = str(s_row["venue_id"]).strip()
        slot_start, slot_end, default_reason = time_slots[min(i, len(time_slots) - 1)]
        stops_list.append({
            "stop_order": len(stops_list) + 1,
            "place_id": s_id,
            "scheduled_start_time": slot_start,
            "scheduled_end_time": slot_end,
            "reason": f"Chặng tiếp nối tại {s_row['name']} ({s_row['district']}): {default_reason}",
            "is_fixed": False
        })

    return {"title": title, "stops": stops_list}

