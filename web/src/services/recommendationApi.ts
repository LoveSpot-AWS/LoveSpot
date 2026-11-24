/**
 * AI gợi ý địa điểm và tạo lịch trình (UC-AI-01, UC-AI-02), theo API LoveSpot:
 * - POST /api/ai/place-suggestions: một khu vực trên bản đồ, một ngân sách (mỗi người), danh mục/tag, forCouple, ghi chú.
 * - POST /api/ai/plans: lịch trình 2–5 chặng trong một khu vực; nháp, chưa lưu (lưu qua POST /api/plans).
 * Không còn vị trí, ngân sách hay trọng số riêng từng người (tài liệu kiến trúc, mục 7). Guest và Member dùng được; không giới hạn lượt, chỉ giới hạn tốc độ (BR-AI-02).
 */
import { api, ApiError } from './apiClient';
import { aiPlaceToRestaurant, districtOf } from './mappers';
import type { components } from '../api/schema';
import type { Restaurant } from '../types';

export { ApiError };

type Suggestions = components['schemas']['PlaceSuggestionsDto'];
type Draft = components['schemas']['PlanDraftDto'];
type AiPlace = components['schemas']['AiPlaceDto'];

/** Bảng tọa độ trung tâm các quận chính tại TP.HCM. */
export const DISTRICT_COORDINATES: Record<string, { lat: number; lng: number }> = {
  'Quận 1': { lat: 10.7769, lng: 106.7009 },
  'Quận 3': { lat: 10.7828, lng: 106.6874 },
  'Bình Thạnh': { lat: 10.803, lng: 106.7118 },
  'Thảo Điền': { lat: 10.8041, lng: 106.7345 },
  'TP. Thủ Đức': { lat: 10.8494, lng: 106.7537 },
  'Phú Nhuận': { lat: 10.7963, lng: 106.6874 },
  'Quận 10': { lat: 10.7716, lng: 106.6664 },
  'Quận 7': { lat: 10.7328, lng: 106.7183 },
  'Quận 2': { lat: 10.7872, lng: 106.7498 },
  'Gò Vấp': { lat: 10.8388, lng: 106.6658 },
  'Tân Bình': { lat: 10.8015, lng: 106.6557 },
  'Quận 5': { lat: 10.7554, lng: 106.6664 }
};

/** Khung bản đồ quanh một điểm, bán kính tính theo km (1° vĩ độ ≈ 111 km). */
export function areaAround(lat: number, lng: number, radiusKm: number) {
  const dLat = radiusKm / 111;
  const dLng = radiusKm / (111 * Math.cos((lat * Math.PI) / 180));
  const r = (v: number) => Math.round(v * 1e6) / 1e6;
  return { minLat: r(lat - dLat), maxLat: r(lat + dLat), minLng: r(lng - dLng), maxLng: r(lng + dLng) };
}

export interface RecommendationRequest {
  /** Tâm khu vực hẹn hò (chọn từ danh sách quận/địa danh TP.HCM). */
  latitude: number;
  longitude: number;
  radiusKm: number;
  /** Ngân sách cho cả hai; API nhận ngân sách mỗi người nên chia đôi. */
  coupleBudget: number;
  /** Gợi ý theo sở thích của cả hai người trong Couple (BR-AI-06). */
  forCouple: boolean;
  /** Mô tả mong muốn, gửi kèm cho AI. */
  note?: string;
  limit?: number;
  /** Sở thích Guest tự chọn (BR-AI-19); Member dùng sở thích trong hồ sơ nên không gửi. */
  interests?: string[];
}

/** BR-AI-02: không giới hạn lượt AI, chỉ giới hạn tốc độ; gọi quá nhanh thì backend trả 429 AI_RATE_LIMITED. */
export const AI_RATE_LIMIT_MESSAGE = 'Bạn thao tác quá nhanh, thử lại sau ít phút.';

export function aiErrorMessage(err: unknown, fallback: string): string {
  if (!(err instanceof ApiError || err instanceof Error)) return fallback;
  if (err instanceof ApiError && err.errorCode === 'AI_RATE_LIMITED') return AI_RATE_LIMIT_MESSAGE;
  return err.message;
}

