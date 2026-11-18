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
    assert health["total_venues"] == 3029
    assert health["total_reviews"] == 20537

    # 2. Place suggestions for District 1 (Full Top 10)
    p1 = {
        "district": "Quận 1",
        "budget_max": 300000,
        "note": "Hẹn hò lãng mạn view đẹp",
        "interests": ["lãng mạn", "view đẹp"],
        "limit": 10
    }
    req1 = urllib.request.Request(
        "http://127.0.0.1:8000/v1/place-suggestions",
        data=json.dumps(p1).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )
    res1 = json.loads(urllib.request.urlopen(req1).read().decode("utf-8"))
    print("\n2. POST /v1/place-suggestions (District 1 - Top 10):")
    print(f"Total found: {res1['total_found']}, is_expanded: {res1['is_expanded_to_neighbors']}, provider: {res1['ai_provider']}")
    for p in res1["places"]:
        print(f"[{p['rank']:02d}] {p['name']} ({p['district']}) - Neighbor: {p['is_neighbor_district']} - ID: {p['place_id']}")
    assert res1["requested_district"] == "Quận 1"
    assert not res1["is_expanded_to_neighbors"]
    assert len(res1["places"]) == 10
    assert all(p["district"] == "Quận 1" for p in res1["places"])
    assert all(not p["is_neighbor_district"] for p in res1["places"])

    # 3. Place suggestions for Can Gio (Top 10: 3 Can Gio + 7 Nha Be)
    p2 = {
        "district": "Huyện Cần Giờ",
        "limit": 10
    }
    req2 = urllib.request.Request(
        "http://127.0.0.1:8000/v1/place-suggestions",
        data=json.dumps(p2).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )
    res2 = json.loads(urllib.request.urlopen(req2).read().decode("utf-8"))
    print("\n3. POST /v1/place-suggestions (Can Gio - Top 10 with 10/7/3 Neighbor Expansion):")
    print(f"Total found: {res2['total_found']}, is_expanded: {res2['is_expanded_to_neighbors']}, provider: {res2['ai_provider']}")
    can_gio_cnt = 0
    nha_be_cnt = 0
    for p in res2["places"]:
        print(f"[{p['rank']:02d}] {p['name']} ({p['district']}) - Neighbor: {p['is_neighbor_district']} - ID: {p['place_id']}")
        if p["district"] == "Huyện Cần Giờ":
            can_gio_cnt += 1
        elif p["district"] == "Huyện Nhà Bè":
            nha_be_cnt += 1
    assert res2["is_expanded_to_neighbors"] is True
    assert len(res2["places"]) == 10
    assert can_gio_cnt == 3, f"Expected exactly 3 Can Gio places, got {can_gio_cnt}"
    assert nha_be_cnt == 7, f"Expected exactly 7 Nha Be neighbor places, got {nha_be_cnt}"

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
    # Verify C# required fields: 'order' (int) and 'start_time' (TimeOnly)
    for s in res3["stops"]:
        assert isinstance(s["order"], int)
        assert s["order"] == s["stop_order"]
        assert s["start_time"] == s["scheduled_start_time"]

    # 5. Backend Candidates Mode (Simulating C# HttpAiClient)
    guid_a = "11111111-1111-1111-1111-111111111111"
    guid_b = "22222222-2222-2222-2222-222222222222"
    guid_c = "33333333-3333-3333-3333-333333333333"
    backend_payload = {
        "district": "Quận 1",
        "limit": 2,
        "candidates": [
            {
                "id": guid_a,
                "name": "Nhà hàng Pháp Le Corto",
                "category": "restaurant",
                "price_min": 250000,
                "price_max": 600000,
                "lat": 10.7769,
                "lng": 106.7009,
                "tags": ["lãng mạn", "ấm cúng"]
            },
            {
                "id": guid_b,
                "name": "Cà phê RuNam d'Or",
                "category": "cafe",
                "price_min": 80000,
                "price_max": 200000,
                "lat": 10.7795,
                "lng": 106.6990,
                "tags": ["view đẹp", "cà phê"]
            },
            {
                "id": guid_c,
                "name": "Quán lề đường không hợp hẹn hò",
                "category": "street_food",
                "price_min": 20000,
                "price_max": 40000,
                "lat": 10.7700,
                "lng": 106.6900,
                "tags": ["ồn ào"]
            }
        ],
        "user_interests": ["lãng mạn", "view đẹp"]
    }
    req_backend = urllib.request.Request(
        "http://127.0.0.1:8000/v1/place-suggestions",
        data=json.dumps(backend_payload).encode("utf-8"),
        headers={"Content-Type": "application/json"}
    )
    res_backend = json.loads(urllib.request.urlopen(req_backend).read().decode("utf-8"))
    print("\n5. POST /v1/place-suggestions (Backend Candidates Mode):")
    print(json.dumps(res_backend, indent=2, ensure_ascii=False))
    assert res_backend["total_found"] == 2
    # Verify C# contract: returned place_id matches candidate Guid
    candidate_pool = [guid_a, guid_b, guid_c]
    for p in res_backend["places"]:
        assert p["place_id"] in candidate_pool
        assert any(c["id"] == p["place_id"] for c in backend_payload["candidates"])
    print(f"Backend candidate Guid matching: 100% PASS ({[p['place_id'] for p in res_backend['places']]})")

    print("\n" + "=" * 60)
    print("ALL LIVE HTTP SOCKET TESTS PASSED SUCCESSFULLY!")
    print("=" * 60)

if __name__ == "__main__":
    run_live_tests()

