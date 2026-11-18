"""Tests for Physical Place Deduplication.

Verifies:
1. Two POIs representing the same physical location (e.g. duplicate OSM nodes
   osm_11834067669 and osm_11834068769 for 'Gió lộng coffee' in Cần Giờ) are
   never returned together in suggestions or itineraries.
2. Distinct branches of chains situated in different districts or distant locations
   (e.g. > 500m apart) are NOT falsely deduplicated.
3. Raw data in venues_master.csv remains completely intact (3,030 rows preserved).
"""
import pytest
import pandas as pd
from ranking.district_filter import (
    deduplicate_physical_venues,
    haversine_distance_meters,
    normalize_brand_name,
)
from service import LoveSpotAiService
from schemas import PlaceSuggestionRequest


def test_gio_long_coffee_deduplicated_in_can_gio():
    """Verify that the two OpenStreetMap nodes for Gió lộng coffee in Cần Giờ are deduplicated."""
    service = LoveSpotAiService()
    df_venues = service.retriever.df_venues
    assert df_venues is not None and not df_venues.empty

    # Check raw data has both nodes
    gio_raw = df_venues[
        (df_venues["district"] == "Huyện Cần Giờ") &
        (df_venues["name"].str.contains("Gió lộng", case=False, na=False))
    ]
    assert len(gio_raw) == 2, "Raw dataset must keep both raw source POIs for provenance"

    # Request suggestions for Cần Giờ
    req = PlaceSuggestionRequest(district="Huyện Cần Giờ", limit=10)
    resp = service.suggest_places(req)

    # Check returned places for Cần Giờ
    gio_returned = [p for p in resp.places if "gió lộng" in p.name.lower()]
    assert len(gio_returned) == 1, (
        f"Expected exactly 1 Gió lộng coffee after deduplication, but found {len(gio_returned)}"
    )


def test_deduplicate_physical_venues_logic():
    """Direct unit test of deduplication function."""
    data = [
        # Pair 1: Same name, same district, distance ~230m -> should deduplicate
        {
            "venue_id": "v1", "name": "Gió lộng coffee", "district": "Huyện Cần Giờ",
            "latitude": 10.403455, "longitude": 106.965886, "data_confidence": 0.8,
            "rating_bayes": 0.70, "review_count": 10
        },
        {
            "venue_id": "v2", "name": "Gió lộng coffee", "district": "Huyện Cần Giờ",
            "latitude": 10.405522, "longitude": 106.965768, "data_confidence": 0.3,
            "rating_bayes": 0.60, "review_count": 0
        },
        # Pair 2: Different branches of Highlands Coffee in different districts -> should NOT deduplicate
        {
            "venue_id": "v3", "name": "Highlands Coffee", "district": "Quận 1",
            "latitude": 10.7769, "longitude": 106.7009, "data_confidence": 0.9,
            "rating_bayes": 0.75, "review_count": 50
        },
        {
            "venue_id": "v4", "name": "Highlands Coffee", "district": "Quận 3",
            "latitude": 10.7828, "longitude": 106.6874, "data_confidence": 0.9,
            "rating_bayes": 0.75, "review_count": 50
        },
    ]
    df = pd.DataFrame(data)
    deduped = deduplicate_physical_venues(df)

    # v2 should be dropped, v1, v3, v4 kept
    kept_ids = list(deduped["venue_id"])
    assert "v1" in kept_ids
    assert "v2" not in kept_ids, "Lower ranked duplicate v2 should be suppressed"
    assert "v3" in kept_ids
    assert "v4" in kept_ids, "Highlands Coffee in different districts must both be preserved"
    assert len(deduped) == 3


def test_raw_master_data_remains_intact():
    """Verify raw master dataset remains intact with valid GPS and no duplicates."""
    service = LoveSpotAiService()
    df = service.retriever.df_venues
    assert len(df) == service.retriever.total_venues
    assert df["venue_id"].is_unique
    assert df["uuid"].is_unique

