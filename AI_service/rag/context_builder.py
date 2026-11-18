"""RAG Context Builder for LoveSpot LLM.

Packages factual, structured venue candidates with aggregated signals:
- Bayesian quality rating and overall rating
- Aggregated ABSA aspect percentages (romantic, view, quiet, privacy)
- Price range and district / neighborhood information

STRICT PRIVACY & NON-INFRINGEMENT GUARDRAILS:
- Never includes raw customer review texts or author names in LLM prompts.
- Employs solely aggregated statistics to protect customer privacy and comply with data fair-use.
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
        v_uuid = str(r["uuid"]).strip()
        name = str(r["name"]).strip()
        cat = str(r.get("category", "restaurant")).strip()
        dist = str(r.get("district", "")).strip()
        addr = str(r.get("address", "")).strip() if pd.notna(r.get("address")) else "TP.HCM"
        is_neighbor = bool(r.get("is_neighbor_district", False))

        p_min = int(r["price_min"]) if pd.notna(r.get("price_min")) else None
        p_max = int(r["price_max"]) if pd.notna(r.get("price_max")) else None
        price_str = f"{p_min:,} - {p_max:,} đ" if p_min and p_max else "Chưa có giá niêm yết"

        # Aggregated ABSA quality highlights
        aspects = []
        if pd.notna(r.get("romantic_pct")) and float(r["romantic_pct"]) >= 0.70:
            aspects.append(f"lãng mạn: {int(float(r['romantic_pct'])*100)}%")
        if pd.notna(r.get("view_pct")) and float(r["view_pct"]) >= 0.70:
            aspects.append(f"view đẹp: {int(float(r['view_pct'])*100)}%")
        if pd.notna(r.get("quiet_pct")) and float(r["quiet_pct"]) >= 0.70:
            aspects.append(f"yên tĩnh: {int(float(r['quiet_pct'])*100)}%")
        if pd.notna(r.get("privacy_pct")) and float(r["privacy_pct"]) >= 0.70:
            aspects.append(f"riêng tư: {int(float(r['privacy_pct'])*100)}%")

        aspect_str = ", ".join(aspects) if aspects else "Không gian hẹn hò ấm cúng"

        # Aggregated Rating Signals (Privacy-preserving, no raw review text)
        bayes_val = r.get("rating_bayes")
        rating_val = r.get("rating")
        if pd.notna(bayes_val):
            rating_desc = f"Điểm tổng hợp: {float(bayes_val):.1f}/10"
        elif pd.notna(rating_val):
            rating_desc = f"Đánh giá: {float(rating_val):.1f}/10"
        else:
            rating_desc = "Đánh giá: Đang cập nhật"

        c_info = {
            "id": vid,
            "uuid": v_uuid,
            "name": name,
            "category": cat,
            "district": dist,
            "address": addr,
            "price_min": p_min,
            "price_max": p_max,
            "price_display": price_str,
            "aspect_highlights": aspect_str,
            "rating_signal": rating_desc,
            "is_neighbor_district": is_neighbor,
            "topsis_score": float(r.get("topsis_score", 0.5)),
        }
        candidates.append(c_info)

        dist_tag = f"[{dist}]" + (" (Quận lân cận)" if is_neighbor else "")
        lines.append(
            f"{idx}. ID: {vid} | {name} {dist_tag}\n"
            f"   - Thể loại: {cat} | Khoảng giá: {price_str} | {rating_desc}\n"
            f"   - Đặc điểm không gian & hẹn hò: {aspect_str}"
        )

    return candidates, "\n".join(lines)
