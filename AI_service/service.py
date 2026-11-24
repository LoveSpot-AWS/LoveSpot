"""LoveSpot AI Service Orchestrator.

Orchestrates the entire AI pipeline:
1. District resolution & strict priority filtering (10 / 7 / 3 / actual count).
2. Physical place deduplication (suppresses duplicate OSM nodes or Foody vs OSM duplicate listings).
3. Multi-Criteria TOPSIS ranking with neutral prior imputation.
4. RAG context assembly from master data and authentic reviews.
5. Gemini reasoning (Warm Light Saigon tone) with strict anti-hallucination guardrails.
6. Instant, robust fallback when Gemini is unavailable, slow, or malformed.
7. Support for direct Backend candidates mode (matching C# Guid PlaceId 100%).
8. Itinerary feasibility: dynamic transit time buffers, GPS verification, opening hours honesty.
"""
import logging
import time
import uuid
from typing import Any, Dict, List, Optional, Set, Tuple
import pandas as pd
import numpy as np

logger = logging.getLogger("lovespot.ai.service")

from config import (
    DEFAULT_TOP_K,
    MAX_CANDIDATES_FOR_LLM,
    OPENROUTER_ITINERARY_MAX_TOKENS,
    OPENROUTER_SUGGESTION_MAX_TOKENS,
)
from schemas import (
    PlaceSuggestionRequest,
    PlaceSuggestionsResponse,
    SuggestedPlaceItem,
    PlanGenerationRequest,
    PlanGenerationResponse,
    PlanStopItem,
)
from ranking.district_filter import (
    normalize_district_name,
    filter_venues_by_district,
    DISTRICT_CENTROIDS,
    haversine_km,
    haversine_distance_meters,
    deduplicate_physical_venues,
)
from ranking.topsis import rank_venues_topsis
from rag.retriever import VenueRetriever
from rag.context_builder import build_candidate_context
from llm.openrouter_client import OpenRouterClient, LLMResult
from llm.gemini_client import GeminiClient  # Deprecated backward compatibility shim
from llm.prompts import (
    SYSTEM_SUGGESTION_PROMPT,
    SYSTEM_PLAN_PROMPT,
    build_place_suggestion_prompt,
    build_plan_generation_prompt,
)
from llm.response_parser import (
    parse_and_validate_suggestions,
    parse_and_validate_plan,
    generate_fallback_suggestion_reasons,
    generate_fallback_plan,
    is_reason_compliant,
    build_factual_reason_for_venue,
    extract_json_from_text,
)


def add_minutes_to_time(time_str: str, minutes: int) -> str:
    """Add minutes to a HH:MM or HH:MM:SS string, returning HH:MM."""
    parts = time_str.strip().split(":")
    h = int(parts[0]) if len(parts) > 0 and parts[0].isdigit() else 18
    m = int(parts[1]) if len(parts) > 1 and parts[1].isdigit() else 0
    total = (h * 60 + m + minutes) % (24 * 60)
    return f"{total // 60:02d}:{total % 60:02d}"


def calculate_saigon_transit_buffer(
    lat1: Optional[float],
    lon1: Optional[float],
    lat2: Optional[float],
    lon2: Optional[float]
) -> int:
    """Calculate realistic estimated transit time in minutes in HCMC urban traffic."""
    dist_m = haversine_distance_meters(lat1, lon1, lat2, lon2)
    if dist_m is None:
        return 20  # Safe default buffer in urban Saigon
    dist_km = dist_m / 1000.0
    # Average speed ~18 km/h in urban Saigon + 10 min parking/walking buffer
    est_mins = int((dist_km / 18.0) * 60) + 10
    return max(15, min(45, est_mins))


class TimingProfile:
    """Safe, lightweight timing profiler for AI_service request lifecycle.

    Captures millisecond breakdown across:
    - TOPSIS candidate selection & filtering
    - Prompt assembly & context formatting
    - OpenRouter LLM API network round-trip
    - JSON extraction & response validation
    - Response formatting & serialization

    Security & Privacy:
    - Zero PII, zero review text, zero authorization headers, zero API keys logged.
    - Minimal CPU overhead (< 0.1ms).
    """

    def __init__(self, operation: str):
        self.operation = operation
        self.t_start = time.perf_counter()
        self.t_topsis: float = 0.0
        self.t_prompt: float = 0.0
        self.t_llm: float = 0.0
        self.t_val: float = 0.0
        self.t_resp: float = 0.0

    def mark_topsis(self):
        self.t_topsis = time.perf_counter()

    def mark_prompt(self):
        self.t_prompt = time.perf_counter()

    def mark_llm(self):
        self.t_llm = time.perf_counter()

    def mark_validation(self):
        self.t_val = time.perf_counter()

    def finish(
        self,
        llm_success: bool,
        fallback_reason: Optional[str],
        candidate_count: int
    ) -> Dict[str, Any]:
        self.t_resp = time.perf_counter()
        t_top = self.t_topsis or self.t_start
        t_prm = self.t_prompt or t_top
        t_l = self.t_llm or t_prm
        t_v = self.t_val or t_l

        topsis_ms = max(0.0, (t_top - self.t_start) * 1000)
        prompt_ms = max(0.0, (t_prm - t_top) * 1000)
        llm_ms = max(0.0, (t_l - t_prm) * 1000)
        val_ms = max(0.0, (t_v - t_l) * 1000)
        resp_ms = max(0.0, (self.t_resp - t_v) * 1000)
        total_ms = max(0.0, (self.t_resp - self.t_start) * 1000)

        profile = {
            "operation": self.operation,
            "total_ms": round(total_ms, 2),
            "topsis_ms": round(topsis_ms, 2),
            "prompt_ms": round(prompt_ms, 2),
            "llm_ms": round(llm_ms, 2),
            "validation_ms": round(val_ms, 2),
            "response_ms": round(resp_ms, 2),
            "llm_success": llm_success,
            "fallback": not llm_success,
            "fallback_reason": fallback_reason,
            "candidate_count": candidate_count,
        }
        logger.info(
            "%s timing: total=%.2fms (topsis=%.2fms, prompt=%.2fms, llm=%.2fms, val=%.2fms, resp=%.2fms) | llm_used=%s fallback=%s reason=%s candidates=%d",
            self.operation,
            profile["total_ms"],
            profile["topsis_ms"],
            profile["prompt_ms"],
            profile["llm_ms"],
            profile["validation_ms"],
            profile["response_ms"],
            profile["llm_success"],
            profile["fallback"],
            profile["fallback_reason"],
            profile["candidate_count"],
        )
        return profile


