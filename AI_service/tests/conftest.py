"""Pytest configuration ensuring LoveSpot/AI_service is on sys.path."""
import sys
from pathlib import Path

AI_SERVICE_DIR = Path(__file__).resolve().parent.parent
if str(AI_SERVICE_DIR) not in sys.path:
    sys.path.insert(0, str(AI_SERVICE_DIR))


def pytest_configure(config):
    config.addinivalue_line(
        "markers", "data_integration: marks tests as data integration requiring full dataset and manifest"
    )
    config.addinivalue_line(
        "markers", "no_data: runs without AI_DATA_DIR and without OPENROUTER_API_KEY (CI job \"AI_service pytest\")"
    )
