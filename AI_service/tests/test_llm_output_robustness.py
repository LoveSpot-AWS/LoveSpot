"""LLM output robustness for place suggestions (staging bug: always fallback with llm_invalid_json).

Verifies:
1. extract_json_from_text accepts clean JSON, ```json fences, <think> blocks and extra prose before/after the JSON
   (outermost balanced object, braces inside strings ignored).
2. JSON cut mid-way (finish_reason "length") yields None and never raises; parse_and_validate_suggestions returns
   ([], False) so the service falls back to TOPSIS.
3. Service maps an unparseable answer with finish_reason "length" to fallback_reason "llm_truncated", otherwise
   "llm_invalid_json", and logs finish_reason and the last 200 characters (never the prompt).
4. Place suggestions request max_tokens = OPENROUTER_SUGGESTION_MAX_TOKENS (default 2000); date plans keep
   OPENROUTER_MAX_TOKENS; no response_format is added for Nemotron.
5. OpenRouter finish_reason is read from the HTTP response.
"""
import json
import logging
import uuid
from unittest.mock import MagicMock, patch

import pytest

import config
from llm.openrouter_client import LLMResult, OpenRouterClient
from llm.response_parser import extract_json_from_text, parse_and_validate_suggestions
from schemas import PlaceSuggestionRequest
from service import LoveSpotAiService

# Chạy được không cần thư mục data và không cần khóa OpenRouter (job CI "AI_service pytest").
pytestmark = pytest.mark.no_data

ID_A = "11111111-1111-1111-1111-111111111111"
ID_B = "22222222-2222-2222-2222-222222222222"
CLEAN = json.dumps(
    {
        "places": [
            {"place_id": ID_A, "rank": 1, "reason": "Nhà hàng món Âu tại Quận 1, khoảng giá 200.000 - 500.000 đ."},
            {"place_id": ID_B, "rank": 2, "reason": "Quán cà phê có món {đặc biệt} tại Quận 3."},
        ]
    },
    ensure_ascii=False,
)


# ---------------------------------------------------------------------------
# 1. Parser: accepted shapes
# ---------------------------------------------------------------------------

def _ids(data):
    return [p["place_id"] for p in data["places"]]


def test_clean_json():
    assert _ids(extract_json_from_text(CLEAN)) == [ID_A, ID_B]


@pytest.mark.parametrize(
    "raw",
    [
        f"```json\n{CLEAN}\n```",
        f"```JSON\n{CLEAN}\n```",
        f"```\n{CLEAN}\n```",
        f"Đây là kết quả:\n```json\n{CLEAN}\n```\nChúc hai bạn vui vẻ!",
    ],
)
def test_code_fence(raw):
    assert _ids(extract_json_from_text(raw)) == [ID_A, ID_B]


@pytest.mark.parametrize(
    "raw",
    [
        f"<think>Người dùng muốn quán {{gần}} Quận 1, chọn \"A\" trước.</think>\n{CLEAN}",
        f"<THINK>\nsuy nghĩ\n</THINK>```json\n{CLEAN}\n```",
        # Opening tag missing (some providers strip it): keep only what follows </think>.
        f"lý luận dở dang {{ chưa xong </think>{CLEAN}",
    ],
)
def test_think_block(raw):
    assert _ids(extract_json_from_text(raw)) == [ID_A, ID_B]


def test_unclosed_think_without_answer_returns_none():
    assert extract_json_from_text("<think>Đang cân nhắc các quán {A}, {B} và") is None


@pytest.mark.parametrize(
    "raw",
    [
        f"Dưới đây là danh sách \"gợi ý\" của tôi: {CLEAN} Hy vọng hữu ích. {{ghi chú}}",
        f"Kết quả {{tham khảo}}:\n{CLEAN}\n\nGiải thích thêm: các quán đều ở trung tâm.",
        f"{CLEAN}\nLưu ý: giá có thể thay đổi.",
    ],
)
def test_extra_text_before_and_after(raw):
    assert _ids(extract_json_from_text(raw)) == [ID_A, ID_B]


def test_braces_and_escaped_quotes_inside_strings():
    raw = 'Trả lời: {"places": [{"place_id": "%s", "rank": 1, "reason": "Quán \\"Góc {nhỏ}\\" tại Quận 1."}]} xong.' % ID_A
    data = extract_json_from_text(raw)
    assert data["places"][0]["reason"] == 'Quán "Góc {nhỏ}" tại Quận 1.'


