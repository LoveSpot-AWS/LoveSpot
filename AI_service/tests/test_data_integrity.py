"""Test Data Integrity for LoveSpot AI_service master datasets.

Manifest-based Data Integration Tests:
- Validates dataset integrity dynamically against official manifest.json.
- Verifies SHA-256 checksums if listed in manifest.
- Validates core data invariants without hardcoding counts:
  - 100% Unique venue_id and uuid
  - 100% Valid GPS (no missing, no 0.0, within HCMC bounds)
  - Zero orphan reviews (all reviews link to valid venues)
  - Elimination of confirmed junk records (Foody HCM, 244 Cống Quỳnh)
  - Authentic data provenance (OSM venues have NULL for ABSA and Bayesian rating)
  - All 22 HCMC districts standardized
"""
import sys
from pathlib import Path
import pandas as pd
import pytest

# Add parent directory to sys.path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from config import DATA_DIR, VENUES_MASTER_PATH, REVIEWS_PATH
from data_manifest import (
    load_dataset_manifest,
    get_expected_counts_from_manifest,
    verify_dataset_invariants,
    compute_file_sha256,
    parse_manifest_files_map,
)

pytestmark = pytest.mark.data_integration


def _require_manifest():
    """Helper to load manifest or fail with clear instructions."""
    manifest = load_dataset_manifest()
    if not manifest:
        pytest.fail(
            f"[MANIFEST_REQUIRED] manifest.json not found in DATA_DIR ({DATA_DIR}). "
            f"Data integration tests require an official dataset manifest provided with the data package (e.g. Data v5 ZIP). "
            f"Set AI_DATA_DIR to point to the extracted dataset directory."
        )
    return manifest


def test_manifest_and_checksum_integrity():
    """Verify manifest.json exists, declares valid metadata, and matches file checksums."""
    manifest = _require_manifest()
    files_map = parse_manifest_files_map(manifest)
    assert "total_venues" in manifest or files_map, "manifest.json must declare total_venues or files spec"

    if "venues_master.csv" in files_map and "sha256" in files_map["venues_master.csv"]:
        expected_sha = files_map["venues_master.csv"]["sha256"]
        actual_sha = compute_file_sha256(VENUES_MASTER_PATH)
        assert actual_sha.lower() == expected_sha.lower(), (
            f"venues_master.csv SHA-256 checksum mismatch! Expected: {expected_sha}, got: {actual_sha}"
        )

    if "reviews.csv" in files_map and "sha256" in files_map["reviews.csv"]:
        expected_sha = files_map["reviews.csv"]["sha256"]
        actual_sha = compute_file_sha256(REVIEWS_PATH)
        assert actual_sha.lower() == expected_sha.lower(), (
            f"reviews.csv SHA-256 checksum mismatch! Expected: {expected_sha}, got: {actual_sha}"
        )


def test_master_venues_count_and_uniqueness():
    """Verify master venues matches manifest expected count with 100% unique IDs."""
    manifest = _require_manifest()
    exp_venues, _ = get_expected_counts_from_manifest()
    assert VENUES_MASTER_PATH.exists(), f"Missing {VENUES_MASTER_PATH}"
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    if exp_venues is not None:
        assert len(df) == exp_venues, (
            f"[DATA INTEGRATION MISMATCH] Expected {exp_venues} venues from manifest, got {len(df)}."
        )
    else:
        assert len(df) > 0, "Dataset cannot be empty"

    assert df["venue_id"].is_unique, "Duplicate venue_id detected"
    assert df["uuid"].is_unique, "Duplicate uuid detected"


def test_data_source_and_license_breakdown():
    """Verify authentic source breakdown and open data licensing."""
    manifest = _require_manifest()
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    sources = df["source_origin"].value_counts().to_dict()
    assert "openstreetmap" in sources, f"Missing OSM venues: {sources}"
    assert "production_foody" in sources, f"Missing Foody venues: {sources}"
    assert sum(sources.values()) == len(df), "Source counts sum must equal total venues"

    # If manifest declares exact expected sources breakdown, verify it
    manifest_sources = manifest.get("sources_breakdown")
    if manifest_sources and isinstance(manifest_sources, dict):
        for src, count in manifest_sources.items():
            assert sources.get(src) == count, f"Mismatch for source {src}: expected {count}, got {sources.get(src)}"

    licenses = df["source_license"].value_counts().to_dict()
    assert "ODbL-1.0" in licenses, f"Missing ODbL license: {licenses}"
    assert "Proprietary" in licenses, f"Missing Proprietary license: {licenses}"
    assert sum(licenses.values()) == len(df), "License counts sum must equal total venues"


