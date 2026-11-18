"""RAG Context Builder for LoveSpot LLM.

Packages factual, structured venue candidates with allowed attributes (BR-PLC-21 & BR-PLC-19):
- Category and cuisine / dish types
- Price range (if available)
- District, neighborhood, and address
- Opening hours (if available)

STRICT BR-PLC-19 & BR-PLC-21 PRIVACY & FAIR-USE GUARDRAILS:
- Never includes raw customer review texts or author names.
- Never includes external rating numbers, review counts, or 'Điểm tổng hợp: x/10'.
- Never includes subjective review-derived claims ('lãng mạn', 'view đẹp', 'yên tĩnh', 'đánh giá cao').
- Solely provides factual venue attributes.
"""
from typing import Dict, List, Optional, Tuple
import pandas as pd

from rag.retriever import VenueRetriever


def build_candidate_context(
    candidates_df: pd.DataFrame,
    retriever: VenueRetriever,
    user_note: Optional[str] = None,
    max_candidates: int = 15
) -> Tuple[List[dict], str]:
    """Build structured context list and formatted text prompt block.

    Returns:
        (candidate_dicts, formatted_context_str)
    """
    candidates = []
    lines = []

    subset = candidates_df.head(max_candidates)
    for idx, (_, r) in enumerate(subset.iterrows(), 1):
        vid = str(r["venue_id"]).strip()
        v_uuid = str(r.get("uuid", "")).strip()
        name = str(r["name"]).strip()
        cat = str(r.get("category", "restaurant")).strip()
        dist = str(r.get("district", "")).strip()
        addr = str(r.get("address", "")).strip() if pd.notna(r.get("address")) else "TP.HCM"
        is_neighbor = bool(r.get("is_neighbor_district", False))

        # Price range (only when factual data exists)
        p_min = int(r["price_min"]) if pd.notna(r.get("price_min")) else None
        p_max = int(r["price_max"]) if pd.notna(r.get("price_max")) else None
        if p_min and p_max:
            price_str = f"{p_min:,} - {p_max:,} đ"
        elif p_min:
            price_str = f"Từ {p_min:,} đ"
        else:
            price_str = "Chưa có thông tin giá niêm yết"

        # Cuisine & Tags (allowed factual attributes, strictly exclude review-derived claims & couple_score per BR-PLC-21)
        forbidden_words = (
            "hẹn hò", "lãng mạn", "view đẹp", "tầm nhìn đẹp", "yên tĩnh", "riêng tư",
            "đánh giá cao", "thực khách yêu thích", "được yêu thích", "phục vụ tốt",
            "ấm cúng", "sang trọng", "view", "romantic", "quiet", "privacy", "chill",
            "thơ mộng", "thân mật", "tinh tế", "chu đáo", "nhiệt tình", "thân thiện",
            "ngon miệng", "tuyệt vời", "đậm đà", "chuẩn vị", "hẹn hò lý tưởng",
            "điểm hẹn hò", "không gian hẹn hò"
        )
        cuisine = str(r.get("cuisine", "")).strip() if pd.notna(r.get("cuisine")) else ""
        clean_cuisine = cuisine if (cuisine and not any(f in cuisine.lower() for f in forbidden_words)) else ""
        raw_tags = str(r.get("tags", "")).strip() if pd.notna(r.get("tags")) else ""
        clean_tags = [
            t.strip() for t in raw_tags.replace(";", ",").replace("|", ",").split(",")
            if t.strip() and t.strip().lower() not in ("nan", "none", cat.lower())
            and not any(f in t.strip().lower() for f in forbidden_words)
        ]
        tag_str = ", ".join(clean_tags[:4]) if clean_tags else (clean_cuisine if clean_cuisine else "")

        # Opening hours (allowed factual attribute when available)
        hours = str(r.get("opening_hours", "")).strip() if pd.notna(r.get("opening_hours")) else ""
        has_valid_hours = bool(hours and hours.lower() not in ("nan", "none", ""))
        hours_str = f"Giờ mở cửa: {hours}" if has_valid_hours else None

        c_info = {
            "id": vid,
            "uuid": v_uuid,
            "name": name,
            "category": cat,
            "cuisine": clean_cuisine,
            "tags": tag_str,
            "district": dist,
            "address": addr,
            "price_min": p_min,
            "price_max": p_max,
            "price_display": price_str,
            "opening_hours": hours if has_valid_hours else None,
            "is_neighbor_district": is_neighbor,
            "topsis_score": float(r.get("topsis_score", 0.5)),
        }
        candidates.append(c_info)

        dist_tag = f"[{dist}]" + (" (Quận lân cận)" if is_neighbor else "")
        info_parts = [f"Thể loại: {cat}", f"Khoảng giá: {price_str}"]
        if tag_str and tag_str.lower() != cat.lower():
            info_parts.append(f"Ẩm thực/món: {tag_str}")
        if hours_str:
            info_parts.append(hours_str)

        lines.append(
            f"{idx}. ID: {vid} | {name} {dist_tag}\n"
            f"   - " + " | ".join(info_parts)
        )

    return candidates, "\n".join(lines)
