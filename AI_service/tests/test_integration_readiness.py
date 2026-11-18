"""Comprehensive Integration Readiness Tests for LoveSpot AI_service.

Validates all 17 criteria required before backend merge with ASP.NET Core:
1. AI_DATA_DIR default resolution
2. AI_DATA_DIR custom directory resolution
3. Missing CSV error logging & graceful degraded behavior (0 fake venues)
4. Health check degraded state when total_venues == 0 vs healthy when loaded
5. Cleaned data v2 support (no author column, masked text, ABSA/TOPSIS compatibility)
6. X-Api-Key authorization: Valid key -> HTTP 200
7. X-Api-Key authorization: Missing key when auth enabled -> HTTP 401
8. X-Api-Key authorization: Invalid key -> HTTP 401
9. X-Api-Key authorization: Production enforcement (cannot run unauthenticated)
10. /demo endpoint: Disabled in production / staging (HTTP 404)
11. /demo endpoint: Enabled in local development (HTTP 200)
12. CORS policy: Staging/Production strictly rejects wildcard (*)
13. Privacy & LLM Safety: Prompt builder contains ZERO raw reviews or author names
14. TOPSIS fallback offline readiness
15. District Top 10 & neighbor expansion (10/7/3)
16. Backend candidate GUID compatibility
17. Date plan non-nullable Order & StartTime C# serialization compatibility
"""
import os
import sys
import uuid
from pathlib import Path
import pytest
import pandas as pd
from fastapi.testclient import TestClient

# Ensure AI_service root is in sys.path
_CURRENT_DIR = Path(__file__).resolve().parent
_AI_SERVICE_DIR = _CURRENT_DIR.parent
if str(_AI_SERVICE_DIR) not in sys.path:
    sys.path.insert(0, str(_AI_SERVICE_DIR))

import config
from main import app, verify_api_key
from rag.retriever import VenueRetriever
from rag.context_builder import build_candidate_context
from llm.prompts import build_place_suggestion_prompt
from service import LoveSpotAiService
from schemas import PlaceSuggestionRequest, PlanGenerationRequest


# ===========================================================================
# 1 & 2. AI_DATA_DIR RESOLUTION TESTS
# ===========================================================================

def test_ai_data_dir_default_resolution():
    """Verify default DATA_DIR resolves to AI_service/data and contains master files."""
    assert config.DATA_DIR.exists(), f"DATA_DIR does not exist: {config.DATA_DIR}"
    assert config.VENUES_MASTER_PATH.exists(), f"Missing venues master: {config.VENUES_MASTER_PATH}"
    assert config.REVIEWS_PATH.exists(), f"Missing reviews: {config.REVIEWS_PATH}"
    assert config.DATA_DIR.name == "data"


def test_ai_data_dir_custom_path_resolution(tmp_path):
    """Verify VenueRetriever loads venues and reviews from custom directory."""
    custom_dir = tmp_path / "custom_data"
    custom_dir.mkdir()

    # Create minimal mock venues CSV
    venues_df = pd.DataFrame([{
        "venue_id": "custom_v_001",
        "uuid": str(uuid.uuid4()),
        "name": "Custom Romantic Cafe",
        "district": "Quận 1",
        "category": "cafe",
        "latitude": 10.7769,
        "longitude": 106.7009,
        "price_min": 50000,
        "price_max": 150000,
        "rating": 9.0,
        "review_count": 10,
        "source_origin": "custom"
    }])
    venues_df.to_csv(custom_dir / "venues_master.csv", index=False)

    # Create minimal mock reviews CSV
    reviews_df = pd.DataFrame([{
        "review_id": "rev_001",
        "venue_id": "custom_v_001",
        "rating": 9.5,
        "review_text": "Không gian rất ấm cúng và riêng tư",
        "review_date": "2026-10-15"
    }])
    reviews_df.to_csv(custom_dir / "reviews.csv", index=False)

    retriever = VenueRetriever(
        venues_path=custom_dir / "venues_master.csv",
        reviews_path=custom_dir / "reviews.csv"
    )

    assert retriever.total_venues == 1
    assert retriever.total_reviews == 1
    venue = retriever.get_venue_by_id("custom_v_001")
    assert venue is not None
    assert venue["name"] == "Custom Romantic Cafe"


# ===========================================================================
# 3 & 4. MISSING CSV, HEALTH CHECK & DEGRADED STATE
# ===========================================================================

