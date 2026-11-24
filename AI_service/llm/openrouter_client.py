"""OpenRouter LLM Client wrapper for LoveSpot AI_service.

Supports:
- OpenRouter API (https://openrouter.ai/api/v1)
- Model: NVIDIA Nemotron 3.5 Super VL (nvidia/nemotron-3.5-super-vl:free)
- Strict Non-Google Policy: Rejects Google Gemini and Gemma models.
- Graceful degradation: Returns None on missing key, timeout, rate limits (HTTP 429),
  or network errors to trigger instant, deterministic TOPSIS fallback.
- Mock mode for comprehensive testing without external network calls.
"""
import json
import logging
import os
import time
from dataclasses import dataclass
from typing import Any, Callable, Dict, List, Optional, Tuple, Union

from config import (
    DEFAULT_OPENROUTER_MODEL,
    OPENROUTER_API_KEY,
    OPENROUTER_BASE_URL,
    FORBIDDEN_MODEL_KEYWORDS,
    OPENROUTER_MAX_TOKENS,
    OPENROUTER_REASONING_MAX_TOKENS,
    OPENROUTER_TOTAL_DEADLINE_SECONDS,
    OPENROUTER_CALL_TIMEOUT_SECONDS,
    OPENROUTER_MAX_RETRIES,
    OPENROUTER_RETRY_BACKOFF_SECONDS,
)

logger = logging.getLogger("lovespot.ai.openrouter")


@dataclass(frozen=True)
class LLMResult:
    """Immutable per-call result object ensuring isolated, race-condition-free state."""
    text: Optional[str] = None
    failure_reason: Optional[str] = None
    # OpenRouter choices[0].finish_reason ("stop", "length", ...); "length" means output was cut at max_tokens.
    finish_reason: Optional[str] = None

    @property
    def is_success(self) -> bool:
        return bool(self.text and self.text.strip())


