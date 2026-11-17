"""LLM package for LoveSpot AI_service."""
from llm.openrouter_client import OpenRouterClient
from llm.gemini_client import GeminiClient  # Deprecated shim
from llm.prompts import (
    SYSTEM_SUGGESTION_PROMPT,
    SYSTEM_PLAN_PROMPT,
    build_place_suggestion_prompt,
    build_plan_generation_prompt,
)
from llm.response_parser import (
    extract_json_from_text,
    parse_and_validate_suggestions,
    parse_and_validate_plan,
    generate_fallback_suggestion_reasons,
    generate_fallback_plan,
)

__all__ = [
    "OpenRouterClient",
    "GeminiClient",
    "SYSTEM_SUGGESTION_PROMPT",
    "SYSTEM_PLAN_PROMPT",
    "build_place_suggestion_prompt",
    "build_plan_generation_prompt",
    "extract_json_from_text",
    "parse_and_validate_suggestions",
    "parse_and_validate_plan",
    "generate_fallback_suggestion_reasons",
    "generate_fallback_plan",
]

