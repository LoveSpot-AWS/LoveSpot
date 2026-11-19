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
from typing import Any, Callable, Dict, List, Optional, Union

from config import (
    DEFAULT_OPENROUTER_MODEL,
    OPENROUTER_API_KEY,
    OPENROUTER_BASE_URL,
    FORBIDDEN_MODEL_KEYWORDS,
    OPENROUTER_MAX_TOKENS,
    OPENROUTER_REASONING_MAX_TOKENS,
)

logger = logging.getLogger("lovespot.ai.openrouter")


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

    def generate_text(
        self,
        prompt: str,
        system_instruction: Optional[str] = None,
        timeout: float = 60.0,
    ) -> Optional[str]:
        """Generate text from OpenRouter. Returns raw string or None on failure to trigger fallback."""
        if self.mock_mode:
            if callable(self._mock_response_generator):
                return self._mock_response_generator(prompt)
            elif isinstance(self._mock_response_generator, str):
                return self._mock_response_generator
            return None
        if not self.is_available():
            logger.info("OpenRouter API key not configured or client unavailable. Using TOPSIS fallback.")
            return None
        messages: List[Dict[str, str]] = []
        if system_instruction:
            messages.append({"role": "system", "content": system_instruction})
        messages.append({"role": "user", "content": prompt})

        payload: Dict[str, Any] = {
            "model": self.model_id,
            "messages": messages,
            "temperature": 0.2,
            "max_tokens": OPENROUTER_MAX_TOKENS,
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

        max_retries = 2
        for attempt in range(max_retries + 1):
            try:
                content = self._send_http_request(endpoint, headers, payload, timeout)
                if content:
                    return content
            except Exception as e:
                err_msg = str(e)
                if "429" in err_msg:
                    if attempt < max_retries:
                        sleep_s = 1.0 * (attempt + 1)
                        logger.warning(f"OpenRouter rate limit (429) hit. Retrying in {sleep_s}s...")
                        time.sleep(sleep_s)
                        continue
                    else:
                        logger.warning("OpenRouter rate limit (429) exceeded maximum retries. Triggering fallback.")
                        return None
                elif "401" in err_msg or "403" in err_msg:
                    logger.warning("OpenRouter authentication failed (401/403). Check OPENROUTER_API_KEY.")
                    return None
                else:
                    logger.warning(f"OpenRouter request failed: {err_msg[:120]}. Triggering fallback.")
                    return None
        return None
    def _send_http_request(
        self,
        endpoint: str,
        headers: Dict[str, str],
        payload: Dict[str, Any],
        timeout: float,
    ) -> Optional[str]:
        """Send HTTP request via httpx or urllib with strict error handling."""
        req_data = json.dumps(payload).encode("utf-8")

        # Try httpx first if available
        try:
            import httpx
            with httpx.Client(timeout=timeout) as client:
                resp = client.post(endpoint, headers=headers, json=payload)
                resp.raise_for_status()
                data = resp.json()
                return self._extract_content_from_response(data)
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
                return self._extract_content_from_response(data)
        except urllib.error.HTTPError as he:
            raise RuntimeError(f"HTTPError {he.code}: {he.reason}")
        except urllib.error.URLError as ue:
            raise RuntimeError(f"URLError: {ue.reason}")

    @staticmethod
    def _extract_content_from_response(data: Dict[str, Any]) -> Optional[str]:
        """Extract completion text from OpenRouter response."""
        choices = data.get("choices")
        if not choices or not isinstance(choices, list):
            return None
        first_choice = choices[0]
        message = first_choice.get("message", {})
        content = message.get("content")
        if content and isinstance(content, str):
            return content.strip()
        return None
