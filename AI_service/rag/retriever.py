"""Lightweight Inverted Index and Review Retriever for RAG.

Operates in-memory without neural embedding weights:
- Fast text index for reviews and venue metadata.
- Resilient loading supporting both v1 and v2 datasets (no author dependency).
- Explicit error logging for missing, corrupted, or empty files.
"""
import logging
import os
import re
from pathlib import Path
from typing import Dict, List, Optional
import pandas as pd

from config import VENUES_MASTER_PATH, REVIEWS_PATH

logger = logging.getLogger("lovespot.ai.retriever")


class VenueRetriever:
    """Retriever for venue metadata and authentic reviews."""

    def __init__(
        self,
        venues_path: Optional[Path] = None,
        reviews_path: Optional[Path] = None
    ):
        self.venues_path = Path(venues_path) if venues_path else VENUES_MASTER_PATH
        self.reviews_path = Path(reviews_path) if reviews_path else REVIEWS_PATH
        self.df_venues: Optional[pd.DataFrame] = None
        self.df_reviews: Optional[pd.DataFrame] = None
        self._reviews_by_venue: Dict[str, List[dict]] = {}
        self.load_errors: List[str] = []
        self._load_data()

    def _load_data(self) -> None:
        """Load venues and reviews with strict integrity checks and clear logging."""
        self._reviews_by_venue.clear()
        self.load_errors.clear()

        # 1. Load Venues Master
        if not self.venues_path.exists():
            msg = f"Mandatory venues file not found at: {self.venues_path}"
            logger.error(msg)
            self.load_errors.append(msg)
            self.df_venues = pd.DataFrame()
        else:
            try:
                df_v = pd.read_csv(self.venues_path, encoding="utf-8-sig")
                if df_v.empty:
                    msg = f"Venues master file is empty (0 rows): {self.venues_path}"
                    logger.error(msg)
                    self.load_errors.append(msg)
                    self.df_venues = pd.DataFrame()
                else:
                    # Validate minimum required columns
                    required_cols = {"venue_id", "name", "district"}
                    missing_cols = required_cols - set(df_v.columns)
                    if missing_cols:
                        msg = f"Venues master missing required columns {missing_cols}: {self.venues_path}"
                        logger.error(msg)
                        self.load_errors.append(msg)
                        self.df_venues = pd.DataFrame()
                    else:
                        self.df_venues = df_v
                        logger.info(f"Loaded {len(self.df_venues)} venues from {self.venues_path}")
            except Exception as e:
                msg = f"Unreadable venues file at {self.venues_path}: {type(e).__name__} - {str(e)}"
                logger.error(msg)
                self.load_errors.append(msg)
                self.df_venues = pd.DataFrame()

        # 2. Load Reviews (Cleaned v1 or v2 without author)
        if not self.reviews_path.exists():
            msg = f"Reviews file not found at: {self.reviews_path}"
            logger.warning(msg)
            self.load_errors.append(msg)
            self.df_reviews = pd.DataFrame()
        else:
            try:
                df_r = pd.read_csv(self.reviews_path, encoding="utf-8-sig")
                if df_r.empty:
                    logger.warning(f"Reviews file is empty: {self.reviews_path}")
                    self.df_reviews = pd.DataFrame()
                else:
                    self.df_reviews = df_r
                    # Index reviews by venue_id (v2 schema: author column omitted or masked)
                    for _, r in self.df_reviews.iterrows():
                        if pd.isna(r.get("venue_id")):
                            continue
                        vid = str(r["venue_id"]).strip()
                        if not vid:
                            continue
                        if vid not in self._reviews_by_venue:
                            self._reviews_by_venue[vid] = []

                        # Extract review attributes cleanly without author dependency
                        rating_val = r.get("rating")
                        if pd.isna(rating_val):
                            rating_val = None
                        else:
                            try:
                                rating_val = float(rating_val)
                            except (ValueError, TypeError):
                                rating_val = None

                        self._reviews_by_venue[vid].append({
                            "rating": rating_val,
                            "text": str(r.get("review_text", "")).strip() if pd.notna(r.get("review_text")) else "",
                            "date": str(r.get("review_date", "")).strip() if pd.notna(r.get("review_date")) else "",
                        })
                    logger.info(f"Loaded {len(self.df_reviews)} reviews across {len(self._reviews_by_venue)} venues from {self.reviews_path}")
            except Exception as e:
                msg = f"Unreadable reviews file at {self.reviews_path}: {type(e).__name__} - {str(e)}"
                logger.error(msg)
                self.load_errors.append(msg)
                self.df_reviews = pd.DataFrame()

    @property
    def total_venues(self) -> int:
        return len(self.df_venues) if self.df_venues is not None else 0

    @property
    def total_reviews(self) -> int:
        return len(self.df_reviews) if self.df_reviews is not None else 0

    def get_venue_by_id(self, venue_id: str) -> Optional[dict]:
        """Lookup venue dictionary by venue_id or uuid."""
        if self.df_venues is None or self.df_venues.empty:
            return None
        match = self.df_venues[(self.df_venues["venue_id"] == venue_id) | (self.df_venues["uuid"] == venue_id)]
        if not match.empty:
            return match.iloc[0].to_dict()
        return None

    def get_top_reviews_for_venue(self, venue_id: str, query: Optional[str] = None, max_reviews: int = 2) -> List[str]:
        """Retrieve top representative reviews for a venue matching query keywords."""
        reviews = self._reviews_by_venue.get(venue_id, [])
        if not reviews:
            return []

        if not query:
            # Sort by rating descending and return top
            sorted_revs = sorted(reviews, key=lambda x: x.get("rating") or 0.0, reverse=True)
            return [r["text"][:220] + ("..." if len(r["text"]) > 220 else "") for r in sorted_revs[:max_reviews] if r["text"]]

        # Score reviews by keyword match
        keywords = [k.lower() for k in re.split(r"[,\s]+", query) if len(k) > 2]
        scored = []
        for r in reviews:
            txt = r["text"].lower()
            if not txt:
                continue
            k_score = sum(1 for k in keywords if k in txt)
            r_val = r.get("rating") or 7.0
            scored.append((k_score * 2.0 + (r_val / 10.0), r["text"]))

        scored.sort(key=lambda x: x[0], reverse=True)
        return [t[:220] + ("..." if len(t) > 220 else "") for _, t in scored[:max_reviews]]
