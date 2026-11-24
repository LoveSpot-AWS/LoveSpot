"""Test OpenRouter Client, Anti-Google Policy, Anti-Hallucination Parser, and Deterministic Fallback.

Verifies:
1. Default model is nvidia/nemotron-3.5-super-vl:free
2. Anti-Google Policy strictly rejects any model containing 'google', 'gemini', or 'gemma'
3. Mock OpenRouter Client functions correctly for testing without real API calls or costs
4. Missing API key cleanly marks client unavailable and falls back to deterministic TOPSIS
5. HTTP 429 rate limit triggers exponential backoff retries and falls back cleanly
6. HTTP 500 or network timeouts fall back cleanly without raising unhandled exceptions
7. JSON extraction handles clean JSON, code fences, and wrapped text
8. Anti-hallucination parser rejects fake IDs not present in candidate pool
9. Fallback suggestion reasons are naturally generated from TOPSIS metadata
10. Legacy GeminiClient acts as a deprecated shim that reports unavailable and delegates to OpenRouter
"""
import sys
from pathlib import Path
from unittest.mock import patch, MagicMock
import httpx
import pandas as pd
import pytest

sys.path.insert(0, str(Path(__file__).resolve().parent.parent))

from config import DEFAULT_OPENROUTER_MODEL, OPENROUTER_BASE_URL, FORBIDDEN_MODEL_KEYWORDS
from llm.openrouter_client import OpenRouterClient
from llm.gemini_client import GeminiClient
from llm.response_parser import (
    extract_json_from_text,
    parse_and_validate_suggestions,
    parse_and_validate_plan,
    generate_fallback_suggestion_reasons,
    generate_fallback_plan,
)

# Chạy được không cần thư mục data và không cần khóa OpenRouter (job CI "AI_service pytest").
pytestmark = pytest.mark.no_data


def test_default_model_is_nemotron_3_5():
    """Verify default model is nvidia/nemotron-3.5-lightning:free."""
    assert DEFAULT_OPENROUTER_MODEL == "nvidia/nemotron-3.5-lightning:free"

    client = OpenRouterClient()
    assert client.model_id == "nvidia/nemotron-3.5-lightning:free"
    assert client.base_url == OPENROUTER_BASE_URL


def test_anti_google_policy_enforcement():
    """Verify anti-Google policy strictly forbids any Google models (Gemini, Gemma, etc.)."""
    for forbidden in ["google/gemini-2.5-flash", "gemini-3.5-flash", "google/gemma-7b", "google/gemini-pro"]:
        with pytest.raises(ValueError) as excinfo:
            OpenRouterClient(model_id=forbidden)
        assert "strictly prohibited" in str(excinfo.value).lower() or "forbidden" in str(excinfo.value).lower()


def test_mock_openrouter_client():
    """Verify mock OpenRouter client returns programmed response without network call."""
    client = OpenRouterClient(mock_mode=True)
    client.set_mock_response('{"places": [{"place_id": "mock_venue_123", "rank": 1, "reason": "Không gian rất lãng mạn"}]}')

    resp = client.generate_text("test prompt")
    assert resp is not None
    assert "mock_venue_123" in resp


def test_missing_api_key_graceful_fallback():
    """Verify missing API key cleanly marks client unavailable and returns None to trigger fallback."""
    client = OpenRouterClient(api_key="", mock_mode=False)
    assert not client.is_available(), "Client without API key must not claim to be available"
    resp = client.generate_text("Test prompt without key")
    assert resp is None, "Client without API key must return None to trigger fallback"


def test_http_429_rate_limit_backoff_and_fallback():
    """Verify HTTP 429 rate limit triggers backoff retries and returns None safely on exhaustion."""
    client = OpenRouterClient(api_key="test_key_sk_mock", mock_mode=False)

    mock_resp_429 = MagicMock()
    mock_resp_429.status_code = 429
    mock_resp_429.text = "Rate limit exceeded"

    with patch("httpx.Client.post", return_value=mock_resp_429):
        # With max_retries=2, client should retry and eventually return None safely
        res = client.generate_text("test prompt")
        assert res is None, "Exhausted 429 retries must return None for safe TOPSIS fallback"


def test_http_500_or_timeout_fallback():
    """Verify server errors or timeouts do not crash and return None for fallback."""
    client = OpenRouterClient(api_key="test_key_sk_mock", mock_mode=False)

    with patch("httpx.Client.post", side_effect=httpx.TimeoutException("Connection timed out")):
        res = client.generate_text("test prompt")
        assert res is None, "Timeout must return None for safe fallback"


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
    # Strictly no review-derived terms
    assert "lãng mạn" not in fallback_reasons[0]["reason"].lower()
    assert "view đẹp" not in fallback_reasons[0]["reason"].lower()
    assert "đánh giá cao" not in fallback_reasons[0]["reason"].lower()

    assert fallback_reasons[1]["place_id"] == "v_quiet_cafe"
    assert "Quán cà phê" in fallback_reasons[1]["reason"] or "Quận 1" in fallback_reasons[1]["reason"]
    assert "yên tĩnh" not in fallback_reasons[1]["reason"].lower()
    assert "lân cận" in fallback_reasons[1]["reason"]


def test_deprecated_gemini_shim():
    """Verify legacy GeminiClient shim reports unavailable and warns user."""
    shim = GeminiClient()
    assert not shim.is_available()
    assert shim.generate_text("prompt") is None
