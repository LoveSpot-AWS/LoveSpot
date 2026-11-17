"""Gemini LLM Client wrapper for LoveSpot AI_service.

Supports:
- Official Google GenAI SDK (`google.genai`).
- Validated model selection (`gemini-2.5-flash` by default).
- Graceful degradation: returns None on missing key, timeout, or network error
  to trigger instant, deterministic TOPSIS fallback.
- Mock mode for comprehensive testing without external network calls.
"""
import logging
import os
from typing import Optional

from config import DEFAULT_GEMINI_MODEL, GEMINI_API_KEY

logger = logging.getLogger("lovespot.ai.gemini")

# Recognized Gemini Models
VALID_MODELS = {
    "gemini-3.5-flash",
    "gemini-2.5-flash",
    "gemini-2.5-pro",
    "gemini-2.0-flash",
    "gemini-1.5-flash",
    "gemini-1.5-pro"
}


class GeminiClient:
    def __init__(
        self,
        api_key: Optional[str] = None,
        model_id: Optional[str] = None,
        mock_mode: bool = False
    ):
        self.api_key = api_key or GEMINI_API_KEY or os.environ.get("GEMINI_API_KEY", "")
        self.model_id = model_id or DEFAULT_GEMINI_MODEL
        self.mock_mode = mock_mode
        self._mock_response_generator = None

        if self.model_id not in VALID_MODELS:
            logger.warning(
                f"Model ID '{self.model_id}' is not in recognized models list. "
                f"Falling back to default '{DEFAULT_GEMINI_MODEL}'."
            )
            self.model_id = DEFAULT_GEMINI_MODEL

        self._client = None
        if not self.mock_mode and self.api_key:
            try:
                from google import genai
                self._client = genai.Client(api_key=self.api_key)
            except Exception as e:
                logger.warning(f"Could not initialize google.genai Client: {e}")
                self._client = None

    def is_available(self) -> bool:
        """Return True if live Gemini API is ready with valid credentials."""
        return bool(self._client and self.api_key)

    def set_mock_response(self, response_or_callable):
        """Set a mock response or callable for unit and integration testing."""
        self.mock_mode = True
        self._mock_response_generator = response_or_callable

    def generate_text(
        self,
        prompt: str,
        system_instruction: Optional[str] = None,
        timeout: float = 12.0
    ) -> Optional[str]:
        """Generate text from Gemini. Returns raw string or None on failure."""
        if self.mock_mode:
            if callable(self._mock_response_generator):
                return self._mock_response_generator(prompt)
            elif isinstance(self._mock_response_generator, str):
                return self._mock_response_generator
            return None

        if not self.is_available():
            logger.info("Gemini API key not configured or client unavailable. Using fallback.")
            return None

        try:
            from google.genai import types
            config = types.GenerateContentConfig(
                system_instruction=system_instruction if system_instruction else None,
                temperature=0.4,
                response_mime_type="application/json"
            )
            response = self._client.models.generate_content(
                model=self.model_id,
                contents=prompt,
                config=config
            )
            if response and response.text:
                return response.text
            return None
        except Exception as e:
            logger.error(f"Error calling Gemini API ({self.model_id}): {e}")
            return None

