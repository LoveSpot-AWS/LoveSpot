"""Tests specifically verifying Backend ASP.NET Core Review Fixes for LoveSpot AI_service:
1. Fallback metadata contract (fallback: bool, fallback_reason: Optional[str]).
2. LLM plan generation 5/5 rejection fix (prompt schema, anchor mapping, valid plan accepted).
3. Concurrency non-blocking event loop execution.
4. Latency timeout (< 25s deadline, max 1 retry, backoff limits).
"""
import concurrent.futures
import json
import time
import uuid
from pathlib import Path
import sys
import pytest
from fastapi.testclient import TestClient

# Add parent directory to sys.path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import config
import main
from main import app
from schemas import (
    PlaceSuggestionRequest,
    PlanGenerationRequest,
    PlaceSuggestionsResponse,
    PlanGenerationResponse,
)
from service import LoveSpotAiService
from llm.openrouter_client import OpenRouterClient


@pytest.fixture
def auth_client():
    old_key = getattr(config, "AI_SERVICE_API_KEY", "")
    config.AI_SERVICE_API_KEY = "test_review_fix_key"
    with TestClient(app) as client:
        client.headers.update({"X-Api-Key": "test_review_fix_key"})
        yield client
    config.AI_SERVICE_API_KEY = old_key


def test_fallback_metadata_serialization_in_http_responses(auth_client):
    """Verify that both place suggestions and date plans include fallback metadata at root."""
    # 1. Place Suggestions
    resp_sug = auth_client.post(
        "/v1/place-suggestions",
        json={"district": "Quận 1", "limit": 3}
    )
    assert resp_sug.status_code == 200
    data_sug = resp_sug.json()
    assert "fallback" in data_sug
    assert "fallback_reason" in data_sug
    assert isinstance(data_sug["fallback"], bool)

    # 2. Date Plans
    resp_plan = auth_client.post(
        "/v1/date-plans",
        json={"district": "Quận 1", "stops": 3}
    )
    assert resp_plan.status_code == 200
    data_plan = resp_plan.json()
    assert "fallback" in data_plan
    assert "fallback_reason" in data_plan
    assert isinstance(data_plan["fallback"], bool)


def test_topsis_fallback_when_llm_unavailable():
    """Verify fallback=True and fallback_reason='llm_unavailable' when no API key or mock."""
    client = OpenRouterClient(api_key="")
    svc = LoveSpotAiService(llm_client=client)

    # Test Suggestions
    req_sug = PlaceSuggestionRequest(district="Quận 1", limit=3)
    res_sug = svc.suggest_places(req_sug)
    assert res_sug.fallback is True
    assert res_sug.fallback_reason == "llm_unavailable"
    assert res_sug.ai_provider == "topsis_fallback"

    # Test Plan
    req_plan = PlanGenerationRequest(district="Quận 1", stops=3)
    res_plan = svc.generate_plan(req_plan)
    assert res_plan.fallback is True
    assert res_plan.fallback_reason == "llm_unavailable"


def test_fallback_reason_on_rate_limit_429():
    """Verify fallback_reason='llm_rate_limited' when OpenRouter returns 429."""
    client = OpenRouterClient(api_key="sk-or-v1-mock-test-key")
    # Test via set_mock_failure
    client.set_mock_failure("llm_rate_limited")
    svc = LoveSpotAiService(llm_client=client)

    res = svc.suggest_places(PlaceSuggestionRequest(district="Quận 1", limit=3))
    assert res.fallback is True
    assert res.fallback_reason == "llm_rate_limited"

    # Also test via callable raising 429 error
    client.set_mock_response(lambda p: (_ for _ in ()).throw(RuntimeError("HTTP 429 Too Many Requests")))
    res2 = svc.suggest_places(PlaceSuggestionRequest(district="Quận 1", limit=3))
    assert res2.fallback is True
    assert res2.fallback_reason == "llm_rate_limited"


