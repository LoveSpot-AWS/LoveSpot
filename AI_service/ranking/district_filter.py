"""Official District Filtering Algorithm for LoveSpot.

Rules:
1. Prioritize strictly the district selected by the user.
2. Only expand to verified neighboring districts if primary district has fewer than 10 matching venues.
3. Example:
   - >= 10 matching in District -> Top 10 exclusively in that District.
   - 7 matching in District -> Take all 7 and supplement 3 from neighbors.
   - 3 matching in District -> Take all 3 and supplement 7 from neighbors.
   - If still < 10 -> Return exact actual count, NEVER fabricate fake venues.
4. Keep exact actual district of each venue for transparent UI display.
"""
import difflib
import math
import re
from typing import Dict, List, Optional, Set, Tuple
import unicodedata
import pandas as pd

# Centroids of 22 HCMC Administrative Units
DISTRICT_CENTROIDS: Dict[str, Tuple[float, float]] = {
    "Quận 1": (10.7769, 106.7009),
    "Quận 3": (10.7828, 106.6874),
    "Quận 4": (10.7578, 106.7013),
    "Quận 5": (10.7554, 106.6664),
    "Quận 6": (10.7471, 106.6346),
    "Quận 7": (10.7328, 106.7183),
    "Quận 8": (10.7225, 106.6582),
    "Quận 10": (10.7716, 106.6664),
    "Quận 11": (10.7635, 106.6508),
    "Quận 12": (10.8672, 106.6413),
    "Quận Bình Tân": (10.7654, 106.6038),
    "Quận Bình Thạnh": (10.8030, 106.7118),
    "Quận Gò Vấp": (10.8388, 106.6658),
    "Quận Phú Nhuận": (10.7963, 106.6874),
    "Quận Tân Bình": (10.8015, 106.6557),
    "Quận Tân Phú": (10.7905, 106.6285),
    "TP. Thủ Đức": (10.8494, 106.7537),
    "Huyện Bình Chánh": (10.6875, 106.5913),
    "Huyện Cần Giờ": (10.4114, 106.9546),
    "Huyện Củ Chi": (11.0067, 106.4952),
    "Huyện Hóc Môn": (10.8842, 106.5913),
    "Huyện Nhà Bè": (10.6953, 106.7289),
}

# Verified Geographical Adjacency Graph for all 22 HCMC districts
# Each neighbor list is sorted by proximity (distance between district centroids)
DISTRICT_NEIGHBORS: Dict[str, List[str]] = {
    "Quận 1": ["Quận 3", "Quận 4", "Quận Bình Thạnh", "Quận 5", "Quận 10", "Quận Phú Nhuận", "TP. Thủ Đức"],
    "Quận 3": ["Quận 1", "Quận Phú Nhuận", "Quận 10", "Quận Tân Bình"],
    "Quận 4": ["Quận 1", "Quận 7", "Quận 8", "TP. Thủ Đức"],
    "Quận 5": ["Quận 10", "Quận 1", "Quận 8", "Quận 11", "Quận 6"],
    "Quận 6": ["Quận 5", "Quận 11", "Quận 8", "Quận Bình Tân"],
    "Quận 7": ["Quận 4", "Huyện Nhà Bè", "Quận 8", "TP. Thủ Đức", "Huyện Bình Chánh"],
    "Quận 8": ["Quận 5", "Quận 4", "Quận 6", "Quận 7", "Huyện Bình Chánh"],
    "Quận 10": ["Quận 3", "Quận 5", "Quận 11", "Quận 1", "Quận Tân Bình"],
    "Quận 11": ["Quận 10", "Quận 5", "Quận Tân Bình", "Quận 6", "Quận Tân Phú"],
    "Quận 12": ["Quận Gò Vấp", "Huyện Hóc Môn", "Quận Tân Bình", "Quận Tân Phú", "Quận Bình Tân", "TP. Thủ Đức"],
    "Quận Bình Tân": ["Quận 6", "Quận Tân Phú", "Quận 11", "Quận 8", "Quận 12", "Huyện Bình Chánh"],
    "Quận Bình Thạnh": ["Quận Phú Nhuận", "Quận 1", "Quận Gò Vấp", "Quận 3", "TP. Thủ Đức"],
    "Quận Gò Vấp": ["Quận Phú Nhuận", "Quận Bình Thạnh", "Quận Tân Bình", "Quận 12"],
    "Quận Phú Nhuận": ["Quận 3", "Quận Bình Thạnh", "Quận Tân Bình", "Quận 1", "Quận Gò Vấp"],
    "Quận Tân Bình": ["Quận Phú Nhuận", "Quận 3", "Quận 10", "Quận Tân Phú", "Quận Gò Vấp", "Quận 11", "Quận 12"],
    "Quận Tân Phú": ["Quận Tân Bình", "Quận 11", "Quận Bình Tân", "Quận 6", "Quận 12"],
    "TP. Thủ Đức": ["Quận Bình Thạnh", "Quận 1", "Quận 4", "Quận 7", "Quận 12"],
    "Huyện Bình Chánh": ["Quận 8", "Quận Bình Tân", "Quận 7", "Huyện Nhà Bè", "Huyện Hóc Môn"],
    "Huyện Cần Giờ": ["Huyện Nhà Bè"],
    "Huyện Củ Chi": ["Huyện Hóc Môn"],
    "Huyện Hóc Môn": ["Quận 12", "Huyện Củ Chi", "Huyện Bình Chánh"],
    "Huyện Nhà Bè": ["Quận 7", "Huyện Bình Chánh", "Huyện Cần Giờ"],
}

