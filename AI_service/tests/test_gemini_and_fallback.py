"""Test Anti-Hallucination Parser and Deterministic TOPSIS Fallback."""
import sys
from pathlib import Path
import pandas as pd
try:
    import pytest
except ImportError:
    pytest = None

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from llm.response_parser import (
    extract_json_from_text,
    parse_and_validate_suggestions,
    parse_and_validate_plan,
    generate_fallback_suggestion_reasons,
    generate_fallback_plan,
)
from llm.gemini_client import GeminiClient
import pytest

# Chạy được không cần thư mục data và không cần khóa OpenRouter (job CI "AI_service pytest").
pytestmark = pytest.mark.no_data


def test_extract_json_from_text():
    """Verify JSON extraction handles clean JSON, code fences, and text wraps."""
    # 1. Clean JSON
    res1 = extract_json_from_text('{"places": [{"place_id": "v1"}]}')
    assert res1 == {"places": [{"place_id": "v1"}]}

    # 2. Markdown fence
    res2 = extract_json_from_text('```json\n{"places": [{"place_id": "v2"}]}\n```')
    assert res2 == {"places": [{"place_id": "v2"}]}

    # 3. Text wrapping
    res3 = extract_json_from_text('Dưới đây là danh sách:\n{"places": [{"place_id": "v3"}]}\nHy vọng bạn hài lòng.')
    assert res3 == {"places": [{"place_id": "v3"}]}

    # 4. Invalid
    assert extract_json_from_text("Không có JSON ở đây") is None


def test_anti_hallucination_rejects_fake_ids():
    """Verify that any place_id not in valid_candidate_ids is discarded."""
    valid_ids = {"venue_001", "venue_002", "venue_003"}

    raw_llm_output = """{
      "places": [
        {"place_id": "venue_001", "rank": 1, "reason": "Không gian rất lãng mạn."},
        {"place_id": "hallucinated_999", "rank": 2, "reason": "Quán tưởng tượng tuyệt đẹp."},
        {"place_id": "venue_002", "rank": 3, "reason": "Cà phê ngon, view hồ."}
      ]
    }"""

    validated_items, is_valid = parse_and_validate_suggestions(
        raw_response=raw_llm_output,
        valid_candidate_ids=valid_ids,
        target_count=10
    )

    assert is_valid
    assert len(validated_items) == 2
    returned_ids = [item["place_id"] for item in validated_items]
    assert returned_ids == ["venue_001", "venue_002"]
    assert "hallucinated_999" not in returned_ids
    # Ranks renumbered sequentially
    assert validated_items[0]["rank"] == 1
    assert validated_items[1]["rank"] == 2


def test_fallback_suggestion_reasons_generation():
    """Verify fallback reasons are generated cleanly from factual candidate metadata (BR-PLC-21)."""
    mock_candidates = pd.DataFrame([
        {
            "venue_id": "v_deck",
            "name": "The Deck Saigon",
            "district": "TP. Thủ Đức",
            "category": "restaurant",
            "cuisine": "Món Âu",
            "price_min": 250000,
            "price_max": 600000,
            "is_neighbor_district": False,
        },
        {
            "venue_id": "v_quiet_cafe",
            "name": "Chidori Coffee in Bed",
            "district": "Quận 1",
            "category": "cafe",
            "cuisine": "Cà phê & Tráng miệng",
            "price_min": 50000,
            "price_max": 90000,
            "is_neighbor_district": True,
        }
    ])

    fallback_reasons = generate_fallback_suggestion_reasons(mock_candidates, limit=2)

    assert len(fallback_reasons) == 2
    assert fallback_reasons[0]["place_id"] == "v_deck"
    assert "Nhà hàng" in fallback_reasons[0]["reason"] or "TP. Thủ Đức" in fallback_reasons[0]["reason"]
    # Strictly no subjective/review-derived claims
    for term in ["lãng mạn", "view đẹp", "đánh giá cao", "yên tĩnh"]:
        assert term not in fallback_reasons[0]["reason"].lower()

    assert fallback_reasons[1]["place_id"] == "v_quiet_cafe"
    assert "lân cận" in fallback_reasons[1]["reason"] or "Quận 1" in fallback_reasons[1]["reason"]
    for term in ["lãng mạn", "view đẹp", "đánh giá cao", "yên tĩnh"]:
        assert term not in fallback_reasons[1]["reason"].lower()


def test_mock_gemini_client():
    """Verify mock Gemini client returns programmed response."""
    client = GeminiClient(mock_mode=True)
    client.set_mock_response('{"places": [{"place_id": "mock_id", "rank": 1, "reason": "Tuyệt vời"}]}')

    resp = client.generate_text("test prompt")
    assert resp is not None
    assert "mock_id" in resp


def test_default_model_is_decommissioned_gemini():
    """Verify legacy Gemini model references are deprecated and unavailable."""
    from config import DEFAULT_GEMINI_MODEL
    assert DEFAULT_GEMINI_MODEL is None

    client = GeminiClient()
    # Gemini client is permanently unavailable per anti-Google policy
    assert not client.is_available()


def test_missing_api_key_graceful_fallback():
    """Verify legacy client cleanly marks unavailable and returns None."""
    client = GeminiClient(api_key="", mock_mode=False)
    assert not client.is_available(), "Decommissioned client must report False"
    resp = client.generate_text("Test prompt without key")
    assert resp is None, "Decommissioned client must return None to trigger fallback"
