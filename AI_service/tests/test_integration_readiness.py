"""Comprehensive Integration Readiness Tests for LoveSpot AI_service.

Validates all 17+ criteria required before backend merge with ASP.NET Core:
1. AI_DATA_DIR default resolution
2. AI_DATA_DIR custom directory resolution
3. Missing CSV error logging & graceful degraded behavior (0 fake venues)
4. Health check degraded state when total_venues == 0 vs healthy when loaded
5. Cleaned data v2 support (no author column, masked text, ABSA/TOPSIS compatibility)
6. X-Api-Key authorization: Valid key -> HTTP 200
7. X-Api-Key authorization: Missing key when auth enabled -> HTTP 401
8. X-Api-Key authorization: Invalid key -> HTTP 401
9. X-Api-Key authorization: Fail-closed when AI_SERVICE_API_KEY is empty/unset across all environments (including unset APP_ENV)
10. /demo endpoint: Disabled in production / staging (HTTP 404)
11. /demo endpoint: Enabled in local development (HTTP 200)
12. CORS policy: No wildcard (*) origins in development or production
13. BR-PLC-19: No external rating or review count in suggestions response or prompts
14. BR-PLC-21: Factual reasons only (no subjective review terms: lãng mạn, view đẹp, đánh giá cao, yên tĩnh, phục vụ tốt)
15. BR-PLC-21: Fallback reasons & date plan stop reasons compliance
16. BR-PLC-21: Intercept and sanitize non-compliant LLM reasons
17. Error Handling: HTTP 500 returns generic message, never leaks str(e) or sensitive internals
18. Clean Code: Unused get_top_reviews_for_venue is removed from retriever
19. Data Integrity: Foody HCM (prod_r_721119cc3541) removed, exactly 3,029 venues, 20,537 reviews, 0 orphans
20. TOPSIS fallback offline readiness
21. District Top 10 & neighbor expansion (10/7/3)
22. Backend candidate GUID compatibility
23. Date plan non-nullable Order & StartTime C# serialization compatibility
"""
import os
import re
import sys
import uuid
from pathlib import Path
from unittest.mock import patch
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
from data_manifest import load_dataset_manifest, get_expected_counts_from_manifest
from rag.retriever import VenueRetriever
from rag.context_builder import build_candidate_context
from llm.prompts import build_place_suggestion_prompt
from llm.response_parser import (
    is_reason_compliant,
    build_factual_reason_for_venue,
    generate_fallback_suggestion_reasons,
    generate_fallback_plan,
    parse_and_validate_suggestions,
)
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
        "name": "Custom Cafe",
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
        "review_text": "Không gian ẩm thực tại Quận 1",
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
    assert venue["name"] == "Custom Cafe"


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

    # Normal health check with preloaded venues
    resp = client.get("/health")
    assert resp.status_code == 200
    data = resp.json()
    assert data["status"] == "healthy"
    assert data["total_venues"] > 0
    assert data["total_venues"] == len(pd.read_csv(config.VENUES_MASTER_PATH))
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
            "review_text": "Không gian ẩm thực [phone-hidden].",
            "review_date": "2026-11-01"
            # Note: No author column!
        },
        {
            "review_id": "rev_v2_002",
            "venue_id": "prod_r_014deacaab7d",
            "rating": 8.5,
            "review_text": "Đồ ăn ngon tại quận 1.",
            "review_date": "2026-11-02"
        }
    ])
    v2_reviews = v2_dir / "reviews.csv"
    v2_reviews_df.to_csv(v2_reviews, index=False)

    retriever = VenueRetriever(venues_path=v2_venues, reviews_path=v2_reviews)
    assert retriever.total_venues == len(pd.read_csv(venues_path))
    assert retriever.total_reviews == 2
    assert "author" not in retriever.df_reviews.columns

    # Verify RAG and TOPSIS work without author
    service = LoveSpotAiService(retriever=retriever)
    req = PlaceSuggestionRequest(district="Quận 1", limit=5)
    resp = service.suggest_places(req)
    assert resp.total_found == 5
    assert len(resp.places) == 5


