"""Standalone Test Runner for LoveSpot AI_service.

Can be run with standard Python without external test runners:
    python tests/run_all_tests.py
"""
import sys
from pathlib import Path
try:
    import pytest
except ImportError:
    class DummyMonkeyPatch:
        def setattr(self, target, name, value):
            setattr(target, name, value)
        def delenv(self, name, raising=True):
            import os
            os.environ.pop(name, None)
    class DummyPytest:
        MonkeyPatch = DummyMonkeyPatch
    pytest = DummyPytest()

# Setup path
ROOT_DIR = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT_DIR))

# Import test functions
from tests.test_data_integrity import (
    test_no_fabricated_scores_for_osm,
    test_authentic_foody_absa_and_reviews,
    test_missing_data_transparency_flags,
    test_no_confirmed_junk_records,
    test_uuid_v5_determinism_and_stability,
)
from tests.test_district_filter import (
    test_district_normalization_and_aliases,
    test_neighbor_graph_completeness,
    test_district_filter_sufficient_candidates,
    test_district_filter_seven_primary_candidates,
    test_district_filter_three_primary_candidates,
    test_district_filter_sparse_district_no_fake_venues,
    test_real_master_district_1_abundant,
    test_real_master_can_gio_supplemented_by_nha_be,
)
from tests.test_topsis import (
    test_topsis_vector_normalization_and_closeness,
    test_topsis_edge_cases,
    test_fair_imputation_no_zero_penalties,
    test_data_confidence_and_match_score_separation,
    test_budget_fit_unpriced_does_not_borrow_high_mean,
)
from tests.test_openrouter_and_fallback import (
    test_extract_json_from_text,
    test_anti_hallucination_rejects_fake_ids,
    test_fallback_suggestion_reasons_generation,
    test_mock_openrouter_client,
    test_default_model_is_nemotron_3_5,
    test_anti_google_policy_enforcement,
    test_missing_api_key_graceful_fallback,
    test_http_429_rate_limit_backoff_and_fallback,
    test_http_500_or_timeout_fallback,
    test_deprecated_gemini_shim,
)
from tests.test_end_to_end import (
    test_suggest_places_district_1_full_flow,
    test_suggest_places_alias_resolution,
    test_generate_plan_full_flow,
    test_suggest_places_without_llm_key_uses_fallback,
    get_test_service,
)
from tests.test_http_endpoints import (
    test_http_health_check,
    test_http_place_suggestions_district_1,
    test_http_place_suggestions_can_gio_expansion,
    test_http_place_suggestions_couple_budget_resolution,
    test_http_date_plans_generation,
)
from tests.test_deduplication import (
    test_gio_long_coffee_deduplicated_in_can_gio,
    test_deduplicate_physical_venues_logic,
    test_raw_master_data_remains_intact,
)
from tests.test_itinerary_feasibility import (
    test_transit_buffer_calculation,
    test_add_minutes_to_time,
    test_itinerary_chronological_continuity_and_feasibility,
    test_opening_hours_honesty,
)
from tests.test_backend_candidates_mode import (
    test_suggest_places_with_backend_candidates,
    test_generate_plan_with_backend_candidates,
)
from tests.test_integration_readiness import (
    test_ai_data_dir_default_resolution,
    test_llm_prompt_privacy_no_raw_reviews,
    test_date_plan_order_and_starttime_contract,
    test_dataset_integrity_manifest_or_active_master,
    test_br_plc_19_no_external_ratings_in_response,
    test_br_plc_19_no_rating_signals_in_prompt,
    test_br_plc_21_factual_reasons_only,
    test_br_plc_21_fallback_reasons_compliance,
    test_br_plc_21_intercept_and_sanitize_non_compliant_llm_reason,
    test_br_plc_21_venue_014deacaab7d_no_dating_tag,
    test_br_plc_21_no_subjective_review_tags_in_any_fallback_reasons,
    test_br_plc_21_forbidden_patterns_extended,
    test_br_plc_21_official_venue_name_with_keywords_preserved,
    test_br_plc_21_default_prompts_no_am_cung,
    test_br_plc_21_date_plan_fallback_no_invented_activities,
    test_x_api_key_fail_closed_when_key_not_configured,
    test_cors_no_wildcard_in_dev_or_prod,
    test_http_500_generic_error_no_leaks,
    test_unused_get_top_reviews_removed,
    test_foody_hcm_removed_integrity,
    test_manifest_v5_array_format_parsing,
    test_manifest_legacy_dict_format_compatibility,
    test_manifest_duplicate_path_rejection,
    test_manifest_invalid_schema_rejection,
)
import tempfile
import config
from rag.retriever import VenueRetriever
from service import LoveSpotAiService
from schemas import PlaceSuggestionRequest
import pandas as pd


