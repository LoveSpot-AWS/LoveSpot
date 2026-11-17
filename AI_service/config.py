"""Configuration settings for LoveSpot AI_service."""
import os
from pathlib import Path

BASE_DIR = Path(__file__).resolve().parent
DATA_DIR = BASE_DIR / "data"

VENUES_MASTER_PATH = DATA_DIR / "venues_master.csv"
REVIEWS_PATH = DATA_DIR / "reviews.csv"

# Gemini Model Settings
# Default: gemini-3.5-flash (configured as primary model)
DEFAULT_GEMINI_MODEL = os.environ.get("GEMINI_MODEL_ID", "gemini-3.5-flash")
GEMINI_API_KEY = os.environ.get("GEMINI_API_KEY", "")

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

