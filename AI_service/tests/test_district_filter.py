"""Test District Filtering and Neighbor Expansion Logic."""
import sys
from pathlib import Path
import pandas as pd
try:
    import pytest
except ImportError:
    pytest = None

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from ranking.district_filter import (
    normalize_district_name,
    get_neighboring_districts,
    filter_venues_by_district,
    DISTRICT_NEIGHBORS,
)


def test_district_normalization_and_aliases():
    """Verify alias normalization across HCMC districts and landmarks."""
    assert normalize_district_name("q1") == "Quận 1"
    assert normalize_district_name("quan 1") == "Quận 1"
    assert normalize_district_name("district-q1") == "Quận 1"
    assert normalize_district_name("ben thanh") == "Quận 1"

    assert normalize_district_name("q3") == "Quận 3"
    assert normalize_district_name("quan 3") == "Quận 3"

    assert normalize_district_name("thao dien") == "TP. Thủ Đức"
    assert normalize_district_name("thu duc") == "TP. Thủ Đức"
    assert normalize_district_name("q2") == "TP. Thủ Đức"

    assert normalize_district_name("landmark 81") == "Quận Bình Thạnh"
    assert normalize_district_name("binh thanh") == "Quận Bình Thạnh"

    assert normalize_district_name("phu nhuan") == "Quận Phú Nhuận"
    assert normalize_district_name("tan binh") == "Quận Tân Bình"
    assert normalize_district_name("can gio") == "Huyện Cần Giờ"


def test_neighbor_graph_completeness():
    """Verify all 22 HCMC districts have defined neighboring districts."""
    assert len(DISTRICT_NEIGHBORS) == 22
    for dist, neighbors in DISTRICT_NEIGHBORS.items():
        assert len(neighbors) > 0, f"District {dist} has no neighbors defined"
        for n in neighbors:
            assert n in DISTRICT_NEIGHBORS, f"Neighbor {n} is not a valid HCMC district"


def _create_mock_df(counts: dict) -> pd.DataFrame:
    """Helper to create a controlled DataFrame with specific venue counts per district."""
    rows = []
    idx = 1
    for dist, count in counts.items():
        for i in range(count):
            rows.append({
                "venue_id": f"mock_{idx}",
                "uuid": f"00000000-0000-0000-0000-{idx:012d}",
                "name": f"Mock Venue {idx} in {dist}",
                "district": dist,
                "category": "restaurant",
                "is_operating": True,
                "price_min": 100000,
                "price_max": 200000,
            })
            idx += 1
    return pd.DataFrame(rows)


def test_district_filter_sufficient_candidates():
    """Case 1: Primary district has >= 10 matching venues.
    Must return ONLY primary district candidates, NEVER including neighbors.
    """
    mock_df = _create_mock_df({"Quận 1": 15, "Quận 3": 10, "Quận 4": 5})

    filtered_df, is_expanded = filter_venues_by_district(
        df_venues=mock_df,
        primary_district="Quận 1",
        target_count=10
    )

    assert not is_expanded, "Should not expand when primary district has >= 10 venues"
    assert (filtered_df["district"] == "Quận 1").all(), "All venues must be from Quận 1"
    assert len(filtered_df) == 15
    assert (filtered_df["is_neighbor_district"] == False).all()


def test_district_filter_seven_primary_candidates():
    """Case 2: Primary district has exactly 7 matching venues.
    Must take all 7 and supplement from neighbors.
    """
    mock_df = _create_mock_df({"Quận 1": 7, "Quận 3": 8, "Quận 4": 4})

    filtered_df, is_expanded = filter_venues_by_district(
        df_venues=mock_df,
        primary_district="Quận 1",
        target_count=10
    )

    assert is_expanded, "Should expand when primary district has < 10 venues"
    primary_count = len(filtered_df[filtered_df["district"] == "Quận 1"])
    assert primary_count == 7, f"Expected all 7 primary venues, got {primary_count}"

    neighbor_count = len(filtered_df[filtered_df["is_neighbor_district"] == True])
    assert neighbor_count > 0, "Expected supplementary venues from neighbors"

    # Total pool available for ranking should be >= 10
    assert len(filtered_df) >= 10