def _run_v2_author_test():
    with tempfile.TemporaryDirectory() as tmpdir:
        tmp_path = Path(tmpdir)
        v_path = config.VENUES_MASTER_PATH
        (tmp_path / "venues_master.csv").write_bytes(v_path.read_bytes())

        v2_df = pd.DataFrame([
            {"review_id": "r1", "venue_id": "prod_r_014deacaab7d", "rating": 9.0, "review_text": "Good", "review_date": "2026-11-01"}
        ])
        v2_df.to_csv(tmp_path / "reviews.csv", index=False)

        retriever = VenueRetriever(venues_path=tmp_path / "venues_master.csv", reviews_path=tmp_path / "reviews.csv")
        assert retriever.total_venues == len(pd.read_csv(v_path))
        assert retriever.total_reviews == 1
        assert "author" not in retriever.df_reviews.columns
        service = LoveSpotAiService(retriever=retriever)
        resp = service.suggest_places(PlaceSuggestionRequest(district="Quận 1", limit=3))
        assert len(resp.places) == 3


def _run_x_api_key_test(client):
    old_key = config.AI_SERVICE_API_KEY
    try:
        config.AI_SERVICE_API_KEY = "test-secret-runner-key"

        # 1. Missing key -> 401
        r1 = client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2})
        assert r1.status_code == 401, f"Expected 401, got {r1.status_code}"

        # 2. Wrong key -> 401
        r2 = client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2}, headers={"X-Api-Key": "bad"})
        assert r2.status_code == 401, f"Expected 401, got {r2.status_code}"

        # 3. Valid key -> 200
        r3 = client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2}, headers={"X-Api-Key": "test-secret-runner-key"})
        assert r3.status_code == 200, f"Expected 200, got {r3.status_code}"

        # 4. Fail-closed when key unconfigured -> 401
        config.AI_SERVICE_API_KEY = ""
        r4 = client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2}, headers={"X-Api-Key": "any-key"})
        assert r4.status_code == 401, f"Expected 401 fail-closed, got {r4.status_code}"
    finally:
        config.AI_SERVICE_API_KEY = old_key


def _run_demo_policy_test(client):
    old_env = config.APP_ENV
    old_demo = config.ENABLE_DEMO
    try:
        config.APP_ENV = "production"
        config.ENABLE_DEMO = False
        r_prod = client.get("/demo")
        assert r_prod.status_code == 404, f"Expected 404 in production, got {r_prod.status_code}"

        config.APP_ENV = "development"
        config.ENABLE_DEMO = True
        r_dev = client.get("/demo")
        assert r_dev.status_code == 200, f"Expected 200 in development, got {r_dev.status_code}"
    finally:
        config.APP_ENV = old_env
        config.ENABLE_DEMO = old_demo