def test_fallback_reason_on_timeout():
    """Verify fallback_reason='llm_timeout' when call exceeds deadline/timeout."""
    client = OpenRouterClient(api_key="sk-or-v1-mock-test-key")
    client.set_mock_failure("llm_timeout")

    svc = LoveSpotAiService(llm_client=client)
    res = svc.generate_plan(PlanGenerationRequest(district="Quận 1", stops=3))
    assert res.fallback is True
    assert res.fallback_reason == "llm_timeout"

    # Also test via callable raising TimeoutError
    client.set_mock_response(lambda p: (_ for _ in ()).throw(TimeoutError("Request timed out")))
    res2 = svc.generate_plan(PlanGenerationRequest(district="Quận 1", stops=3))
    assert res2.fallback is True
    assert res2.fallback_reason == "llm_timeout"


def test_fallback_reason_on_http_error_5xx():
    """Verify fallback_reason='llm_http_error' on 500/502/503 server errors."""
    client = OpenRouterClient(api_key="sk-or-v1-mock-test-key")
    client.set_mock_failure("llm_http_error")

    svc = LoveSpotAiService(llm_client=client)
    res = svc.suggest_places(PlaceSuggestionRequest(district="Quận 1", limit=3))
    assert res.fallback is True
    assert res.fallback_reason == "llm_http_error"

    # Also test via callable raising 500 error
    client.set_mock_response(lambda p: (_ for _ in ()).throw(RuntimeError("HTTP 500 Internal Server Error")))
    res2 = svc.suggest_places(PlaceSuggestionRequest(district="Quận 1", limit=3))
    assert res2.fallback is True
    assert res2.fallback_reason == "llm_http_error"


def test_fallback_reason_on_invalid_json():
    """Verify fallback_reason='llm_invalid_json' when LLM returns non-JSON text."""
    client = OpenRouterClient(api_key="sk-or-v1-mock-test-key")
    client.set_mock_response("Dạ đây là lịch trình gợi ý của em: 1. Quán cà phê, 2. Nhà hàng...")

    svc = LoveSpotAiService(llm_client=client)
    res = svc.generate_plan(PlanGenerationRequest(district="Quận 1", stops=3))
    assert res.fallback is True
    assert res.fallback_reason == "llm_invalid_json"


def test_fallback_reason_on_invalid_plan():
    """Verify fallback_reason='llm_invalid_plan' when LLM returns JSON missing required fields."""
    client = OpenRouterClient(api_key="sk-or-v1-mock-test-key")
    # Return JSON without "stops" list
    client.set_mock_response(json.dumps({"itinerary_name": "Test", "destinations": []}))

    svc = LoveSpotAiService(llm_client=client)
    res = svc.generate_plan(PlanGenerationRequest(district="Quận 1", stops=3))
    assert res.fallback is True
    assert res.fallback_reason == "llm_invalid_plan"


def test_llm_valid_plan_accepted_successfully():
    """Verify that a properly structured LLM response is accepted (fallback=False, fallback_reason=None)."""
    # Use candidates mode to test exact anchor + satellite validation
    candidates = [
        {
            "id": "c-anchor-001",
            "name": "Nhà Hàng Hoa Hồng",
            "category": "restaurant",
            "district": "Quận 1",
            "latitude": 10.7769,
            "longitude": 106.7009,
            "price_min": 200000,
            "price_max": 400000,
            "has_opening_hours": True,
        },
        {
            "id": "c-sat-002",
            "name": "Cà Phê Sông Sài Gòn",
            "category": "cafe",
            "district": "Quận 1",
            "latitude": 10.7775,
            "longitude": 106.7015,
            "price_min": 50000,
            "price_max": 100000,
            "has_opening_hours": True,
        },
        {
            "id": "c-sat-003",
            "name": "Tráng Miệng Bến Nghé",
            "category": "bakery",
            "district": "Quận 1",
            "latitude": 10.7780,
            "longitude": 106.7020,
            "price_min": 40000,
            "price_max": 80000,
            "has_opening_hours": True,
        },
    ]

    valid_llm_json = json.dumps({
        "title": "Buổi Hẹn Hò Khám Phá Quận 1",
        "stops": [
            {
                "place_id": "c-anchor-001",
                "scheduled_start_time": "18:00",
                "scheduled_end_time": "19:30",
                "reason": "Khởi đầu tại Nhà Hàng Hoa Hồng chuyên ẩm thực tại Quận 1."
            },
            {
                "place_id": "c-sat-002",
                "scheduled_start_time": "19:45",
                "scheduled_end_time": "21:00",
                "reason": "Cà Phê Sông Sài Gòn tại Quận 1 với không gian thoáng mát."
            },
            {
                "place_id": "c-sat-003",
                "scheduled_start_time": "21:15",
                "scheduled_end_time": "22:15",
                "reason": "Tráng Miệng Bến Nghé tại Quận 1 thích hợp kết thúc buổi tối."
            }
        ]
    })

    client = OpenRouterClient(api_key="sk-or-v1-mock-test-key")
    client.set_mock_response(valid_llm_json)

    svc = LoveSpotAiService(llm_client=client)
    req = PlanGenerationRequest(
        anchor_venue_id="c-anchor-001",
        stops=3,
        candidates=candidates
    )

    res = svc.generate_plan(req)
    # The plan MUST be accepted, NOT rejected!
    assert res.fallback is False
    assert res.fallback_reason is None
    assert res.total_stops == 3
    assert res.stops[0].place_id == "c-anchor-001"
    assert res.stops[1].place_id == "c-sat-002"
    assert res.stops[2].place_id == "c-sat-003"