def _call_llm(client: Any, prompt: str, system_instruction: str, max_tokens: Optional[int] = None) -> LLMResult:
    """Helper invoking LLM client returning isolated LLMResult without shared mutable state."""
    if hasattr(client, "generate_result"):
        if max_tokens is not None:
            return client.generate_result(prompt=prompt, system_instruction=system_instruction, max_tokens=max_tokens)
        return client.generate_result(prompt=prompt, system_instruction=system_instruction)
    raw = client.generate_text(prompt=prompt, system_instruction=system_instruction)
    return LLMResult(text=raw, failure_reason=None if raw else "llm_unavailable")


def _invalid_output_reason(llm_res: LLMResult, label: str) -> str:
    """Classify an LLM answer that failed validation and log why (no prompt, no key, no headers).

    - JSON could not be extracted and finish_reason == "length": output was cut at max_tokens -> "llm_truncated".
    - JSON could not be extracted otherwise -> "llm_invalid_json".
    - JSON extracted but content invalid (unknown ids, missing fields) -> "llm_invalid_plan".
    """
    raw = llm_res.text or ""
    if extract_json_from_text(raw) is not None:
        return "llm_invalid_plan"
    reason = "llm_truncated" if llm_res.finish_reason == "length" else "llm_invalid_json"
    logger.warning(
        "%s: could not parse LLM JSON (reason=%s, finish_reason=%s, raw length=%d, tail=%r)",
        label, reason, llm_res.finish_reason, len(raw), raw[-200:],
    )
    return reason


