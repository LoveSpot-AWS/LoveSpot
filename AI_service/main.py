"""FastAPI Application for LoveSpot AI_service.

Exposes RESTful endpoints matching LoveSpot Backend contract:
- GET  /health               : Service health, venue count, OpenRouter provider, degraded state check
- POST /v1/place-suggestions : Suggest top venues using district priority + TOPSIS + OpenRouter/RAG
- POST /v1/date-plans        : Generate multi-stop date itinerary anchored at chosen venue
- GET  /demo                 : Internal development web demo (disabled in production/staging)

Security & Governance:
- Authenticated via header `X-Api-Key` matching `AI_SERVICE_API_KEY`.
- Strict CORS whitelist in production environments.
"""
import logging
import os
import secrets
import sys
from contextlib import asynccontextmanager
from pathlib import Path
from typing import Any, Dict, Optional

# Ensure AI_service root is in sys.path
_CURRENT_DIR = Path(__file__).resolve().parent
if str(_CURRENT_DIR) not in sys.path:
    sys.path.insert(0, str(_CURRENT_DIR))

from fastapi import Depends, FastAPI, HTTPException, Security, status
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import HTMLResponse, JSONResponse
from fastapi.security.api_key import APIKeyHeader

import config
from config import (
    AI_SERVICE_API_KEY,
    APP_ENV,
    CORS_ORIGINS,
    DEFAULT_GEMINI_MODEL,
    DEFAULT_OPENROUTER_MODEL,
    ENABLE_DEMO,
    is_production,
)
from llm.gemini_client import GeminiClient
from llm.openrouter_client import OpenRouterClient
from rag.retriever import VenueRetriever
from schemas import (
    PlaceSuggestionRequest,
    PlaceSuggestionsResponse,
    PlanGenerationRequest,
    PlanGenerationResponse,
)
from service import LoveSpotAiService

logger = logging.getLogger("lovespot.ai.main")

# Global service instance
ai_service: Optional[LoveSpotAiService] = None

# API Key Security Header Definition
API_KEY_HEADER = APIKeyHeader(name="X-Api-Key", auto_error=False)


async def verify_api_key(api_key: Optional[str] = Security(API_KEY_HEADER)) -> Optional[str]:
    """Verify X-Api-Key header against AI_SERVICE_API_KEY.

    Security Policies:
    1. In Staging/Production:
       - AI_SERVICE_API_KEY is strictly mandatory.
       - Missing or non-matching key returns HTTP 401 Unauthorized.
    2. In Development:
       - If AI_SERVICE_API_KEY is configured: enforces exact match, else HTTP 401.
       - If AI_SERVICE_API_KEY is unset/empty: permits request with a logged warning.
    """
    configured_key = (getattr(config, "AI_SERVICE_API_KEY", "") or os.environ.get("AI_SERVICE_API_KEY", "")).strip()

    if config.is_production():
        if not configured_key:
            logger.error("Production security alert: AI_SERVICE_API_KEY is not configured!")
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Unauthorized: Server requires AI_SERVICE_API_KEY configuration.",
                headers={"WWW-Authenticate": "ApiKey"},
            )
        if not api_key or not secrets.compare_digest(api_key, configured_key):
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Invalid or missing X-Api-Key header.",
                headers={"WWW-Authenticate": "ApiKey"},
            )
        return api_key

    # Development mode
    if configured_key:
        if not api_key or not secrets.compare_digest(api_key, configured_key):
            raise HTTPException(
                status_code=status.HTTP_401_UNAUTHORIZED,
                detail="Invalid or missing X-Api-Key header.",
                headers={"WWW-Authenticate": "ApiKey"},
            )
        return api_key

    # Development mode without configured key: permit with debug log
    logger.debug("Development mode: request permitted without API key enforcement.")
    return None


@asynccontextmanager
async def lifespan(app: FastAPI):
    """Lifecycle manager preloading data and initializing OpenRouter client."""
    global ai_service
    retriever = VenueRetriever()
    llm_client = OpenRouterClient()
    ai_service = LoveSpotAiService(retriever=retriever, llm_client=llm_client)
    yield


app = FastAPI(
    title="LoveSpot AI Service",
    description="Intelligent Venue Suggestion & Date Plan Generation for HCMC Couples",
    version="1.0.0",
    lifespan=lifespan,
)

