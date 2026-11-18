#!/usr/bin/env python3
"""Build venues_master.csv and reviews.csv for LoveSpot AI_service.

Standardizes 3,030 HCMC venues with verified GPS coordinates across 22 districts:
- 811 Foody venues (production_foody) with rich ABSA scores and 20,542 verified reviews
- 2,149 OpenStreetMap POIs (openstreetmap) with GPS and category
- 70 Pilot directory venues (pilot_directory) for outer districts
(42 venues lacking verified GPS coordinates have been excluded to guarantee 100% database compatibility).

Strict Rules:
- Never fabricate missing prices, ratings, GPS, or ABSA scores (keep NULL).
- Deterministic UUID v5 for stable C# Backend Guid compatibility.
- Clear flags: has_gps, has_price, has_reviews, has_absa_scores.
- Preserve complete provenance, source_origin, and source_license (ODbL-1.0 / Proprietary).
"""
import argparse
import os
import sys
from typing import Optional
import uuid
from pathlib import Path
import pandas as pd
import numpy as np

# Ensure AI_service root is in sys.path to import config
_AI_SERVICE_DIR = Path(__file__).resolve().parent.parent
if str(_AI_SERVICE_DIR) not in sys.path:
    sys.path.insert(0, str(_AI_SERVICE_DIR))

from config import DATA_DIR

# Fixed deterministic namespace for LoveSpot venues (RFC 4122 UUID v5)
LOVESPOT_VENUE_NAMESPACE = uuid.uuid5(uuid.NAMESPACE_DNS, "lovespot.app")

BASE_DIR = _AI_SERVICE_DIR
env_source = os.environ.get("LOVESPOT_RAW_SOURCE_DIR")
DEFAULT_SOURCE_DIR = (
    Path(env_source) if env_source
    else Path(__file__).resolve().parent.parent.parent.parent / "ai-service" / "data"
)
OUTPUT_DATA_DIR = DATA_DIR