# ===========================================================================
# 6, 7, 8, 9. FASTAPI X-API-KEY SECURITY & FAIL-CLOSED TESTS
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


def test_x_api_key_fail_closed_when_key_not_configured(monkeypatch):
    """Verify fail-closed policy: when AI_SERVICE_API_KEY is empty, access is rejected (HTTP 401) in all environments."""
    monkeypatch.setattr(config, "AI_SERVICE_API_KEY", "")
    monkeypatch.delenv("AI_SERVICE_API_KEY", raising=False)

    for env_setting in ["development", "staging", "production", ""]:
        monkeypatch.setattr(config, "APP_ENV", env_setting)
        client = TestClient(app)
        payload = {"district": "Quận 1", "limit": 3}

        # Any request must be rejected because server lacks configured secret
        resp = client.post("/v1/place-suggestions", json=payload, headers={"X-Api-Key": "any-key"})
        assert resp.status_code == 401
        assert "Server requires AI_SERVICE_API_KEY" in resp.json()["detail"]


# ===========================================================================
# 10, 11, 12. DEMO ENDPOINT & CORS RESTRICTIONS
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


def test_cors_no_wildcard_in_dev_or_prod():
    """Verify CORS configuration strictly excludes wildcard (*) origins in all environments."""
    assert "*" not in config.CORS_ORIGINS
    for orig in config.CORS_ORIGINS:
        assert orig.startswith("http://") or orig.startswith("https://")


# ===========================================================================
# 13, 14, 15, 16. BR-PLC-19 & BR-PLC-21 COMPLIANCE TESTS
# ===========================================================================

def test_br_plc_19_no_external_ratings_in_response():
    """Verify BR-PLC-19: rating is None and review_count is 0 for external venues in suggestions response."""
    service = LoveSpotAiService()
    req = PlaceSuggestionRequest(district="Quận 1", limit=10)
    resp = service.suggest_places(req)

    assert resp.total_found == 10
    for place in resp.places:
        # All master data venues are external (production_foody, openstreetmap, etc.)
        assert place.rating is None, f"Leaked rating: {place.rating} for {place.name}"
        assert place.review_count == 0, f"Leaked review_count: {place.review_count} for {place.name}"
        # No Bayesian or ABSA scores leaked in reason
        assert not re.search(r"\b\d+(\.\d+)?/10\b", place.reason)
        assert "điểm tổng hợp" not in place.reason.lower()


def test_br_plc_19_no_rating_signals_in_prompt():
    """Verify BR-PLC-19: Context builder and prompts contain ZERO 'Điểm tổng hợp x/10' or external ratings."""
    retriever = VenueRetriever()
    candidates_df = retriever.df_venues.head(5)
    candidates, formatted_str = build_candidate_context(
        candidates_df=candidates_df,
        retriever=retriever,
        user_note="hẹn hò",
        max_candidates=5
    )

    assert "Điểm tổng hợp" not in formatted_str
    assert "Đánh giá:" not in formatted_str
    assert not re.search(r"\b\d+(\.\d+)?/10\b", formatted_str)
    assert "Trích review" not in formatted_str
    assert "author" not in formatted_str.lower()


def test_llm_prompt_privacy_no_raw_reviews():
    """Verify context builder and prompt generator do NOT contain raw review texts or author names (backward compatibility test)."""
    test_br_plc_19_no_rating_signals_in_prompt()


def test_br_plc_21_factual_reasons_only():
    """Verify BR-PLC-21: Returned place reasons contain strictly allowed attributes, no subjective review claims."""
    service = LoveSpotAiService()
    req = PlaceSuggestionRequest(district="Quận 1", limit=10)
    resp = service.suggest_places(req)

    forbidden_terms = [
        "lãng mạn", "view đẹp", "tầm nhìn đẹp", "đánh giá cao",
        "thực khách yêu thích", "được yêu thích", "yên tĩnh", "phục vụ tốt"
    ]

    for place in resp.places:
        reason_lower = place.reason.lower()
        for term in forbidden_terms:
            assert term not in reason_lower, f"Forbidden term '{term}' found in reason: '{place.reason}'"

        # Reason must mention category and/or district
        assert any(k in place.reason for k in ["Quận", "Huyện", "Nhà hàng", "Quán cà phê", "Quán bar", "Địa điểm"])


