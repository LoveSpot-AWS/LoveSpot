"""Lightweight Inverted Index and Review Retriever for RAG.

Operates in-memory without 2.27 GB neural embedding weights:
- Fast text index for reviews and venue metadata.
- Retrieves representative customer reviews for candidate venues.
"""
import re
from typing import Dict, List, Optional
import pandas as pd

from config import VENUES_MASTER_PATH, REVIEWS_PATH


class VenueRetriever:
    def __init__(self, venues_path=None, reviews_path=None):
        self.venues_path = venues_path or VENUES_MASTER_PATH
        self.reviews_path = reviews_path or REVIEWS_PATH
        self.df_venues: Optional[pd.DataFrame] = None
        self.df_reviews: Optional[pd.DataFrame] = None
        self._reviews_by_venue: Dict[str, List[dict]] = {}
        self._load_data()

    def _load_data(self):
        if self.venues_path.exists():
            self.df_venues = pd.read_csv(self.venues_path, encoding="utf-8-sig")
        else:
            self.df_venues = pd.DataFrame()

        if self.reviews_path.exists():
            self.df_reviews = pd.read_csv(self.reviews_path, encoding="utf-8-sig")
            # Index reviews by venue_id for O(1) lookup
            for _, r in self.df_reviews.iterrows():
                vid = str(r["venue_id"]).strip()
                if vid not in self._reviews_by_venue:
                    self._reviews_by_venue[vid] = []
                self._reviews_by_venue[vid].append({
                    "rating": r.get("rating"),
                    "text": str(r.get("review_text", "")).strip(),
                    "date": str(r.get("review_date", "")).strip(),
                })
        else:
            self.df_reviews = pd.DataFrame()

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
            sorted_revs = sorted(reviews, key=lambda x: x.get("rating") or 0, reverse=True)
            return [r["text"][:220] + ("..." if len(r["text"]) > 220 else "") for r in sorted_revs[:max_reviews]]

        # Score reviews by keyword match
        keywords = [k.lower() for k in re.split(r"[,\s]+", query) if len(k) > 2]
        scored = []
        for r in reviews:
            txt = r["text"].lower()
            k_score = sum(1 for k in keywords if k in txt)
            r_val = r.get("rating") or 7.0
            scored.append((k_score * 2.0 + (r_val / 10.0), r["text"]))

        scored.sort(key=lambda x: x[0], reverse=True)
        return [t[:220] + ("..." if len(t) > 220 else "") for _, t in scored[:max_reviews]]