def test_concurrency_threadpool_does_not_block_health_check(auth_client):
    """Verify that slow LLM execution in Starlette threadpool does NOT block /health endpoint."""
    import threading
    old_service = main.ai_service

    slow_entered = threading.Event()
    health_finished_event = threading.Event()
    results = {}

    def slow_llm(p):
        slow_entered.set()
        # Wait until health check completes (or max 2.0s as safety timeout)
        health_finished_event.wait(timeout=2.0)
        return json.dumps({"places": []})

    slow_client = OpenRouterClient(api_key="sk-test")
    slow_client.set_mock_response(slow_llm)
    main.ai_service = LoveSpotAiService(llm_client=slow_client)

    try:
        def call_slow_endpoint():
            t0 = time.monotonic()
            r = auth_client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2})
            results["slow"] = (r.status_code, time.monotonic() - t0)

        def call_health_check():
            # Wait until slow endpoint has actually entered the LLM call inside its worker thread
            assert slow_entered.wait(timeout=3.0), "Slow endpoint never entered LLM execution"
            t0 = time.monotonic()
            r = auth_client.get("/health")
            t_health = time.monotonic() - t0
            health_finished_event.set()
            results["health"] = (r.status_code, t_health)

        with concurrent.futures.ThreadPoolExecutor(max_workers=2) as executor:
            f1 = executor.submit(call_slow_endpoint)
            f2 = executor.submit(call_health_check)
            concurrent.futures.wait([f1, f2], timeout=6.0)

        assert "health" in results, "Health check must finish"
        assert "slow" in results, "Slow endpoint must finish"
        health_status, health_duration = results["health"]
        slow_status, slow_duration = results["slow"]

        assert health_status == 200
        assert slow_status == 200
        # /health must return rapidly without waiting for the slow endpoint to finish
        assert health_finished_event.is_set(), "Health check must complete while slow endpoint is blocked"
        assert health_duration < 1.0, f"Health check took too long: {health_duration:.2f}s"
    finally:
        main.ai_service = old_service


def test_timeout_and_deadline_budget():
    """Verify that timeout settings adhere strictly to < 25s deadline requirements."""
    assert config.OPENROUTER_TOTAL_DEADLINE_SECONDS <= 25.0
    # One call (default 20 s, long outputs up to 2000 tokens) must still fit inside the total deadline.
    assert config.OPENROUTER_CALL_TIMEOUT_SECONDS <= 20.0
    assert config.OPENROUTER_CALL_TIMEOUT_SECONDS < config.OPENROUTER_TOTAL_DEADLINE_SECONDS
    assert config.OPENROUTER_MAX_RETRIES <= 1
    assert config.OPENROUTER_RETRY_BACKOFF_SECONDS <= 2.0