/** BR-AI-15: AI trả gợi ý dự phòng (mô hình ngôn ngữ quá tải) thì vẫn có kết quả, kèm thông báo này. */
export const AI_FALLBACK_NOTICE = 'Gợi ý cơ bản do AI đang quá tải.';

/**
 * Chỉ báo "quá tải" khi lý do dự phòng là mô hình quá tải, quá giờ hoặc lỗi HTTP (quyết định 20/11/2026). Lý do khác, ví dụ
 * llm_unavailable (chưa cấu hình mô hình), llm_invalid_json, llm_invalid_plan, llm_truncated (đầu ra bị cắt ở max_tokens), thì vẫn
 * hiện kết quả xếp hạng nhưng không báo gì.
 */
const OVERLOAD_REASONS = new Set(['llm_rate_limited', 'llm_timeout', 'llm_http_error']);
export const showsFallbackNotice = (fallback: boolean | undefined, reason: string | null | undefined): boolean =>
  Boolean(fallback) && OVERLOAD_REASONS.has(reason ?? '');

export async function getRecommendations(
  request: RecommendationRequest
): Promise<{ restaurants: Restaurant[]; requestId: string; fallback: boolean }> {
  const res = await api<Suggestions>('POST', '/api/ai/place-suggestions', {
    area: areaAround(request.latitude, request.longitude, request.radiusKm),
    budgetMax: request.coupleBudget > 0 ? Math.round(request.coupleBudget / 2) : null,
    forCouple: request.forCouple,
    note: request.note?.trim() || null,
    limit: Math.min(request.limit ?? 10, 10),
    interests: request.interests?.length ? request.interests : null
  });
  return {
    requestId: res.requestId,
    fallback: showsFallbackNotice(res.fallback, res.fallbackReason),
    restaurants: res.places.map((s) =>
      aiPlaceToRestaurant(s.place, { rank: Number(s.rank), explanation: s.reason, category: s.place.category })
    )
  };
}

export interface ItineraryRequest {
  /** Quán Member chọn làm điểm neo: chặng đầu của lịch trình. */
  anchor: Restaurant;
  num_stops?: number;
  /** yyyy-MM-dd; bỏ trống là hôm nay. */
  date?: string;
  /** HH:mm; bỏ trống là 18:00. */
  start_time?: string;
  total_budget_couple?: number;
  /** Quán không muốn gặp lại khi tạo lại. */
  exclude_ids?: string[];
  for_couple?: boolean;
  query?: string;
  /** Sở thích Guest tự chọn (BR-AI-19). */
  interests?: string[];
}

export interface ItineraryStopItem {
  stop_order: number;
  stop_role: string;
  role_title: string;
  stop_type: string;
  is_fixed: boolean;
  restaurant_id: string;
  name: string;
  district: string;
  address?: string | null;
  latitude?: number | null;
  longitude?: number | null;
  place_category?: string | null;
  category?: string | null;
  community_stars?: number | null;
  review_count: number;
  price_min?: number | null;
  price_max?: number | null;
  price_unit: string;
  cost_couple_min?: number | null;
  cost_couple_max?: number | null;
  cost_couple_estimated?: number | null;
  estimated_cost_per_person?: number | null;
  estimated_cost_couple?: number | null;
  is_price_available: boolean;
  is_cost_certain: boolean;
  scheduled_start_time: string;
  scheduled_end_time: string;
  opening_hours_reference?: string | null;
  opening_hours?: string | null;
  hours_compatibility: string;
  is_hours_verified: boolean;
  hours_notes: string;
  opening_hours_note: string;
  travel_buffer_minutes: number;
  haversine_distance_from_previous_km?: number | null;
  google_maps_place_url: string;
  /** Ghi chú của AI cho chặng. */
  note?: string | null;
}

