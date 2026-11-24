"""Test Multi-Criteria TOPSIS Mathematical Formulation and Fair Imputation."""
import sys
from pathlib import Path
import numpy as np
import pandas as pd
try:
    import pytest
except ImportError:
    pytest = None

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from ranking.topsis import (
    run_topsis,
    rank_venues_topsis,
    compute_budget_fit,
    compute_spatial_proximity,
    compute_preference_match,
    compute_data_confidence,
)
import pytest

# Chạy được không cần thư mục data và không cần khóa OpenRouter (job CI "AI_service pytest").
pytestmark = pytest.mark.no_data


def test_topsis_vector_normalization_and_closeness():
    """Verify TOPSIS closeness is bounded in [0, 1] and orders correctly."""
    # 3 alternatives, 3 benefit criteria
    # Alt 1 is clearly superior, Alt 2 is middle, Alt 3 is worst
    matrix = np.array([
        [0.9, 0.85, 0.95],
        [0.5, 0.50, 0.55],
        [0.1, 0.15, 0.20],
    ])
    weights = np.array([0.4, 0.3, 0.3])
    benefit_mask = np.ones(3, dtype=bool)

    closeness = run_topsis(matrix, weights, benefit_mask)

    assert len(closeness) == 3
    assert (closeness >= 0.0).all() and (closeness <= 1.0).all()
    # Superior alternative must have higher closeness
    assert closeness[0] > closeness[1] > closeness[2]


def test_topsis_edge_cases():
    """Verify single element, empty matrix, and zero-variance columns do not fail."""
    # Empty
    assert len(run_topsis(np.zeros((0, 3)), np.ones(3)/3, np.ones(3, bool))) == 0

    # Single alternative
    single = run_topsis(np.array([[0.5, 0.6, 0.7]]), np.ones(3)/3, np.ones(3, bool))
    assert len(single) == 1
    assert single[0] == 1.0

    # All identical alternatives
    uniform = np.array([
        [0.5, 0.5],
        [0.5, 0.5]
    ])
    closeness_uniform = run_topsis(uniform, np.array([0.5, 0.5]), np.ones(2, bool))
    assert np.allclose(closeness_uniform, 0.5)


def test_fair_imputation_no_zero_penalties():
    """Verify that venues with missing Bayesian rating or price are NOT assigned 0.
    OSM venue without reviews should receive population prior mean (~0.66).
    """
    candidates = pd.DataFrame([
        {
            "venue_id": "foody_high",
            "name": "Foody Star Venue",
            "category": "restaurant",
            "district": "Quận 1",
            "latitude": 10.7769,
            "longitude": 106.7009,
            "price_min": 150000,
            "price_max": 250000,
            "rating_bayes": 8.8,
            "couple_score": 0.85,
            "tags": "romantic, cozy",
            "cuisine": "vietnamese",
            "source_origin": "production_foody",
        },
        {
            "venue_id": "osm_neutral",
            "name": "OSM Charming Cafe",
            "category": "cafe",
            "district": "Quận 1",
            "latitude": 10.7780,
            "longitude": 106.7015,
            "price_min": np.nan,  # Unverified price
            "price_max": np.nan,
            "rating_bayes": np.nan,  # No reviews
            "couple_score": np.nan,  # No ABSA
            "tags": "coffee",
            "cuisine": "coffee",
            "source_origin": "openstreetmap",
        },
        {
            "venue_id": "foody_poor",
            "name": "Foody Low Venue",
            "category": "restaurant",
            "district": "Quận 1",
            "latitude": 10.7750,
            "longitude": 106.7020,
            "price_min": 100000,
            "price_max": 150000,
            "rating_bayes": 4.5,
            "couple_score": 0.30,
            "tags": "fastfood",
            "cuisine": "vietnamese",
            "source_origin": "production_foody",
        }
    ])

    ranked = rank_venues_topsis(
        candidates_df=candidates,
        target_district="Quận 1",
        target_lat=10.7769,
        target_lon=106.7009,
        budget_per_person=200000,
        user_note="buổi hẹn lãng mạn"
    )

    scores = dict(zip(ranked["venue_id"], ranked["topsis_score"]))

    # 1. Star venue should rank highest
    assert scores["foody_high"] > scores["osm_neutral"]

    # 2. OSM neutral venue MUST NOT be penalized with 0 or rank below low-quality foody venue
    assert scores["osm_neutral"] > 0.25, f"OSM score too low (unfairly penalized): {scores['osm_neutral']}"
    assert scores["osm_neutral"] > scores["foody_poor"], (
        f"Neutral OSM venue ({scores['osm_neutral']}) should rank above poor Foody venue ({scores['foody_poor']})"
    )


def test_data_confidence_and_match_score_separation():
    """Verify data_confidence is calculated separately from topsis_score.

    Rich data Foody venue has confidence ~1.0.
    Sparse venue has confidence < 0.60.
    Both have independent, valid topsis match scores.
    """
    rich_row = pd.Series({
        "latitude": 10.7769,
        "longitude": 106.7009,
        "price_min": 150000,
        "price_max": 250000,
        "rating_bayes": 8.8,
        "review_count": 45,
        "has_absa_scores": True,
    })
    sparse_row = pd.Series({
        "latitude": 10.7769,
        "longitude": 106.7009,
        "price_min": np.nan,
        "price_max": np.nan,
        "rating_bayes": np.nan,
        "review_count": 0,
        "has_absa_scores": False,
    })

    conf_rich = compute_data_confidence(rich_row)
    conf_sparse = compute_data_confidence(sparse_row)

    assert conf_rich == 1.0, f"Expected 1.0 confidence for fully verified venue, got {conf_rich}"
    assert conf_sparse <= 0.50, f"Expected <= 0.50 confidence for sparse venue, got {conf_sparse}"


def test_budget_fit_unpriced_does_not_borrow_high_mean():
    """Verify unpriced venues get neutral 0.50 and NEVER borrow high fit from priced venues."""
    budget = 200000

    # 1. Verified perfect fit
    fit_perfect = compute_budget_fit(180000, 200000, budget)
    assert fit_perfect >= 0.90, f"Expected >= 0.90, got {fit_perfect}"

    # 2. Unpriced venue
    fit_unpriced = compute_budget_fit(None, None, budget)
    assert fit_unpriced == 0.50, f"Unpriced venue must get neutral 0.50, got {fit_unpriced}"

    # 3. Verified over-budget venue
    fit_expensive = compute_budget_fit(800000, 1000000, budget)
    assert fit_expensive <= 0.20, f"Over-budget venue must get <= 0.20, got {fit_expensive}"

    # Strict ordering
    assert fit_perfect > fit_unpriced > fit_expensive