class OpenRouterClient:
    """Production-grade client for OpenRouter chat completions."""

    def __init__(
        self,
        api_key: Optional[str] = None,
        model_id: Optional[str] = None,
        base_url: Optional[str] = None,
        mock_mode: bool = False,
    ):
        if api_key is not None:
            raw_key = api_key
        else:
            raw_key = OPENROUTER_API_KEY or os.environ.get("OPENROUTER_API_KEY", "")
        self.api_key = raw_key.strip()

        self.model_id = (model_id or DEFAULT_OPENROUTER_MODEL).strip()
        self.base_url = (base_url or OPENROUTER_BASE_URL).strip().rstrip("/")
        self.mock_mode = mock_mode
        self._mock_response_generator: Optional[Union[str, Callable[[str], str]]] = None

        # Strict No-Google Policy Enforcement
        self._enforce_non_google_policy(self.model_id)

    @staticmethod
    def _enforce_non_google_policy(model_id: str) -> None:
        """Validate that the model does NOT belong to Google."""
        model_lower = model_id.lower()
        for kw in FORBIDDEN_MODEL_KEYWORDS:
            if kw in model_lower:
                raise ValueError(
                    f"Model '{model_id}' is forbidden under LoveSpot policy! "
                    f"Google models ({kw}) are strictly prohibited."
                )

    def is_available(self) -> bool:
        """Return True if live OpenRouter API is ready with valid credentials."""
        if not self.api_key or self.api_key.startswith("your_") or len(self.api_key) < 10:
            return False
        return True

    def set_mock_response(self, response_or_callable: Union[str, Callable[[str], str]]) -> None:
        """Set a mock response or callable for unit and integration testing."""
        self.mock_mode = True
        self._mock_response_generator = response_or_callable
        self.mock_failure_reason = None

    def set_mock_failure(self, reason: str) -> None:
        """Set a simulated failure reason for unit testing (e.g. llm_rate_limited, llm_timeout)."""
        self.mock_mode = True
        self._mock_response_generator = None
        self.mock_failure_reason = reason

    def generate_result(
        self,
        prompt: str,
        system_instruction: Optional[str] = None,
        timeout: Optional[float] = None,
        max_tokens: Optional[int] = None,
    ) -> LLMResult:
        """Generate text from OpenRouter returning an isolated, immutable LLMResult object.

        max_tokens overrides OPENROUTER_MAX_TOKENS for this call (place suggestions use OPENROUTER_SUGGESTION_MAX_TOKENS).
        """
        if self.mock_mode:
            if getattr(self, "mock_failure_reason", None):
                return LLMResult(text=None, failure_reason=self.mock_failure_reason)
            if callable(self._mock_response_generator):
                try:
                    res = self._mock_response_generator(prompt)
                    if isinstance(res, LLMResult):
                        return res
                    if res is None:
                        return LLMResult(text=None, failure_reason="llm_unavailable")
                    return LLMResult(text=str(res), failure_reason=None)
                except Exception as e:
                    err_msg = str(e).lower()
                    if "429" in err_msg or "rate limit" in err_msg:
                        return LLMResult(text=None, failure_reason="llm_rate_limited")
                    elif "timeout" in err_msg or "timed out" in err_msg or isinstance(e, TimeoutError):
                        return LLMResult(text=None, failure_reason="llm_timeout")
                    elif any(c in err_msg for c in ("500", "502", "503", "504", "http")):
                        return LLMResult(text=None, failure_reason="llm_http_error")
                    else:
                        return LLMResult(text=None, failure_reason="llm_unavailable")
            elif isinstance(self._mock_response_generator, str):
                return LLMResult(text=self._mock_response_generator, failure_reason=None)
            return LLMResult(text=None, failure_reason="llm_unavailable")

        if not self.is_available():
            logger.info("OpenRouter API key not configured or client unavailable. Using TOPSIS fallback.")
            return LLMResult(text=None, failure_reason="llm_unavailable")

        messages: List[Dict[str, str]] = []
        if system_instruction:
            messages.append({"role": "system", "content": system_instruction})
        messages.append({"role": "user", "content": prompt})

        payload: Dict[str, Any] = {
            "model": self.model_id,
            "messages": messages,
            "temperature": 0.2,
            "max_tokens": max_tokens if max_tokens is not None else OPENROUTER_MAX_TOKENS,
        }

        # Control hidden reasoning tokens for reasoning models (e.g. Nemotron Lightning)
        if OPENROUTER_REASONING_MAX_TOKENS is not None:
            payload["reasoning"] = {"max_tokens": OPENROUTER_REASONING_MAX_TOKENS}

        # Include response_format only when model natively supports it (avoid unlisted parameter on free endpoint)
        if "nemotron" not in self.model_id.lower():
            payload["response_format"] = {"type": "json_object"}

        headers = {
            "Authorization": f"Bearer {self.api_key}",
            "Content-Type": "application/json",
            "HTTP-Referer": "https://lovespot.app",
            "X-Title": "LoveSpot AI Service",
        }

        endpoint = f"{self.base_url}/chat/completions"

        start_time = time.monotonic()
        overall_deadline = start_time + OPENROUTER_TOTAL_DEADLINE_SECONDS
        max_retries = OPENROUTER_MAX_RETRIES

        for attempt in range(max_retries + 1):
            now = time.monotonic()
            remaining_time = overall_deadline - now
            if remaining_time <= 1.0:
                logger.warning("Overall request deadline exceeded (%0.2fs remaining). Triggering fallback.", remaining_time)
                return LLMResult(text=None, failure_reason="llm_timeout")

            # Enforce single call timeout limit
            call_timeout = min(
                timeout if timeout is not None else OPENROUTER_CALL_TIMEOUT_SECONDS,
                OPENROUTER_CALL_TIMEOUT_SECONDS,
                remaining_time
            )

            try:
                content, finish_reason = self._send_http_request(endpoint, headers, payload, call_timeout)
                if content:
                    return LLMResult(text=content, failure_reason=None, finish_reason=finish_reason)
                if finish_reason == "length":
                    # Whole budget spent (e.g. on hidden reasoning) before any visible content.
                    logger.warning("OpenRouter returned no content (finish_reason=length). Triggering fallback.")
                    return LLMResult(text=None, failure_reason="llm_truncated", finish_reason=finish_reason)
                logger.warning("OpenRouter returned no content (finish_reason=%s). Triggering fallback.", finish_reason)
                return LLMResult(text=None, failure_reason="llm_unavailable", finish_reason=finish_reason)
            except Exception as e:
                err_msg = str(e)
                err_lower = err_msg.lower()
                is_timeout = (
                    "timeout" in err_lower
                    or "timed out" in err_lower
                    or isinstance(e, (TimeoutError,))
                )

                if is_timeout:
                    logger.warning("OpenRouter timeout (attempt %d/%d): %s", attempt + 1, max_retries + 1, err_msg[:100])
                    # Only retry if sufficient time left
                    now = time.monotonic()
                    if attempt < max_retries and (overall_deadline - now) > (OPENROUTER_CALL_TIMEOUT_SECONDS + 1.0):
                        time.sleep(OPENROUTER_RETRY_BACKOFF_SECONDS)
                        continue
                    return LLMResult(text=None, failure_reason="llm_timeout")
                elif "429" in err_msg:
                    if attempt < max_retries:
                        sleep_s = OPENROUTER_RETRY_BACKOFF_SECONDS * (attempt + 1)
                        now = time.monotonic()
                        if (overall_deadline - now) > (sleep_s + 2.0):
                            logger.warning("OpenRouter 429 rate limit hit. Retrying in %0.1fs...", sleep_s)
                            time.sleep(sleep_s)
                            continue
                        else:
                            logger.warning("Insufficient deadline remaining to wait for 429 backoff.")
                            return LLMResult(text=None, failure_reason="llm_rate_limited")
                    else:
                        logger.warning("OpenRouter rate limit (429) exceeded retries. Triggering fallback.")
                        return LLMResult(text=None, failure_reason="llm_rate_limited")
                elif "401" in err_msg or "403" in err_msg:
                    logger.warning("OpenRouter auth failed (401/403).")
                    return LLMResult(text=None, failure_reason="llm_unavailable")
                elif any(code in err_msg for code in ("500", "502", "503", "504", "HTTPStatusError")):
                    logger.warning("OpenRouter HTTP server error: %s", err_msg[:120])
                    return LLMResult(text=None, failure_reason="llm_http_error")
                else:
                    reason = "llm_http_error" if "http" in err_lower else "llm_unavailable"
                    logger.warning("OpenRouter request failed: %s", err_msg[:120])
                    return LLMResult(text=None, failure_reason=reason)

        return LLMResult(text=None, failure_reason="llm_unavailable")

    def generate_text(
        self,
        prompt: str,
        system_instruction: Optional[str] = None,
        timeout: Optional[float] = None,
    ) -> Optional[str]:
        """Backward-compatible helper returning raw text string or None."""
        return self.generate_result(prompt, system_instruction, timeout).text
    def _send_http_request(
        self,
        endpoint: str,
        headers: Dict[str, str],
        payload: Dict[str, Any],
        timeout: float,
    ) -> Tuple[Optional[str], Optional[str]]:
        """Send HTTP request via httpx or urllib with strict error handling. Returns (content, finish_reason)."""
        req_data = json.dumps(payload).encode("utf-8")

        # Try httpx first if available
        try:
            import httpx
            with httpx.Client(timeout=timeout) as client:
                resp = client.post(endpoint, headers=headers, json=payload)
                resp.raise_for_status()
                data = resp.json()
                return self._extract_choice(data)
        except ImportError:
            pass

        # Fallback to standard library urllib
        import urllib.request
        import urllib.error

        req = urllib.request.Request(endpoint, data=req_data, headers=headers, method="POST")
        try:
            with urllib.request.urlopen(req, timeout=timeout) as resp:
                resp_text = resp.read().decode("utf-8")
                data = json.loads(resp_text)
                return self._extract_choice(data)
        except urllib.error.HTTPError as he:
            raise RuntimeError(f"HTTPError {he.code}: {he.reason}")
        except urllib.error.URLError as ue:
            raise RuntimeError(f"URLError: {ue.reason}")

    @staticmethod
    def _extract_choice(data: Dict[str, Any]) -> Tuple[Optional[str], Optional[str]]:
        """Extract (completion text, finish_reason) from an OpenRouter response."""
        choices = data.get("choices")
        if not choices or not isinstance(choices, list) or not isinstance(choices[0], dict):
            return None, None
        first_choice = choices[0]
        finish_reason = first_choice.get("finish_reason")
        finish_reason = str(finish_reason) if finish_reason is not None else None
        message = first_choice.get("message") or {}
        content = message.get("content") if isinstance(message, dict) else None
        if content and isinstance(content, str):
            return content.strip(), finish_reason
        return None, finish_reason

    @staticmethod
    def _extract_content_from_response(data: Dict[str, Any]) -> Optional[str]:
        """Extract completion text from OpenRouter response (backward-compatible helper)."""
        return OpenRouterClient._extract_choice(data)[0]