def test_http_backend_aspnet_request_format_and_llm_acceptance(auth_client):
    """Integration test with exact Backend ASP.NET Core C# JSON structure."""
    anchor_guid = str(uuid.uuid4())
    sat1_guid = str(uuid.uuid4())
    sat2_guid = str(uuid.uuid4())

    backend_payload = {
        "planDate": "2026-11-20",
        "startTime": "18:30",
        "stops": 3,
        "anchorVenueId": anchor_guid,
        "district": "Quận 1",
        "candidates": [
            {
                "id": anchor_guid,
                "name": "Nhà Hàng Bờ Sông Landmark",
                "category": "restaurant",
                "district": "Quận 1",
                "latitude": 10.7769,
                "longitude": 106.7009,
                "priceMin": 250000,
                "priceMax": 500000,
                "hasOpeningHours": True,
            },
            {
                "id": sat1_guid,
                "name": "Café Tinh Tế Nguyễn Huệ",
                "category": "cafe",
                "district": "Quận 1",
                "latitude": 10.7740,
                "longitude": 106.7030,
                "priceMin": 60000,
                "priceMax": 120000,
                "hasOpeningHours": True,
            },
            {
                "id": sat2_guid,
                "name": "Bar Hoàng Hôn Sài Gòn",
                "category": "bar",
                "district": "Quận 1",
                "latitude": 10.7755,
                "longitude": 106.7015,
                "priceMin": 150000,
                "priceMax": 300000,
                "hasOpeningHours": True,
            },
        ],
    }

    valid_plan_response = json.dumps({
        "title": "Hành Trình Tối Lãng Mạn Tại Quận 1",
        "stops": [
            {
                "place_id": anchor_guid,
                "scheduled_start_time": "18:30",
                "scheduled_end_time": "20:00",
                "reason": "Khởi đầu tại Nhà Hàng Bờ Sông Landmark tại Quận 1."
            },
            {
                "place_id": sat1_guid,
                "scheduled_start_time": "20:15",
                "scheduled_end_time": "21:30",
                "reason": "Café Tinh Tế Nguyễn Huệ tại Quận 1 thích hợp trò chuyện."
            },
            {
                "place_id": sat2_guid,
                "scheduled_start_time": "21:45",
                "scheduled_end_time": "22:45",
                "reason": "Bar Hoàng Hôn Sài Gòn tại Quận 1 để kết thúc buổi hẹn."
            }
        ]
    })

    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test-csharp-match")
    mock_client.set_mock_response(valid_plan_response)
    main.ai_service = LoveSpotAiService(llm_client=mock_client)

    try:
        resp = auth_client.post("/v1/date-plans", json=backend_payload)
        assert resp.status_code == 200
        data = resp.json()

        # LLM Plan must be ACCEPTED, NOT rejected or fallen back
        assert data["fallback"] is False
        assert data["fallback_reason"] is None
        assert data["total_stops"] == 3
        assert data["stops"][0]["place_id"] == anchor_guid
        assert data["stops"][1]["place_id"] == sat1_guid
        assert data["stops"][2]["place_id"] == sat2_guid
        assert data["stops"][0]["is_fixed"] is True
    finally:
        main.ai_service = old_svc


