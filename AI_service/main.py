"""FastAPI Application for LoveSpot AI_service.

Exposes RESTful endpoints matching LoveSpot Backend contract:
- GET  /health               : Service health, venue count, and Gemini/fallback provider status
- POST /v1/place-suggestions : Suggest top venues using district priority + TOPSIS + RAG/Gemini
- POST /v1/date-plans        : Generate multi-stop date itinerary anchored at chosen venue
"""
import sys
from pathlib import Path
from contextlib import asynccontextmanager
from typing import Dict, Any

# Ensure AI_service root is in sys.path
_CURRENT_DIR = Path(__file__).resolve().parent
if str(_CURRENT_DIR) not in sys.path:
    sys.path.insert(0, str(_CURRENT_DIR))

from fastapi import FastAPI, HTTPException, status
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse, HTMLResponse

from config import DEFAULT_OPENROUTER_MODEL, DEFAULT_GEMINI_MODEL
from schemas import (
    PlaceSuggestionRequest,
    PlaceSuggestionsResponse,
    PlanGenerationRequest,
    PlanGenerationResponse,
)
from service import LoveSpotAiService
from rag.retriever import VenueRetriever
from llm.openrouter_client import OpenRouterClient
from llm.gemini_client import GeminiClient

# Global service instance
ai_service: LoveSpotAiService = None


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
    lifespan=lifespan
)

# Enable CORS for local development and backend proxy
app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_credentials=True,
    allow_methods=["*"],
    allow_headers=["*"],
)


@app.get("/health", tags=["Monitoring"])
async def health_check() -> Dict[str, Any]:
    """Health check endpoint reporting dataset status, OpenRouter provider, and TOPSIS fallback readiness."""
    global ai_service
    if ai_service is None:
        retriever = VenueRetriever()
        llm_client = OpenRouterClient()
        ai_service = LoveSpotAiService(retriever=retriever, llm_client=llm_client)

    openrouter_avail = ai_service.llm_client.is_available()
    active_prov = DEFAULT_OPENROUTER_MODEL if openrouter_avail else "topsis_fallback"

    venues_count = len(ai_service.retriever.df_venues) if ai_service.retriever.df_venues is not None else 0
    reviews_count = len(ai_service.retriever.df_reviews) if ai_service.retriever.df_reviews is not None else 0

    return {
        "status": "healthy",
        "service": "LoveSpot AI_service",
        "version": "1.0.0",
        "model_configured": DEFAULT_OPENROUTER_MODEL,
        "llm_provider": "openrouter",
        "openrouter_api_available": openrouter_avail,
        "gemini_api_available": False,  # Deprecated: Google models permanently decommissioned per policy
        "active_provider": active_prov,
        "total_venues": venues_count,
        "total_reviews": reviews_count,
        "districts_covered": 22
    }


@app.post(
    "/v1/place-suggestions",
    response_model=PlaceSuggestionsResponse,
    tags=["Suggestions"],
    summary="Suggest Top Date Places"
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
            detail=f"Error executing place suggestions: {str(e)}"
        )


@app.post(
    "/v1/date-plans",
    response_model=PlanGenerationResponse,
    tags=["Itinerary"],
    summary="Generate Multi-Stop Date Itinerary"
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
            detail=f"Error generating date plan: {str(e)}"
        )


@app.get("/demo", response_class=HTMLResponse, tags=["Demo"])
async def serve_demo():
    """Serve internal web demo interface for LoveSpot AI_service."""
    demo_file = _CURRENT_DIR / "templates" / "demo.html"
    if demo_file.exists():
        return HTMLResponse(content=demo_file.read_text(encoding="utf-8"))
    return HTMLResponse(content="<h1>Demo template not found</h1>", status_code=404)


if __name__ == "__main__":
    import uvicorn
    uvicorn.run("main:app", host="127.0.0.1", port=8000, reload=False)