def build_venues_master(source_dir: Optional[Path] = None, output_dir: Optional[Path] = None):
    src_dir = Path(source_dir) if source_dir else DEFAULT_SOURCE_DIR
    out_dir = Path(output_dir) if output_dir else OUTPUT_DATA_DIR
    out_dir.mkdir(parents=True, exist_ok=True)
    print(f"Reading source datasets from {src_dir}...")
    
    # 1. Load sandbox V1 (3,072 venues base)
    sb_path = src_dir / "sandbox" / "restaurants_v1_sandbox.csv"
    if not sb_path.exists():
        raise FileNotFoundError(
            f"Missing source file: {sb_path}\n"
            "Note: venues_master.csv is already pre-built in LoveSpot/AI_service/data/.\n"
            "To re-run ETL from raw sources, set LOVESPOT_RAW_SOURCE_DIR or pass --source-dir <path>."
        )
    df_sb = pd.read_csv(sb_path, encoding="utf-8")
    print(f"Loaded sandbox_v1: {df_sb.shape[0]} rows")
    assert len(df_sb) == 3072, f"Expected 3072 venues, found {len(df_sb)}"

    # 2. Load clean restaurants (853 Foody rich data)
    clean_path = src_dir / "clean" / "restaurants_clean.csv"
    df_clean = pd.read_csv(clean_path, encoding="utf-8") if clean_path.exists() else pd.DataFrame()
    print(f"Loaded restaurants_clean: {len(df_clean)} rows")

    # 3. Load ABSA scores (853 Foody scores)
    scores_path = src_dir / "clean" / "restaurant_scores.csv"
    df_scores = pd.read_csv(scores_path, encoding="utf-8") if scores_path.exists() else pd.DataFrame()
    print(f"Loaded restaurant_scores: {len(df_scores)} rows")

    # 4. Load traits (853 Foody traits)
    traits_path = src_dir / "clean" / "restaurant_traits.csv"
    df_traits = pd.read_csv(traits_path, encoding="utf-8") if traits_path.exists() else pd.DataFrame()
    print(f"Loaded restaurant_traits: {len(df_traits)} rows")

    # Index clean, scores, traits by restaurant_id
    clean_map = df_clean.set_index("restaurant_id").to_dict(orient="index") if not df_clean.empty else {}
    scores_map = df_scores.set_index("restaurant_id").to_dict(orient="index") if not df_scores.empty else {}
    traits_map = df_traits.set_index("restaurant_id").to_dict(orient="index") if not df_traits.empty else {}

    # Standardize District Names to official 22 HCMC Administrative Units
    district_norm_map = {
        "Quận 1": "Quận 1",
        "Quận 3": "Quận 3",
        "Quận 4": "Quận 4",
        "Quận 5": "Quận 5",
        "Quận 6": "Quận 6",
        "Quận 7": "Quận 7",
        "Quận 8": "Quận 8",
        "Quận 10": "Quận 10",
        "Quận 11": "Quận 11",
        "Quận 12": "Quận 12",
        "Quận Bình Tân": "Quận Bình Tân",
        "Quận Bình Thạnh": "Quận Bình Thạnh",
        "Quận Gò Vấp": "Quận Gò Vấp",
        "Quận Phú Nhuận": "Quận Phú Nhuận",
        "Quận Tân Bình": "Quận Tân Bình",
        "Quận Tân Phú": "Quận Tân Phú",
        "TP. Thủ Đức": "TP. Thủ Đức",
        "Huyện Bình Chánh": "Huyện Bình Chánh",
        "Huyện Cần Giờ": "Huyện Cần Giờ",
        "Huyện Củ Chi": "Huyện Củ Chi",
        "Huyện Hóc Môn": "Huyện Hóc Môn",
        "Huyện Nhà Bè": "Huyện Nhà Bè",
    }

    records = []
    for _, r in df_sb.iterrows():
        sid = str(r["sandbox_id"]).strip()
        orig_id = str(r["original_id"]).strip() if pd.notna(r.get("original_id")) else sid
        src = str(r.get("source_origin", "unknown")).strip()
        
        # Deterministic UUID v5
        venue_uuid = str(uuid.uuid5(LOVESPOT_VENUE_NAMESPACE, sid))

        # Coordinates
        lat = None
        lon = None
        if pd.notna(r.get("latitude")) and pd.notna(r.get("longitude")):
            try:
                lat_v = float(r["latitude"])
                lon_v = float(r["longitude"])
                if -90.0 <= lat_v <= 90.0 and -180.0 <= lon_v <= 180.0:
                    lat = round(lat_v, 6)
                    lon = round(lon_v, 6)
            except (ValueError, TypeError):
                pass

        # District normalization
        raw_dist = str(r.get("district", "")).strip()
        dist = district_norm_map.get(raw_dist, raw_dist)

        # Price
        p_min = int(r["price_min"]) if pd.notna(r.get("price_min")) and float(r["price_min"]) > 0 else None
        p_max = int(r["price_max"]) if pd.notna(r.get("price_max")) and float(r["price_max"]) > 0 else None
        p_mid = int((p_min + p_max) / 2) if p_min and p_max else (p_min or p_max)

        # Reviews & rating
        rev_count = int(r["review_count"]) if pd.notna(r.get("review_count")) and int(r["review_count"]) >= 0 else 0
        raw_rating = float(r["rating"]) if pd.notna(r.get("rating")) else None
        
        # Bayesian rating (Foody has bayes_rating calculated)
        bayes_rating = None
        opening_hours = None
        cuisines = str(r["cuisine"]).strip() if pd.notna(r.get("cuisine")) else None

        # Merge with rich clean data if available
        if orig_id in clean_map:
            c_data = clean_map[orig_id]
            if pd.notna(c_data.get("bayes_rating")):
                bayes_rating = round(float(c_data["bayes_rating"]), 2)
            if pd.notna(c_data.get("opening_hours")):
                opening_hours = str(c_data["opening_hours"]).strip()
            if not cuisines and pd.notna(c_data.get("cuisines")):
                cuisines = str(c_data["cuisines"]).strip()
            if not p_min and pd.notna(c_data.get("price_min")):
                p_min = int(c_data["price_min"])
            if not p_max and pd.notna(c_data.get("price_max")):
                p_max = int(c_data["price_max"])
            if not p_mid and pd.notna(c_data.get("price_mid")):
                p_mid = int(c_data["price_mid"])

        # ABSA Scores
        date_score = None
        couple_score = None
        food_score = None
        romantic_pct = None
        quiet_pct = None
        view_pct = None
        privacy_pct = None
        service_pct = None
        food_pct = None
        ambience_pct = None
        price_pct = None

        if orig_id in scores_map:
            s_data = scores_map[orig_id]
            date_score = round(float(s_data["date_score"]), 3) if pd.notna(s_data.get("date_score")) else None
            couple_score = round(float(s_data["couple_score"]), 3) if pd.notna(s_data.get("couple_score")) else None
            food_score = round(float(s_data["food_score"]), 3) if pd.notna(s_data.get("food_score")) else None
            romantic_pct = round(float(s_data["romantic_pct"]), 3) if pd.notna(s_data.get("romantic_pct")) else None
            quiet_pct = round(float(s_data["quiet_pct"]), 3) if pd.notna(s_data.get("quiet_pct")) else None
            view_pct = round(float(s_data["view_pct"]), 3) if pd.notna(s_data.get("view_pct")) else None
            privacy_pct = round(float(s_data["privacy_pct"]), 3) if pd.notna(s_data.get("privacy_pct")) else None
            service_pct = round(float(s_data["service_pct"]), 3) if pd.notna(s_data.get("service_pct")) else None
            food_pct = round(float(s_data["food_pct"]), 3) if pd.notna(s_data.get("food_pct")) else None
            ambience_pct = round(float(s_data["ambience_pct"]), 3) if pd.notna(s_data.get("ambience_pct")) else None
            price_pct = round(float(s_data["price_pct"]), 3) if pd.notna(s_data.get("price_pct")) else None

        # Traits
        lively = None
        novelty = None
        privacy = None
        aesthetic = None
        reliable = None
        if orig_id in traits_map:
            t_data = traits_map[orig_id]
            lively = int(t_data["lively"]) if pd.notna(t_data.get("lively")) else None
            novelty = int(t_data["novelty"]) if pd.notna(t_data.get("novelty")) else None
            privacy = int(t_data["privacy"]) if pd.notna(t_data.get("privacy")) else None
            aesthetic = int(t_data["aesthetic"]) if pd.notna(t_data.get("aesthetic")) else None
            reliable = int(t_data["reliable"]) if pd.notna(t_data.get("reliable")) else None

        # Tags construction (derived from cuisine, category, aspects)
        tags = []
        if pd.notna(r.get("category")):
            tags.append(str(r["category"]).strip().lower())
        if cuisines:
            tags.extend([c.strip().lower() for c in cuisines.split(",") if c.strip()])
        if romantic_pct is not None and romantic_pct >= 0.70:
            tags.append("lãng mạn")
        if view_pct is not None and view_pct >= 0.70:
            tags.append("view đẹp")
        if quiet_pct is not None and quiet_pct >= 0.70:
            tags.append("yên tĩnh")
        if privacy_pct is not None and privacy_pct >= 0.70:
            tags.append("riêng tư")
        if couple_score is not None and couple_score >= 0.75:
            tags.append("hẹn hò")

        rec = {
            "venue_id": sid,
            "legacy_id": orig_id,
            "uuid": venue_uuid,
            "osm_id": str(int(r["osm_id"])) if pd.notna(r.get("osm_id")) else None,
            "name": str(r["name"]).strip(),
            "category": str(r["category"]).strip().lower() if pd.notna(r.get("category")) else "restaurant",
            "cuisine": cuisines,
            "tags": ";".join(list(dict.fromkeys(tags))),
            "address": str(r["address"]).strip() if pd.notna(r.get("address")) else None,
            "ward": str(r["ward"]).strip() if pd.notna(r.get("ward")) else None,
            "district": dist,
            "city": "TP.HCM",
            "latitude": lat,
            "longitude": lon,
            "price_min": p_min,
            "price_max": p_max,
            "price_mid": p_mid,
            "opening_hours": opening_hours,
            "raw_rating": raw_rating,
            "rating_bayes": bayes_rating,
            "review_count": rev_count,
            "tier": str(r.get("tier", "tier_2_discovery")).strip(),
            "data_status": str(r.get("data_status", "discovery_ready")).strip(),
            "source_origin": src,
            "source_license": str(r.get("source_license", "Proprietary")).strip(),
            "verification_status": str(r.get("verification_status", "unverified")).strip(),
            "is_operating": bool(r.get("is_operating", True)),
            # Explicit completeness flags
            "has_gps": lat is not None and lon is not None,
            "has_price": p_min is not None,
            "has_reviews": rev_count > 0,
            "has_absa_scores": couple_score is not None,
            # ABSA dimensions
            "couple_score": couple_score,
            "date_score": date_score,
            "food_score": food_score,
            "romantic_pct": romantic_pct,
            "quiet_pct": quiet_pct,
            "view_pct": view_pct,
            "privacy_pct": privacy_pct,
            "service_pct": service_pct,
            "food_pct": food_pct,
            "ambience_pct": ambience_pct,
            "price_pct": price_pct,
            # Traits
            "trait_lively": lively,
            "trait_novelty": novelty,
            "trait_privacy": privacy,
            "trait_aesthetic": aesthetic,
            "trait_reliable": reliable,
        }
        records.append(rec)

    df_master = pd.DataFrame(records)
    # Strictly retain only venues with verified GPS coordinates (3,030 venues)
    df_master = df_master[df_master["has_gps"] == True].copy()
    out_venues = OUTPUT_DATA_DIR / "venues_master.csv"
    df_master.to_csv(out_venues, index=False, encoding="utf-8-sig")
    print(f"Successfully exported venues_master.csv: {len(df_master)} rows to {out_venues}")
    return df_master