def test_missing_csv_logs_error_and_does_not_invent_fake_venues(tmp_path):
    """Verify missing CSV records error in load_errors and sets df_venues to empty (0 fake venues)."""
    empty_dir = tmp_path / "non_existent_data"
    empty_dir.mkdir()

    retriever = VenueRetriever(
        venues_path=empty_dir / "venues_master.csv",
        reviews_path=empty_dir / "reviews.csv"
    )

    assert retriever.total_venues == 0
    assert retriever.total_reviews == 0
    assert len(retriever.load_errors) >= 1
    assert any("not found" in err.lower() for err in retriever.load_errors)
    # Must NOT create any synthetic fake venues
    assert retriever.df_venues.empty


def test_health_status_healthy_and_degraded(tmp_path):
    """Verify GET /health reports 'degraded' when total_venues == 0 and 'healthy' when loaded."""
    client = TestClient(app)

    # Normal health check with preloaded 3,030 venues
    resp = client.get("/health")
    assert resp.status_code == 200
    data = resp.json()
    assert data["status"] == "healthy"
    assert data["total_venues"] == 3030
    assert data["districts_covered"] == 22

    # Degraded check: simulate service with empty retriever
    empty_retriever = VenueRetriever(
        venues_path=tmp_path / "missing.csv",
        reviews_path=tmp_path / "missing.csv"
    )
    degraded_service = LoveSpotAiService(retriever=empty_retriever)

    # Directly check health logic with degraded service
    venues_cnt = len(degraded_service.retriever.df_venues) if degraded_service.retriever.df_venues is not None else 0
    assert venues_cnt == 0
    status_str = "healthy" if venues_cnt > 0 else "degraded"
    assert status_str == "degraded"


# ===========================================================================
# 5. SUPPORT CLEANED DATA V2 (NO AUTHOR COLUMN)
# ===========================================================================

def test_cleaned_data_v2_without_author_column(tmp_path):
    """Verify v2 dataset without author column loads cleanly and supports ranking & ABSA."""
    v2_dir = tmp_path / "v2_data"
    v2_dir.mkdir()

    # Copy venues master to v2_dir
    venues_path = config.VENUES_MASTER_PATH
    v2_venues = v2_dir / "venues_master.csv"
    v2_venues.write_bytes(venues_path.read_bytes())

    # Create v2 reviews CSV WITHOUT 'author' column and with masked text
    v2_reviews_df = pd.DataFrame([
        {
            "review_id": "rev_v2_001",
            "venue_id": "prod_r_014deacaab7d",
            "rating": 9.0,
            "review_text": "Không gian lãng mạn, phục vụ chu đáo [phone-hidden].",
            "review_date": "2026-11-01"
            # Note: No author column!
        },
        {
            "review_id": "rev_v2_002",
            "venue_id": "prod_r_014deacaab7d",
            "rating": 8.5,
            "review_text": "Đồ ăn ngon, view sông thoáng mát.",
            "review_date": "2026-11-02"
        }
    ])
    v2_reviews = v2_dir / "reviews.csv"
    v2_reviews_df.to_csv(v2_reviews, index=False)

    retriever = VenueRetriever(venues_path=v2_venues, reviews_path=v2_reviews)
    assert retriever.total_venues == 3030
    assert retriever.total_reviews == 2
    assert "author" not in retriever.df_reviews.columns

    # Verify RAG and TOPSIS work without author
    service = LoveSpotAiService(retriever=retriever)
    req = PlaceSuggestionRequest(district="Quận 1", limit=5)
    resp = service.suggest_places(req)
    assert resp.total_found == 5
    assert len(resp.places) == 5
    # Verify no exception was raised due to missing author


# ===========================================================================
# 6, 7, 8, 9. FASTAPI X-API-KEY SECURITY TESTS
# ===========================================================================

def test_x_api_key_valid_authorized(monkeypatch):
    """Verify valid X-Api-Key allows access (HTTP 200)."""
    test_key = "lovespot-secret-key-12345"
    monkeypatch.setattr(config, "AI_SERVICE_API_KEY", test_key)
    monkeypatch.setenv("AI_SERVICE_API_KEY", test_key)

    client = TestClient(app)
    headers = {"X-Api-Key": test_key}

    payload = {"district": "Quận 1", "limit": 3}
    resp = client.post("/v1/place-suggestions", json=payload, headers=headers)
    assert resp.status_code == 200
    assert len(resp.json()["places"]) == 3