def test_http_backend_aspnet_request_hallucination_rejected_with_fallback(auth_client):
    """Verify that hallucinated candidate IDs are rejected, triggering fallback with valid candidates only."""
    anchor_guid = str(uuid.uuid4())
    sat1_guid = str(uuid.uuid4())
    hallucinated_id = "ai-hallucinated-fake-venue-999"

    backend_payload = {
        "startTime": "18:00",
        "stops": 2,
        "anchorVenueId": anchor_guid,
        "district": "Quận 1",
        "candidates": [
            {
                "id": anchor_guid,
                "name": "Quán Cơm Niêu Sài Gòn",
                "category": "restaurant",
                "district": "Quận 1",
                "latitude": 10.7769,
                "longitude": 106.7009,
            },
            {
                "id": sat1_guid,
                "name": "Trà Sữa Phố Đi Bộ",
                "category": "cafe",
                "district": "Quận 1",
                "latitude": 10.7740,
                "longitude": 106.7030,
            },
        ],
    }

    # LLM hallucinates an unknown ID for stop 2
    hallucinated_plan = json.dumps({
        "title": "Lịch Trình Bị Hallucinate",
        "stops": [
            {
                "place_id": anchor_guid,
                "scheduled_start_time": "18:00",
                "scheduled_end_time": "19:30",
                "reason": "Khởi đầu tại quán neo."
            },
            {
                "place_id": hallucinated_id,
                "scheduled_start_time": "19:45",
                "scheduled_end_time": "21:00",
                "reason": "Địa điểm bịa đặt không có trong danh sách."
            }
        ]
    })

    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test")
    mock_client.set_mock_response(hallucinated_plan)
    main.ai_service = LoveSpotAiService(llm_client=mock_client)

    try:
        resp = auth_client.post("/v1/date-plans", json=backend_payload)
        assert resp.status_code == 200
        data = resp.json()
        assert data["fallback"] is True
        assert data["fallback_reason"] == "llm_invalid_plan"

        # The hallucinated ID must NEVER appear in the response!
        returned_ids = [s["place_id"] for s in data["stops"]]
        assert hallucinated_id not in returned_ids, "Anti-hallucination violation!"
        # All returned IDs must be in the backend candidates
        for pid in returned_ids:
            assert pid in (anchor_guid, sat1_guid)
    finally:
        main.ai_service = old_svc


def test_anchor_id_mapping_variants():
    """Verify that build_plan_generation_prompt resolves anchor_id from candidate_id, id, or venue_id."""
    from llm.prompts import build_plan_generation_prompt

    # 1. From candidate_id
    prompt1 = build_plan_generation_prompt(
        anchor_venue={"candidate_id": "guid-from-backend", "name": "Quán A"},
        satellite_context="context"
    )
    assert "guid-from-backend" in prompt1
    assert "Chặng 1 bắt buộc có place_id là \"guid-from-backend\"" in prompt1

    # 2. From id
    prompt2 = build_plan_generation_prompt(
        anchor_venue={"id": "id-from-dict", "name": "Quán B"},
        satellite_context="context"
    )
    assert "id-from-dict" in prompt2

    # 3. From venue_id
    prompt3 = build_plan_generation_prompt(
        anchor_venue={"venue_id": "venue-from-db", "name": "Quán C"},
        satellite_context="context"
    )
    assert "venue-from-db" in prompt3


def test_worst_case_endpoint_latency_within_budget(auth_client):
    """Verify end-to-end execution completes under 25s even in simulated slow LLM timeout scenario."""
    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test-latency")

    # Simulate an LLM call that times out after 1.5 seconds (representing full call timeout in fast test)
    def timeout_simulator(p):
        time.sleep(0.5)
        raise TimeoutError("Simulated LLM network timeout")

    mock_client.set_mock_response(timeout_simulator)
    main.ai_service = LoveSpotAiService(llm_client=mock_client)

    try:
        t0 = time.monotonic()
        resp = auth_client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 3})
        elapsed = time.monotonic() - t0

        assert resp.status_code == 200
        data = resp.json()
        assert data["fallback"] is True
        assert data["fallback_reason"] == "llm_timeout"
        # Total time must be well under 25s
        assert elapsed < 25.0, f"Endpoint took too long: {elapsed:.2f}s"
    finally:
        main.ai_service = old_svc


def test_timing_profile_instrumentation(auth_client):
    """Verify that timing instrumentation profiles every lifecycle step accurately."""
    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test-timing")
    valid_resp = json.dumps([
        {"place_id": "test-vid-1", "rank": 1, "reason": "Không gian thoáng đãng tại Quận 1."},
        {"place_id": "test-vid-2", "rank": 2, "reason": "Địa điểm ẩm thực đặc trưng tại Quận 1."}
    ])
    mock_client.set_mock_response(valid_resp)
    svc = LoveSpotAiService(llm_client=mock_client)
    main.ai_service = svc

    try:
        resp = auth_client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2})
        assert resp.status_code == 200
        timing = svc._last_timing
        assert timing is not None
        assert timing["operation"] == "place_suggestions"
        assert timing["total_ms"] >= 0.0
        assert timing["topsis_ms"] >= 0.0
        assert timing["prompt_ms"] >= 0.0
        assert timing["llm_ms"] >= 0.0
        assert timing["validation_ms"] >= 0.0
        assert timing["response_ms"] >= 0.0
        assert "fallback" in timing
        assert "fallback_reason" in timing
    finally:
        main.ai_service = old_svc


