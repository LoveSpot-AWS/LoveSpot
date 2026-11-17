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

export interface MapBounds {
  minLat: number;
  maxLat: number;
  minLng: number;
  maxLng: number;
}

export interface PlaceQuery {
  q?: string;
  categoryId?: number;
  /** Quán phải có tất cả các tag (BR-PLC-13). */
  tagIds?: number[];
  /** Quán có giá cao nhất từ mức này trở lên. */
  minPrice?: number;
  /** Quán có giá thấp nhất không quá mức này. */
  maxPrice?: number;
  /** Chỉ lấy quán trong khung bản đồ. */
  bounds?: MapBounds;
  page?: number;
  pageSize?: number;
}

/** Danh sách địa điểm đang hoạt động (API chỉ trả địa điểm active, BR-PLC-02). Guest xem được. */
export async function listPlaces(query: PlaceQuery = {}): Promise<{ items: Restaurant[]; hasMore: boolean }> {
  const params = new URLSearchParams();
  if (query.q) params.set('q', query.q);
  if (query.categoryId) params.set('categoryId', String(query.categoryId));
  for (const id of query.tagIds ?? []) params.append('tagIds', String(id));
  if (query.minPrice !== undefined) params.set('minPrice', String(query.minPrice));
  if (query.maxPrice !== undefined) params.set('maxPrice', String(query.maxPrice));
  if (query.bounds) {
    const b = query.bounds;
    params.set('minLat', b.minLat.toFixed(6));
    params.set('maxLat', b.maxLat.toFixed(6));
    params.set('minLng', b.minLng.toFixed(6));
    params.set('maxLng', b.maxLng.toFixed(6));
  }
  params.set('page', String(query.page ?? 1));
  params.set('pageSize', String(query.pageSize ?? 12));
  const page = await fetchWithAuth<PageOfPlaces>(`/api/places?${params}`);
  return { items: page.items.map(summaryToRestaurant), hasMore: page.hasMore };
}

export interface NamedItem {
  id: number;
  name: string;
}

/** Danh mục địa điểm (bộ lọc). */
export const getCategories = () => fetchWithAuth<NamedItem[]>('/api/categories');

/** Tag địa điểm (bộ lọc theo nhiều tag, BR-PLC-13). */
export const getPlaceTags = () => fetchWithAuth<NamedItem[]>('/api/place-tags');

/** Chi tiết đầy đủ: thêm Shop, nhận đặt chỗ hay không, số điện thoại (trang chi tiết quán). */
export interface PlaceFull {
  restaurant: Restaurant;
  phone: string | null;
  shopName: string | null;
  bookable: boolean;
  /** Nhà cung cấp dữ liệu của quán nhập vào (osm, prod_r…); null với quán người dùng, Shop tạo (BR-PLC-22). */
  dataProvider: string | null;
}

export async function getPlaceFull(placeId: string): Promise<PlaceFull> {
  const [detail, reviews] = await Promise.all([
    fetchWithAuth<PlaceDetail>(`/api/places/${placeId}`),
    getPlaceReviews(placeId, 20).catch(() => [] as ReviewItem[])
  ]);
  return {
    restaurant: detailToRestaurant(detail, reviews),
    phone: detail.phone,
    shopName: detail.shop?.businessName ?? null,
    bookable: detail.bookable,
    dataProvider: detail.dataProvider ?? null
  };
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
