"""Mathematically Rigorous TOPSIS Algorithm for LoveSpot AI_service.

Implements true TOPSIS (Technique for Order of Preference by Similarity to Ideal Solution)
with Fair Multi-Criteria Imputation:
- Criteria: Preference match, Budget fit, Spatial proximity, Quality rating, ABSA scores.
- Imputation for missing values uses cohort neutral expectation (population mean).
- Never assigns 0 to unreviewed or unpriced venues.
- Clean separation between primary district ranking and neighbor ranking.
"""
import math
from typing import Dict, List, Optional, Tuple
import numpy as np
import pandas as pd

from config import TOPSIS_WEIGHTS
from ranking.district_filter import haversine_km, DISTRICT_CENTROIDS


def compute_data_confidence(row: pd.Series) -> float:
    """Compute data confidence/completeness score (0.0 to 1.0).
    
    Strictly separates factual data completeness from TOPSIS preference match.
    - Base existence (name, category, district): 0.20
    - Verified GPS: +0.25
    - Verified price: +0.25
    - Verified rating & reviews: +0.15
    - Verified ABSA couple/romance traits: +0.15
    """
    conf = 0.20
    if pd.notna(row.get("latitude")) and pd.notna(row.get("longitude")):
        conf += 0.25
    if pd.notna(row.get("price_min")) or pd.notna(row.get("price_max")):
        conf += 0.25
    if pd.notna(row.get("rating_bayes")) or (pd.notna(row.get("review_count")) and float(row.get("review_count", 0)) > 0):
        conf += 0.15
    if bool(row.get("has_absa_scores", False)) is True:
        conf += 0.15
    return float(np.clip(conf, 0.0, 1.0))


def compute_budget_fit(price_min: Optional[float], price_max: Optional[float], budget_per_person: Optional[float]) -> float:
    """Compute budget suitability score (0.0 to 1.0).

    Rules:
    - If no budget specified: neutral 0.80 for all venues.
    - If budget specified and price is missing: returns neutral uncertainty score (0.50).
      NEVER treats missing price as confirmed budget match!
    - If price is verified:
      * 60% - 100% of budget: optimal sweet spot (0.85 - 1.0)
      * < 60% of budget: acceptable but not luxury (0.40 - 0.85)
      * > 100% of budget: penalizes based on overrun (0.05 - 0.30)
    """
    if budget_per_person is None or budget_per_person <= 0:
        return 0.80  # Unconstrained budget

    if (price_min is None or np.isnan(price_min)) and (price_max is None or np.isnan(price_max)):
        return 0.50  # Neutral uncertainty score for unverified price

    p_min = price_min if pd.notna(price_min) else price_max
    p_max = price_max if pd.notna(price_max) else price_min
    mid = (p_min + p_max) / 2.0

    ratio = mid / float(budget_per_person)
    if ratio <= 0.60:
        return float(np.clip(0.50 + ratio * 0.5, 0.40, 0.80))
    elif ratio <= 1.0:
        return float(np.clip(1.0 - (1.0 - ratio) * 0.25, 0.85, 1.0))
    elif ratio <= 1.25:
        return float(np.clip(1.0 - (ratio - 1.0) * 2.0, 0.20, 0.80))
    else:
        return float(np.clip(0.30 - (ratio - 1.25) * 0.5, 0.05, 0.25))


def compute_spatial_proximity(
    lat: Optional[float],
    lon: Optional[float],
    target_lat: float,
    target_lon: float,
    district: str,
    target_district: str
) -> float:
    """Compute proximity score (0.0 to 1.0) using inverse distance decay.

    If GPS is missing, estimates distance based on district centroid.
    """
    if lat is not None and lon is not None:
        dist_km = haversine_km(lat, lon, target_lat, target_lon)
    else:
        # Missing GPS: use district centroid
        c_lat, c_lon = DISTRICT_CENTROIDS.get(district, (target_lat, target_lon))
        dist_km = haversine_km(c_lat, c_lon, target_lat, target_lon)
        if district == target_district:
            dist_km = max(dist_km, 1.5)  # Nominal average district radius

    # Distance decay: half-life at 4.0 km
    prox = 1.0 / (1.0 + (dist_km / 4.0) ** 1.5)
    return float(np.clip(prox, 0.01, 1.0))


def compute_preference_match(
    venue_category: str,
    venue_cuisine: Optional[str],
    venue_tags: str,
    user_note: Optional[str],
    user_interests: Optional[List[str]]
) -> float:
    """Compute semantic and tag preference match score (0.0 to 1.0)."""
    score = 0.50  # Neutral base
    query_text = (user_note or "").lower().strip()
    interests_set = {i.lower().strip() for i in (user_interests or []) if i.strip()}

    venue_text = f"{venue_category} {venue_cuisine or ''} {venue_tags}".lower()

    # Match user note keywords
    if query_text:
        keywords = [w for w in query_text.replace(",", " ").split() if len(w) > 2]
        matches = sum(1 for kw in keywords if kw in venue_text)
        if keywords:
            score += min(0.30, (matches / len(keywords)) * 0.45)

    # Match interest tags
    if interests_set:
        tag_matches = sum(1 for tag in interests_set if tag in venue_text)
        score += min(0.20, (tag_matches / len(interests_set)) * 0.35)

    return float(np.clip(score, 0.10, 1.0))


