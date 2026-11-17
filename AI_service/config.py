"""Configuration settings for LoveSpot AI_service."""
import os
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
DATA_DIR = BASE_DIR / "data"

VENUES_MASTER_PATH = DATA_DIR / "venues_master.csv"
REVIEWS_PATH = DATA_DIR / "reviews.csv"

# OpenRouter LLM Settings
# Primary Model: NVIDIA Nemotron 3.5 Super VL (Free tier via OpenRouter)
# Strictly Non-Google Policy: No Google Gemini/Gemma models permitted
DEFAULT_OPENROUTER_MODEL = os.environ.get("OPENROUTER_MODEL", "nvidia/nemotron-3.5-super-vl:free")
OPENROUTER_API_KEY = os.environ.get("OPENROUTER_API_KEY", "")
OPENROUTER_BASE_URL = os.environ.get("OPENROUTER_BASE_URL", "https://openrouter.ai/api/v1")

# Deprecated legacy aliases (kept for backward compatibility, deactivated)
DEFAULT_GEMINI_MODEL = None
GEMINI_API_KEY = ""

# Prohibited model keywords to strictly enforce No-Google policy
FORBIDDEN_MODEL_KEYWORDS = ["google", "gemini", "gemma"]

# Request Limits
DEFAULT_TOP_K = 10
MAX_CANDIDATES_FOR_LLM = 20

# TOPSIS Baseline Weights (Configurable)
# sum = 1.0 (balanced to ensure poor quality cannot be masked solely by low price)
TOPSIS_WEIGHTS = {
    "preference_match": 0.25,    # Tag, category & keyword alignment
    "quality_rating": 0.22,      # Bayesian rating / prior mean
    "absa_couple": 0.18,         # Couple & date score / romance
    "budget_fit": 0.18,          # Price suitability for couple (0.50 for unpriced)
    "spatial_proximity": 0.17,   # Distance / district priority
}