class LoveSpotAiService:
    def __init__(
        self,
        retriever: Optional[VenueRetriever] = None,
        llm_client: Optional[OpenRouterClient] = None,
        gemini_client: Optional[Any] = None  # Deprecated backward compatibility
    ):
        self.retriever = retriever or VenueRetriever()
        self.llm_client = llm_client or gemini_client or OpenRouterClient()
        # Backward compatibility alias for tests or external callers
        self.gemini_client = self.llm_client
        self._last_timing: Optional[Dict[str, Any]] = None

    def _resolve_target_location(
        self,
        district_input: Optional[str],
        lat_input: Optional[float],
        lon_input: Optional[float],
        area_input: Optional[object] = None
    ) -> Tuple[str, float, float]:
        """Determine target district and coordinates from request parameters."""
        if district_input:
            norm_dist = normalize_district_name(district_input)
            c_lat, c_lon = DISTRICT_CENTROIDS.get(norm_dist, (10.7769, 106.7009))
            return norm_dist, c_lat, c_lon

        if lat_input is not None and lon_input is not None:
            # Find nearest district by centroid distance
            nearest_dist = "Quận 1"
            min_dist = float("inf")
            for dist, (c_lat, c_lon) in DISTRICT_CENTROIDS.items():
                d = haversine_km(lat_input, lon_input, c_lat, c_lon)
                if d < min_dist:
                    min_dist = d
                    nearest_dist = dist
            return nearest_dist, lat_input, lon_input

        if area_input and hasattr(area_input, "minLat"):
            mid_lat = (area_input.minLat + area_input.maxLat) / 2.0
            mid_lng = (area_input.minLng + area_input.maxLng) / 2.0
            return self._resolve_target_location(None, mid_lat, mid_lng)

        # Default fallback
        return "Quận 1", 10.7769, 106.7009

    def _enrich_backend_candidates(
        self,
        raw_candidates: List[Dict[str, Any]],
        target_district: str
    ) -> pd.DataFrame:
        """Convert Backend candidate objects (from PostgreSQL places) into DataFrame enriched with ABSA and ratings."""
        master_df = self.retriever.df_venues
        venue_by_uuid: Dict[str, dict] = {}
        venue_by_id: Dict[str, dict] = {}

        if master_df is not None and not master_df.empty:
            for _, r in master_df.iterrows():
                vid = str(r["venue_id"]).strip()
                v_uuid = str(r.get("uuid", "")).strip()
                v_dict = r.to_dict()
                venue_by_id[vid] = v_dict
                if v_uuid:
                    venue_by_uuid[v_uuid] = v_dict

        records = []
        for c in raw_candidates:
            c_id = str(c.get("id") or c.get("Id") or c.get("place_id") or c.get("PlaceId") or uuid.uuid4())
            name = str(c.get("name") or c.get("Name") or "Địa điểm")
            cat = str(c.get("category") or c.get("Category") or "restaurant")
            p_min = c.get("price_min") if "price_min" in c else c.get("PriceMin")
            p_max = c.get("price_max") if "price_max" in c else c.get("PriceMax")
            lat = c.get("lat") if "lat" in c else (c.get("Lat") if "Lat" in c else c.get("latitude"))
            lng = c.get("lng") if "lng" in c else (c.get("Lng") if "Lng" in c else c.get("longitude"))
            tags = c.get("tags") or c.get("Tags") or []

            # Try match against master data by UUID or external_id
            matched = venue_by_uuid.get(c_id) or venue_by_id.get(c_id)
            if matched:
                r_bayes = matched.get("rating_bayes", 0.66)
                r_raw = matched.get("raw_rating")
                c_score = matched.get("couple_score", 0.50)
                f_score = matched.get("food_score", 0.50)
                romantic = matched.get("romantic_pct", 0.50)
                view = matched.get("view_pct", 0.50)
                quiet = matched.get("quiet_pct", 0.50)
                privacy = matched.get("privacy_pct", 0.50)
                rev_count = matched.get("review_count", 0)
                conf = matched.get("data_confidence", 0.50)
                dist = matched.get("district", target_district)
                origin = matched.get("source_origin", "backend_db")
                has_hours = matched.get("has_opening_hours", False)
            else:
                r_bayes = 0.66
                r_raw = None
                c_score = 0.50
                f_score = 0.50
                romantic = 0.50
                view = 0.50
                quiet = 0.50
                privacy = 0.50
                rev_count = 0
                conf = 0.50
                dist = target_district
                origin = "backend_db"
                has_hours = False

            records.append({
                "venue_id": c_id,  # Use Backend candidate ID so output matches
                "candidate_id": c_id,
                "uuid": c_id,
                "name": name,
                "category": cat,
                "district": dist,
                "latitude": float(lat) if lat is not None and pd.notna(lat) else None,
                "longitude": float(lng) if lng is not None and pd.notna(lng) else None,
                "price_min": int(p_min) if p_min is not None and pd.notna(p_min) else None,
                "price_max": int(p_max) if p_max is not None and pd.notna(p_max) else None,
                "rating_bayes": float(r_bayes) if pd.notna(r_bayes) else 0.66,
                "rating_raw": float(r_raw) if r_raw is not None and pd.notna(r_raw) else None,
                "couple_score": float(c_score) if pd.notna(c_score) else 0.50,
                "food_score": float(f_score) if pd.notna(f_score) else 0.50,
                "romantic_pct": float(romantic) if pd.notna(romantic) else 0.50,
                "view_pct": float(view) if pd.notna(view) else 0.50,
                "quiet_pct": float(quiet) if pd.notna(quiet) else 0.50,
                "privacy_pct": float(privacy) if pd.notna(privacy) else 0.50,
                "review_count": int(rev_count) if pd.notna(rev_count) else 0,
                "data_confidence": float(conf) if pd.notna(conf) else 0.50,
                "source_origin": origin,
                "has_opening_hours": has_hours,
                "is_operating": True,
                "tags": "|".join(tags) if isinstance(tags, list) else str(tags),
                "is_neighbor_district": False
            })

        return pd.DataFrame(records)

    def suggest_places(self, request: PlaceSuggestionRequest) -> PlaceSuggestionsResponse:
        """Main endpoint for LoveSpot venue suggestions."""
        req_id = str(uuid.uuid4())
        limit = request.limit or DEFAULT_TOP_K

        # Resolve budget per person
        budget_person = request.budget_max
        if not budget_person and request.couple_budget:
            budget_person = request.couple_budget // 2

        # Step 1: Resolve target district & coordinates
        target_dist, target_lat, target_lon = self._resolve_target_location(
            request.district,
            request.latitude,
            request.longitude,
            request.area
        )

        # Resolve combined interests (Frontend 'interests' + Backend 'user_interests' + 'partner_interests')
        all_interests = []
        if request.interests:
            all_interests.extend(request.interests)
        if request.user_interests:
            all_interests.extend(request.user_interests)
        if request.partner_interests:
            all_interests.extend(request.partner_interests)
        combined_interests = list(dict.fromkeys(all_interests)) if all_interests else None

        # --- BACKEND CANDIDATES MODE ---
        if request.candidates and len(request.candidates) > 0:
            return self._suggest_places_from_candidates(
                request=request,
                req_id=req_id,
                limit=limit,
                budget_person=budget_person,
                target_dist=target_dist,
                target_lat=target_lat,
                target_lon=target_lon,
                combined_interests=combined_interests
            )

        # --- STANDALONE / MASTER DATA MODE ---
        profile = TimingProfile("place_suggestions")
        df_venues = self.retriever.df_venues
        if df_venues is None or df_venues.empty:
            return PlaceSuggestionsResponse(
                request_id=req_id,
                total_found=0,
                requested_district=target_dist,
                is_expanded_to_neighbors=False,
                places=[]
            )

        # Step 2: District Filtering (Strict 10 / 7 / 3 Priority Rule)
        filtered_df, is_expanded = filter_venues_by_district(
            df_venues=df_venues,
            primary_district=target_dist,
            target_count=limit,
            budget_max=budget_person
        )

        if filtered_df.empty:
            return PlaceSuggestionsResponse(
                request_id=req_id,
                total_found=0,
                requested_district=target_dist,
                is_expanded_to_neighbors=False,
                places=[]
            )

        # Step 3: TOPSIS Ranking (Fair Imputation & Vector Normalization)
        ranked_df = rank_venues_topsis(
            candidates_df=filtered_df,
            target_district=target_dist,
            target_lat=target_lat,
            target_lon=target_lon,
            budget_per_person=budget_person,
            user_note=request.note,
            user_interests=combined_interests
        )

        # Step 3.5: Physical Deduplication (remove duplicate OSM/Foody POIs)
        ranked_df = deduplicate_physical_venues(ranked_df)

        # If primary district had enough (>= limit), ensure only primary venues appear
        if not is_expanded:
            ranked_df = ranked_df[ranked_df["district"] == target_dist].reset_index(drop=True)

        candidate_pool = ranked_df.head(MAX_CANDIDATES_FOR_LLM).copy()
        profile.mark_topsis()
        valid_ids: Set[str] = set(candidate_pool["venue_id"].astype(str))
        candidate_lookup = {str(r["venue_id"]).strip(): r.to_dict() for _, r in candidate_pool.iterrows()}

        # Step 4: RAG Context Assembly
        candidate_dicts, formatted_context = build_candidate_context(
            candidates_df=candidate_pool,
            retriever=self.retriever,
            user_note=request.note,
            max_candidates=MAX_CANDIDATES_FOR_LLM
        )

        # Step 5: OpenRouter / NVIDIA Nemotron LLM Re-Ranking or TOPSIS Fallback
        selected_items: List[dict] = []
        llm_success = False
        fallback_reason: Optional[str] = None

        if self.llm_client and (self.llm_client.is_available() or self.llm_client.mock_mode):
            prompt = build_place_suggestion_prompt(
                formatted_context=formatted_context,
                user_note=request.note,
                user_interests=combined_interests,
                budget_per_person=budget_person,
                limit=limit
            )
            profile.mark_prompt()
            llm_res = _call_llm(self.llm_client, prompt, SYSTEM_SUGGESTION_PROMPT, max_tokens=OPENROUTER_SUGGESTION_MAX_TOKENS)
            profile.mark_llm()
            if llm_res.text:
                parsed_items, is_valid = parse_and_validate_suggestions(
                    raw_response=llm_res.text,
                    valid_candidate_ids=valid_ids,
                    target_count=limit,
                    candidate_lookup=candidate_lookup
                )
                if is_valid:
                    selected_items = parsed_items
                    llm_success = True
                    logger.info("Place suggestions successfully generated via LLM (%s)", self.llm_client.model_id)
                else:
                    fallback_reason = _invalid_output_reason(llm_res, "Place suggestions")
                    logger.warning("Place suggestions LLM validation failed. Fallback reason: %s", fallback_reason)
            else:
                fallback_reason = llm_res.failure_reason or "llm_unavailable"
                logger.warning("Place suggestions LLM call returned empty/None. Fallback reason: %s", fallback_reason)
        else:
            fallback_reason = "llm_unavailable"
            logger.info("OpenRouter not available or configured. Using TOPSIS fallback.")

        if not llm_success:
            # Deterministic fallback directly from TOPSIS rankings
            selected_items = generate_fallback_suggestion_reasons(
                ranked_candidates_df=candidate_pool,
                limit=limit
            )
        profile.mark_validation()

        # Step 6: Assemble Response Items with Metadata
        venue_lookup = {str(r["venue_id"]).strip(): r for _, r in candidate_pool.iterrows()}
        result_places: List[SuggestedPlaceItem] = []

        for item in selected_items:
            vid = item["place_id"]
            v_data = venue_lookup.get(vid)
            if v_data is None:
                continue

            p_min = int(v_data["price_min"]) if pd.notna(v_data.get("price_min")) else None
            p_max = int(v_data["price_max"]) if pd.notna(v_data.get("price_max")) else None

            # BR-PLC-19: External rating and review_count are strictly suppressed
            # Only genuine native LoveSpot user reviews may populate these fields
            src_origin = str(v_data.get("source_origin", "foody")).lower()
            is_lovespot_native = src_origin in ("lovespot", "lovespot_user")
            out_rating = float(v_data["rating"]) if is_lovespot_native and pd.notna(v_data.get("rating")) else None
            out_review_count = int(v_data["review_count"]) if is_lovespot_native and pd.notna(v_data.get("review_count")) else 0

            # BR-PLC-21: Enforce factual reasons without review-derived claims
            reason_str = item["reason"]
            v_name = str(v_data.get("name", ""))
            if not is_reason_compliant(reason_str, v_name):
                v_dict = v_data.to_dict() if hasattr(v_data, "to_dict") else dict(v_data)
                reason_str = build_factual_reason_for_venue(v_dict)

            v_uuid = str(v_data.get("uuid", "")).strip()
            result_places.append(
                SuggestedPlaceItem(
                    place_id=v_uuid,
                    venue_id=vid,
                    uuid=v_uuid,
                    name=str(v_data["name"]),
                    category=str(v_data.get("category", "restaurant")),
                    district=str(v_data.get("district", target_dist)),
                    address=str(v_data.get("address", "")) if pd.notna(v_data.get("address")) else None,
                    latitude=float(v_data["latitude"]) if pd.notna(v_data.get("latitude")) else None,
                    longitude=float(v_data["longitude"]) if pd.notna(v_data.get("longitude")) else None,
                    price_min=p_min,
                    price_max=p_max,
                    rating=out_rating,
                    review_count=out_review_count,
                    rank=int(item["rank"]),
                    reason=reason_str,
                    is_neighbor_district=bool(v_data.get("is_neighbor_district", False)),
                    source_origin=str(v_data.get("source_origin", "foody")),
                    is_price_available=bool(v_data.get("has_price", True)),
                    is_hours_verified=bool(v_data.get("has_opening_hours", False)),
                    data_confidence=float(v_data.get("data_confidence", 0.5))
                )
            )

        self._last_timing = profile.finish(llm_success, fallback_reason, len(candidate_pool))
        return PlaceSuggestionsResponse(
            request_id=req_id,
            total_found=len(result_places),
            requested_district=target_dist,
            is_expanded_to_neighbors=is_expanded,
            ai_provider=(self.llm_client.model_id if self.llm_client else "none") if llm_success else "topsis_fallback",
            places=result_places,
            fallback=not llm_success,
            fallback_reason=None if llm_success else fallback_reason
        )

    def _suggest_places_from_candidates(
        self,
        request: PlaceSuggestionRequest,
        req_id: str,
        limit: int,
        budget_person: Optional[int],
        target_dist: str,
        target_lat: float,
        target_lon: float,
        combined_interests: Optional[List[str]]
    ) -> PlaceSuggestionsResponse:
        """Handle suggestion request using explicit Backend candidate objects (C# Guid compatibility)."""
        profile = TimingProfile("candidate_place_suggestions")
        df_candidates = self._enrich_backend_candidates(request.candidates or [], target_dist)
        if df_candidates.empty:
            return PlaceSuggestionsResponse(
                request_id=req_id,
                total_found=0,
                requested_district=target_dist,
                is_expanded_to_neighbors=False,
                places=[],
                fallback=True,
                fallback_reason="llm_unavailable"
            )

        # Deduplicate candidates physically
        df_candidates = deduplicate_physical_venues(df_candidates)

        # TOPSIS ranking
        ranked_df = rank_venues_topsis(
            candidates_df=df_candidates,
            target_district=target_dist,
            target_lat=target_lat,
            target_lon=target_lon,
            budget_per_person=budget_person,
            user_note=request.note,
            user_interests=combined_interests
        )

        candidate_pool = ranked_df.head(MAX_CANDIDATES_FOR_LLM).copy()
        profile.mark_topsis()
        valid_ids: Set[str] = set(candidate_pool["venue_id"].astype(str))
        candidate_lookup = {str(r["venue_id"]).strip(): r.to_dict() for _, r in candidate_pool.iterrows()}

        candidate_dicts, formatted_context = build_candidate_context(
            candidates_df=candidate_pool,
            retriever=self.retriever,
            user_note=request.note,
            max_candidates=MAX_CANDIDATES_FOR_LLM
        )

        selected_items: List[dict] = []
        llm_success = False
        fallback_reason: Optional[str] = None

        if self.llm_client and (self.llm_client.is_available() or self.llm_client.mock_mode):
            prompt = build_place_suggestion_prompt(
                formatted_context=formatted_context,
                user_note=request.note,
                user_interests=combined_interests,
                budget_per_person=budget_person,
                limit=limit
            )
            profile.mark_prompt()
            llm_res = _call_llm(self.llm_client, prompt, SYSTEM_SUGGESTION_PROMPT, max_tokens=OPENROUTER_SUGGESTION_MAX_TOKENS)
            profile.mark_llm()
            if llm_res.text:
                parsed_items, is_valid = parse_and_validate_suggestions(
                    raw_response=llm_res.text,
                    valid_candidate_ids=valid_ids,
                    target_count=limit,
                    candidate_lookup=candidate_lookup
                )
                if is_valid:
                    selected_items = parsed_items
                    llm_success = True
                    logger.info("Candidate place suggestions generated via LLM (%s)", self.llm_client.model_id)
                else:
                    fallback_reason = _invalid_output_reason(llm_res, "Candidate place suggestions")
                    logger.warning("Candidate place suggestions LLM validation failed. Fallback reason: %s", fallback_reason)
            else:
                fallback_reason = llm_res.failure_reason or "llm_unavailable"
                logger.warning("Candidate place suggestions LLM call returned empty/None. Fallback reason: %s", fallback_reason)
        else:
            fallback_reason = "llm_unavailable"
            logger.info("OpenRouter not available. Using TOPSIS candidate fallback.")

        if not llm_success:
            selected_items = generate_fallback_suggestion_reasons(
                ranked_candidates_df=candidate_pool,
                limit=limit
            )
        profile.mark_validation()

        venue_lookup = {str(r["venue_id"]).strip(): r for _, r in candidate_pool.iterrows()}
        result_places: List[SuggestedPlaceItem] = []

        for item in selected_items:
            vid = item["place_id"]
            v_data = venue_lookup.get(vid)
            if v_data is None:
                continue

            # Return candidate_id as place_id for exact C# Guid matching
            c_guid = str(v_data.get("candidate_id", vid))
            p_min = int(v_data["price_min"]) if pd.notna(v_data.get("price_min")) else None
            p_max = int(v_data["price_max"]) if pd.notna(v_data.get("price_max")) else None

            # BR-PLC-19: External rating and review_count are strictly suppressed
            src_origin = str(v_data.get("source_origin", "backend_db")).lower()
            is_lovespot_native = src_origin in ("lovespot", "lovespot_user")
            out_rating = float(v_data["rating"]) if is_lovespot_native and pd.notna(v_data.get("rating")) else None
            out_review_count = int(v_data["review_count"]) if is_lovespot_native and pd.notna(v_data.get("review_count")) else 0

            # BR-PLC-21: Enforce factual reasons without review-derived claims
            reason_str = item["reason"]
            v_name = str(v_data.get("name", ""))
            if not is_reason_compliant(reason_str, v_name):
                v_dict = v_data.to_dict() if hasattr(v_data, "to_dict") else dict(v_data)
                reason_str = build_factual_reason_for_venue(v_dict)

            result_places.append(
                SuggestedPlaceItem(
                    place_id=c_guid,
                    venue_id=c_guid,
                    uuid=c_guid,
                    name=str(v_data["name"]),
                    category=str(v_data.get("category", "restaurant")),
                    district=str(v_data.get("district", target_dist)),
                    latitude=float(v_data["latitude"]) if pd.notna(v_data.get("latitude")) else None,
                    longitude=float(v_data["longitude"]) if pd.notna(v_data.get("longitude")) else None,
                    price_min=p_min,
                    price_max=p_max,
                    rating=out_rating,
                    review_count=out_review_count,
                    rank=int(item["rank"]),
                    reason=reason_str,
                    is_neighbor_district=False,
                    source_origin=str(v_data.get("source_origin", "backend_db")),
                    is_price_available=bool(p_min is not None),
                    is_hours_verified=bool(v_data.get("has_opening_hours", False)),
                    data_confidence=float(v_data.get("data_confidence", 0.5))
                )
            )

        self._last_timing = profile.finish(llm_success, fallback_reason, len(candidate_pool))
        return PlaceSuggestionsResponse(
            request_id=req_id,
            total_found=len(result_places),
            requested_district=target_dist,
            is_expanded_to_neighbors=False,
            ai_provider=(self.llm_client.model_id if self.llm_client else "none") if llm_success else "topsis_fallback",
            places=result_places,
            fallback=not llm_success,
            fallback_reason=None if llm_success else fallback_reason
        )

    def generate_plan(self, request: PlanGenerationRequest) -> PlanGenerationResponse:
        """Endpoint for Date Plan generation anchored at a chosen venue."""
        req_id = str(uuid.uuid4())
        stops_count = request.stops or 3
        plan_date = request.plan_date or "Hôm nay"
        start_time = request.start_time or "18:00"

        # Check if Backend provided explicit candidates
        if request.candidates and len(request.candidates) > 0:
            return self._generate_plan_from_candidates(
                request=request,
                req_id=req_id,
                stops_count=stops_count,
                plan_date=plan_date,
                start_time=start_time
            )

        # 1. Resolve anchor venue (strictly requiring GPS)
        profile = TimingProfile("date_plan")
        df_venues = self.retriever.df_venues
        gps_venues = (
            df_venues[df_venues["latitude"].notna() & df_venues["longitude"].notna()].copy()
            if df_venues is not None and not df_venues.empty
            else pd.DataFrame()
        )

        anchor_dict = None
        if request.anchor_venue_id:
            anchor_dict = self.retriever.get_venue_by_id(request.anchor_venue_id)

        if anchor_dict is None or pd.isna(anchor_dict.get("latitude")) or pd.isna(anchor_dict.get("longitude")):
            # Pick top GPS-verified venue in district as default anchor
            target_dist, _, _ = self._resolve_target_location(request.district, None, None, request.area)
            d_venues = gps_venues[gps_venues["district"] == target_dist] if not gps_venues.empty else pd.DataFrame()
            if not d_venues.empty:
                anchor_dict = d_venues.iloc[0].to_dict()
            else:
                anchor_dict = gps_venues.iloc[0].to_dict() if not gps_venues.empty else {}

        anchor_id = str(anchor_dict.get("venue_id", ""))
        anchor_dist = str(anchor_dict.get("district", "Quận 1"))
        anchor_lat = float(anchor_dict.get("latitude", 10.7769)) if pd.notna(anchor_dict.get("latitude")) else 10.7769
        anchor_lon = float(anchor_dict.get("longitude", 106.7009)) if pd.notna(anchor_dict.get("longitude")) else 106.7009

        # 2. Find satellite candidates (only GPS-verified venues)
        exclude_set = set(request.exclude_ids or [])
        exclude_set.add(anchor_id)

        filtered_satellites, _ = filter_venues_by_district(
            df_venues=gps_venues,
            primary_district=anchor_dist,
            target_count=15,
            budget_max=request.budget_max
        )
        filtered_satellites = filtered_satellites[~filtered_satellites["venue_id"].isin(exclude_set)].copy()

        # Rank satellites
        ranked_satellites = rank_venues_topsis(
            candidates_df=filtered_satellites,
            target_district=anchor_dist,
            target_lat=anchor_lat,
            target_lon=anchor_lon,
            budget_per_person=request.budget_max,
            user_note=request.note,
            user_interests=request.interests
        )

        # Deduplicate satellites physically
        ranked_satellites = deduplicate_physical_venues(ranked_satellites)
        valid_satellite_ids: Set[str] = set(ranked_satellites["venue_id"].astype(str))
        profile.mark_topsis()

        # 3. Context & LLM or Fallback
        sat_pool = ranked_satellites.head(10)
        sat_lookup = {str(r["venue_id"]).strip(): r.to_dict() for _, r in sat_pool.iterrows()}
        sat_lookup[anchor_id] = anchor_dict

        candidate_dicts, formatted_context = build_candidate_context(
            candidates_df=sat_pool,
            retriever=self.retriever,
            user_note=request.note,
            max_candidates=10
        )

        plan_result = None
        llm_success = False
        fallback_reason: Optional[str] = None

        if self.llm_client and (self.llm_client.is_available() or self.llm_client.mock_mode):
            prompt = build_plan_generation_prompt(
                anchor_venue=anchor_dict,
                satellite_context=formatted_context,
                start_time=start_time,
                stops=stops_count,
                user_note=request.note,
                user_interests=request.interests
            )
            profile.mark_prompt()
            llm_res = _call_llm(self.llm_client, prompt, SYSTEM_PLAN_PROMPT, max_tokens=OPENROUTER_ITINERARY_MAX_TOKENS)
            profile.mark_llm()
            if llm_res.text:
                parsed_plan, is_valid = parse_and_validate_plan(
                    raw_response=llm_res.text,
                    anchor_id=anchor_id,
                    valid_satellite_ids=valid_satellite_ids,
                    stops_count=stops_count,
                    candidate_lookup=sat_lookup
                )
                if is_valid:
                    plan_result = parsed_plan
                    llm_success = True
                    logger.info("Date plan successfully generated via LLM (%s)", self.llm_client.model_id)
                else:
                    fallback_reason = _invalid_output_reason(llm_res, "Date plan")
                    logger.warning("Date plan LLM validation failed. Fallback reason: %s", fallback_reason)
            else:
                fallback_reason = llm_res.failure_reason or "llm_unavailable"
                logger.warning("Date plan LLM call returned empty/None. Fallback reason: %s", fallback_reason)
        else:
            fallback_reason = "llm_unavailable"
            logger.info("OpenRouter not available. Using TOPSIS fallback plan.")

        if not plan_result:
            plan_result = generate_fallback_plan(
                anchor_venue=anchor_dict,
                satellite_candidates_df=ranked_satellites,
                start_time=start_time,
                stops=stops_count
            )
        profile.mark_validation()

        # 4. Map stops to PlanStopItem with chronological continuity and transit buffers
        stop_items: List[PlanStopItem] = []
        raw_stops = plan_result["stops"]

        # Default stop durations in minutes (Stop 1: dinner 90m, Stop 2: cafe/drinks 75m, Stop 3: dessert/walk 60m)
        durations = [90, 75, 60]

        current_time = start_time
        for idx, s in enumerate(raw_stops):
            pid = s["place_id"]
            v_info = self.retriever.get_venue_by_id(pid) or {}
            s_uuid = str(v_info.get("uuid", pid))
            s_vid = str(v_info.get("venue_id", pid))

            p_min = int(v_info["price_min"]) if pd.notna(v_info.get("price_min")) else None
            p_max = int(v_info["price_max"]) if pd.notna(v_info.get("price_max")) else None
            lat = float(v_info["latitude"]) if pd.notna(v_info.get("latitude")) else None
            lon = float(v_info["longitude"]) if pd.notna(v_info.get("longitude")) else None

            duration = durations[min(idx, len(durations) - 1)]
            s_start = current_time
            s_end = add_minutes_to_time(s_start, duration)

            v_name = str(v_info.get("name", "Điểm hẹn")).strip()
            v_cat = str(v_info.get("category", "ẩm thực")).strip()
            v_dist = str(v_info.get("district", anchor_dist)).strip()
            reason_str = s["reason"]
            if not is_reason_compliant(reason_str, v_name):
                if idx == 0:
                    reason_str = f"Khởi đầu lịch trình tại {v_name} ({v_cat}) tại {v_dist}."
                else:
                    reason_str = f"Chặng tiếp nối tại {v_name} ({v_cat}) tại {v_dist} theo lịch trình di chuyển thuận tiện."

            stop_items.append(
                PlanStopItem(
                    stop_order=idx + 1,
                    place_id=s_uuid,
                    venue_id=s_vid,
                    uuid=s_uuid,
                    name=str(v_info.get("name", "Điểm hẹn")),
                    district=str(v_info.get("district", anchor_dist)),
                    category=str(v_info.get("category", "restaurant")),
                    scheduled_start_time=s_start,
                    scheduled_end_time=s_end,
                    reason=reason_str,
                    is_fixed=(idx == 0),
                    latitude=lat,
                    longitude=lon,
                    price_min=p_min,
                    price_max=p_max,
                    is_travel_time_estimated=True,
                    is_hours_verified=bool(v_info.get("has_opening_hours", False))
                )
            )

            # Advance time for next stop by adding transit buffer
            if idx < len(raw_stops) - 1:
                next_pid = raw_stops[idx + 1]["place_id"]
                next_info = self.retriever.get_venue_by_id(next_pid) or {}
                n_lat = float(next_info["latitude"]) if pd.notna(next_info.get("latitude")) else None
                n_lon = float(next_info["longitude"]) if pd.notna(next_info.get("longitude")) else None

                transit_mins = calculate_saigon_transit_buffer(lat, lon, n_lat, n_lon)
                stop_items[-1].transit_minutes_to_next = transit_mins
                current_time = add_minutes_to_time(s_end, transit_mins)

        self._last_timing = profile.finish(llm_success, fallback_reason, len(valid_satellite_ids) + 1)
        return PlanGenerationResponse(
            request_id=req_id,
            title=plan_result.get("title", "Lịch Trình Hẹn Hò"),
            plan_date=plan_date,
            total_stops=len(stop_items),
            stops=stop_items,
            fallback=not llm_success,
            fallback_reason=None if llm_success else fallback_reason
        )

    def _generate_plan_from_candidates(
        self,
        request: PlanGenerationRequest,
        req_id: str,
        stops_count: int,
        plan_date: str,
        start_time: str
    ) -> PlanGenerationResponse:
        """Handle itinerary generation using Backend candidate places (matching C# Guid)."""
        target_dist, _, _ = self._resolve_target_location(request.district, None, None, request.area)
        profile = TimingProfile("candidate_date_plan")
        df_candidates = self._enrich_backend_candidates(request.candidates or [], target_dist)

        # Require GPS for candidate stops
        df_candidates = df_candidates[df_candidates["latitude"].notna() & df_candidates["longitude"].notna()].copy()
        if df_candidates.empty:
            return PlanGenerationResponse(
                request_id=req_id,
                title="Lịch Trình Hẹn Hò",
                plan_date=plan_date,
                total_stops=0,
                stops=[],
                fallback=True,
                fallback_reason="llm_unavailable"
            )

        df_candidates = deduplicate_physical_venues(df_candidates)
        candidate_lookup = {str(r["candidate_id"]).strip(): r for _, r in df_candidates.iterrows()}

        # Pick anchor from candidates
        anchor_row = None
        if request.anchor_venue_id:
            m = df_candidates[df_candidates["candidate_id"] == str(request.anchor_venue_id)]
            if not m.empty:
                anchor_row = m.iloc[0].to_dict()

        if anchor_row is None:
            anchor_row = df_candidates.iloc[0].to_dict()

        anchor_id = str(anchor_row["candidate_id"])
        anchor_lat = float(anchor_row.get("latitude", 10.7769))
        anchor_lon = float(anchor_row.get("longitude", 106.7009))

        # Rank satellites
        satellites = df_candidates[df_candidates["candidate_id"] != anchor_id].copy()
        ranked_satellites = rank_venues_topsis(
            candidates_df=satellites,
            target_district=target_dist,
            target_lat=anchor_lat,
            target_lon=anchor_lon,
            budget_per_person=request.budget_max,
            user_note=request.note,
            user_interests=request.interests
        )

        valid_satellite_ids: Set[str] = set(ranked_satellites["candidate_id"].astype(str))
        profile.mark_topsis()
        plan_result = None
        llm_success = False
        fallback_reason: Optional[str] = None

        if self.llm_client and (self.llm_client.is_available() or self.llm_client.mock_mode):
            _, formatted_context = build_candidate_context(
                candidates_df=ranked_satellites.head(10),
                retriever=self.retriever,
                user_note=request.note,
                max_candidates=10
            )
            prompt = build_plan_generation_prompt(
                anchor_venue=anchor_row,
                satellite_context=formatted_context,
                start_time=start_time,
                stops=stops_count,
                user_note=request.note,
                user_interests=request.interests
            )
            profile.mark_prompt()
            llm_res = _call_llm(self.llm_client, prompt, SYSTEM_PLAN_PROMPT, max_tokens=OPENROUTER_ITINERARY_MAX_TOKENS)
            profile.mark_llm()
            if llm_res.text:
                parsed_plan, is_valid = parse_and_validate_plan(
                    raw_response=llm_res.text,
                    anchor_id=anchor_id,
                    valid_satellite_ids=valid_satellite_ids,
                    stops_count=stops_count,
                    candidate_lookup=candidate_lookup
                )
                if is_valid:
                    plan_result = parsed_plan
                    llm_success = True
                    logger.info("Candidate date plan generated via LLM (%s)", self.llm_client.model_id)
                else:
                    fallback_reason = _invalid_output_reason(llm_res, "Candidate date plan")
                    logger.warning("Candidate date plan LLM validation failed. Fallback reason: %s", fallback_reason)
            else:
                fallback_reason = llm_res.failure_reason or "llm_unavailable"
                logger.warning("Candidate date plan LLM call returned empty/None. Fallback reason: %s", fallback_reason)
        else:
            fallback_reason = "llm_unavailable"
            logger.info("OpenRouter not available. Using TOPSIS candidate fallback plan.")

        if not plan_result:
            plan_result = generate_fallback_plan(
                anchor_venue=anchor_row,
                satellite_candidates_df=ranked_satellites,
                start_time=start_time,
                stops=stops_count
            )
        profile.mark_validation()

        stop_items: List[PlanStopItem] = []
        durations = [90, 75, 60]
        current_time = start_time
        raw_stops = plan_result["stops"]

        candidate_lookup = {str(r["candidate_id"]).strip(): r for _, r in df_candidates.iterrows()}

        for idx, s in enumerate(raw_stops):
            pid = str(s["place_id"])
            c_info = candidate_lookup.get(pid, {})
            duration = durations[min(idx, len(durations) - 1)]
            s_start = current_time
            s_end = add_minutes_to_time(s_start, duration)

            lat = float(c_info["latitude"]) if pd.notna(c_info.get("latitude")) else None
            lon = float(c_info["longitude"]) if pd.notna(c_info.get("longitude")) else None

            c_name = str(c_info.get("name", "Điểm hẹn")).strip()
            c_cat = str(c_info.get("category", "ẩm thực")).strip()
            c_dist = str(c_info.get("district", target_dist)).strip()
            reason_str = s["reason"]
            if not is_reason_compliant(reason_str, c_name):
                if idx == 0:
                    reason_str = f"Khởi đầu lịch trình tại {c_name} ({c_cat}) tại {c_dist}."
                else:
                    reason_str = f"Chặng tiếp nối tại {c_name} ({c_cat}) tại {c_dist} theo lịch trình di chuyển thuận tiện."

            stop_items.append(
                PlanStopItem(
                    stop_order=idx + 1,
                    place_id=pid,
                    venue_id=pid,
                    uuid=pid,
                    name=str(c_info.get("name", "Điểm hẹn")),
                    district=str(c_info.get("district", target_dist)),
                    category=str(c_info.get("category", "restaurant")),
                    scheduled_start_time=s_start,
                    scheduled_end_time=s_end,
                    reason=reason_str,
                    is_fixed=(idx == 0),
                    latitude=lat,
                    longitude=lon,
                    price_min=int(c_info["price_min"]) if pd.notna(c_info.get("price_min")) else None,
                    price_max=int(c_info["price_max"]) if pd.notna(c_info.get("price_max")) else None,
                    is_travel_time_estimated=True,
                    is_hours_verified=bool(c_info.get("has_opening_hours", False))
                )
            )

            if idx < len(raw_stops) - 1:
                next_pid = str(raw_stops[idx + 1]["place_id"])
                next_info = candidate_lookup.get(next_pid, {})
                n_lat = float(next_info["latitude"]) if pd.notna(next_info.get("latitude")) else None
                n_lon = float(next_info["longitude"]) if pd.notna(next_info.get("longitude")) else None

                transit_mins = calculate_saigon_transit_buffer(lat, lon, n_lat, n_lon)
                stop_items[-1].transit_minutes_to_next = transit_mins
                current_time = add_minutes_to_time(s_end, transit_mins)

        self._last_timing = profile.finish(llm_success, fallback_reason, len(df_candidates))
        return PlanGenerationResponse(
            request_id=req_id,
            title=plan_result.get("title", "Lịch Trình Hẹn Hò"),
            plan_date=plan_date,
            total_stops=len(stop_items),
            stops=stop_items,
            fallback=not llm_success,
            fallback_reason=None if llm_success else fallback_reason
        )