# Configure CORS based on deployment environment
if is_production():
    # Production: strictly explicit origins (no wildcard), server-to-server calls do not require CORS
    app.add_middleware(
        CORSMiddleware,
        allow_origins=CORS_ORIGINS,
        allow_credentials=True,
        allow_methods=["GET", "POST", "OPTIONS"],
        allow_headers=["Content-Type", "X-Api-Key", "Authorization"],
    )
else:
    # Development: allow local frontend origins
    dev_origins = CORS_ORIGINS if CORS_ORIGINS else ["*"]
    app.add_middleware(
        CORSMiddleware,
        allow_origins=dev_origins,
        allow_credentials=True,
        allow_methods=["*"],
        allow_headers=["*"],
    )


@app.get("/health", tags=["Monitoring"])
async def health_check() -> Dict[str, Any]:
    """Health check endpoint reporting dataset status, provider readiness, and degraded state."""
    global ai_service
    if ai_service is None:
        retriever = VenueRetriever()
        llm_client = OpenRouterClient()
        ai_service = LoveSpotAiService(retriever=retriever, llm_client=llm_client)

    openrouter_avail = ai_service.llm_client.is_available()
    active_prov = DEFAULT_OPENROUTER_MODEL if openrouter_avail else "topsis_fallback"

    venues_count = len(ai_service.retriever.df_venues) if ai_service.retriever.df_venues is not None else 0
    reviews_count = len(ai_service.retriever.df_reviews) if ai_service.retriever.df_reviews is not None else 0

    overall_status = "healthy" if venues_count > 0 else "degraded"
    districts_count = (
        len(ai_service.retriever.df_venues["district"].dropna().unique())
        if venues_count > 0 and "district" in ai_service.retriever.df_venues.columns
        else 0
    )

    return {
        "status": overall_status,
        "service": "LoveSpot AI_service",
        "version": "1.0.0",
        "model_configured": DEFAULT_OPENROUTER_MODEL,
        "llm_provider": "openrouter",
        "openrouter_api_available": openrouter_avail,
        "gemini_api_available": False,  # Deprecated: Google models permanently decommissioned per policy
        "active_provider": active_prov,
        "total_venues": venues_count,
        "total_reviews": reviews_count,
        "districts_covered": districts_count,
    }


@app.post(
    "/v1/place-suggestions",
    response_model=PlaceSuggestionsResponse,
    tags=["Suggestions"],
    summary="Suggest Top Date Places",
    dependencies=[Depends(verify_api_key)],
)
async def suggest_places(request: PlaceSuggestionRequest) -> PlaceSuggestionsResponse:
    """Generate top place suggestions based on district, budget, and couple preferences."""
    global ai_service
    if ai_service is None:
        ai_service = LoveSpotAiService()

    try:
        response = ai_service.suggest_places(request)
        return response
    except Exception as e:
        raise HTTPException(
            status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
            detail=f"Error executing place suggestions: {str(e)}",
        )


@app.post(
    "/v1/date-plans",
    response_model=PlanGenerationResponse,
    tags=["Itinerary"],
    summary="Generate Multi-Stop Date Itinerary",
    dependencies=[Depends(verify_api_key)],
)
async def generate_date_plan(request: PlanGenerationRequest) -> PlanGenerationResponse:
    """Generate a coordinated multi-stop date plan anchored at a selected venue."""
    global ai_service
    if ai_service is None:
        ai_service = LoveSpotAiService()

    try:
        response = ai_service.generate_plan(request)
        return response
    except Exception as e:
        raise HTTPException(
            status_code=status.HTTP_500_INTERNAL_SERVER_ERROR,
            detail=f"Error generating date plan: {str(e)}",
        )


@app.get("/demo", response_class=HTMLResponse, tags=["Demo"])
async def serve_demo():
    """Serve internal web demo interface for LoveSpot AI_service.

    Disabled in staging/production environments or when ENABLE_DEMO is False.
    """
    if config.is_production() or not getattr(config, "ENABLE_DEMO", True):
        raise HTTPException(
            status_code=status.HTTP_404_NOT_FOUND,
            detail="Demo interface is disabled in this environment.",
        )
    demo_file = _CURRENT_DIR / "templates" / "demo.html"
    if demo_file.exists():
        return HTMLResponse(content=demo_file.read_text(encoding="utf-8"))
    return HTMLResponse(content="<h1>Demo template not found</h1>", status_code=404)


if __name__ == "__main__":
    import uvicorn
    uvicorn.run("main:app", host="127.0.0.1", port=8000, reload=False)
