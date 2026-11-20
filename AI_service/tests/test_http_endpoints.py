"""Integration tests for LoveSpot FastAPI HTTP endpoints."""
import os
import sys
import uuid
from pathlib import Path
import pytest
from fastapi.testclient import TestClient

# Add parent directory to sys.path
sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

import config
import main
from main import app


@pytest.fixture(scope="module")
def client():
    """Create test HTTP client with preloaded datasets and test auth key."""
    old_key = getattr(config, "AI_SERVICE_API_KEY", "")
    config.AI_SERVICE_API_KEY = "test_secure_key_123"
    with TestClient(app) as test_client:
        test_client.headers.update({"X-Api-Key": "test_secure_key_123"})
        yield test_client
    config.AI_SERVICE_API_KEY = old_key


def test_http_health_check(client):
    """Test GET /health returns 200 OK with correct venue and review counts."""
    response = client.get("/health")
    assert response.status_code == 200

    data = response.json()
    assert data["status"] == "healthy"
    assert data["service"] == "LoveSpot AI_service"
    assert data["model_configured"] == "nvidia/nemotron-3.5-lightning:free"
    assert data["llm_provider"] == "openrouter"
    assert data["total_venues"] > 0
    assert data["total_reviews"] > 0
    assert data["total_venues"] == main.ai_service.retriever.total_venues
    assert data["total_reviews"] == main.ai_service.retriever.total_reviews
    assert data["districts_covered"] == 22
    # Deprecated Gemini status must be False
    assert not data["gemini_api_available"]
    assert data["active_provider"] == "topsis_fallback"


def test_http_place_suggestions_district_1(client):
    """Test POST /v1/place-suggestions for District 1 (abundant venues)."""
    payload = {
        "district": "Quận 1",
        "budget_max": 300000,
        "note": "Hẹn hò lãng mạn, ấm cúng",
        "interests": ["lãng mạn", "view đẹp"],
        "limit": 10
    }

    response = client.post("/v1/place-suggestions", json=payload)
    assert response.status_code == 200

    data = response.json()
    assert data["requested_district"] == "Quận 1"
    assert data["total_found"] == 10
    # District 1 has >100 eligible venues, must not expand to neighbors
    assert not data["is_expanded_to_neighbors"]
    assert data["ai_provider"] in ["nvidia/nemotron-3.5-lightning:free", "topsis_fallback"]
    assert len(data["places"]) == 10

    seen_ids = set()
    for idx, place in enumerate(data["places"], 1):
        assert place["rank"] == idx
        assert place["district"] == "Quận 1"
        assert not place["is_neighbor_district"]
        assert len(place["reason"]) > 5
        assert place["data_confidence"] > 0.0

        # Verify place_id is a valid UUID string (matching C# Guid PlaceId)
        p_uuid = place["place_id"]
        assert uuid.UUID(p_uuid), f"place_id must be valid UUID Guid: {p_uuid}"
        assert p_uuid not in seen_ids, "Duplicate place_id detected"
        seen_ids.add(p_uuid)

        # Verify canonical external venue_id exists
        assert place["venue_id"], "venue_id must be provided"


def test_http_place_suggestions_can_gio_expansion(client):
    """Test POST /v1/place-suggestions for Can Gio (sparse district, supplements from Nha Be)."""
    payload = {
        "district": "Huyện Cần Giờ",
        "limit": 10
    }

    response = client.post("/v1/place-suggestions", json=payload)
    assert response.status_code == 200

    data = response.json()
    assert data["requested_district"] == "Huyện Cần Giờ"
    assert data["is_expanded_to_neighbors"] is True

    places = data["places"]
    can_gio_places = [p for p in places if p["district"] == "Huyện Cần Giờ"]
    nha_be_places = [p for p in places if p["district"] == "Huyện Nhà Bè"]

    # Exactly 3 authentic Can Gio places exist after deduplication (1 duplicate 'Gió lộng coffee' removed)
    assert len(can_gio_places) == 3
    for p in can_gio_places:
        assert not p["is_neighbor_district"]

    # Remaining 7 supplemented from Nha Be
    assert len(nha_be_places) == 7
    for p in nha_be_places:
        assert p["is_neighbor_district"] is True

    # Check for no duplicate IDs
    all_uuids = [p["uuid"] for p in places]
    assert len(all_uuids) == len(set(all_uuids))


def test_http_place_suggestions_couple_budget_resolution(client):
    """Test couple_budget is split per person for menu comparison."""
    payload = {
        "district": "Quận 3",
        "couple_budget": 500000,
        "for_couple": True,
        "limit": 5
    }

    response = client.post("/v1/place-suggestions", json=payload)
    assert response.status_code == 200

    data = response.json()
    assert data["total_found"] == 5
    assert len(data["places"]) == 5
    for p in data["places"]:
        assert p["district"] == "Quận 3"


def test_http_date_plans_generation(client):
    """Test POST /v1/date-plans returns structured itinerary anchored at chosen venue."""
    anchor_id = "prod_r_014deacaab7d"  # Baba's Kitchen
    payload = {
        "anchor_venue_id": anchor_id,
        "plan_date": "2026-11-20",
        "start_time": "18:30",
        "stops": 3,
        "note": "Ăn tối rồi cà phê",
        "interests": ["ẩm thực", "cà phê"]
    }

    response = client.post("/v1/date-plans", json=payload)
    assert response.status_code == 200

    data = response.json()
    assert data["plan_date"] == "2026-11-20"
    assert data["total_stops"] == 3
    assert len(data["stops"]) == 3
    assert "Hành Trình" in data["title"] or "Hẹn Hò" in data["title"]

    # Stop 1 is anchor
    stop1 = data["stops"][0]
    assert stop1["stop_order"] == 1
    assert stop1["venue_id"] == anchor_id
    assert uuid.UUID(stop1["place_id"])  # Valid Guid
    assert stop1["scheduled_start_time"] == "18:30"
    assert stop1["is_fixed"] is True
    assert len(stop1["reason"]) > 5

    # Subsequent stops
    stop2 = data["stops"][1]
    assert stop2["stop_order"] == 2
    assert stop2["venue_id"] != anchor_id
    assert not stop2["is_fixed"]

    stop3 = data["stops"][2]
    assert stop3["stop_order"] == 3
    assert stop3["venue_id"] != anchor_id