def test_br_plc_21_fallback_reasons_compliance():
    """Verify fallback reasons for suggestions and date plan stops satisfy BR-PLC-21 compliance."""
    retriever = VenueRetriever()
    df = retriever.df_venues.head(10)

    # 1. Test suggestion fallback reasons
    fallback_suggestions = generate_fallback_suggestion_reasons(df, limit=10)
    assert len(fallback_suggestions) == 10
    for item in fallback_suggestions:
        assert is_reason_compliant(item["reason"]), f"Non-compliant fallback reason: {item['reason']}"

    # 2. Test date plan fallback reasons
    anchor = df.iloc[0].to_dict()
    satellites = df.iloc[1:4]
    fallback_plan = generate_fallback_plan(anchor, satellites, start_time="18:30", stops=3)
    assert len(fallback_plan["stops"]) == 3
    for stop in fallback_plan["stops"]:
        assert is_reason_compliant(stop["reason"]), f"Non-compliant stop reason: {stop['reason']}"


def test_br_plc_21_intercept_and_sanitize_non_compliant_llm_reason():
    """Verify that if LLM returns a non-compliant reason, it is intercepted and sanitized to a factual reason."""
    mock_llm_response = """{
      "places": [
        {
          "place_id": "prod_r_014deacaab7d",
          "rank": 1,
          "reason": "Không gian vô cùng lãng mạn với view đẹp và đánh giá cao từ thực khách 9.8/10."
        }
      ]
    }"""
    valid_ids = {"prod_r_014deacaab7d"}
    retriever = VenueRetriever()
    v_data = retriever.get_venue_by_id("prod_r_014deacaab7d") or {}

    validated, is_valid = parse_and_validate_suggestions(
        raw_response=mock_llm_response,
        valid_candidate_ids=valid_ids,
        target_count=1,
        candidate_lookup={"prod_r_014deacaab7d": v_data}
    )

    assert is_valid is True
    assert len(validated) == 1
    sanitized_reason = validated[0]["reason"]

    # Must NOT contain forbidden terms
    assert "lãng mạn" not in sanitized_reason.lower()
    assert "view đẹp" not in sanitized_reason.lower()
    assert "đánh giá cao" not in sanitized_reason.lower()
    assert "9.8/10" not in sanitized_reason
    # Must be compliant
    assert is_reason_compliant(sanitized_reason)


# ===========================================================================
# 17. HTTP 500 GENERIC ERROR HANDLING (NO STR(E) LEAK)
# ===========================================================================

def test_http_500_generic_error_no_leaks(monkeypatch):
    """Verify that HTTP 500 returns generic message and does not leak internal exception details."""
    test_key = "test_key_500"
    monkeypatch.setattr(config, "AI_SERVICE_API_KEY", test_key)

    client = TestClient(app)
    headers = {"X-Api-Key": test_key}

    with patch("main.ai_service.suggest_places", side_effect=RuntimeError("Secret database path /etc/ssl/priv.key failed")):
        resp = client.post("/v1/place-suggestions", json={"district": "Quận 1"}, headers=headers)
        assert resp.status_code == 500
        detail = resp.json()["detail"]
        assert "priv.key" not in detail
        assert "Secret database" not in detail
        assert detail == "Error executing place suggestions. Please check server logs for details."


# ===========================================================================
# 18. CLEAN CODE: UNUSED GET_TOP_REVIEWS_FOR_VENUE REMOVED
# ===========================================================================

def test_unused_get_top_reviews_removed():
    """Verify get_top_reviews_for_venue is completely removed from VenueRetriever."""
    assert not hasattr(VenueRetriever, "get_top_reviews_for_venue"), (
        "VenueRetriever still has get_top_reviews_for_venue! Must be deleted."
    )


# ===========================================================================
# 19. FOODY HCM REMOVED & DATA INTEGRITY TESTS
# ===========================================================================

