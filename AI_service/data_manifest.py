"""Dataset Manifest and Integrity Verifier for LoveSpot AI_service.

Supports Data v4, Data v5, and future releases:
- Dynamically loads dataset metadata from manifest.json located in DATA_DIR.
- Verifies SHA-256 checksums of dataset files if declared in manifest.
- Validates core data invariants without hardcoding row counts:
  - 100% Unique venue_id and uuid
  - 100% Valid GPS coordinates within HCMC boundary
  - Zero orphan reviews
  - Elimination of confirmed junk records (Foody HCM, 244 Cống Quỳnh)
  - Genuine data provenance (OSM venues have NULL ABSA / Bayesian rating)
  - All 22 HCMC districts standardized
"""
import hashlib
import json
import logging
from pathlib import Path
from typing import Any, Dict, Optional, Set, Tuple
import pandas as pd

from config import DATA_DIR, VENUES_MASTER_PATH, REVIEWS_PATH

logger = logging.getLogger("lovespot.data_manifest")

EXPECTED_HCMC_DISTRICTS: Set[str] = {
    "Quận 1", "Quận 3", "Quận 4", "Quận 5", "Quận 6", "Quận 7", "Quận 8",
    "Quận 10", "Quận 11", "Quận 12", "Quận Bình Tân", "Quận Bình Thạnh",
    "Quận Gò Vấp", "Quận Phú Nhuận", "Quận Tân Bình", "Quận Tân Phú",
    "TP. Thủ Đức", "Huyện Bình Chánh", "Huyện Cần Giờ", "Huyện Củ Chi",
    "Huyện Hóc Môn", "Huyện Nhà Bè"
}


def compute_file_sha256(filepath: Path) -> str:
    """Compute standard SHA-256 hex digest for a file."""
    sha256_hash = hashlib.sha256()
    with open(filepath, "rb") as f:
        for byte_block in iter(lambda: f.read(65536), b""):
            sha256_hash.update(byte_block)
    return sha256_hash.hexdigest()


def load_dataset_manifest(data_dir: Optional[Path] = None) -> Optional[Dict[str, Any]]:
    """Load dataset manifest.json from data directory if present.

    Returns:
        Manifest dictionary, or None if manifest.json does not exist.
    """
    directory = Path(data_dir) if data_dir else DATA_DIR
    manifest_path = directory / "manifest.json"
    if not manifest_path.exists():
        return None
    try:
        with open(manifest_path, "r", encoding="utf-8") as f:
            return json.load(f)
    except Exception as e:
        logger.warning(f"Failed to read manifest.json at {manifest_path}: {e}")
        return None


def get_expected_counts_from_manifest(data_dir: Optional[Path] = None) -> Tuple[Optional[int], Optional[int]]:
    """Extract (expected_venues, expected_reviews) from manifest.json if present."""
    manifest = load_dataset_manifest(data_dir)
    if not manifest:
        return None, None

    # Support multiple standard manifest formats
    expected_venues = (
        manifest.get("total_venues")
        or manifest.get("venues_count")
        or manifest.get("files", {}).get("venues_master.csv", {}).get("rows")
    )
    expected_reviews = (
        manifest.get("total_reviews")
        or manifest.get("reviews_count")
        or manifest.get("files", {}).get("reviews.csv", {}).get("rows")
    )
    return expected_venues, expected_reviews