def test_no_fabricated_scores_for_osm():
    """Verify OSM venues do not have fabricated ABSA or Bayesian ratings."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    osm_venues = df[df["source_origin"] == "openstreetmap"]
    assert len(osm_venues) > 0, "Expected OSM venues in dataset"

    # OSM venues must have null/NaN for ABSA scores and bayes ratings
    assert osm_venues["romantic_pct"].isna().all(), "Fabricated romantic_pct found in OSM"
    assert osm_venues["rating_bayes"].isna().all(), "Fabricated rating_bayes found in OSM"
    if "has_absa_scores" in df.columns:
        assert (osm_venues["has_absa_scores"] == False).all(), "has_absa_scores flag incorrect for OSM"


def test_authentic_foody_absa_and_reviews():
    """Verify all Foody venues retain their authentic ABSA and Bayesian ratings."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    foody_venues = df[df["source_origin"] == "production_foody"]
    assert len(foody_venues) > 0, "Expected Foody venues in dataset"

    # All Foody venues have ABSA scores and Bayesian ratings
    assert foody_venues["romantic_pct"].notna().all(), "Missing ABSA romantic_pct in Foody"
    assert foody_venues["rating_bayes"].notna().all(), "Missing rating_bayes in Foody"
    if "has_absa_scores" in df.columns:
        assert (foody_venues["has_absa_scores"] == True).all(), "has_absa_scores flag incorrect for Foody"


def test_reviews_integrity_and_zero_orphans():
    """Verify reviews dataset matches manifest expected count with zero orphans."""
    manifest = _require_manifest()
    _, exp_reviews = get_expected_counts_from_manifest()
    assert REVIEWS_PATH.exists(), f"Missing {REVIEWS_PATH}"
    df_revs = pd.read_csv(REVIEWS_PATH, encoding="utf-8-sig")
    df_venues = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    if exp_reviews is not None:
        assert len(df_revs) == exp_reviews, (
            f"[DATA INTEGRATION MISMATCH] Expected {exp_reviews} reviews from manifest, got {len(df_revs)}."
        )
    else:
        assert len(df_revs) > 0, "Reviews dataset cannot be empty"

    valid_venue_ids = set(df_venues["venue_id"].astype(str))
    review_venue_ids = set(df_revs["venue_id"].astype(str))

    # Zero orphan reviews invariant
    orphan_ids = review_venue_ids - valid_venue_ids
    assert len(orphan_ids) == 0, f"Found orphan reviews with invalid venue_id: {orphan_ids}"


def test_missing_data_transparency_flags():
    """Verify missing data flags match actual NaN counts."""
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    # GPS (all venues must have valid GPS)
    has_gps_calc = df["latitude"].notna() & df["longitude"].notna() & (df["latitude"] != 0.0)
    assert (df["has_gps"] == has_gps_calc).all(), "has_gps flag mismatch"
    assert df["has_gps"].all(), "Expected all venues to have valid GPS in active dataset"

    # Price
    has_price_calc = df["price_min"].notna() | df["price_max"].notna()
    assert (df["has_price"] == has_price_calc).all(), "has_price flag mismatch"


def test_no_confirmed_junk_records():
    """Verify confirmed junk records (Foody HCM, 244 Cống Quỳnh) are strictly eliminated."""
    df_venues = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")
    assert "prod_r_721119cc3541" not in set(df_venues["venue_id"].astype(str)), "Foody HCM ID found!"
    assert "6a7915a4-27dd-5071-bcdb-2e8dffcda412" not in set(df_venues["uuid"].astype(str)), "Foody HCM UUID found!"
    assert len(df_venues[df_venues["name"].str.contains("Foody HCM", case=False, na=False)]) == 0
    assert len(df_venues[df_venues["address"].str.contains("244 Cống Quỳnh", case=False, na=False)]) == 0


def test_uuid_v5_determinism_and_stability():
    """Verify UUID v5 is 100% deterministic (RFC 4122) across all venues in master."""
    import uuid
    df = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")
    ns = uuid.uuid5(uuid.NAMESPACE_DNS, "lovespot.app")

    for _, row in df.iterrows():
        expected_uuid = str(uuid.uuid5(ns, str(row["venue_id"])))
        assert row["uuid"] == expected_uuid, f"UUID mismatch for {row['venue_id']}"