# Aliases and landmark normalization mapping
DISTRICT_ALIASES: Dict[str, str] = {
    # District codes
    "q1": "Quận 1", "quan 1": "Quận 1", "d1": "Quận 1", "district-q1": "Quận 1",
    "q3": "Quận 3", "quan 3": "Quận 3", "d3": "Quận 3", "district-q3": "Quận 3",
    "q4": "Quận 4", "quan 4": "Quận 4", "d4": "Quận 4", "district-q4": "Quận 4",
    "q5": "Quận 5", "quan 5": "Quận 5", "d5": "Quận 5", "district-q5": "Quận 5",
    "q6": "Quận 6", "quan 6": "Quận 6", "d6": "Quận 6", "district-q6": "Quận 6",
    "q7": "Quận 7", "quan 7": "Quận 7", "d7": "Quận 7", "district-q7": "Quận 7",
    "q8": "Quận 8", "quan 8": "Quận 8", "d8": "Quận 8", "district-q8": "Quận 8",
    "q10": "Quận 10", "quan 10": "Quận 10", "d10": "Quận 10", "district-q10": "Quận 10",
    "q11": "Quận 11", "quan 11": "Quận 11", "d11": "Quận 11", "district-q11": "Quận 11",
    "q12": "Quận 12", "quan 12": "Quận 12", "d12": "Quận 12", "district-q12": "Quận 12",
    "binh tan": "Quận Bình Tân", "quan binh tan": "Quận Bình Tân", "district-binh-tan": "Quận Bình Tân",
    "binh thanh": "Quận Bình Thạnh", "quan binh thanh": "Quận Bình Thạnh", "district-binh-thanh": "Quận Bình Thạnh",
    "go vap": "Quận Gò Vấp", "quan go vap": "Quận Gò Vấp", "district-go-vap": "Quận Gò Vấp",
    "phu nhuan": "Quận Phú Nhuận", "quan phu nhuan": "Quận Phú Nhuận", "district-phu-nhuan": "Quận Phú Nhuận",
    "tan binh": "Quận Tân Bình", "quan tan binh": "Quận Tân Bình", "district-tan-binh": "Quận Tân Bình",
    "tan phu": "Quận Tân Phú", "quan tan phu": "Quận Tân Phú", "district-tan-phu": "Quận Tân Phú",
    "thu duc": "TP. Thủ Đức", "tp thu duc": "TP. Thủ Đức", "thanh pho thu duc": "TP. Thủ Đức", "district-thu-duc": "TP. Thủ Đức",
    "q2": "TP. Thủ Đức", "quan 2": "TP. Thủ Đức", "district-q2": "TP. Thủ Đức",
    "q9": "TP. Thủ Đức", "quan 9": "TP. Thủ Đức",
    "binh chanh": "Huyện Bình Chánh", "huyen binh chanh": "Huyện Bình Chánh", "district-binh-chanh": "Huyện Bình Chánh",
    "can gio": "Huyện Cần Giờ", "huyen can gio": "Huyện Cần Giờ", "district-can-gio": "Huyện Cần Giờ",
    "cu chi": "Huyện Củ Chi", "huyen cu chi": "Huyện Củ Chi", "district-cu-chi": "Huyện Củ Chi",
    "hoc mon": "Huyện Hóc Môn", "huyen hoc mon": "Huyện Hóc Môn", "district-hoc-mon": "Huyện Hóc Môn",
    "nha be": "Huyện Nhà Bè", "huyen nha be": "Huyện Nhà Bè", "district-nha-be": "Huyện Nhà Bè",
    # Well-known landmarks and areas
    "thao dien": "TP. Thủ Đức", "area-thao-dien": "TP. Thủ Đức",
    "ben thanh": "Quận 1", "cho ben thanh": "Quận 1", "landmark-ben-thanh": "Quận 1",
    "landmark 81": "Quận Bình Thạnh", "landmark-81": "Quận Bình Thạnh",
    "nha tho duc ba": "Quận 1",
    "cho lon": "Quận 5", "pho nguoi hoa": "Quận 5",
    "phu my hung": "Quận 7", "ho ban nguyet": "Quận 7", "cau anh sao": "Quận 7",
    "vinh khanh": "Quận 4", "pho oc vinh khanh": "Quận 4",
    "phan xich long": "Quận Phú Nhuận",
}


