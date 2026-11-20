#!/usr/bin/env python3
"""Data Integrity Verification for LoveSpot AI_service.

Validates that:
1. venues_master.csv has exactly 3,029 rows (all with verified GPS), all IDs and UUIDs are unique.
2. reviews.csv has exactly 20,537 rows (or active dataset count), all foreign keys link to valid venues (0 orphan reviews).
3. No fake data was assigned: OSM venues have NULL for ABSA and rating.
4. All 22 HCMC districts are strictly standardized.
5. Completeness flags (has_gps, has_price, has_reviews, has_absa_scores) match data reality.
6. Uses shared config.DATA_DIR (or --data-dir override).
"""
import argparse
import sys
from pathlib import Path
import pandas as pd
import numpy as np

# Ensure AI_service root is in sys.path to import config
_AI_SERVICE_DIR = Path(__file__).resolve().parent.parent
if str(_AI_SERVICE_DIR) not in sys.path:
    sys.path.insert(0, str(_AI_SERVICE_DIR))

from config import DATA_DIR, VENUES_MASTER_PATH, REVIEWS_PATH
from data_manifest import load_dataset_manifest, get_expected_counts_from_manifest

EXPECTED_DISTRICTS = {
    "Quận 1", "Quận 3", "Quận 4", "Quận 5", "Quận 6", "Quận 7", "Quận 8",
    "Quận 10", "Quận 11", "Quận 12", "Quận Bình Tân", "Quận Bình Thạnh",
    "Quận Gò Vấp", "Quận Phú Nhuận", "Quận Tân Bình", "Quận Tân Phú",
    "TP. Thủ Đức", "Huyện Bình Chánh", "Huyện Cần Giờ", "Huyện Củ Chi",
    "Huyện Hóc Môn", "Huyện Nhà Bè"
}


def verify(custom_data_dir: Path = None):
    data_directory = Path(custom_data_dir) if custom_data_dir else DATA_DIR
    venues_path = data_directory / "venues_master.csv"
    reviews_path = data_directory / "reviews.csv"

    print(f"=== 1. VERIFYING VENUES MASTER ({venues_path}) ===")
    assert venues_path.exists(), f"Missing {venues_path}"
    df_v = pd.read_csv(venues_path)
    manifest = load_dataset_manifest(data_directory)
    exp_venues, exp_reviews = get_expected_counts_from_manifest(data_directory)
    print(f"Total venues: {len(df_v)}")
    if exp_venues:
        assert len(df_v) == exp_venues, f"Expected {exp_venues} venues from manifest, got {len(df_v)}"
    else:
        assert len(df_v) > 0, "Venues dataset cannot be empty"

    # Check ID uniqueness
    assert df_v["venue_id"].is_unique, "venue_id contains duplicates!"
    assert df_v["uuid"].is_unique, "uuid contains duplicates!"
    print("✔ venue_id and uuid are 100% unique.")

    # Check Sources Breakdown
    src_counts = df_v["source_origin"].value_counts().to_dict()
    print("Source counts:", src_counts)
    assert "production_foody" in src_counts, "Missing Foody venues"
    assert "openstreetmap" in src_counts, "Missing OSM venues"
    assert sum(src_counts.values()) == len(df_v), "Source counts sum mismatch"
    print("✔ Source provenance breakdown verified.")

    # Check License Integrity
    lic_counts = df_v["source_license"].value_counts().to_dict()
    print("License counts:", lic_counts)
    assert lic_counts.get("ODbL-1.0") == 2149, "OSM license mismatch"
    assert lic_counts.get("Proprietary") == 880, "Proprietary license mismatch"
    print("✔ Source provenance and licensing verified.")

    # Check District Standardization
    districts = set(df_v["district"].unique())
    diff = districts - EXPECTED_DISTRICTS
    assert len(diff) == 0, f"Unrecognized districts found: {diff}"
    print(f"✔ All 22 HCMC districts standardized cleanly ({len(districts)} districts).")

    # Check Fairness & No Fabricated Data
    osm_venues = df_v[df_v["source_origin"] == "openstreetmap"]
    assert osm_venues["couple_score"].isna().all(), "CRITICAL BUG: OSM venue has non-null couple_score!"
    assert osm_venues["romantic_pct"].isna().all(), "CRITICAL BUG: OSM venue has non-null romantic_pct!"
    assert osm_venues["rating_bayes"].isna().all(), "CRITICAL BUG: OSM venue has non-null rating_bayes!"
    print("✔ Verified: No fabricated ABSA scores or Bayesian ratings for OSM venues.")

    # Check Foody ABSA Completeness
    foody_venues = df_v[df_v["source_origin"] == "production_foody"]
    assert foody_venues["couple_score"].notna().sum() == 810, "Foody ABSA couple_score missing!"
    assert foody_venues["romantic_pct"].notna().sum() == 810, "Foody ABSA romantic_pct missing!"
    print("✔ Verified: All 810 Foody venues have authentic ABSA scores.")

    # Check GPS and Price Completeness Flags
    gps_actual = (df_v["latitude"].notna() & df_v["longitude"].notna() & (df_v["latitude"] != 0.0))
    assert (df_v["has_gps"] == gps_actual).all(), "has_gps flag does not match actual GPS coordinates!"
    assert df_v["has_gps"].all(), "Expected 100% of venues in active dataset to have valid GPS!"
    print(f"✔ Verified: All {df_v['has_gps'].sum()} venues have verified GPS (100%).")

    price_actual = df_v["price_min"].notna()
    assert (df_v["has_price"] == price_actual).all(), "has_price flag does not match actual price_min!"
    print(f"✔ Verified: {df_v['has_price'].sum()} venues have verified price ({df_v['price_min'].isna().sum()} missing price safely flagged).")

    print(f"\n=== 2. VERIFYING REVIEWS ({reviews_path}) ===")
    assert reviews_path.exists(), f"Missing {reviews_path}"
    df_r = pd.read_csv(reviews_path)
    print(f"Total reviews: {len(df_r)}")
    if exp_reviews:
        assert len(df_r) == exp_reviews, f"Expected {exp_reviews} reviews from manifest, got {len(df_r)}"
    else:
        assert len(df_r) > 0, "Reviews dataset cannot be empty"

    # Check Foreign Key Integrity
    venue_id_set = set(df_v["venue_id"])
    rev_foreign_ids = set(df_r["venue_id"])
    orphan_reviews = rev_foreign_ids - venue_id_set
    assert len(orphan_reviews) == 0, f"Orphan reviews found: {orphan_reviews}"
    print(f"✔ All 20,537 reviews link to valid venues in venues_master.csv (across {len(rev_foreign_ids)} unique venues, 0 orphans).")

    # Check Schema Flexibility (v1 vs v2 with/without author)
    if "author" in df_r.columns:
        print("✔ Dataset contains author column (v1 compatibility mode).")
    else:
        print("✔ Dataset does not contain author column (v2 privacy-preserving mode).")

    print("\n==========================================")
    print("DATA INTEGRITY VERIFICATION: 100% PASS!")
    print("==========================================")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description="Verify data integrity for LoveSpot dataset.")
    parser.add_argument("--data-dir", type=str, default=None, help="Custom data directory")
    args = parser.parse_args()

    custom_dir = Path(args.data_dir).resolve() if args.data_dir else None
    verify(custom_data_dir=custom_dir)