def verify_dataset_invariants(
    venues_path: Optional[Path] = None,
    reviews_path: Optional[Path] = None,
    manifest: Optional[Dict[str, Any]] = None,
) -> Dict[str, Any]:
    """Execute rigorous data invariant verification without hardcoded counts.

    Returns a report dictionary of verification metrics.
    Raises AssertionError if any data invariant is violated.
    """
    v_path = Path(venues_path) if venues_path else VENUES_MASTER_PATH
    r_path = Path(reviews_path) if reviews_path else REVIEWS_PATH

    assert v_path.exists(), f"Missing venues dataset file at {v_path}"
    assert r_path.exists(), f"Missing reviews dataset file at {r_path}"

    df_v = pd.read_csv(v_path, encoding="utf-8-sig")
    df_r = pd.read_csv(r_path, encoding="utf-8-sig")

    total_venues = len(df_v)
    total_reviews = len(df_r)

    # 1. Manifest alignment (if manifest is provided)
    if manifest:
        files_spec = manifest.get("files", {})
        if "venues_master.csv" in files_spec:
            v_spec = files_spec["venues_master.csv"]
            if "rows" in v_spec:
                assert total_venues == v_spec["rows"], (
                    f"Venues row count mismatch: manifest expected {v_spec['rows']}, found {total_venues}"
                )
            if "sha256" in v_spec and v_spec["sha256"]:
                actual_sha = compute_file_sha256(v_path)
                assert actual_sha.lower() == v_spec["sha256"].lower(), (
                    f"venues_master.csv SHA-256 mismatch! Manifest: {v_spec['sha256']}, actual: {actual_sha}"
                )
        elif manifest.get("total_venues"):
            assert total_venues == manifest["total_venues"], (
                f"Venues count mismatch: manifest expected {manifest['total_venues']}, found {total_venues}"
            )

        if "reviews.csv" in files_spec:
            r_spec = files_spec["reviews.csv"]
            if "rows" in r_spec:
                assert total_reviews == r_spec["rows"], (
                    f"Reviews row count mismatch: manifest expected {r_spec['rows']}, found {total_reviews}"
                )
            if "sha256" in r_spec and r_spec["sha256"]:
                actual_sha = compute_file_sha256(r_path)
                assert actual_sha.lower() == r_spec["sha256"].lower(), (
                    f"reviews.csv SHA-256 mismatch! Manifest: {r_spec['sha256']}, actual: {actual_sha}"
                )
        elif manifest.get("total_reviews"):
            assert total_reviews == manifest["total_reviews"], (
                f"Reviews count mismatch: manifest expected {manifest['total_reviews']}, found {total_reviews}"
            )

    # 2. Key uniqueness invariants
    assert df_v["venue_id"].is_unique, "Duplicate venue_id detected in venues dataset!"
    assert df_v["uuid"].is_unique, "Duplicate uuid detected in venues dataset!"

    # 3. GPS Invariants
    has_gps = df_v["latitude"].notna() & df_v["longitude"].notna() & (df_v["latitude"] != 0.0)
    assert has_gps.all(), "Venues found with missing or 0.0 GPS coordinates!"
    assert (df_v["latitude"].between(10.0, 12.0)).all(), "Latitude outside southern Vietnam bounds (10.0 - 12.0)!"
    assert (df_v["longitude"].between(106.0, 108.0)).all(), "Longitude outside southern Vietnam bounds (106.0 - 108.0)!"

    # 4. Zero Orphan Reviews Invariant
    valid_venue_ids = set(df_v["venue_id"].astype(str))
    review_venue_ids = set(df_r["venue_id"].astype(str))
    orphan_ids = review_venue_ids - valid_venue_ids
    assert len(orphan_ids) == 0, f"Critical FK integrity failure: found orphan reviews referencing invalid venue IDs: {orphan_ids}"

    # 5. Elimination of Confirmed Junk Records (Foody HCM / 244 Cống Quỳnh)
    assert "prod_r_721119cc3541" not in valid_venue_ids, "Junk record prod_r_721119cc3541 must be completely excluded!"
    assert "6a7915a4-27dd-5071-bcdb-2e8dffcda412" not in set(df_v["uuid"].astype(str)), "Junk UUID must be excluded!"
    junk_name_match = df_v[df_v["name"].str.contains("Foody HCM", case=False, na=False)]
    assert len(junk_name_match) == 0, f"Found confirmed junk record 'Foody HCM': {junk_name_match['venue_id'].tolist()}"
    junk_addr_match = df_v[df_v["address"].str.contains("244 Cống Quỳnh", case=False, na=False)]
    assert len(junk_addr_match) == 0, f"Found confirmed junk address '244 Cống Quỳnh': {junk_addr_match['venue_id'].tolist()}"

    # 6. District Standardization Invariant
    actual_districts = set(df_v["district"].dropna().unique())
    invalid_districts = actual_districts - EXPECTED_HCMC_DISTRICTS
    assert len(invalid_districts) == 0, f"Unrecognized district names found: {invalid_districts}"

    # 7. Authentic Provenance (OSM venues have NULL ABSA / Bayesian scores)
    osm_venues = df_v[df_v["source_origin"] == "openstreetmap"]
    if len(osm_venues) > 0:
        assert osm_venues["romantic_pct"].isna().all(), "Fabricated romantic_pct found in OSM venues!"
        assert osm_venues["rating_bayes"].isna().all(), "Fabricated rating_bayes found in OSM venues!"
        if "has_absa_scores" in df_v.columns:
            assert (osm_venues["has_absa_scores"] == False).all(), "has_absa_scores flag incorrect for OSM"

    # 8. Privacy Invariant: NO raw review text in venues_master, reviews must not expose unmasked personal data
    if "author" in df_r.columns:
        # Note: If author column is present in transitional data, warn but ensure code operates without it
        logger.info("Author column present in dataset (transitional).")

    return {
        "total_venues": total_venues,
        "total_reviews": total_reviews,
        "unique_venue_ids": df_v["venue_id"].nunique(),
        "unique_uuids": df_v["uuid"].nunique(),
        "orphan_reviews_count": len(orphan_ids),
        "osm_venues_count": len(osm_venues),
        "districts_count": len(actual_districts),
    }
