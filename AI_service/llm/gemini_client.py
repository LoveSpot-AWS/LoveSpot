"""[DEPRECATED] Gemini LLM Client wrapper for LoveSpot AI_service.

NOTE: This module is deprecated.
LoveSpot has officially migrated from Google Gemini to OpenRouter (NVIDIA Nemotron 3.5 Super VL).
Use `llm.openrouter_client.OpenRouterClient` instead.
"""
import logging
import warnings
from typing import Optional, Callable, Union

from llm.openrouter_client import OpenRouterClient, LLMResult

logger = logging.getLogger("lovespot.ai.gemini_deprecated")


class GeminiClient:
    """Deprecated compatibility shim. Forwards mock calls to OpenRouterClient."""

    def __init__(
        self,
        api_key: Optional[str] = None,
        model_id: Optional[str] = None,
        mock_mode: bool = False
    ):
        warnings.warn(
            "GeminiClient is deprecated. Migrated to OpenRouterClient with nvidia/nemotron-3.5-super-vl:free.",
            DeprecationWarning,
            stacklevel=2
        )
        self._delegate = OpenRouterClient(mock_mode=mock_mode)

    @property
    def mock_mode(self) -> bool:
        return self._delegate.mock_mode

    @mock_mode.setter
    def mock_mode(self, value: bool) -> None:
        self._delegate.mock_mode = value

    def is_available(self) -> bool:
        """Always return False since Google Gemini is officially decommissioned."""
        return False

    def set_mock_response(self, response_or_callable: Union[str, Callable[[str], str]]) -> None:
        self._delegate.set_mock_response(response_or_callable)

    def generate_result(
        self,
        prompt: str,
        system_instruction: Optional[str] = None,
        timeout: float = 12.0,
        max_tokens: Optional[int] = None,
    ) -> LLMResult:
        if self._delegate.mock_mode:
            return self._delegate.generate_result(prompt, system_instruction, timeout, max_tokens=max_tokens)
        return LLMResult(text=None, failure_reason="llm_unavailable")

    def generate_text(
        self,
        prompt: str,
        system_instruction: Optional[str] = None,
        timeout: float = 12.0
    ) -> Optional[str]:
        if self._delegate.mock_mode:
            return self._delegate.generate_text(prompt, system_instruction, timeout)
        return None