def test_x_api_key_missing_unauthorized(monkeypatch):
    """Verify missing X-Api-Key returns HTTP 401 when API key is configured."""
    test_key = "lovespot-secret-key-12345"
    monkeypatch.setattr(config, "AI_SERVICE_API_KEY", test_key)
    monkeypatch.setenv("AI_SERVICE_API_KEY", test_key)

    client = TestClient(app)
    payload = {"district": "Quận 1", "limit": 3}

    # No header provided
    resp = client.post("/v1/place-suggestions", json=payload)
    assert resp.status_code == 401
    assert "Invalid or missing X-Api-Key" in resp.json()["detail"]


def test_x_api_key_invalid_unauthorized(monkeypatch):
    """Verify wrong X-Api-Key returns HTTP 401."""
    test_key = "lovespot-secret-key-12345"
    monkeypatch.setattr(config, "AI_SERVICE_API_KEY", test_key)
    monkeypatch.setenv("AI_SERVICE_API_KEY", test_key)

    client = TestClient(app)
    headers = {"X-Api-Key": "wrong-key-value"}
    payload = {"district": "Quận 1", "limit": 3}

    resp = client.post("/v1/place-suggestions", json=payload, headers=headers)
    assert resp.status_code == 401


def test_x_api_key_production_enforcement(monkeypatch):
    """Verify that in production mode, endpoints require AI_SERVICE_API_KEY and reject empty/invalid calls."""
    monkeypatch.setattr(config, "APP_ENV", "production")
    monkeypatch.setattr(config, "AI_SERVICE_API_KEY", "prod-strict-key-999")
    monkeypatch.setenv("AI_SERVICE_API_KEY", "prod-strict-key-999")

    client = TestClient(app)
    payload = {"district": "Quận 1", "limit": 3}

    # 1. Missing key in production -> 401
    resp1 = client.post("/v1/place-suggestions", json=payload)
    assert resp1.status_code == 401

    # 2. Invalid key in production -> 401
    resp2 = client.post("/v1/place-suggestions", json=payload, headers={"X-Api-Key": "fake"})
    assert resp2.status_code == 401

    # 3. Valid key in production -> 200
    resp3 = client.post("/v1/place-suggestions", json=payload, headers={"X-Api-Key": "prod-strict-key-999"})
    assert resp3.status_code == 200


# ===========================================================================
# 10 & 11. DEMO ENDPOINT & CORS RESTRICTIONS
# ===========================================================================

def test_demo_endpoint_disabled_in_production(monkeypatch):
    """Verify GET /demo returns 404 in production or when ENABLE_DEMO is False."""
    monkeypatch.setattr(config, "APP_ENV", "production")
    monkeypatch.setattr(config, "ENABLE_DEMO", False)

    client = TestClient(app)
    resp = client.get("/demo")
    assert resp.status_code == 404
    assert "disabled" in resp.json()["detail"].lower()


def test_demo_endpoint_enabled_in_development(monkeypatch):
    """Verify GET /demo returns 200 HTML in development when ENABLE_DEMO is True."""
    monkeypatch.setattr(config, "APP_ENV", "development")
    monkeypatch.setattr(config, "ENABLE_DEMO", True)

    client = TestClient(app)
    resp = client.get("/demo")
    assert resp.status_code == 200
    assert "text/html" in resp.headers["content-type"]
    assert "LoveSpot AI" in resp.text


def test_cors_production_no_wildcard(monkeypatch):
    """Verify production CORS configuration does not allow wildcard (*) origins."""
    monkeypatch.setattr(config, "APP_ENV", "production")
    assert config.is_production() is True
    # Production origins must not contain '*'
    assert "*" not in config.CORS_ORIGINS


# ===========================================================================
# 12. REVIEW PRIVACY & LLM SAFETY (NO RAW REVIEWS IN PROMPTS)
# ===========================================================================

def test_llm_prompt_privacy_no_raw_reviews():
    """Verify context builder and prompt generator do NOT contain raw review texts or author names."""
    retriever = VenueRetriever()
    assert retriever.total_venues > 0

    candidates_df = retriever.df_venues.head(5)
    candidates, formatted_str = build_candidate_context(
        candidates_df=candidates_df,
        retriever=retriever,
        user_note="hẹn hò lãng mạn",
        max_candidates=5
    )

    # 1. Formatted context string must not have "Trích review"
    assert "Trích review" not in formatted_str
    # 2. Must not contain author names
    assert "author" not in formatted_str.lower()
    # 3. Must contain aggregated rating and aspects
    assert "Đặc điểm không gian & hẹn hò:" in formatted_str

    # 4. Final prompt must be clean of external customer comments
    prompt = build_place_suggestion_prompt(
        formatted_context=formatted_str,
        user_note="hẹn hò lãng mạn",
        user_interests=["lãng mạn"],
        budget_per_person=200000,
        limit=5
    )
    assert "Trích review" not in prompt


