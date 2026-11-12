/**
 * Địa điểm (UC-PLC-01): quán nổi bật (BR-PLC-20), danh sách, chi tiết kèm review của người dùng LoveSpot (BR-PLC-19).
 * Guest xem được, không cần đăng nhập.
 */
import { fetchWithAuth } from './apiClient';
import { detailToRestaurant, summaryToRestaurant } from './mappers';
import type { components } from '../api/schema';
import type { Restaurant, ReviewItem } from '../types';

type PlaceSummary = components['schemas']['PlaceSummaryDto'];
type PlaceDetail = components['schemas']['PlaceDetailDto'];
type PageOfPlaces = components['schemas']['PageResultOfPlaceSummaryDto'];
type PostPage = components['schemas']['CursorPageOfPostDto'];

/** Quán nổi bật ở trang chủ (BR-PLC-20). */
export async function getFeaturedPlaces(limit = 8): Promise<Restaurant[]> {
  const rows = await fetchWithAuth<PlaceSummary[]>(`/api/places/featured?limit=${limit}`);
  return rows.map(summaryToRestaurant);
}

export interface PlaceQuery {
  q?: string;
  categoryId?: number;
  page?: number;
  pageSize?: number;
}

/** Danh sách địa điểm đang hoạt động (lưới quán). */
export async function listPlaces(query: PlaceQuery = {}): Promise<{ items: Restaurant[]; hasMore: boolean }> {
  const params = new URLSearchParams();
  if (query.q) params.set('q', query.q);
  if (query.categoryId) params.set('categoryId', String(query.categoryId));
  params.set('page', String(query.page ?? 1));
  params.set('pageSize', String(query.pageSize ?? 12));
  const page = await fetchWithAuth<PageOfPlaces>(`/api/places?${params}`);
  return { items: page.items.map(summaryToRestaurant), hasMore: page.hasMore };
}

/** Review đang hiển thị của người dùng LoveSpot cho địa điểm (bài loại review). */
export async function getPlaceReviews(placeId: string, limit = 10): Promise<ReviewItem[]> {
  const page = await fetchWithAuth<PostPage>(`/api/places/${placeId}/posts?limit=${limit}`);
  return page.items
    .filter((p) => p.postType === 'review' && p.rating !== null)
    .map((p) => ({
      id: p.id,
      author: p.author.name,
      rating: Number(p.rating),
      date: new Date(p.createdAt).toLocaleDateString('vi-VN'),
      comment: p.content ?? '',
      sentimentAspects: []
    }));
}

/** Chi tiết địa điểm kèm review; dùng khi mở thẻ quán. */
export async function getPlaceDetail(placeId: string): Promise<Restaurant> {
  const [detail, reviews] = await Promise.all([
    fetchWithAuth<PlaceDetail>(`/api/places/${placeId}`),
    getPlaceReviews(placeId).catch(() => [] as ReviewItem[])
  ]);
  return detailToRestaurant(detail, reviews);
}
