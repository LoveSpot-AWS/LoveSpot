"""Test Data Integrity for LoveSpot AI_service master datasets."""
import os
import sys
from pathlib import Path
import pandas as pd
try:
    import pytest
except ImportError:
    pytest = None

# Add parent directory to sys.path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from config import VENUES_MASTER_PATH, REVIEWS_PATH


def test_master_venues_count_and_uniqueness():
    """Verify master venues has exactly 3,029 venues with 100% unique IDs."""
    assert VENUES_MASTER_PATH.exists(), f"Missing {VENUES_MASTER_PATH}"
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    assert len(df) == 3029, (
        f"[DATA V4 REQUIREMENT] Expected 3,029 venues, got {len(df)}. "
        f"Fresh clones without ZIP v4 read legacy 3,030 dataset. Set AI_DATA_DIR to v4 folder."
    )
    assert df["venue_id"].nunique() == 3029, "Duplicate venue_id detected"
    assert df["uuid"].nunique() == 3029, "Duplicate uuid detected"


def test_data_source_and_license_breakdown():
    """Verify authentic source breakdown and open data licensing."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    sources = df["source_origin"].value_counts().to_dict()
    assert sources.get("openstreetmap") == 2149, f"Unexpected OSM count: {sources}"
    assert sources.get("production_foody") == 810, (
        f"[DATA V4 REQUIREMENT] Expected 810 Foody venues (excluding Foody HCM), got {sources.get('production_foody')}. "
        f"Set AI_DATA_DIR to v4 folder."
    )
    assert sources.get("pilot_directory") == 70, f"Unexpected Pilot count: {sources}"

    licenses = df["source_license"].value_counts().to_dict()
    assert licenses.get("ODbL-1.0") == 2149, f"Unexpected ODbL count: {licenses}"
    assert licenses.get("Proprietary") == 880, f"Unexpected Proprietary count: {licenses}"


def test_no_fabricated_scores_for_osm():
    """Verify OSM venues do not have fabricated ABSA or Bayesian ratings."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    osm_venues = df[df["source_origin"] == "openstreetmap"]
    assert len(osm_venues) == 2149

    # OSM venues must have null/NaN for ABSA scores and bayes ratings
    assert osm_venues["romantic_pct"].isna().all(), "Fabricated romantic_pct found in OSM"
    assert osm_venues["rating_bayes"].isna().all(), "Fabricated rating_bayes found in OSM"
    assert (osm_venues["has_absa_scores"] == False).all(), "has_absa_scores flag incorrect for OSM"


def test_authentic_foody_absa_and_reviews():
    """Verify all 810 Foody venues retain their authentic ABSA and Bayesian ratings."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    foody_venues = df[df["source_origin"] == "production_foody"]
    assert len(foody_venues) == 810

    # All Foody venues have ABSA scores and Bayesian ratings
    assert foody_venues["romantic_pct"].notna().all(), "Missing ABSA romantic_pct in Foody"
    assert foody_venues["rating_bayes"].notna().all(), "Missing rating_bayes in Foody"
    assert (foody_venues["has_absa_scores"] == True).all(), "has_absa_scores flag incorrect for Foody"


def test_reviews_integrity():
    """Verify reviews dataset has exactly 20,537 reviews with zero orphans."""
    assert REVIEWS_PATH.exists(), f"Missing {REVIEWS_PATH}"
    df_revs = pd.read_csv(REVIEWS_PATH, encoding="utf-8-sig")
    df_venues = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    assert len(df_revs) == 20537, (
        f"[DATA V4 REQUIREMENT] Expected 20,537 reviews, got {len(df_revs)}. "
        f"Fresh clones without ZIP v4 read legacy 20,542 dataset. Set AI_DATA_DIR to v4 folder."
    )

    valid_venue_ids = set(df_venues["venue_id"].astype(str))
    review_venue_ids = set(df_revs["venue_id"].astype(str))

    # Zero orphan reviews
    orphan_ids = review_venue_ids - valid_venue_ids
    assert len(orphan_ids) == 0, f"Found orphan reviews with invalid venue_id: {orphan_ids}"


def test_missing_data_transparency_flags():
    """Verify missing data flags match actual NaN counts."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    # GPS (all 3,029 venues have valid GPS)
    has_gps_calc = df["latitude"].notna() & df["longitude"].notna() & (df["latitude"] != 0.0)
    assert (df["has_gps"] == has_gps_calc).all(), "has_gps flag mismatch"
    assert df["has_gps"].all(), "Expected all venues to have valid GPS in active dataset"

    # Price
    has_price_calc = df["price_min"].notna() | df["price_max"].notna()
    assert (df["has_price"] == has_price_calc).all(), "has_price flag mismatch"


def test_foody_venues_without_reviews_explanation():
    """Verify and explain why reviews link to 792 / 810 Foody venues.
    
    18 Foody venues in clean data had 0 reviews in reviews_clean.csv
    (they were in directory but had empty review text or spam-filtered reviews).
    """
    df_venues = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")
    df_revs = pd.read_csv(REVIEWS_PATH, encoding="utf-8-sig")

    foody = df_venues[df_venues["source_origin"] == "production_foody"]
    v_with_revs = set(df_revs["venue_id"].unique())

    foody_without_revs = foody[~foody["venue_id"].isin(v_with_revs)]
    assert len(foody_without_revs) == 18, f"Expected exactly 18 Foody venues without reviews, got {len(foody_without_revs)}"
    # All 792 Foody venues with reviews have valid reviews
    foody_with_revs = foody[foody["venue_id"].isin(v_with_revs)]
    assert len(foody_with_revs) == 792


def test_uuid_v5_determinism_and_stability():
    """Verify UUID v5 is 100% deterministic (RFC 4122) across all 3,029 venues."""
    import uuid
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")
    ns = uuid.uuid5(uuid.NAMESPACE_DNS, "lovespot.app")

    for _, row in df.iterrows():
        expected_uuid = str(uuid.uuid5(ns, str(row["venue_id"])))
        assert row["uuid"] == expected_uuid, f"UUID mismatch for {row['venue_id']}"
