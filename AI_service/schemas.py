"""Pydantic Request and Response Schemas matching LoveSpot Contract."""
from typing import List, Optional, Dict, Any
from pydantic import BaseModel, Field


class MapArea(BaseModel):
    minLat: float = Field(..., alias="min_lat", description="Minimum Latitude")
    maxLat: float = Field(..., alias="max_lat", description="Maximum Latitude")
    minLng: float = Field(..., alias="min_lng", description="Minimum Longitude")
    maxLng: float = Field(..., alias="max_lng", description="Maximum Longitude")

    model_config = {"populate_by_name": True}


class PlaceSuggestionRequest(BaseModel):
    area: Optional[MapArea] = None
    district: Optional[str] = None
    latitude: Optional[float] = None
    longitude: Optional[float] = None
    budget_max: Optional[int] = Field(None, alias="budgetMax", description="Ngân sách mỗi người (VND)")
    couple_budget: Optional[int] = Field(None, alias="coupleBudget", description="Ngân sách cả 2 người (VND)")
    for_couple: bool = Field(False, alias="forCouple")
    note: Optional[str] = None
    limit: int = 10
    interests: Optional[List[str]] = None
    user_interests: Optional[List[str]] = Field(None, alias="userInterests")
    partner_interests: Optional[List[str]] = Field(None, alias="partnerInterests")
    candidates: Optional[List[Dict[str, Any]]] = None

    model_config = {"populate_by_name": True}


class SuggestedPlaceItem(BaseModel):
    place_id: str  # Deterministic UUID v5 string, matching C# Guid PlaceId
    venue_id: Optional[str] = None  # Canonical external string ID (e.g. prod_r_014deacaab7d)
    uuid: str
    name: str
    category: str
    district: str
    address: Optional[str] = None
    latitude: Optional[float] = None
    longitude: Optional[float] = None
    price_min: Optional[int] = None
    price_max: Optional[int] = None
    rating: Optional[float] = None
    review_count: int = 0
    rank: int
    reason: str
    is_neighbor_district: bool = False
    source_origin: str
    is_price_available: bool = True
    is_hours_verified: bool = False
    data_confidence: float = 1.0

    model_config = {"populate_by_name": True}


class PlaceSuggestionsResponse(BaseModel):
    request_id: str
    total_found: int
    requested_district: Optional[str]
    is_expanded_to_neighbors: bool
    ai_provider: str = "topsis_fallback"
    places: List[SuggestedPlaceItem]
    tokens_used: Optional[int] = None
    fallback: bool = False
    fallback_reason: Optional[str] = None

    model_config = {"populate_by_name": True}


class PlanGenerationRequest(BaseModel):
    plan_date: Optional[str] = Field(None, alias="planDate")
    start_time: str = Field("18:00", alias="startTime")
    stops: int = 3
    anchor_venue_id: Optional[str] = Field(None, alias="anchorVenueId")
    district: Optional[str] = None
    area: Optional[MapArea] = None
    budget_max: Optional[int] = Field(None, alias="budgetMax")
    couple_budget: Optional[int] = Field(None, alias="coupleBudget")
    for_couple: bool = Field(False, alias="forCouple")
    note: Optional[str] = None
    interests: Optional[List[str]] = None
    user_interests: Optional[List[str]] = Field(None, alias="userInterests")
    partner_interests: Optional[List[str]] = Field(None, alias="partnerInterests")
    exclude_ids: Optional[List[str]] = Field(None, alias="excludeIds")
    candidates: Optional[List[Dict[str, Any]]] = None

    model_config = {"populate_by_name": True}


class PlanStopItem(BaseModel):
    stop_order: int
    order: Optional[int] = None
    place_id: str  # Deterministic UUID v5 string, matching C# Guid PlaceId
    venue_id: Optional[str] = None
    uuid: str
    name: str
    district: str
    category: str
    scheduled_start_time: str
    start_time: Optional[str] = None
    scheduled_end_time: str
    end_time: Optional[str] = None
    reason: str
    is_fixed: bool = False
    latitude: Optional[float] = None
    longitude: Optional[float] = None
    price_min: Optional[int] = None
    price_max: Optional[int] = None
    transit_minutes_to_next: Optional[int] = None
    is_travel_time_estimated: bool = True
    is_hours_verified: bool = False

    model_config = {"populate_by_name": True}

    def model_post_init(self, __context: Any) -> None:
        if self.order is None:
            self.order = self.stop_order
        if self.start_time is None:
            self.start_time = self.scheduled_start_time
        if self.end_time is None:
            self.end_time = self.scheduled_end_time


class PlanGenerationResponse(BaseModel):
    request_id: str
    title: str
    plan_date: str
    total_stops: int
    stops: List[PlanStopItem]
    routing_disclaimer: str = (
        "Thời gian di chuyển giữa các chặng là ước lượng gần đúng theo khoảng cách địa lý, "
        "chưa tính lưu lượng giao thông thời gian thực."
    )
    tokens_used: Optional[int] = None
    fallback: bool = False
    fallback_reason: Optional[str] = None

    model_config = {"populate_by_name": True}