export interface ItineraryData {
  itinerary_id: string;
  /** Id lần gọi AI, gửi kèm khi lưu plan (AiRequestId). */
  ai_request_id?: string;
  /** BR-AI-15: lịch trình dự phòng do mô hình quá tải; true khi cần hiện AI_FALLBACK_NOTICE (showsFallbackNotice). */
  ai_fallback?: boolean;
  title?: string;
  date?: string | null;
  start_time: string;
  total_stops: number;
  requested_stops: number;
  stops: ItineraryStopItem[];
  total_cost_couple_min?: number | null;
  total_cost_couple_max?: number | null;
  total_cost_couple_estimated?: number | null;
  cost_status: string;
  cost_notes: string;
  total_haversine_distance_km: number;
  distance_notes: string;
  travel_buffer_note: string;
  google_maps_full_route_url: string;
  google_maps_disclaimer: string;
  status: string;
  message: string;
  couple_personalization_notes: string;
}

function haversineKm(a: { lat: number; lng: number }, b: { lat: number; lng: number }): number {
  const R = 6371;
  const toRad = (d: number) => (d * Math.PI) / 180;
  const dLat = toRad(b.lat - a.lat);
  const dLng = toRad(b.lng - a.lng);
  const h = Math.sin(dLat / 2) ** 2 + Math.cos(toRad(a.lat)) * Math.cos(toRad(b.lat)) * Math.sin(dLng / 2) ** 2;
  return Math.round(2 * R * Math.asin(Math.sqrt(h)) * 100) / 100;
}

function addMinutes(hhmm: string, minutes: number): string {
  const [h, m] = hhmm.split(':').map(Number);
  const total = (h * 60 + m + minutes) % (24 * 60);
  return `${String(Math.floor(total / 60)).padStart(2, '0')}:${String(total % 60).padStart(2, '0')}`;
}

interface StopSource {
  id: string;
  name: string;
  address: string;
  lat: number;
  lng: number;
  category: string;
  priceMin: number | null;
  priceMax: number | null;
  startTime: string;
  note?: string | null;
  fixed: boolean;
}

/** Dựng dữ liệu lịch trình mà các màn hình bản đồ, lịch trình đang dùng, từ danh sách chặng. */
export function buildItinerary(id: string, date: string | null, stopsIn: StopSource[], extra: Partial<ItineraryData> = {}): ItineraryData {
  let total = 0;
  const stops: ItineraryStopItem[] = stopsIn.map((s, i) => {
    const prev = i > 0 ? stopsIn[i - 1] : null;
    const dist = prev ? haversineKm({ lat: prev.lat, lng: prev.lng }, { lat: s.lat, lng: s.lng }) : null;
    total += dist ?? 0;
    const hasPrice = s.priceMin != null || s.priceMax != null;
    return {
      stop_order: i + 1,
      stop_role: i === 0 ? 'anchor' : 'satellite',
      role_title: `Chặng ${i + 1}`,
      stop_type: s.category,
      is_fixed: s.fixed,
      restaurant_id: s.id,
      name: s.name,
      district: districtOf(s.address),
      address: s.address,
      latitude: s.lat,
      longitude: s.lng,
      place_category: s.category,
      category: s.category,
      community_stars: null,
      review_count: 0,
      price_min: s.priceMin,
      price_max: s.priceMax,
      price_unit: 'đ/người',
      cost_couple_min: s.priceMin != null ? s.priceMin * 2 : null,
      cost_couple_max: s.priceMax != null ? s.priceMax * 2 : null,
      cost_couple_estimated: hasPrice ? Math.round((((s.priceMin ?? s.priceMax)! + (s.priceMax ?? s.priceMin)!) / 2) * 2 / 1000) * 1000 : null,
      estimated_cost_per_person: hasPrice ? Math.round(((s.priceMin ?? s.priceMax)! + (s.priceMax ?? s.priceMin)!) / 2) : null,
      estimated_cost_couple: hasPrice ? Math.round((((s.priceMin ?? s.priceMax)! + (s.priceMax ?? s.priceMin)!) / 2) * 2 / 1000) * 1000 : null,
      is_price_available: hasPrice,
      is_cost_certain: false,
      scheduled_start_time: s.startTime,
      scheduled_end_time: addMinutes(s.startTime, 75),
      opening_hours: null,
      hours_compatibility: 'unknown',
      is_hours_verified: false,
      hours_notes: '',
      opening_hours_note: '',
      travel_buffer_minutes: 15,
      haversine_distance_from_previous_km: dist,
      google_maps_place_url: `https://www.google.com/maps/search/?api=1&query=${s.lat},${s.lng}`,
      note: s.note ?? null
    };
  });
  const sum = (key: 'cost_couple_min' | 'cost_couple_max') =>
    stops.every((s) => s[key] != null) ? stops.reduce((acc, s) => acc + (s[key] ?? 0), 0) : null;
  const route = stops.map((s) => `${s.latitude},${s.longitude}`).join('/');
  return {
    itinerary_id: id,
    date,
    start_time: stops[0]?.scheduled_start_time ?? '18:00',
    total_stops: stops.length,
    requested_stops: stops.length,
    stops,
    total_cost_couple_min: sum('cost_couple_min'),
    total_cost_couple_max: sum('cost_couple_max'),
    total_cost_couple_estimated: stops.every((s) => s.cost_couple_estimated != null)
      ? stops.reduce((acc, s) => acc + (s.cost_couple_estimated ?? 0), 0)
      : null,
    cost_status: 'estimated',
    cost_notes: 'Chi phí ước tính theo khoảng giá của quán cho hai người.',
    total_haversine_distance_km: Math.round(total * 100) / 100,
    distance_notes: 'Khoảng cách đường chim bay giữa các chặng.',
    travel_buffer_note: 'Dự trù 15 phút di chuyển giữa các chặng.',
    google_maps_full_route_url: `https://www.google.com/maps/dir/${route}`,
    google_maps_disclaimer: 'Đường đi thực tế có thể khác; mở Google Maps để xem chỉ đường.',
    status: 'success',
    message: '',
    couple_personalization_notes: '',
    ...extra
  };
}

