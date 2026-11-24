"""Tests for Backend C# Candidates Mode (Matching PostgreSQL Guid PlaceId).

Verifies:
1. When ASP.NET Core Backend sends explicit candidate objects from PostgreSQL,
   AI Service returns winning venues whose place_id exactly matches candidate Guid.
2. The returned place_id matches the Backend candidate pool 100%, satisfying
   Backend validation: `candidates.Any(x => x.Place.Id == p.PlaceId)`.
3. Date Plan generation with Backend candidates successfully selects stops from
   the candidate pool and respects anchor choice.
"""
import uuid
import pytest
from service import LoveSpotAiService
from schemas import PlaceSuggestionRequest, PlanGenerationRequest

# Chạy được không cần thư mục data và không cần khóa OpenRouter (job CI "AI_service pytest").
pytestmark = pytest.mark.no_data


def test_suggest_places_with_backend_candidates():
    """Verify that place_id returned matches the candidate Guid passed by Backend."""
    service = LoveSpotAiService()

    # Create 5 mock candidates with random C# GUIDs
    candidate_guids = [str(uuid.uuid4()) for _ in range(5)]
    candidates = [
        {
            "id": candidate_guids[0],
            "name": "Nhà hàng Pháp Le Corto",
            "category": "restaurant",
            "price_min": 200000,
            "price_max": 500000,
            "lat": 10.7769,
            "lng": 106.7009,
            "tags": ["lãng mạn", "ấm cúng", "âu"]
        },
        {
            "id": candidate_guids[1],
            "name": "Cà phê Runam d'Or",
            "category": "cafe",
            "price_min": 80000,
            "price_max": 180000,
            "lat": 10.7795,
            "lng": 106.6990,
            "tags": ["view đẹp", "cổ điển", "cà phê"]
        },
        {
            "id": candidate_guids[2],
            "name": "Quán nướng Yakiniku",
            "category": "restaurant",
            "price_min": 150000,
            "price_max": 350000,
            "lat": 10.7810,
            "lng": 106.7020,
            "tags": ["nhộn nhịp", "thịt nướng"]
        },
        {
            "id": candidate_guids[3],
            "name": "Cocktail Bar The Alley",
            "category": "bar",
            "price_min": 120000,
            "price_max": 250000,
            "lat": 10.7750,
            "lng": 106.7040,
            "tags": ["cocktail", "riêng tư", "nhạc nhẹ"]
        },
        {
            "id": candidate_guids[4],
            "name": "Tiệm Bánh Ngọt Maison Marou",
            "category": "dessert",
            "price_min": 60000,
            "price_max": 150000,
            "lat": 10.7730,
            "lng": 106.6980,
            "tags": ["ngọt ngào", "chocolate", "tráng miệng"]
        },
    ]

    req = PlaceSuggestionRequest(
        district="Quận 1",
        budget_max=300000,
        limit=3,
        candidates=candidates,
        user_interests=["lãng mạn", "view đẹp"]
    )
    resp = service.suggest_places(req)

    assert resp.total_found == 3
    assert len(resp.places) == 3

    # CRITICAL CHECK: Every place_id in response MUST be in candidate_guids
    returned_ids = [p.place_id for p in resp.places]
    for pid in returned_ids:
        assert pid in candidate_guids, f"Returned place_id {pid} must match a Backend candidate Guid"

    # Backend validation check: candidates.Any(x => x.Place.Id == p.PlaceId)
    for p in resp.places:
        assert any(c["id"] == p.place_id for c in candidates)


def test_generate_plan_with_backend_candidates():
    """Verify that itinerary generated from Backend candidates uses candidate GUIDs."""
    service = LoveSpotAiService()

    candidate_guids = [str(uuid.uuid4()) for _ in range(4)]
    candidates = [
        {
            "id": candidate_guids[0],
            "name": "Bữa tối The Deck Saigon",
            "category": "restaurant",
            "price_min": 300000,
            "price_max": 800000,
            "lat": 10.8030,
            "lng": 106.7380,
            "tags": ["bên sông", "lãng mạn"]
        },
        {
            "id": candidate_guids[1],
            "name": "Cà phê ngắm hoàng hôn",
            "category": "cafe",
            "price_min": 70000,
            "price_max": 150000,
            "lat": 10.8040,
            "lng": 106.7370,
            "tags": ["hoàng hôn", "view sông"]
        },
        {
            "id": candidate_guids[2],
            "name": "Bar cocktail bờ sông",
            "category": "bar",
            "price_min": 150000,
            "price_max": 300000,
            "lat": 10.8020,
            "lng": 106.7390,
            "tags": ["cocktail", "chill"]
        },
        {
            "id": candidate_guids[3],
            "name": "Tráng miệng Gelato",
            "category": "dessert",
            "price_min": 50000,
            "price_max": 100000,
            "lat": 10.8050,
            "lng": 106.7360,
            "tags": ["kem", "ngọt ngào"]
        },
    ]

    req = PlanGenerationRequest(
        district="TP. Thủ Đức",
        anchor_venue_id=candidate_guids[0],
        start_time="18:00",
        stops=3,
        candidates=candidates
    )
    resp = service.generate_plan(req)

    assert resp.total_stops == 3
    # Stop 1 must be the chosen anchor
    assert resp.stops[0].place_id == candidate_guids[0]

    # Every stop place_id must belong to the candidates
    for s in resp.stops:
        assert s.place_id in candidate_guids
