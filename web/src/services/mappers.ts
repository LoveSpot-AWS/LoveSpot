/**
 * Đổi dữ liệu của API LoveSpot sang kiểu Restaurant mà các component của giao diện đang dùng.
 * Sao và số review lấy từ review của người dùng LoveSpot (BR-PLC-19); không còn điểm hay phân tích cảm xúc từ nguồn ngoài.
 */
import type { components } from '../api/schema';
import type { Restaurant, ReviewItem } from '../types';
import { placeholderFor } from './placeholders';

type PlaceSummary = components['schemas']['PlaceSummaryDto'];
type PlaceDetail = components['schemas']['PlaceDetailDto'];
type AiPlace = components['schemas']['AiPlaceDto'];

const num = (v: number | string | null | undefined): number | null =>
  v === null || v === undefined || v === '' ? null : Number(v);

/** Lấy quận/huyện từ địa chỉ dạng "12 Lê Lợi, Quận 1, TP.HCM". */
export function districtOf(address: string): string {
  const parts = address.split(',').map((p) => p.trim()).filter(Boolean);
  const hit = parts.find((p) => /^(Quận|Huyện|TP\.? ?Thủ Đức|Thành phố Thủ Đức|Q\.?\s?\d)/i.test(p));
  if (hit) return hit;
  return parts.length >= 2 ? parts[parts.length - 2] : parts[0] ?? '';
}

export function priceText(min: number | null, max: number | null): string {
  if (!min && !max) return 'Chưa có thông tin giá';
  if (min && max && max > min) return `${min.toLocaleString('vi-VN')} đ - ${max.toLocaleString('vi-VN')} đ`;
  return `${(min || max)!.toLocaleString('vi-VN')} đ/người`;
}

function openHoursText(openHours: unknown): string {
  if (!openHours || typeof openHours !== 'object') return 'Chưa cập nhật giờ';
  const days: Record<string, string> = { daily: 'Hằng ngày', mon: 'T2', tue: 'T3', wed: 'T4', thu: 'T5', fri: 'T6', sat: 'T7', sun: 'CN' };
  return Object.entries(openHours as Record<string, unknown>)
    .map(([k, v]) => `${days[k] ?? k}: ${String(v)}`)
    .join(' · ');
}

interface PlaceLike {
  id: string;
  name: string;
  address: string;
  lat: number | string;
  lng: number | string;
  category?: string | null;
  priceMin: number | string | null;
  priceMax: number | string | null;
  averageRating?: number | string | null;
  reviewCount?: number | string;
  images?: string[];
  imageUrl?: string | null;
  tags?: string[];
  openHours?: unknown;
}

export function toRestaurant(p: PlaceLike, extra: Partial<Restaurant> = {}): Restaurant {
  const min = num(p.priceMin);
  const max = num(p.priceMax);
  const images = p.images && p.images.length > 0 ? p.images : p.imageUrl ? [p.imageUrl] : [];
  const district = districtOf(p.address);
  // Ảnh thật (place_images) luôn ưu tiên; chưa có thì ảnh minh họa theo danh mục, cố định theo id quán.
  const placeholder = images.length === 0 ? placeholderFor(p.id, p.category) : null;
  return {
    id: p.id,
    name: p.name,
    category: p.category || 'Địa điểm',
    district,
    address: p.address,
    price_min: min ?? 0,
    price_max: max ?? min ?? 0,
    price_text: priceText(min, max),
    opening_hours: openHoursText(p.openHours),
    latitude: Number(p.lat),
    longitude: Number(p.lng),
    image_url: placeholder ? placeholder.src : images[0],
    gallery: placeholder ? [placeholder.src] : images,
    image_is_placeholder: placeholder !== null,
    image_credit: placeholder?.credit,
    food_score: 0,
    date_score: 0,
    couple_score: 0,
    is_balanced: false,
    review_count: Number(p.reviewCount ?? 0),
    community_stars: num(p.averageRating),
    explanation: '',
    tags: p.tags && p.tags.length > 0 ? p.tags : [district, p.category || ''].filter(Boolean),
    highlight_reviews: [],
    ...extra
  };
}

export const summaryToRestaurant = (p: PlaceSummary) => toRestaurant({ ...p, category: p.categoryName });

export const detailToRestaurant = (p: PlaceDetail, reviews: ReviewItem[] = []) =>
  toRestaurant(
    { ...p, category: p.categoryName, tags: p.tags.map((t) => t.name), openHours: p.openHours },
    { highlight_reviews: reviews }
  );

export const aiPlaceToRestaurant = (p: AiPlace, extra: Partial<Restaurant> = {}) => toRestaurant(p, extra);