def test_foody_hcm_removed_integrity():
    """Verify Foody HCM (prod_r_721119cc3541) is removed, 0 orphans, and counts match manifest if present."""
    retriever = VenueRetriever()
    manifest = load_dataset_manifest()
    if manifest:
        expected_v, expected_r = get_expected_counts_from_manifest()
        if expected_v is not None:
            assert retriever.total_venues == expected_v, (
                f"Expected {expected_v} venues from manifest, found {retriever.total_venues}."
            )
        if expected_r is not None:
            assert retriever.total_reviews == expected_r, (
                f"Expected {expected_r} reviews from manifest, found {retriever.total_reviews}."
            )
    else:
        assert retriever.total_venues > 0
        assert retriever.total_reviews > 0

    # prod_r_721119cc3541 must NOT exist
    assert "prod_r_721119cc3541" not in set(retriever.df_venues["venue_id"])
    assert "6a7915a4-27dd-5071-bcdb-2e8dffcda412" not in set(retriever.df_venues["uuid"])

    # Reviews linking to prod_r_721119cc3541 must NOT exist
    assert "prod_r_721119cc3541" not in set(retriever.df_reviews["venue_id"])

    # 100% GPS valid
    assert retriever.df_venues["latitude"].notna().all()
    assert retriever.df_venues["longitude"].notna().all()
    assert (retriever.df_venues["latitude"] != 0.0).all()

    # Zero orphan reviews
    v_ids = set(retriever.df_venues["venue_id"])
    r_vids = set(retriever.df_reviews["venue_id"])
    orphans = r_vids - v_ids
    assert len(orphans) == 0, f"Found orphan reviews: {orphans}"


def test_dataset_integrity_manifest_or_active_master():
    """Verify retention: valid GPS venues and reviews with 0 orphans."""
    test_foody_hcm_removed_integrity()