def test_backend_request_malformed_json_fallback(auth_client):
    """Verify that malformed JSON from LLM triggers fallback with llm_invalid_json."""
    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test")
    mock_client.set_mock_response("```json\n{ this is broken json invalid syntax\n```")
    main.ai_service = LoveSpotAiService(llm_client=mock_client)

    try:
        resp = auth_client.post("/v1/place-suggestions", json={"district": "Quận 1", "limit": 2})
        assert resp.status_code == 200
        data = resp.json()
        assert data["fallback"] is True
        assert data["fallback_reason"] == "llm_invalid_json"
    finally:
        main.ai_service = old_svc


def test_backend_request_missing_required_fields_fallback(auth_client):
    """Verify that plan JSON missing required fields triggers fallback with llm_invalid_plan."""
    anchor_guid = str(uuid.uuid4())
    sat1_guid = str(uuid.uuid4())

    backend_payload = {
        "startTime": "18:00",
        "stops": 2,
        "anchorVenueId": anchor_guid,
        "district": "Quận 1",
        "candidates": [
            {"id": anchor_guid, "name": "Quán A", "category": "restaurant", "latitude": 10.77, "longitude": 106.70},
            {"id": sat1_guid, "name": "Quán B", "category": "cafe", "latitude": 10.78, "longitude": 106.70},
        ],
    }

    # Missing 'stops' array entirely
    incomplete_plan = json.dumps({
        "title": "Lịch Trình Thiếu Điểm Dừng",
        "description": "Lịch trình không có stops."
    })

    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test")
    mock_client.set_mock_response(incomplete_plan)
    main.ai_service = LoveSpotAiService(llm_client=mock_client)

    try:
        resp = auth_client.post("/v1/date-plans", json=backend_payload)
        assert resp.status_code == 200
        data = resp.json()
        assert data["fallback"] is True
        assert data["fallback_reason"] == "llm_invalid_plan"
    finally:
        main.ai_service = old_svc


def test_backend_request_wrong_candidate_id_fallback(auth_client):
    """Verify that valid Guid not present in candidates list is rejected as invalid plan."""
    anchor_guid = str(uuid.uuid4())
    sat1_guid = str(uuid.uuid4())
    unknown_guid = str(uuid.uuid4())  # Valid Guid format, but NOT in candidate list

    backend_payload = {
        "startTime": "18:00",
        "stops": 2,
        "anchorVenueId": anchor_guid,
        "district": "Quận 1",
        "candidates": [
            {"id": anchor_guid, "name": "Quán A", "category": "restaurant", "latitude": 10.77, "longitude": 106.70},
            {"id": sat1_guid, "name": "Quán B", "category": "cafe", "latitude": 10.78, "longitude": 106.70},
        ],
    }

    wrong_id_plan = json.dumps({
        "title": "Lịch Trình Dùng ID Sai",
        "stops": [
            {"place_id": anchor_guid, "reason": "Quán neo."},
            {"place_id": unknown_guid, "reason": "ID ngoài danh sách."}
        ]
    })

    old_svc = main.ai_service
    mock_client = OpenRouterClient(api_key="sk-test")
    mock_client.set_mock_response(wrong_id_plan)
    main.ai_service = LoveSpotAiService(llm_client=mock_client)

    try:
        resp = auth_client.post("/v1/date-plans", json=backend_payload)
        assert resp.status_code == 200
        data = resp.json()
        assert data["fallback"] is True
        assert data["fallback_reason"] == "llm_invalid_plan"
        returned_ids = [s["place_id"] for s in data["stops"]]
        assert unknown_guid not in returned_ids
    finally:
        main.ai_service = old_svc


