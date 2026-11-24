"""Configuration settings for LoveSpot AI_service."""
import os
from pathlib import Path
from typing import List

BASE_DIR = Path(__file__).resolve().parent

# Data directory resolution (supports AI_DATA_DIR environment variable)
DATA_DIR = Path(
    os.environ.get("AI_DATA_DIR") or (BASE_DIR / "data")
).resolve()

VENUES_MASTER_PATH = DATA_DIR / "venues_master.csv"
REVIEWS_PATH = DATA_DIR / "reviews.csv"

# Environment & Deployment Mode
# Values: development, staging, production
APP_ENV = os.environ.get("APP_ENV", os.environ.get("AI_SERVICE_ENV", "development")).lower().strip()


def is_production() -> bool:
    """Return True if running in staging or production mode."""
    return APP_ENV in ("production", "staging", "prod")


# Security & Authentication Settings
# Header: X-Api-Key
AI_SERVICE_API_KEY = os.environ.get("AI_SERVICE_API_KEY", "").strip()

# Internal Demo Interface Configuration
# In production/staging, demo is permanently disabled by default
_default_enable_demo = "true" if not is_production() else "false"
ENABLE_DEMO = os.environ.get("ENABLE_DEMO", _default_enable_demo).lower() in ("true", "1", "yes")

# CORS Origin Whitelist Configuration
# Staging, production, and development all reject wildcard origins (*)
_raw_cors = os.environ.get("CORS_ORIGINS", "").strip()
if _raw_cors:
    parsed_origins = [orig.strip() for orig in _raw_cors.split(",") if orig.strip()]
    if "*" in parsed_origins and is_production():
        raise ValueError("CRITICAL SECURITY ERROR: Wildcard CORS origin (*) is strictly forbidden in production/staging.")
    CORS_ORIGINS: List[str] = [orig for orig in parsed_origins if orig != "*"]
elif is_production():
    # Production default: strictly require explicit origins or empty (backend calls are server-to-server)
    CORS_ORIGINS = []
else:
    # Development default: allowlist explicit local dev server origins (never wildcard)
    CORS_ORIGINS = [
        "http://localhost:3000",
        "http://localhost:5173",
        "http://localhost:5174",
        "http://localhost:5200",
        "http://localhost:5000",
        "http://127.0.0.1:3000",
        "http://127.0.0.1:5173",
        "http://127.0.0.1:5174",
        "http://127.0.0.1:5200",
        "http://127.0.0.1:5000",
    ]

# OpenRouter LLM Settings
# Primary Model: NVIDIA Nemotron 3.5 Lightning (Free tier via OpenRouter)
# Strictly Non-Google Policy: No Google Gemini/Gemma models permitted
DEFAULT_OPENROUTER_MODEL = os.environ.get("OPENROUTER_MODEL", "nvidia/nemotron-3.5-lightning:free")
OPENROUTER_API_KEY = os.environ.get("OPENROUTER_API_KEY", "")
OPENROUTER_BASE_URL = os.environ.get("OPENROUTER_BASE_URL", "https://openrouter.ai/api/v1")
OPENROUTER_MAX_TOKENS = int(os.environ.get("OPENROUTER_MAX_TOKENS", "600"))
# Place suggestions return up to 10 places with a reason each (~1000-1500 tokens of Vietnamese JSON); 600 cut the output
# mid-JSON on staging (finish_reason "length" -> llm_invalid_json).
OPENROUTER_SUGGESTION_MAX_TOKENS = int(os.environ.get("OPENROUTER_SUGGESTION_MAX_TOKENS", "2000"))
# Date plans (title + stops with times and reasons) need the same headroom; OPENROUTER_MAX_TOKENS stays the generic default.
OPENROUTER_ITINERARY_MAX_TOKENS = int(os.environ.get("OPENROUTER_ITINERARY_MAX_TOKENS", "2000"))
OPENROUTER_REASONING_MAX_TOKENS = int(os.environ.get("OPENROUTER_REASONING_MAX_TOKENS", "0"))

# OpenRouter Latency & Timeout Control (< 25s total duration budget)
OPENROUTER_TOTAL_DEADLINE_SECONDS = float(os.environ.get("OPENROUTER_TOTAL_DEADLINE_SECONDS", "24.0"))
# 2000 output tokens on a free model can take more than 10 s; 20 s per call still fits the 24 s total deadline (the .NET
# backend waits Ai:TimeoutSeconds, default 30 s). A timed-out call is retried only if a full call still fits the deadline.
OPENROUTER_CALL_TIMEOUT_SECONDS = float(os.environ.get("OPENROUTER_CALL_TIMEOUT_SECONDS", "20.0"))
OPENROUTER_MAX_RETRIES = int(os.environ.get("OPENROUTER_MAX_RETRIES", "1"))
OPENROUTER_RETRY_BACKOFF_SECONDS = float(os.environ.get("OPENROUTER_RETRY_BACKOFF_SECONDS", "1.0"))

# Deprecated legacy aliases (kept for backward compatibility, deactivated)
DEFAULT_GEMINI_MODEL = None
GEMINI_API_KEY = ""

# Prohibited model keywords to strictly enforce No-Google policy
FORBIDDEN_MODEL_KEYWORDS = ["google", "gemini", "gemma"]

# Request Limits
DEFAULT_TOP_K = 10
MAX_CANDIDATES_FOR_LLM = 10

# TOPSIS Baseline Weights (Configurable)
# sum = 1.0 (balanced to ensure poor quality cannot be masked solely by low price)
TOPSIS_WEIGHTS = {
    "preference_match": 0.25,    # Tag, category & keyword alignment
    "quality_rating": 0.22,      # Bayesian rating / prior mean
    "absa_couple": 0.18,         # Couple & date score / romance
    "budget_fit": 0.18,          # Price suitability for couple (0.50 for unpriced)
    "spatial_proximity": 0.17,   # Distance / district priority
}