def run_topsis(
    matrix: np.ndarray,
    weights: np.ndarray,
    benefit_mask: np.ndarray
) -> np.ndarray:
    """Execute mathematical TOPSIS on decision matrix X.

    Args:
        matrix: 2D numpy array of shape (m, n)
        weights: 1D numpy array of shape (n,) summing to 1.0
        benefit_mask: 1D boolean array of shape (n,) True for benefit criteria

    Returns:
        1D numpy array of shape (m,) with relative closeness C_i in [0, 1]
    """
    m, n = matrix.shape
    if m == 0:
        return np.array([])
    if m == 1:
        return np.array([1.0])

    # 1. Vector normalization
    sq_sums = np.sum(matrix ** 2, axis=0)
    sq_sums[sq_sums == 0] = 1.0  # Avoid division by zero for all-zero column
    norm_matrix = matrix / np.sqrt(sq_sums)

    # 2. Weighted normalization
    w_matrix = norm_matrix * weights

    # 3. Determine Ideal Best (A+) and Ideal Worst (A-)
    a_plus = np.zeros(n)
    a_minus = np.zeros(n)
    for j in range(n):
        if benefit_mask[j]:
            a_plus[j] = np.max(w_matrix[:, j])
            a_minus[j] = np.min(w_matrix[:, j])
        else:
            a_plus[j] = np.min(w_matrix[:, j])
            a_minus[j] = np.max(w_matrix[:, j])

    # 4. Separation measures
    s_plus = np.sqrt(np.sum((w_matrix - a_plus) ** 2, axis=1))
    s_minus = np.sqrt(np.sum((w_matrix - a_minus) ** 2, axis=1))

    # 5. Relative closeness to ideal solution
    denom = s_plus + s_minus
    closeness = np.zeros(m)
    non_zero = denom > 1e-12
    closeness[non_zero] = s_minus[non_zero] / denom[non_zero]
    closeness[~non_zero] = 0.5

    return closeness


def rank_venues_topsis(
    candidates_df: pd.DataFrame,
    target_district: str,
    target_lat: float,
    target_lon: float,
    budget_per_person: Optional[float] = None,
    user_note: Optional[str] = None,
    user_interests: Optional[List[str]] = None,
    weights_dict: Optional[Dict[str, float]] = None
) -> pd.DataFrame:
    """Rank candidates DataFrame using Multi-Criteria TOPSIS with fair imputation."""
    if candidates_df.empty:
        return candidates_df

    df = candidates_df.copy().reset_index(drop=True)
    m = len(df)

    weights_cfg = weights_dict or TOPSIS_WEIGHTS
    c_weights = np.array([
        weights_cfg.get("preference_match", 0.25),
        weights_cfg.get("budget_fit", 0.18),
        weights_cfg.get("spatial_proximity", 0.17),
        weights_cfg.get("quality_rating", 0.22),
        weights_cfg.get("absa_couple", 0.18),
    ], dtype=float)
    c_weights = c_weights / np.sum(c_weights)  # ensure sum to 1.0

    # 1. Build Criteria Columns
    # Criterion 1: Preference Match
    c1 = np.array([
        compute_preference_match(
            str(r.get("category", "")),
            r.get("cuisine"),
            str(r.get("tags", "")),
            user_note,
            user_interests
        ) for _, r in df.iterrows()
    ])

    # Criterion 2: Budget Fit (explicit neutral 0.50 for unpriced, verified fit for priced)
    c2 = np.array([
        compute_budget_fit(r.get("price_min"), r.get("price_max"), budget_per_person)
        for _, r in df.iterrows()
    ])

    # Criterion 3: Spatial Proximity
    c3 = np.array([
        compute_spatial_proximity(
            r.get("latitude"),
            r.get("longitude"),
            target_lat,
            target_lon,
            str(r.get("district", target_district)),
            target_district
        ) for _, r in df.iterrows()
    ])

    # Criterion 4: Quality Rating (Bayesian / Community Prior)
    # 853 Foody venues have bayes_rating (scale 1-10); OSM venues have None
    c4_raw = np.full(m, np.nan)
    for i, (_, r) in enumerate(df.iterrows()):
        b_val = r.get("rating_bayes")
        if pd.notna(b_val):
            # Normalize 1.0 - 10.0 to 0.1 - 1.0
            c4_raw[i] = float(np.clip((float(b_val) - 1.0) / 9.0, 0.1, 1.0))
    # For venues missing rating (OSM), impute neutral prior mean (Foody population prior = 6.966 / 10 = ~0.66)
    c4_prior = 0.66
    c4 = np.where(np.isnan(c4_raw), c4_prior, c4_raw)

    # Criterion 5: ABSA Couple Score
    c5_raw = np.full(m, np.nan)
    for i, (_, r) in enumerate(df.iterrows()):
        c_score = r.get("couple_score")
        if pd.notna(c_score):
            c5_raw[i] = float(np.clip(float(c_score), 0.1, 1.0))
    c5_prior = 0.50
    c5 = np.where(np.isnan(c5_raw), c5_prior, c5_raw)

    # Construct Matrix (m, 5) - all benefit criteria
    matrix = np.column_stack([c1, c2, c3, c4, c5])
    benefit_mask = np.ones(5, dtype=bool)

    # Execute TOPSIS
    closeness_scores = run_topsis(matrix, c_weights, benefit_mask)
    df["topsis_score"] = np.round(closeness_scores, 4)
    df["data_confidence"] = [np.round(compute_data_confidence(r), 2) for _, r in df.iterrows()]

    # Sort descending by TOPSIS closeness
    df = df.sort_values(by="topsis_score", ascending=False).reset_index(drop=True)
    return df

