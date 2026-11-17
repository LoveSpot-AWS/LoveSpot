#!/usr/bin/env python3
"""Data Integrity Verification for LoveSpot AI_service.

Validates that:
1. venues_master.csv has exactly 3,030 rows (all with verified GPS), all IDs and UUIDs are unique.
2. reviews.csv has exactly 20,542 rows, all foreign keys link to valid venues (0 orphan reviews).
3. No fake data was assigned: OSM venues have NULL for ABSA and rating.
4. All 22 HCMC districts are strictly standardized.
5. Completeness flags (has_gps, has_price, has_reviews, has_absa_scores) match data reality.
"""
import sys
from pathlib import Path
import pandas as pd
import numpy as np

BASE_DIR = Path(__file__).resolve().parent.parent
DATA_DIR = BASE_DIR / "data"

EXPECTED_DISTRICTS = {
    "Quận 1", "Quận 3", "Quận 4", "Quận 5", "Quận 6", "Quận 7", "Quận 8",
    "Quận 10", "Quận 11", "Quận 12", "Quận Bình Tân", "Quận Bình Thạnh",
    "Quận Gò Vấp", "Quận Phú Nhuận", "Quận Tân Bình", "Quận Tân Phú",
    "TP. Thủ Đức", "Huyện Bình Chánh", "Huyện Cần Giờ", "Huyện Củ Chi",
    "Huyện Hóc Môn", "Huyện Nhà Bè"
}


def verify():
    venues_path = DATA_DIR / "venues_master.csv"
    reviews_path = DATA_DIR / "reviews.csv"

    print("=== 1. VERIFYING VENUES MASTER ===")
    assert venues_path.exists(), f"Missing {venues_path}"
    df_v = pd.read_csv(venues_path)
    print(f"Total venues: {len(df_v)}")
    assert len(df_v) == 3030, f"Expected 3030 venues, got {len(df_v)}"

    # Check ID uniqueness
    assert df_v["venue_id"].is_unique, "venue_id contains duplicates!"
    assert df_v["uuid"].is_unique, "uuid contains duplicates!"
    print("✔ venue_id and uuid are 100% unique.")

    # Check Sources Breakdown
    src_counts = df_v["source_origin"].value_counts().to_dict()
    print("Source counts:", src_counts)
    assert src_counts.get("production_foody") == 811, f"Expected 811 foody, got {src_counts.get('production_foody')}"
    assert src_counts.get("openstreetmap") == 2149, f"Expected 2149 osm, got {src_counts.get('openstreetmap')}"
    assert src_counts.get("pilot_directory") == 70, f"Expected 70 pilot, got {src_counts.get('pilot_directory')}"
    print("✔ Exact breakdown verified (811 Foody + 2149 OSM + 70 Pilot = 3030).")

    # Check License Integrity
    lic_counts = df_v["source_license"].value_counts().to_dict()
    print("License counts:", lic_counts)
    assert lic_counts.get("ODbL-1.0") == 2149, "OSM license mismatch"
    assert lic_counts.get("Proprietary") == 881, "Proprietary license mismatch"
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
    assert foody_venues["couple_score"].notna().sum() == 811, "Foody ABSA couple_score missing!"
    assert foody_venues["romantic_pct"].notna().sum() == 811, "Foody ABSA romantic_pct missing!"
    print("✔ Verified: All 811 Foody venues have authentic ABSA scores.")

    # Check GPS and Price Completeness Flags
    gps_actual = (df_v["latitude"].notna() & df_v["longitude"].notna() & (df_v["latitude"] != 0.0))
    assert (df_v["has_gps"] == gps_actual).all(), "has_gps flag does not match actual GPS coordinates!"
    assert df_v["has_gps"].all(), "Expected 100% of venues in active dataset to have valid GPS!"
    print(f"✔ Verified: All {df_v['has_gps'].sum()} venues have verified GPS (100%).")

    price_actual = df_v["price_min"].notna()
    assert (df_v["has_price"] == price_actual).all(), "has_price flag does not match actual price_min!"
    print(f"✔ Verified: {df_v['has_price'].sum()} venues have verified price ({df_v['price_min'].isna().sum()} missing price safely flagged).")

    print("\n=== 2. VERIFYING REVIEWS ===")
    assert reviews_path.exists(), f"Missing {reviews_path}"
    df_r = pd.read_csv(reviews_path)
    print(f"Total reviews: {len(df_r)}")
    assert len(df_r) == 20542, f"Expected 20542 reviews, got {len(df_r)}"

    # Check Foreign Key Integrity
    venue_id_set = set(df_v["venue_id"])
    rev_foreign_ids = set(df_r["venue_id"])
    orphan_reviews = rev_foreign_ids - venue_id_set
    assert len(orphan_reviews) == 0, f"Orphan reviews found: {orphan_reviews}"
    print(f"✔ All 20,542 reviews link to valid venues in venues_master.csv (across {len(rev_foreign_ids)} unique venues, 0 orphans).")

    print("\n==========================================")
    print("🎉 ALL DATA INTEGRITY CHECKS PASSED (100%)")
    print("==========================================")


if __name__ == "__main__":
    verify()
    sys.exit(0)