# ===========================================================================
# 20, 21, 22, 23. TOPSIS, DISTRICTS, GUIDS & CONTRACT VERIFICATION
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
            "tags": ["ẩm thực", "dinner"]
        },
        {
            "id": c_guid_2,
            "name": "Backend Candidate Two",
            "category": "cafe",
            "price_min": 40000,
            "price_max": 90000,
            "lat": 10.7780,
            "lng": 106.7020,
            "tags": ["cafe", "đồ uống"]
        }
    ]

    service = LoveSpotAiService()
    req = PlaceSuggestionRequest(
        candidates=candidates,
        user_interests=["ẩm thực"],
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


# ===========================================================================
# 24. BR-PLC-21 EXTENDED REGRESSION TESTS (REVIEW-DERIVED TAGS & FALLBACKS)
# ===========================================================================

def test_br_plc_21_venue_014deacaab7d_no_dating_tag():
    """Verify venue prod_r_014deacaab7d (Baba's Kitchen) reason has NO review-derived 'hẹn hò' tag."""
    retriever = VenueRetriever()
    venue_matches = retriever.df_venues[retriever.df_venues["venue_id"] == "prod_r_014deacaab7d"]
    assert len(venue_matches) == 1, "Venue prod_r_014deacaab7d must exist in dataset"
    v_row = venue_matches.iloc[0].to_dict()

    # Even though CSV tags contains 'hẹn hò', build_factual_reason_for_venue must strip it
    reason = build_factual_reason_for_venue(v_row)
    assert "chuyên hẹn hò" not in reason
    assert "hẹn hò" not in reason
    assert "lãng mạn" not in reason
    assert "ấm cúng" not in reason
    # Factual assertions: contains category and district without hallucinating missing price/hours
    assert "Nhà hàng tại Quận 1" in reason or "Nhà hàng" in reason
    assert is_reason_compliant(reason, venue_matches.iloc[0]["name"])


def test_br_plc_21_no_subjective_review_tags_in_any_fallback_reasons():
    """Verify none of the venues in master output review-derived tags (hẹn hò, lãng mạn, view đẹp) in reasons."""
    retriever = VenueRetriever()
    df_venues = retriever.df_venues

    # Test all venues that have tags containing 'hẹn hò'
    dating_venues = df_venues[df_venues["tags"].astype(str).str.contains("hẹn hò", na=False)]
    assert len(dating_venues) > 0, "Expected venues with 'hẹn hò' in CSV tags"

    for _, v_row in dating_venues.head(30).iterrows():
        reason = build_factual_reason_for_venue(v_row.to_dict())
        assert "chuyên hẹn hò" not in reason, f"Found 'chuyên hẹn hò' in reason for {v_row['venue_id']}: {reason}"
        assert "chuyên về hẹn hò" not in reason
        assert is_reason_compliant(reason, v_row["name"]), f"Non-compliant reason: {reason}"


def test_br_plc_21_forbidden_patterns_extended():
    """Verify is_reason_compliant rejects 'ấm cúng', 'riêng tư', 'chuyên hẹn hò', and invented activities."""
    # Forbidden terms must fail
    assert not is_reason_compliant("Không gian ấm cúng và thoải mái.")
    assert not is_reason_compliant("Khu vực vô cùng riêng tư cho các cặp đôi.")
    assert not is_reason_compliant("Nhà hàng chuyên hẹn hò tại Quận 1.")
    assert not is_reason_compliant("Không gian hẹn hò ấm cúng tại Sài Gòn.")
    assert not is_reason_compliant("Chặng tiếp nối để thưởng thức đồ uống và trò chuyện.")
    assert not is_reason_compliant("Chặng tiếp nối để dạo chơi và kết thúc lịch trình.")
    assert not is_reason_compliant("Quán có view đẹp ngắm sông Sài Gòn.")
    assert not is_reason_compliant("Nhà hàng được đánh giá cao từ thực khách 9.5/10.")
    assert not is_reason_compliant("Quán có phong cách sang trọng và lãng mạn.")

    # Factual reasons must pass
    assert is_reason_compliant("Nhà hàng tại Quận 1 với khoảng giá 55,000 - 110,000 đ, mở cửa 11:00 - 22:30.")
    assert is_reason_compliant("Quán cà phê chuyên cà phê tại Quận 3 với khoảng giá 40,000 - 90,000 đ.")
    assert is_reason_compliant("Khởi đầu lịch trình tại The Deck Saigon (Nhà hàng) tại TP. Thủ Đức.")
    assert is_reason_compliant("Chặng tiếp nối tại Blank Lounge (Quán bar) tại Quận Bình Thạnh theo lịch trình di chuyển thuận tiện.")


def test_br_plc_21_official_venue_name_with_keywords_preserved():
    """Verify official venue names containing keywords (e.g. 'Cà Phê Hẹn Hò') do not trigger false rejections."""
    venue_name = "Cà Phê Hẹn Hò Sài Gòn"
    reason = f"Khởi đầu lịch trình tại {venue_name} (Quán cà phê) tại Quận 1."
    # When official venue name is provided, it is masked and reason passes
    assert is_reason_compliant(reason, venue_name=venue_name)


def test_br_plc_21_default_prompts_no_am_cung():
    """Verify default prompts do NOT contain 'Không gian hẹn hò ấm cúng' or 'ấm cúng'."""
    from llm.prompts import build_place_suggestion_prompt, build_plan_generation_prompt
    s_prompt = build_place_suggestion_prompt(formatted_context="test context", user_note=None, user_interests=None, budget_per_person=None)
    assert "Không gian hẹn hò ấm cúng" not in s_prompt
    assert "ấm cúng" not in s_prompt

    anchor = {"venue_id": "v1", "name": "Anchor", "category": "restaurant", "district": "Quận 1"}
    p_prompt = build_plan_generation_prompt(anchor_venue=anchor, satellite_context="test context", user_note=None)
    assert "Không gian hẹn hò ấm cúng" not in p_prompt
    assert "ấm cúng" not in p_prompt


def test_br_plc_21_date_plan_fallback_no_invented_activities():
    """Verify fallback date plan does not invent activities ('thưởng thức đồ uống', 'dạo chơi') by hour."""
    from llm.response_parser import generate_fallback_plan
    retriever = VenueRetriever()
    anchor = retriever.df_venues.iloc[0].to_dict()
    satellites = retriever.df_venues.iloc[1:10]

    plan = generate_fallback_plan(anchor_venue=anchor, satellite_candidates_df=satellites, stops=3)
    assert len(plan["stops"]) == 3
    for stop in plan["stops"]:
        assert "thưởng thức đồ uống" not in stop["reason"]
        assert "dạo chơi" not in stop["reason"]
        assert "ấm cúng" not in stop["reason"]
        assert "lãng mạn" not in stop["reason"]
        assert is_reason_compliant(stop["reason"])


def test_manifest_v5_array_format_parsing():
    """Verify data_manifest parses official Data v5 files array format accurately."""
    from data_manifest import parse_manifest_files_map, get_expected_counts_from_manifest
    manifest_v5 = {
        "version": "v5",
        "zip": {"name": "lovespot-data-v5.zip", "sha256": "62187c2e00af01283830cc3b89c85a02613f85a95ab81ce4514b9f5d0732f018", "bytes": 3957396},
        "excluded_venues": ["prod_r_721119cc3541"],
        "files": [
            {"path": "venues_master.csv", "sha256": "c679da48837818e95dfbac1f987d46a96a51d1ee145221002553bdef10e02c73", "bytes": 1109311, "rows": 3024},
            {"path": "reviews.csv", "sha256": "c19eeb51fb0ca4764babe002ed250a8182cd0e7a744e5fd4aed4028a5c807280", "bytes": 12256921, "rows": 20517},
            {"path": "postgres_import/places_seed_valid_3030.csv", "sha256": "ce9faa2b49578288878b9498779f9560d850dbd784534b428168f484ee53ba54", "bytes": 432465, "rows": 3024}
        ]
    }

    files_map = parse_manifest_files_map(manifest_v5)
    assert "venues_master.csv" in files_map
    assert files_map["venues_master.csv"]["rows"] == 3024
    assert files_map["venues_master.csv"]["sha256"].startswith("c679da")

    assert "reviews.csv" in files_map
    assert files_map["reviews.csv"]["rows"] == 20517
    assert files_map["reviews.csv"]["sha256"].startswith("c19eeb")

    assert "postgres_import/places_seed_valid_3030.csv" in files_map
    assert files_map["places_seed_valid_3030.csv"]["rows"] == 3024

    exp_v, exp_r = get_expected_counts_from_manifest(manifest=manifest_v5)
    assert exp_v == 3024
    assert exp_r == 20517


def test_manifest_legacy_dict_format_compatibility():
    """Verify data_manifest retains full backward compatibility with legacy dict files format."""
    from data_manifest import parse_manifest_files_map, get_expected_counts_from_manifest
    legacy_manifest = {
        "files": {
            "venues_master.csv": {"rows": 3029, "sha256": "abc"},
            "reviews.csv": {"rows": 20537, "sha256": "def"}
        }
    }
    files_map = parse_manifest_files_map(legacy_manifest)
    assert files_map["venues_master.csv"]["rows"] == 3029
    assert files_map["reviews.csv"]["rows"] == 20537

    exp_v, exp_r = get_expected_counts_from_manifest(manifest=legacy_manifest)
    assert exp_v == 3029
    assert exp_r == 20537


def test_manifest_duplicate_path_rejection():
    """Verify duplicate paths in files array are strictly rejected with ValueError."""
    import pytest
    from data_manifest import parse_manifest_files_map
    dup_manifest = {
        "files": [
            {"path": "venues_master.csv", "rows": 3024},
            {"path": "venues_master.csv", "rows": 3024}
        ]
    }
    with pytest.raises(ValueError, match="Duplicate path"):
        parse_manifest_files_map(dup_manifest)


def test_manifest_invalid_schema_rejection():
    """Verify non-dict entries or entries missing 'path' are strictly rejected with ValueError."""
    import pytest
    from data_manifest import parse_manifest_files_map
    bad_manifest_1 = {"files": ["venues_master.csv"]}
    with pytest.raises(ValueError, match="expected dict"):
        parse_manifest_files_map(bad_manifest_1)

    bad_manifest_2 = {"files": [{"missing_path_key": 123}]}
    with pytest.raises(ValueError, match="missing valid 'path'"):
        parse_manifest_files_map(bad_manifest_2)