def test_non_object_json_is_rejected():
    assert extract_json_from_text("[1, 2, 3]") is None
    assert extract_json_from_text('"chỉ là chuỗi"') is None


# ---------------------------------------------------------------------------
# 2. Parser: truncated output -> fallback, no crash
# ---------------------------------------------------------------------------

@pytest.mark.parametrize(
    "raw",
    [
        CLEAN[: len(CLEAN) // 2],
        CLEAN[:-3],
        f"```json\n{CLEAN[:-10]}",
        f"<think>ok</think>{CLEAN[:120]}",
        '{"places": [{"place_id": "%s", "rank": 1, "reason": "Nhà hàng tại Quận 1 với {' % ID_A,
        "",
        None,
    ],
)
def test_truncated_json_returns_fallback_without_crash(raw):
    assert extract_json_from_text(raw) is None
    items, ok = parse_and_validate_suggestions(raw, {ID_A, ID_B}, target_count=2)
    assert items == [] and ok is False


def test_parse_and_validate_accepts_fenced_answer_with_think():
    raw = f"<think>chọn A, B</think>\n```json\n{CLEAN}\n```\nXong."
    items, ok = parse_and_validate_suggestions(raw, {ID_A, ID_B}, target_count=2)
    assert ok is True
    assert [i["place_id"] for i in items] == [ID_A, ID_B]


# ---------------------------------------------------------------------------
# 3. Service: fallback_reason, logging
# ---------------------------------------------------------------------------

def _candidates():
    return [
        {"id": ID_A, "name": "Nhà hàng A", "category": "restaurant", "price_min": 200000, "price_max": 500000,
         "lat": 10.7769, "lng": 106.7009, "tags": ["âu"]},
        {"id": ID_B, "name": "Cà phê B", "category": "cafe", "price_min": 50000, "price_max": 120000,
         "lat": 10.7795, "lng": 106.6990, "tags": ["cà phê"]},
        {"id": str(uuid.uuid4()), "name": "Quán C", "category": "restaurant", "price_min": 100000, "price_max": 200000,
         "lat": 10.7810, "lng": 106.7020, "tags": ["nướng"]},
    ]


def _service_with(result: LLMResult, calls: list):
    client = OpenRouterClient(mock_mode=True)

    def respond(prompt):
        calls.append(prompt)
        return result

    client.set_mock_response(respond)
    return LoveSpotAiService(llm_client=client)


NOTE = "ghi chú riêng tư của người dùng 12345"


def _suggest(service):
    return service.suggest_places(
        PlaceSuggestionRequest(district="Quận 1", limit=2, candidates=_candidates(), note=NOTE)
    )


def test_service_truncated_output_maps_to_llm_truncated_and_logs_tail(caplog):
    tail_marker = "ĐUÔI-CẮT-GIỮA-CHỪNG"
    truncated = CLEAN[:150] + tail_marker
    service = _service_with(LLMResult(text=truncated, finish_reason="length"), calls := [])

    with caplog.at_level(logging.WARNING, logger="lovespot.ai.service"):
        resp = _suggest(service)

    assert resp.fallback is True
    assert resp.fallback_reason == "llm_truncated"
    assert len(resp.places) == 2  # TOPSIS fallback still answers
    log = "\n".join(r.getMessage() for r in caplog.records if r.name == "lovespot.ai.service")
    assert "finish_reason=length" in log
    assert tail_marker in log
    assert NOTE not in log  # never the user's prompt


def test_service_invalid_json_without_length_stays_llm_invalid_json(caplog):
    service = _service_with(LLMResult(text="Xin lỗi, tôi không thể trả lời.", finish_reason="stop"), [])
    with caplog.at_level(logging.WARNING, logger="lovespot.ai.service"):
        resp = _suggest(service)
    assert resp.fallback is True
    assert resp.fallback_reason == "llm_invalid_json"
    assert any("finish_reason=stop" in r.getMessage() for r in caplog.records)


def test_service_accepts_noisy_but_complete_answer():
    raw = f"<think>cân nhắc</think>\nKết quả:\n```json\n{CLEAN}\n```\nChúc vui!"
    resp = _suggest(_service_with(LLMResult(text=raw, finish_reason="stop"), []))
    assert resp.fallback is False
    assert [p.place_id for p in resp.places] == [ID_A, ID_B]


def test_suggestion_prompt_limits_reason_length_and_demands_json_only():
    calls = []
    _suggest(_service_with(LLMResult(text=CLEAN, finish_reason="stop"), calls))
    from llm.prompts import SYSTEM_SUGGESTION_PROMPT

    assert "khoảng 25 từ" in calls[0]
    assert "CHỈ trả về JSON" in calls[0]
    assert "tối đa 1 câu, khoảng 25 từ" in SYSTEM_SUGGESTION_PROMPT
    assert "không giải thích" in SYSTEM_SUGGESTION_PROMPT


# ---------------------------------------------------------------------------
# 4-5. HTTP payload: max_tokens, no response_format, finish_reason read back
# ---------------------------------------------------------------------------

def _http_ok(content, finish_reason):
    resp = MagicMock()
    resp.raise_for_status.return_value = None
    resp.json.return_value = {"choices": [{"message": {"content": content}, "finish_reason": finish_reason}]}
    return resp


def test_suggestion_max_tokens_default_is_2000():
    assert config.OPENROUTER_SUGGESTION_MAX_TOKENS == 2000


def test_payload_uses_suggestion_max_tokens_and_no_response_format_for_nemotron():
    client = OpenRouterClient(api_key="test_key_sk_mock_value", model_id="nvidia/nemotron-3.5-lightning:free")
    with patch("httpx.Client.post", return_value=_http_ok(CLEAN, "stop")) as post:
        result = client.generate_result("p", "s", max_tokens=config.OPENROUTER_SUGGESTION_MAX_TOKENS)
    payload = post.call_args.kwargs["json"]
    assert payload["max_tokens"] == 2000
    assert "response_format" not in payload
    assert result.text == CLEAN and result.finish_reason == "stop"


def test_payload_without_override_keeps_default_max_tokens():
    client = OpenRouterClient(api_key="test_key_sk_mock_value", model_id="nvidia/nemotron-3.5-lightning:free")
    with patch("httpx.Client.post", return_value=_http_ok(CLEAN, "stop")) as post:
        client.generate_result("p", "s")
    assert post.call_args.kwargs["json"]["max_tokens"] == config.OPENROUTER_MAX_TOKENS


def test_finish_reason_length_is_returned_with_text():
    client = OpenRouterClient(api_key="test_key_sk_mock_value")
    with patch("httpx.Client.post", return_value=_http_ok(CLEAN[:100], "length")):
        result = client.generate_result("p", "s")
    assert result.text == CLEAN[:100].strip()
    assert result.finish_reason == "length"


def test_empty_content_with_length_is_llm_truncated():
    client = OpenRouterClient(api_key="test_key_sk_mock_value")
    with patch("httpx.Client.post", return_value=_http_ok(None, "length")):
        result = client.generate_result("p", "s")
    assert result.text is None
    assert result.failure_reason == "llm_truncated"


def test_service_requests_suggestion_max_tokens():
    client = OpenRouterClient(api_key="test_key_sk_mock_value", model_id="nvidia/nemotron-3.5-lightning:free")
    with patch("httpx.Client.post", return_value=_http_ok(CLEAN, "stop")) as post:
        resp = _suggest(LoveSpotAiService(llm_client=client))
    assert post.call_args.kwargs["json"]["max_tokens"] == config.OPENROUTER_SUGGESTION_MAX_TOKENS
    assert resp.fallback is False


def test_itinerary_max_tokens_and_call_timeout_defaults():
    assert config.OPENROUTER_ITINERARY_MAX_TOKENS == 2000
    assert config.OPENROUTER_CALL_TIMEOUT_SECONDS == 20.0
    assert config.OPENROUTER_CALL_TIMEOUT_SECONDS < config.OPENROUTER_TOTAL_DEADLINE_SECONDS


def test_date_plan_requests_itinerary_max_tokens():
    from schemas import PlanGenerationRequest

    client = OpenRouterClient(api_key="test_key_sk_mock_value", model_id="nvidia/nemotron-3.5-lightning:free")
    plan = json.dumps({"title": "Lịch trình", "stops": [{"place_id": ID_A, "scheduled_start_time": "18:00",
                                                         "scheduled_end_time": "19:30", "reason": "Nhà hàng tại Quận 1."}]})
    with patch("httpx.Client.post", return_value=_http_ok(plan, "stop")) as post:
        LoveSpotAiService(llm_client=client).generate_plan(
            PlanGenerationRequest(district="Quận 1", stops=2, anchor_venue_id=ID_A, candidates=_candidates())
        )
    payload = post.call_args.kwargs["json"]
    assert payload["max_tokens"] == config.OPENROUTER_ITINERARY_MAX_TOKENS
    assert "response_format" not in payload