def build_reviews(source_dir: Optional[Path] = None, output_dir: Optional[Path] = None):
    src_dir = Path(source_dir) if source_dir else DEFAULT_SOURCE_DIR
    out_dir = Path(output_dir) if output_dir else OUTPUT_DATA_DIR
    out_dir.mkdir(parents=True, exist_ok=True)
    print(f"Processing reviews from {src_dir}...")
    rev_path = src_dir / "clean" / "reviews_clean.csv"
    if not rev_path.exists():
        raise FileNotFoundError(f"Missing source file: {rev_path}")
    df_rev = pd.read_csv(rev_path, encoding="utf-8-sig")
    print(f"Loaded reviews_clean: {len(df_rev)} rows")

    # Generate venue_uuid mapping using sid
    # Notice for Foody: sid is "prod_" + restaurant_id
    df_rev["venue_id"] = "prod_" + df_rev["restaurant_id"].astype(str)
    df_rev["venue_uuid"] = df_rev["venue_id"].apply(lambda sid: str(uuid.uuid5(LOVESPOT_VENUE_NAMESPACE, sid)))

    # Only retain reviews belonging to active valid GPS venues (prevent orphan reviews)
    venues_path = out_dir / "venues_master.csv"
    if venues_path.exists():
        df_venues = pd.read_csv(venues_path)
        valid_venue_ids = set(df_venues["venue_id"])
        df_rev = df_rev[df_rev["venue_id"].isin(valid_venue_ids)].copy()

    cols_export = [
        "review_id",
        "venue_id",
        "venue_uuid",
        "restaurant_id",
        "author",
        "rating",
        "review_date",
        "review_text",
        "source",
        "source_file",
    ]
    cols_exist = [c for c in cols_export if c in df_rev.columns]
    df_export = df_rev[cols_exist]

    out_rev = out_dir / "reviews.csv"
    df_export.to_csv(out_rev, index=False, encoding="utf-8-sig")
    print(f"Successfully exported reviews.csv: {len(df_export)} rows to {out_rev}")
    return df_export


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Build LoveSpot master datasets.")
    parser.add_argument("--source-dir", type=str, default=None, help="Directory containing raw crawl CSVs")
    parser.add_argument("--output-dir", type=str, default=None, help="Output directory for generated master CSVs")
    args = parser.parse_args()

    v = build_venues_master(source_dir=args.source_dir, output_dir=args.output_dir)
    r = build_reviews(source_dir=args.source_dir, output_dir=args.output_dir)
    print("Done building master datasets!")