def test_district_filter_three_primary_candidates():
    """Case 3: Primary district has exactly 3 matching venues.
    Must take all 3 and supplement from neighbors.
    """
    mock_df = _create_mock_df({"Quận 1": 3, "Quận 3": 12, "Quận 4": 5})

    filtered_df, is_expanded = filter_venues_by_district(
        df_venues=mock_df,
        primary_district="Quận 1",
        target_count=10
    )

    assert is_expanded, "Should expand when primary has only 3 venues"
    primary_venues = filtered_df[filtered_df["district"] == "Quận 1"]
    assert len(primary_venues) == 3, "Expected all 3 primary venues"
    assert (primary_venues["is_neighbor_district"] == False).all()

    neighbor_venues = filtered_df[filtered_df["is_neighbor_district"] == True]
    assert len(neighbor_venues) > 0, "Expected neighbor candidates"


def test_district_filter_sparse_district_no_fake_venues():
    """Case 4: Remote district (e.g. Cần Giờ) with total candidates < 10.
    Must return actual count without inventing fake venues!
    """
    mock_df = _create_mock_df({"Huyện Cần Giờ": 2, "Huyện Nhà Bè": 3})

    filtered_df, is_expanded = filter_venues_by_district(
        df_venues=mock_df,
        primary_district="Huyện Cần Giờ",
        target_count=10
    )

    # Total in Cần Giờ + Nhà Bè = 5
    assert len(filtered_df) == 5, f"Expected exactly 5 real venues, got {len(filtered_df)}"
    assert is_expanded, "Should be flagged as expanded"
    assert len(filtered_df[filtered_df["district"] == "Huyện Cần Giờ"]) == 2
    assert len(filtered_df[filtered_df["district"] == "Huyện Nhà Bè"]) == 3


def test_real_master_district_1_abundant():
    """Real Master Data Test: District 1 has 143 venues (> 10).
    Must strictly return only District 1 venues, never expanding to neighbors.
    """
    from config import VENUES_MASTER_PATH
    df_master = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    filtered_df, is_expanded = filter_venues_by_district(
        df_venues=df_master,
        primary_district="Quận 1",
        target_count=10
    )

    assert not is_expanded, "District 1 has 143 venues, must not expand to neighbors"
    assert len(filtered_df) >= 10
    assert (filtered_df["district"] == "Quận 1").all()
    assert (filtered_df["is_neighbor_district"] == False).all()
    assert filtered_df["venue_id"].nunique() == len(filtered_df), "No duplicate venues allowed"


def test_real_master_can_gio_supplemented_by_nha_be():
    """Real Master Data Test: Can Gio has exactly 4 venues (< 10).
    Must take all 4 Can Gio venues and supplement from Nha Be neighbor.
    """
    from config import VENUES_MASTER_PATH
    df_master = pd.read_csv(VENUES_MASTER_PATH, encoding="utf-8-sig")

    filtered_df, is_expanded = filter_venues_by_district(
        df_venues=df_master,
        primary_district="Huyện Cần Giờ",
        target_count=10
    )

    assert is_expanded, "Can Gio has 4 venues, must expand to neighbors"
    can_gio_venues = filtered_df[filtered_df["district"] == "Huyện Cần Giờ"]
    assert len(can_gio_venues) == 4, f"Expected all 4 Can Gio venues, got {len(can_gio_venues)}"
    assert (can_gio_venues["is_neighbor_district"] == False).all()

    # Supplemented from Nha Be
    nha_be_venues = filtered_df[filtered_df["district"] == "Huyện Nhà Bè"]
    assert len(nha_be_venues) > 0, "Expected Nha Be supplementary venues"
    assert (nha_be_venues["is_neighbor_district"] == True).all()

    # Zero duplicate venues
    assert filtered_df["venue_id"].nunique() == len(filtered_df)