def test_offline_performance_benchmark_scenarios(auth_client):
    """Benchmark offline latency across 5 core scenarios and confirm they remain well within budget."""
    anchor_guid = str(uuid.uuid4())
    sat1_guid = str(uuid.uuid4())
    sat2_guid = str(uuid.uuid4())

    backend_payload = {
        "startTime": "18:00",
        "stops": 3,
        "anchorVenueId": anchor_guid,
        "district": "Quận 1",
        "candidates": [
            {"id": anchor_guid, "name": "Nhà Hàng A", "category": "restaurant", "latitude": 10.77, "longitude": 106.70},
            {"id": sat1_guid, "name": "Café B", "category": "cafe", "latitude": 10.78, "longitude": 106.70},
            {"id": sat2_guid, "name": "Bar C", "category": "bar", "latitude": 10.79, "longitude": 106.70},
        ],
    }

    valid_plan = json.dumps({
        "title": "Lịch Trình Hợp Lệ Benchmark",
        "stops": [
            {"place_id": anchor_guid, "reason": "Khởi đầu."},
            {"place_id": sat1_guid, "reason": "Tiếp nối cafe."},
            {"place_id": sat2_guid, "reason": "Kết thúc bar."}
        ]
    })

    old_svc = main.ai_service
    results = {}

    try:
        # 1. Normal LLM Success (Mock)
        client_success = OpenRouterClient(api_key="sk-test")
        client_success.set_mock_response(valid_plan)
        main.ai_service = LoveSpotAiService(llm_client=client_success)
        t0 = time.perf_counter()
        resp1 = auth_client.post("/v1/date-plans", json=backend_payload)
        t1 = time.perf_counter()
        d1 = resp1.json()
        assert d1["fallback"] is False
        results["normal_llm_success"] = (t1 - t0) * 1000

        # 2. TOPSIS only (No LLM key / unavailable)
        client_unavail = OpenRouterClient(api_key="")
        main.ai_service = LoveSpotAiService(llm_client=client_unavail)
        t0 = time.perf_counter()
        resp2 = auth_client.post("/v1/date-plans", json=backend_payload)
        t1 = time.perf_counter()
        d2 = resp2.json()
        assert d2["fallback"] is True
        assert d2["fallback_reason"] == "llm_unavailable"
        results["topsis_only"] = (t1 - t0) * 1000

        # 3. 429 Rate Limit Fallback
        client_429 = OpenRouterClient(api_key="sk-test")
        client_429.set_mock_failure("llm_rate_limited")
        main.ai_service = LoveSpotAiService(llm_client=client_429)
        t0 = time.perf_counter()
        resp3 = auth_client.post("/v1/date-plans", json=backend_payload)
        t1 = time.perf_counter()
        d3 = resp3.json()
        assert d3["fallback"] is True
        assert d3["fallback_reason"] == "llm_rate_limited"
        results["429_fallback"] = (t1 - t0) * 1000

        # 4. Invalid Plan Fallback
        client_invalid = OpenRouterClient(api_key="sk-test")
        client_invalid.set_mock_response(json.dumps({"title": "Invalid"}))
        main.ai_service = LoveSpotAiService(llm_client=client_invalid)
        t0 = time.perf_counter()
        resp4 = auth_client.post("/v1/date-plans", json=backend_payload)
        t1 = time.perf_counter()
        d4 = resp4.json()
        assert d4["fallback"] is True
        assert d4["fallback_reason"] == "llm_invalid_plan"
        results["invalid_plan_fallback"] = (t1 - t0) * 1000

        # Internal processing without external network calls must remain well within offline budget (< 2000ms),
        # preventing regression while accommodating slower CI machines and CPU throttling.
        for k, v in results.items():
            assert v < 2000.0, f"Scenario {k} exceeded 2000ms internal processing: {v:.2f}ms"
    finally:
        main.ai_service = old_svc