def haversine_km(lat1: float, lon1: float, lat2: float, lon2: float) -> float:
    """Compute Haversine distance in kilometers."""
    R = 6371.0
    d_lat = math.radians(lat2 - lat1)
    d_lon = math.radians(lon2 - lon1)
    a = math.sin(d_lat / 2.0) ** 2 + math.cos(math.radians(lat1)) * math.cos(math.radians(lat2)) * math.sin(d_lon / 2.0) ** 2
    return 2.0 * R * math.asin(math.sqrt(a))


def normalize_district_name(district_input: Optional[str], lat: Optional[float] = None, lon: Optional[float] = None) -> Optional[str]:
    """Standardize district input string to one of the 22 HCMC units."""
    if not district_input and lat is not None and lon is not None:
        # Resolve closest centroid
        closest = None
        min_d = float("inf")
        for d_name, (c_lat, c_lon) in DISTRICT_CENTROIDS.items():
            d = haversine_km(lat, lon, c_lat, c_lon)
            if d < min_d:
                min_d = d
                closest = d_name
        return closest

    if not district_input:
        return "Quận 1"

    cleaned = str(district_input).strip().lower()
    if district_input in DISTRICT_CENTROIDS:
        return district_input

    # Direct alias lookup
    if cleaned in DISTRICT_ALIASES:
        return DISTRICT_ALIASES[cleaned]

    # Partial substring check
    for alias, canonical in DISTRICT_ALIASES.items():
        if alias in cleaned:
            return canonical

    return "Quận 1"


def get_neighboring_districts(district: str) -> List[str]:
    """Return ordered list of neighboring districts for the given district."""
    norm = normalize_district_name(district)
    return DISTRICT_NEIGHBORS.get(norm, [])


def filter_venues_by_district(
    df_venues: pd.DataFrame,
    primary_district: str,
    target_count: int = 10,
    budget_max: Optional[int] = None,
    category_intent: Optional[str] = None
) -> Tuple[pd.DataFrame, bool]:
    """Filter venues with strict District Priority Rule:

    1. Prioritize Primary District.
    2. If primary district has >= target_count (10), take ONLY primary district venues.
    3. If primary district has N < target_count, take all N and supplement from neighboring districts.
    4. If total is still < target_count, return actual found without fake venues.

    Returns:
        (filtered_df, is_expanded_to_neighbors)
    """
    norm_primary = normalize_district_name(primary_district)

    # 1. Base eligibility mask (operating and budget)
    mask = df_venues["is_operating"] == True
    if budget_max and budget_max > 0:
        # Match if price_min is within budget * 1.2 OR price is unverified/null
        mask = mask & ((df_venues["price_min"].isna()) | (df_venues["price_min"] <= budget_max * 1.2))

    if category_intent:
        mask = mask & (df_venues["category"] == category_intent.lower().strip())

    eligible = df_venues[mask].copy()

    # 2. Select primary district candidates
    primary_candidates = eligible[eligible["district"] == norm_primary].copy()
    primary_candidates["is_neighbor_district"] = False

    n_primary = len(primary_candidates)

    # Case A: Primary district has sufficient candidates
    if n_primary >= target_count:
        return primary_candidates, False

    # Case B: Primary district has fewer than target_count -> Supplement from neighbors
    needed = target_count - n_primary
    neighbors = get_neighboring_districts(norm_primary)
    
    neighbor_candidates_list = []
    for neighbor in neighbors:
        n_df = eligible[eligible["district"] == neighbor].copy()
        if not n_df.empty:
            n_df["is_neighbor_district"] = True
            neighbor_candidates_list.append(n_df)
            if sum(len(x) for x in neighbor_candidates_list) >= needed * 3:
                # Collect enough candidate pool for ranking
                break

    if neighbor_candidates_list:
        neighbor_pool = pd.concat(neighbor_candidates_list, ignore_index=True)
    else:
        neighbor_pool = pd.DataFrame(columns=df_venues.columns)

    # Combined candidate pool (Primary guaranteed first, neighbors as supplementary)
    combined = pd.concat([primary_candidates, neighbor_pool], ignore_index=True)
    combined = combined.drop_duplicates(subset=["venue_id"]).reset_index(drop=True)
    is_expanded = len(neighbor_pool) > 0 and n_primary < target_count

    return combined, is_expanded


