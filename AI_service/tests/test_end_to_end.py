"""End-to-End Integration Tests for LoveSpot AI Service."""
import sys
from pathlib import Path
try:
    import pytest
    fixture = pytest.fixture
except ImportError:
    # Standalone fallback when pytest is not installed
    def fixture(*args, **kwargs):
        def decorator(fn):
            return fn
        return decorator

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from schemas import (
    PlaceSuggestionRequest,
    PlaceSuggestionsResponse,
    PlanGenerationRequest,
    PlanGenerationResponse,
)
from service import LoveSpotAiService
from llm.openrouter_client import OpenRouterClient
from llm.gemini_client import GeminiClient


def get_test_service():
    """Create test LoveSpotAiService with mock OpenRouter client."""
    mock_client = OpenRouterClient(mock_mode=True)
    return LoveSpotAiService(llm_client=mock_client)


@fixture(scope="module")
def ai_service():
    """Pytest fixture yielding test service."""
    return get_test_service()


def test_suggest_places_district_1_full_flow(ai_service):
    """Test full suggestion flow for District 1 with couple budget."""
    request = PlaceSuggestionRequest(
        district="Quận 1",
        budgetMax=350000,
        forCouple=True,
        note="Buổi hẹn đầu lãng mạn, ấm cúng",
        interests=["view đẹp", "lãng mạn"],
        limit=10
    )

    response = ai_service.suggest_places(request)

    assert isinstance(response, PlaceSuggestionsResponse)
    assert response.requested_district == "Quận 1"
    assert response.total_found == 10
    # District 1 has >100 eligible venues, so is_expanded_to_neighbors must be False
    assert not response.is_expanded_to_neighbors
    assert len(response.places) == 10

    for idx, place in enumerate(response.places, 1):
        assert place.rank == idx
        assert place.district == "Quận 1"
        assert not place.is_neighbor_district
        assert len(place.reason) > 5
        assert place.place_id
        assert place.uuid
        assert place.name
        assert place.data_confidence > 0.0


def test_suggest_places_without_llm_key_uses_fallback():
    """Verify service without live key cleanly falls back to TOPSIS and reports status."""
    offline_service = LoveSpotAiService(llm_client=OpenRouterClient(api_key="", mock_mode=False))
    request = PlaceSuggestionRequest(
        district="Quận 3",
        limit=5
    )

    response = offline_service.suggest_places(request)
    assert response.ai_provider == "topsis_fallback"
    assert response.total_found == 5
    assert len(response.places) == 5
    for p in response.places:
        assert p.district == "Quận 3"
        assert len(p.reason) > 5


def test_suggest_places_alias_resolution(ai_service):
    """Test that landmark/district alias 'thao dien' resolves to TP. Thủ Đức."""
    request = PlaceSuggestionRequest(
        district="thao dien",
        budgetMax=400000,
        limit=5
    )

    response = ai_service.suggest_places(request)
    assert response.requested_district == "TP. Thủ Đức"
    assert response.total_found == 5
    for place in response.places:
        assert place.district == "TP. Thủ Đức"


def test_generate_plan_full_flow(ai_service):
    """Test full plan generation flow starting at anchor venue."""
    # Pick a well-known venue in District 1 (Baba's Kitchen)
    anchor_id = "prod_r_014deacaab7d"
    request = PlanGenerationRequest(
        anchor_venue_id=anchor_id,
        planDate="2026-11-20",
        startTime="18:30",
        stops=3,
        note="Tối lãng mạn, ăn tối rồi đi dạo cà phê",
        interests=["cà phê", "view đẹp"]
    )

    response = ai_service.generate_plan(request)

    assert isinstance(response, PlanGenerationResponse)
    assert response.plan_date == "2026-11-20"
    assert response.total_stops == 3
    assert len(response.stops) == 3

    # Stop 1 must be the anchor (verified by venue_id or place_id UUID)
    assert response.stops[0].stop_order == 1
    assert response.stops[0].venue_id == anchor_id or response.stops[0].place_id == anchor_id
    assert response.stops[0].scheduled_start_time == "18:30"
    assert response.stops[0].is_fixed

    # Subsequent stops must have valid places
    assert response.stops[1].stop_order == 2
    assert response.stops[2].stop_order == 3
    assert response.stops[1].venue_id != anchor_id
    assert response.stops[2].venue_id != anchor_id
