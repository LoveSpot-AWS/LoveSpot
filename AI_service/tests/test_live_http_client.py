"""Live Socket HTTP Client Test for LoveSpot AI_service."""
import json
import urllib.request

def run_live_tests():
    print("=" * 60)
    print("LIVE SOCKET HTTP INTEGRATION TEST (http://127.0.0.1:8000)")
    print("=" * 60)

    # 1. Health check
    req = urllib.request.urlopen("http://127.0.0.1:8000/health")
    health = json.loads(req.read().decode("utf-8"))
    print("\n1. GET /health:")
    print(json.dumps(health, indent=2, ensure_ascii=False))
    assert health["status"] == "healthy"
    assert health["total_venues"] == 3030
    assert health["total_reviews"] == 20542

    # 2. Place suggestions for District 1
    p1 = {
        "district": "Quận 1",
        "budget_max": 250000,
        "note": "Hẹn hò lãng mạn view đẹp",
        "interests": ["lãng mạn", "view đẹp"],
        "limit": 3
    }
    req1 = urllib.request.Request(
        "http://127.0.0.1:8000/v1/place-suggestions",
        data=json.dumps(p1).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )
    res1 = json.loads(urllib.request.urlopen(req1).read().decode("utf-8"))
    print("\n2. POST /v1/place-suggestions (District 1):")
    print(json.dumps(res1, indent=2, ensure_ascii=False))
    assert res1["requested_district"] == "Quận 1"
    assert not res1["is_expanded_to_neighbors"]
    assert len(res1["places"]) == 3

    # 3. Place suggestions for Can Gio
    p2 = {
        "district": "Huyện Cần Giờ",
        "limit": 5
    }
    req2 = urllib.request.Request(
        "http://127.0.0.1:8000/v1/place-suggestions",
        data=json.dumps(p2).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )
    res2 = json.loads(urllib.request.urlopen(req2).read().decode("utf-8"))
    print("\n3. POST /v1/place-suggestions (Can Gio):")
    print(f"Total found: {res2['total_found']}, is_expanded: {res2['is_expanded_to_neighbors']}")
    for p in res2["places"]:
        print(f"[{p['rank']}] {p['name']} ({p['district']}) - Neighbor: {p['is_neighbor_district']}")
    assert res2["is_expanded_to_neighbors"] is True

    # 4. Date plans
    p3 = {
        "anchor_venue_id": "prod_r_014deacaab7d",
        "plan_date": "2026-11-20",
        "start_time": "18:30",
        "stops": 3,
        "note": "Ăn tối lãng mạn rồi cà phê yên tĩnh"
    }
    req3 = urllib.request.Request(
        "http://127.0.0.1:8000/v1/date-plans",
        data=json.dumps(p3).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )
    res3 = json.loads(urllib.request.urlopen(req3).read().decode("utf-8"))
    print("\n4. POST /v1/date-plans:")
    print(json.dumps(res3, indent=2, ensure_ascii=False))
    assert res3["total_stops"] == 3
    assert res3["stops"][0]["venue_id"] == "prod_r_014deacaab7d"

    print("\n" + "=" * 60)
    print("ALL LIVE HTTP SOCKET TESTS PASSED SUCCESSFULLY!")
    print("=" * 60)

if __name__ == "__main__":
    run_live_tests()