def test_concurrent_different_failures_isolated_state(auth_client):
    """Verify that multiple concurrent requests with different failure modes receive their exact isolated fallback reasons without race conditions."""
    old_svc = main.ai_service

    # Create a shared mock client (as used in production singleton)
    shared_client = OpenRouterClient(api_key="sk-test")

    # Define a dispatch generator that inspects the prompt note and simulates overlapping execution
    def mock_dispatch(prompt: str):
        if "TRIGGER_429" in prompt:
            time.sleep(0.1)
            raise RuntimeError("HTTP 429 Too Many Requests: Rate limit exceeded")
        elif "TRIGGER_TIMEOUT" in prompt:
            time.sleep(0.15)
            raise TimeoutError("Client timeout waiting for response")
        elif "TRIGGER_HTTP500" in prompt:
            time.sleep(0.05)
            raise RuntimeError("HTTP 500 Internal Server Error")
        elif "TRIGGER_SUCCESS" in prompt:
            time.sleep(0.12)
            return json.dumps({
                "places": [
                    {"place_id": "cand_1", "reason": "Hợp sở thích cà phê."},
                    {"place_id": "cand_2", "reason": "Không gian lãng mạn."}
                ]
            })
        return None

    shared_client.set_mock_response(mock_dispatch)
    main.ai_service = LoveSpotAiService(llm_client=shared_client)

    try:
        scenarios = [
            ("TRIGGER_429", "llm_rate_limited", True),
            ("TRIGGER_TIMEOUT", "llm_timeout", True),
            ("TRIGGER_HTTP500", "llm_http_error", True),
            ("TRIGGER_SUCCESS", None, False),
        ]

        def call_scenario(tag: str):
            payload = {
                "district": "Quận 1",
                "limit": 2,
                "note": f"Please process {tag}",
                "candidates": [
                    {"id": "cand_1", "name": "Quán 1", "category": "cafe", "lat": 10.77, "lng": 106.70},
                    {"id": "cand_2", "name": "Quán 2", "category": "restaurant", "lat": 10.78, "lng": 106.70},
                ]
            }
            resp = auth_client.post("/v1/place-suggestions", json=payload)
            return tag, resp.status_code, resp.json()

        # Run all 4 scenarios concurrently across 4 threads
        with concurrent.futures.ThreadPoolExecutor(max_workers=4) as executor:
            futures = [executor.submit(call_scenario, tag) for tag, _, _ in scenarios]
            results = [f.result(timeout=5.0) for f in futures]

        result_map = {tag: (status, data) for tag, status, data in results}

        for tag, expected_reason, expected_fallback in scenarios:
            assert tag in result_map, f"Scenario {tag} did not execute"
            status, data = result_map[tag]
            assert status == 200, f"Scenario {tag} returned HTTP {status}"
            assert data["fallback"] is expected_fallback, f"Scenario {tag} fallback mismatch: {data['fallback']} != {expected_fallback}"
            assert data["fallback_reason"] == expected_reason, f"Scenario {tag} reason mismatch: {data['fallback_reason']} != {expected_reason}"

    finally:
        main.ai_service = old_svc


def test_llm_unavailable_when_no_api_key_or_client(auth_client):
    """Verify that fallback=True and fallback_reason='llm_unavailable' when LLM is missing or unconfigured."""
    old_svc = main.ai_service

    try:
        # 1. Client with empty API key
        empty_key_client = OpenRouterClient(api_key="")
        main.ai_service = LoveSpotAiService(llm_client=empty_key_client)
        resp1 = auth_client.post(
            "/v1/place-suggestions",
            json={
                "district": "Quận 1",
                "limit": 2,
                "candidates": [
                    {"id": "c1", "name": "A", "category": "cafe", "lat": 10.77, "lng": 106.70},
                    {"id": "c2", "name": "B", "category": "cafe", "lat": 10.78, "lng": 106.70},
                ]
            }
        )
        assert resp1.status_code == 200
        d1 = resp1.json()
        assert d1["fallback"] is True
        assert d1["fallback_reason"] == "llm_unavailable"

        # 2. Service with llm_client=None
        main.ai_service = LoveSpotAiService(llm_client=None)
        main.ai_service.llm_client = None
        resp2 = auth_client.post(
            "/v1/place-suggestions",
            json={
                "district": "Quận 1",
                "limit": 2,
                "candidates": [
                    {"id": "c1", "name": "A", "category": "cafe", "lat": 10.77, "lng": 106.70},
                    {"id": "c2", "name": "B", "category": "cafe", "lat": 10.78, "lng": 106.70},
                ]
            }
        )
        assert resp2.status_code == 200
        d2 = resp2.json()
        assert d2["fallback"] is True
        assert d2["fallback_reason"] == "llm_unavailable"

    finally:
        main.ai_service = old_svc