def remove_vietnamese_accents(text: str) -> str:
    """Normalize Vietnamese text by stripping tone diacritics."""
    if not isinstance(text, str):
        return ""
    norm = unicodedata.normalize("NFD", text)
    stripped = "".join(c for c in norm if unicodedata.category(c) != "Mn")
    return stripped.replace("đ", "d").replace("Đ", "D").lower().strip()


def normalize_brand_name(name: str) -> str:
    """Extract clean core brand name for robust duplicate detection."""
    raw = remove_vietnamese_accents(name)
    cleaned = re.sub(r"[^\w\s]", " ", raw)
    words = [w for w in cleaned.split() if w]
    filtered = [w for w in words if w not in {"quan", "tiem"}]
    return " ".join(filtered) if filtered else " ".join(words)


def haversine_distance_meters(
    lat1: Optional[float],
    lon1: Optional[float],
    lat2: Optional[float],
    lon2: Optional[float]
) -> Optional[float]:
    """Calculate Great Circle distance in meters between two coordinates."""
    if (
        lat1 is None or lon1 is None or lat2 is None or lon2 is None or
        pd.isna(lat1) or pd.isna(lon1) or pd.isna(lat2) or pd.isna(lon2)
    ):
        return None
    R = 6371000.0  # Earth radius in meters
    phi1, phi2 = math.radians(lat1), math.radians(lat2)
    dphi = math.radians(lat2 - lat1)
    dlam = math.radians(lon2 - lon1)
    a = math.sin(dphi / 2.0) ** 2 + math.cos(phi1) * math.cos(phi2) * math.sin(dlam / 2.0) ** 2
    return 2.0 * R * math.atan2(math.sqrt(a), math.sqrt(1.0 - a))


def deduplicate_physical_venues(
    df: pd.DataFrame,
    max_distance_meters: float = 300.0,
    name_similarity_threshold: float = 0.85
) -> pd.DataFrame:
    """Detect and remove duplicate physical venues from a candidate pool.

    Identifies POIs representing the exact same physical place (e.g. duplicate OSM nodes
    or Foody vs OSM duplicate listings) based on:
    1. Same district and identical normalized brand name with distance <= max_distance_meters
       (or unverified GPS in both/one).
    2. Same district and fuzzy brand name similarity >= 0.85 with distance <= 150m.

    Preserves candidate order (higher-scored candidate kept) and suppresses redundant duplicates
    without altering raw source data.
    """
    if df.empty or len(df) == 1:
        return df

    records = df.to_dict("records")
    keep_indices = []
    dropped_ids: Set[str] = set()

    for i in range(len(records)):
        r1 = records[i]
        vid1 = str(r1.get("venue_id", r1.get("place_id", i)))
        if vid1 in dropped_ids:
            continue

        b1 = normalize_brand_name(str(r1.get("name", "")))
        d1 = str(r1.get("district", ""))
        lat1 = r1.get("latitude")
        lon1 = r1.get("longitude")

        for j in range(i + 1, len(records)):
            r2 = records[j]
            vid2 = str(r2.get("venue_id", r2.get("place_id", j)))
            if vid2 in dropped_ids:
                continue

            d2 = str(r2.get("district", ""))
            if d1 != d2:
                continue

            b2 = normalize_brand_name(str(r2.get("name", "")))
            dist_m = haversine_distance_meters(lat1, lon1, r2.get("latitude"), r2.get("longitude"))

            is_dup = False
            if b1 == b2:
                # Same brand name in same district: duplicate if within max_distance_meters or if GPS missing
                if dist_m is None or dist_m <= max_distance_meters:
                    is_dup = True
            else:
                # High brand name similarity within immediate walking proximity (<= 150m)
                sim = difflib.SequenceMatcher(None, b1, b2).ratio()
                if sim >= name_similarity_threshold and dist_m is not None and dist_m <= 150.0:
                    is_dup = True

            if is_dup:
                dropped_ids.add(vid2)

        keep_indices.append(i)

    return df.iloc[keep_indices].reset_index(drop=True)