const fromAiPlace = (p: AiPlace, startTime: string, note: string | null, fixed: boolean): StopSource => ({
  id: p.id,
  name: p.name,
  address: p.address,
  lat: Number(p.lat),
  lng: Number(p.lng),
  category: p.category,
  priceMin: p.priceMin == null ? null : Number(p.priceMin),
  priceMax: p.priceMax == null ? null : Number(p.priceMax),
  startTime: startTime.slice(0, 5),
  note,
  fixed
});

/**
 * Tạo lịch trình bằng AI trong khu vực quanh quán neo. Quán neo luôn là chặng đầu do Member tự chọn; AI chọn các chặng còn lại
 * (bỏ quán neo và các quán muốn loại nếu AI trả lại).
 */
export async function generateItinerary(request: ItineraryRequest): Promise<ItineraryData> {
  const stopsWanted = Math.min(Math.max(request.num_stops ?? 3, 2), 5);
  const date = request.date ?? new Date().toISOString().slice(0, 10);
  const startTime = request.start_time ?? '18:00';
  const draft = await api<Draft>('POST', '/api/ai/plans', {
    planDate: date,
    area: areaAround(request.anchor.latitude, request.anchor.longitude, 3),
    budgetMax: request.total_budget_couple ? Math.round(request.total_budget_couple / 2) : null,
    stops: stopsWanted,
    startTime,
    forCouple: request.for_couple ?? false,
    note: request.query?.trim() || null,
    interests: request.interests?.length ? request.interests : null
  });

  const excluded = new Set([request.anchor.id, ...(request.exclude_ids ?? [])]);
  const anchorStop: StopSource = {
    id: request.anchor.id,
    name: request.anchor.name,
    address: request.anchor.address,
    lat: request.anchor.latitude,
    lng: request.anchor.longitude,
    category: request.anchor.category,
    priceMin: request.anchor.price_min || null,
    priceMax: request.anchor.price_max || null,
    startTime,
    note: 'Quán bạn đã chọn',
    fixed: true
  };
  const others = draft.items
    .filter((it) => !excluded.has(it.place.id))
    .slice(0, stopsWanted - 1)
    .map((it, i) => fromAiPlace(it.place, addMinutes(startTime, 90 * (i + 1)), it.note, false));

  return buildItinerary(draft.requestId, draft.planDate, [anchorStop, ...others], {
    ai_request_id: draft.requestId,
    ai_fallback: showsFallbackNotice(draft.fallback, draft.fallbackReason),
    title: draft.title,
    requested_stops: stopsWanted
  });
}

export { fromAiPlace };
