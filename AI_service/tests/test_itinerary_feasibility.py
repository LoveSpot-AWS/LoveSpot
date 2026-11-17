"""Tests for Date Plan Itinerary Feasibility.

Verifies:
1. Dynamic transit buffers are calculated based on geographic distance in Saigon.
2. Chronological sequence: Stop i+1 starts after Stop i ends + transit buffer.
3. Stop i has transit_minutes_to_next populated (between 15 and 45 mins).
4. All stops explicitly set is_travel_time_estimated = True.
5. PlanGenerationResponse includes routing_disclaimer stating times are heuristic estimates.
6. Opening hours honesty: is_hours_verified reflects data reality (False for missing hours).
7. Strict GPS requirement: stops without GPS coordinates are NEVER selected.
"""
import pytest
from service import LoveSpotAiService, calculate_saigon_transit_buffer, add_minutes_to_time
from schemas import PlanGenerationRequest


def test_transit_buffer_calculation():
    """Verify transit buffer formula returns realistic urban Saigon transit times."""
    # Coords close (~100m) -> min 15 mins
    t_close = calculate_saigon_transit_buffer(10.7769, 106.7009, 10.7770, 106.7010)
    assert t_close == 15

    # Coords ~3km apart (e.g. Q1 to Q3) -> ~20 mins
    t_med = calculate_saigon_transit_buffer(10.7769, 106.7009, 10.7828, 106.6874)
    assert 15 <= t_med <= 25

    # Missing coords -> safe default 20 mins
    t_none = calculate_saigon_transit_buffer(None, None, 10.7828, 106.6874)
    assert t_none == 20


def test_add_minutes_to_time():
    """Verify time arithmetic."""
    assert add_minutes_to_time("18:00", 90) == "19:30"
    assert add_minutes_to_time("19:30", 20) == "19:50"
    assert add_minutes_to_time("23:45", 30) == "00:15"


def test_itinerary_chronological_continuity_and_feasibility():
    """Generate a 3-stop date plan and verify feasibility constraints."""
    service = LoveSpotAiService()
    req = PlanGenerationRequest(
        district="Quận 1",
        start_time="18:00",
        stops=3,
        note="Buổi hẹn lãng mạn nhẹ nhàng"
    )
    resp = service.generate_plan(req)

    assert resp.total_stops == 3
    assert len(resp.stops) == 3

    # Check routing disclaimer
    assert resp.routing_disclaimer is not None
    assert "ước lượng" in resp.routing_disclaimer.lower()

    for idx, stop in enumerate(resp.stops):
        # 1. GPS must be valid for all itinerary stops
        assert stop.latitude is not None and stop.longitude is not None
        # 2. Travel time estimation flag must be True
        assert stop.is_travel_time_estimated is True
        # 3. Stop order must be 1, 2, 3
        assert stop.stop_order == idx + 1
        assert stop.order == idx + 1

        # Check transit buffer to next stop
        if idx < len(resp.stops) - 1:
            assert stop.transit_minutes_to_next is not None
            assert 15 <= stop.transit_minutes_to_next <= 45

            # Chronological check: next stop start time == this stop end time + transit
            expected_next_start = add_minutes_to_time(stop.scheduled_end_time, stop.transit_minutes_to_next)
            actual_next_start = resp.stops[idx + 1].scheduled_start_time
            assert actual_next_start == expected_next_start, (
                f"Stop {idx+2} start time ({actual_next_start}) must equal "
                f"Stop {idx+1} end time ({stop.scheduled_end_time}) + transit ({stop.transit_minutes_to_next}m)"
            )
        else:
            assert stop.transit_minutes_to_next is None


def test_opening_hours_honesty():
    """Verify that is_hours_verified is transparent and accurate."""
    service = LoveSpotAiService()
    req = PlanGenerationRequest(district="Quận 1", stops=3)
    resp = service.generate_plan(req)

    for stop in resp.stops:
        v_info = service.retriever.get_venue_by_id(stop.venue_id) or {}
        has_hours = bool(v_info.get("has_opening_hours", False))
        assert stop.is_hours_verified == has_hours