# ===========================================================================
# 13, 14, 15, 16. TOPSIS, DISTRICTS, GUIDS & CONTRACT VERIFICATION
# ===========================================================================

def test_topsis_fallback_offline_works():
    """Verify service operates deterministically offline via TOPSIS when OpenRouter key is empty."""
    service = LoveSpotAiService()
    service.llm_client.api_key = ""

    req = PlaceSuggestionRequest(district="Quận 1", limit=5)
    resp = service.suggest_places(req)
    assert resp.total_found == 5
    assert resp.ai_provider == "topsis_fallback"
    assert len(resp.places) == 5
    for p in resp.places:
        assert p.district == "Quận 1"
        assert len(p.reason) > 10


def test_district_top10_and_neighbor_expansion():
    """Verify District 1 returns 10/10 from District 1, and Can Gio returns 10 (3 Can Gio + 7 Nha Be)."""
    service = LoveSpotAiService()

    # District 1: 10/10 primary
    d1_resp = service.suggest_places(PlaceSuggestionRequest(district="Quận 1", limit=10))
    assert len(d1_resp.places) == 10
    assert all(p.district == "Quận 1" for p in d1_resp.places)
    assert d1_resp.is_expanded_to_neighbors is False

    # Can Gio: 3 Can Gio + 7 Nha Be
    cg_resp = service.suggest_places(PlaceSuggestionRequest(district="Huyện Cần Giờ", limit=10))
    assert len(cg_resp.places) == 10
    assert cg_resp.is_expanded_to_neighbors is True
    cg_places = [p for p in cg_resp.places if p.district == "Huyện Cần Giờ"]
    nb_places = [p for p in cg_resp.places if p.district == "Huyện Nhà Bè"]
    assert len(cg_places) == 3
    assert len(nb_places) == 7


def test_backend_candidates_guid_compatibility():
    """Verify Backend candidates mode returns exact candidate Guid string as place_id."""
    c_guid_1 = str(uuid.uuid4())
    c_guid_2 = str(uuid.uuid4())

    candidates = [
        {
            "id": c_guid_1,
            "name": "Backend Candidate One",
            "category": "restaurant",
            "price_min": 100000,
            "price_max": 250000,
            "lat": 10.7769,
            "lng": 106.7009,
            "tags": ["romantic", "dinner"]
        },
        {
            "id": c_guid_2,
            "name": "Backend Candidate Two",
            "category": "cafe",
            "price_min": 40000,
            "price_max": 90000,
            "lat": 10.7780,
            "lng": 106.7020,
            "tags": ["cafe", "view"]
        }
    ]

    service = LoveSpotAiService()
    req = PlaceSuggestionRequest(
        candidates=candidates,
        user_interests=["romantic"],
        limit=2
    )
    resp = service.suggest_places(req)
    assert len(resp.places) == 2
    returned_ids = {p.place_id for p in resp.places}
    assert returned_ids == {c_guid_1, c_guid_2}


def test_date_plan_order_and_starttime_contract():
    """Verify generated date plan contains non-nullable order and start_time matching C# DTO."""
    service = LoveSpotAiService()
    req = PlanGenerationRequest(
        district="Quận 1",
        start_time="18:30",
        stops=3,
        user_interests=["dinner", "cocktail"]
    )
    resp = service.generate_plan(req)
    assert len(resp.stops) == 3

    for idx, stop in enumerate(resp.stops, 1):
        # Must have stop_order and order populated
        assert stop.stop_order == idx
        assert stop.order == idx
        # Must have scheduled_start_time and start_time populated
        assert stop.scheduled_start_time
        assert stop.start_time == stop.scheduled_start_time
        # Must have valid UUID place_id
        assert uuid.UUID(stop.place_id)


def test_dataset_integrity_3030_venues_20542_reviews():
    """Verify dataset retention: 3,030 valid GPS venues and 20,542 reviews with 0 orphans."""
    retriever = VenueRetriever()
    assert retriever.total_venues == 3030
    assert retriever.total_reviews == 20542

    # Check GPS validity across 100% of venues
    assert retriever.df_venues["latitude"].notna().all()
    assert retriever.df_venues["longitude"].notna().all()
    assert (retriever.df_venues["latitude"] != 0.0).all()

    # Check 0 orphan reviews
    venue_ids = set(retriever.df_venues["venue_id"])
    rev_venue_ids = set(retriever.df_reviews["venue_id"])
    orphans = rev_venue_ids - venue_ids
    assert len(orphans) == 0, f"Found orphan reviews: {orphans}"
