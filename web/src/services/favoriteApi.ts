/**
 * Quán yêu thích = địa điểm đã lưu (UC-PLC-03, chỉ Member): /api/me/saved-places. Mã quán là UUID của địa điểm.
 */
import { api } from './apiClient';
import { districtOf } from './mappers';
import type { components } from '../api/schema';

type PageOfPlaces = components['schemas']['PageResultOfPlaceSummaryDto'];

export interface FavoriteRestaurantItem {
  /** UUID của địa điểm (dùng để bỏ lưu). */
  id: string;
  restaurant_id: string;
  restaurant_name: string;
  district?: string;
  address?: string;
  category?: string;
  image_url?: string;
  price_min?: number;
  price_max?: number;
  community_stars?: number;
  created_at?: string;
}

export interface AddFavoritePayload {
  restaurant_id: string;
  restaurant_name: string;
  district?: string;
  address?: string;
  category?: string;
  image_url?: string;
  price_min?: number;
  price_max?: number;
  community_stars?: number;
}

export async function getFavorites(page = 1, size = 50): Promise<FavoriteRestaurantItem[]> {
  const res = await api<PageOfPlaces>('GET', `/api/me/saved-places?page=${page}&pageSize=${Math.min(size, 50)}`);
  return res.items.map((p) => ({
    id: p.id,
    restaurant_id: p.id,
    restaurant_name: p.name,
    district: districtOf(p.address),
    address: p.address,
    category: p.categoryName ?? undefined,
    image_url: p.imageUrl ?? undefined,
    price_min: p.priceMin == null ? undefined : Number(p.priceMin),
    price_max: p.priceMax == null ? undefined : Number(p.priceMax),
    community_stars: p.averageRating == null ? undefined : Number(p.averageRating)
  }));
}

/** Quán đã nằm trong danh sách đã lưu chưa (đọc lần lượt các trang, tối đa 20 trang × 50). */
export async function isPlaceSaved(placeId: string): Promise<boolean> {
  for (let page = 1; page <= 20; page++) {
    const res = await api<PageOfPlaces>('GET', `/api/me/saved-places?page=${page}&pageSize=50`);
    if (res.items.some((p) => p.id === placeId)) return true;
    if (!res.hasMore) return false;
  }
  return false;
}

/** Gọi lại khi đã lưu thì không lỗi. */
export async function addFavorite(payload: AddFavoritePayload): Promise<FavoriteRestaurantItem> {
  await api('PUT', `/api/me/saved-places/${payload.restaurant_id}`);
  return { id: payload.restaurant_id, ...payload };
}

export async function removeFavorite(id: string): Promise<void> {
  await api('DELETE', `/api/me/saved-places/${id}`);
}