def run():
    tests = [
        # 1. Data Integrity & Invariants
        ("Data Integrity: No confirmed junk records (Foody HCM, 244 Cong Quynh)", test_no_confirmed_junk_records),
        ("Data Integrity: No fabricated scores for OSM", test_no_fabricated_scores_for_osm),
        ("Data Integrity: Authentic Foody ABSA & Bayesian", test_authentic_foody_absa_and_reviews),
        ("Data Integrity: Missing data transparency flags", test_missing_data_transparency_flags),
        ("Data Integrity: UUID v5 determinism & stability across master venues", test_uuid_v5_determinism_and_stability),

        # 2. District Filter & Spatial Adjacency
        ("District Filter: Normalization & aliases", test_district_normalization_and_aliases),
        ("District Filter: 22 HCMC neighbor graph completeness", test_neighbor_graph_completeness),
        ("District Filter: Sufficient candidates (>= 10, no neighbors)", test_district_filter_sufficient_candidates),
        ("District Filter: 7 primary candidates (+ 3 neighbors)", test_district_filter_seven_primary_candidates),
        ("District Filter: 3 primary candidates (+ 7 neighbors)", test_district_filter_three_primary_candidates),
        ("District Filter: Remote district (< 10 total, no fake venues)", test_district_filter_sparse_district_no_fake_venues),
        ("District Filter (Real Master): District 1 (142 venues, strictly no neighbors)", test_real_master_district_1_abundant),
        ("District Filter (Real Master): Can Gio (4 venues, supplemented from Nha Be)", test_real_master_can_gio_supplemented_by_nha_be),

        # 3. TOPSIS & Fair Ranking
        ("TOPSIS: Vector normalization & closeness", test_topsis_vector_normalization_and_closeness),
        ("TOPSIS: Edge cases & stability", test_topsis_edge_cases),
        ("TOPSIS: Fair imputation (no zero penalties, star > neutral > poor)", test_fair_imputation_no_zero_penalties),
        ("TOPSIS: Data confidence separated from match score", test_data_confidence_and_match_score_separation),
        ("TOPSIS: Unpriced venues get neutral 0.50 budget fit (no mean borrow)", test_budget_fit_unpriced_does_not_borrow_high_mean),

        # 4. LLM & Anti-Hallucination (OpenRouter + NVIDIA Nemotron)
        ("LLM: Extract JSON from markdown/text", test_extract_json_from_text),
        ("LLM: Anti-hallucination rejects fake IDs", test_anti_hallucination_rejects_fake_ids),
        ("LLM: Fallback reasons generation from TOPSIS", test_fallback_suggestion_reasons_generation),
        ("LLM: Mock OpenRouter client execution", test_mock_openrouter_client),
        ("LLM: Default model is nvidia/nemotron-3.5-lightning:free", test_default_model_is_nemotron_3_5),
        ("LLM: Anti-Google policy blocks gemini/gemma models", test_anti_google_policy_enforcement),
        ("LLM: Missing API key returns None and triggers fallback", test_missing_api_key_graceful_fallback),
        ("LLM: HTTP 429 rate limit backoff and fallback", test_http_429_rate_limit_backoff_and_fallback),
        ("LLM: HTTP 500 / timeout safe fallback", test_http_500_or_timeout_fallback),
        ("LLM: Deprecated Gemini shim reports unavailable", test_deprecated_gemini_shim),
    ]

    service_instance = get_test_service()
    e2e_tests = [
        ("E2E: Suggest places in District 1 full flow", lambda: test_suggest_places_district_1_full_flow(service_instance)),
        ("E2E: Suggest places alias resolution (Thao Dien -> Thu Duc)", lambda: test_suggest_places_alias_resolution(service_instance)),
        ("E2E: Generate date plan anchored at Baba's Kitchen", lambda: test_generate_plan_full_flow(service_instance)),
        ("E2E: Offline service without API key falls back to TOPSIS", test_suggest_places_without_llm_key_uses_fallback),
    ]

    from main import app
    from fastapi.testclient import TestClient
    http_client = TestClient(app)
    # Set test API key on http_client for endpoints requiring auth
    config.AI_SERVICE_API_KEY = "test-shared-key-123"
    http_client.headers.update({"X-Api-Key": "test-shared-key-123"})

    http_tests = [
        ("HTTP Endpoint: GET /health (status, venues, reviews count)", lambda: test_http_health_check(http_client)),
        ("HTTP Endpoint: POST /v1/place-suggestions (District 1, UUID v5, 10 places)", lambda: test_http_place_suggestions_district_1(http_client)),
        ("HTTP Endpoint: POST /v1/place-suggestions (Can Gio, expansion to Nha Be)", lambda: test_http_place_suggestions_can_gio_expansion(http_client)),
        ("HTTP Endpoint: POST /v1/place-suggestions (Couple budget split)", lambda: test_http_place_suggestions_couple_budget_resolution(http_client)),
        ("HTTP Endpoint: POST /v1/date-plans (Multi-stop date itinerary)", lambda: test_http_date_plans_generation(http_client)),
    ]

    print("=" * 75)
    print("LOVESPOT AI_SERVICE VERIFICATION TEST RUNNER (PHASE 2.5 COMPREHENSIVE)")
    print("=" * 75)

    passed = 0
    failed = 0

    qa_tests = [
        # 5. Physical Deduplication
        ("Deduplication: Gio long coffee deduplicated in Can Gio", test_gio_long_coffee_deduplicated_in_can_gio),
        ("Deduplication: Deduplicate physical venues logic (chains preserved)", test_deduplicate_physical_venues_logic),
        ("Deduplication: Raw master data preserved intact without duplicates", test_raw_master_data_remains_intact),

        # 6. Itinerary Feasibility
        ("Feasibility: Transit buffer calculation based on Saigon distance", test_transit_buffer_calculation),
        ("Feasibility: Time arithmetic (add_minutes_to_time)", test_add_minutes_to_time),
        ("Feasibility: Itinerary chronological continuity & transit buffer", test_itinerary_chronological_continuity_and_feasibility),
        ("Feasibility: Opening hours honesty (is_hours_verified)", test_opening_hours_honesty),

        # 7. Backend C# Candidate Guid Compatibility
        ("Backend Compatibility: Suggest places with C# candidate GUIDs", test_suggest_places_with_backend_candidates),
        ("Backend Compatibility: Generate date plan with C# candidate GUIDs", test_generate_plan_with_backend_candidates),

        # 8. Integration Readiness, Security & Data v2
        ("Integration: AI_DATA_DIR default resolution", test_ai_data_dir_default_resolution),
        ("Integration: Dataset integrity (valid GPS venues, reviews, 0 orphans)", test_dataset_integrity_manifest_or_active_master),
        ("Integration: Privacy & LLM safety (zero raw reviews in prompt)", test_llm_prompt_privacy_no_raw_reviews),
        ("Integration: Date plan Order & StartTime non-nullable contract", test_date_plan_order_and_starttime_contract),
        ("Integration: Cleaned v2 dataset without author column support", lambda: _run_v2_author_test()),
        ("Integration: X-Api-Key authentication validation", lambda: _run_x_api_key_test(http_client)),
        ("Integration: Demo endpoint disabled outside development", lambda: _run_demo_policy_test(http_client)),

        # 9. BR-PLC-19, BR-PLC-21, Fail-Closed & Error Handling
        ("BR-PLC-19: No external rating or review count in suggestions response", test_br_plc_19_no_external_ratings_in_response),
        ("BR-PLC-19: No rating signals or summary scores in prompt", test_br_plc_19_no_rating_signals_in_prompt),
        ("BR-PLC-21: Factual reasons only (no subjective review claims)", test_br_plc_21_factual_reasons_only),
        ("BR-PLC-21: Fallback reasons & plan stop reasons compliance", test_br_plc_21_fallback_reasons_compliance),
        ("BR-PLC-21: Intercept & sanitize non-compliant LLM reasons", test_br_plc_21_intercept_and_sanitize_non_compliant_llm_reason),
        ("BR-PLC-21: Venue 014deacaab7d (Baba's Kitchen) no review-derived 'hẹn hò' tag", test_br_plc_21_venue_014deacaab7d_no_dating_tag),
        ("BR-PLC-21: No subjective review tags in any fallback reasons", test_br_plc_21_no_subjective_review_tags_in_any_fallback_reasons),
        ("BR-PLC-21: Extended forbidden terms ('ấm cúng', 'riêng tư', 'chuyên hẹn hò')", test_br_plc_21_forbidden_patterns_extended),
        ("BR-PLC-21: Official venue names with keywords preserved", test_br_plc_21_official_venue_name_with_keywords_preserved),
        ("BR-PLC-21: Default prompts free of 'Không gian hẹn hò ấm cúng'", test_br_plc_21_default_prompts_no_am_cung),
        ("BR-PLC-21: Date plan fallback free of invented time-based activities", test_br_plc_21_date_plan_fallback_no_invented_activities),
        ("Security: X-Api-Key fail-closed across all environments when key unset", lambda: test_x_api_key_fail_closed_when_key_not_configured(pytest.MonkeyPatch())),
        ("Security: CORS no wildcard in any environment", test_cors_no_wildcard_in_dev_or_prod),
        ("Security: HTTP 500 generic error with zero str(e) leaks", lambda: test_http_500_generic_error_no_leaks(pytest.MonkeyPatch())),
        ("Clean Code: Unused get_top_reviews_for_venue removed", test_unused_get_top_reviews_removed),
        ("Data Integrity: Foody HCM removed and 0 orphans verified", test_foody_hcm_removed_integrity),
        ("Manifest v5: Array format files parsing and counts extraction", test_manifest_v5_array_format_parsing),
        ("Manifest v5: Legacy dict format backward compatibility", test_manifest_legacy_dict_format_compatibility),
        ("Manifest v5: Strict duplicate path rejection in files array", test_manifest_duplicate_path_rejection),
        ("Manifest v5: Strict invalid schema rejection", test_manifest_invalid_schema_rejection),
    ]

    for name, fn in tests + e2e_tests + http_tests + qa_tests:
        try:
            fn()
            print(f"[PASS] {name}")
            passed += 1
        except Exception as e:
            print(f"[FAIL] {name}: {e}")
            failed += 1

    print("=" * 75)
    print(f"RESULTS: {passed} PASSED, {failed} FAILED (TOTAL: {passed + failed})")
    print("=" * 75)

    if failed > 0:
        sys.exit(1)


if __name__ == "__main__":
    run()
