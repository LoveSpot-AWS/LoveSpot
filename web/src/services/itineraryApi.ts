/**
 * Lịch trình đã lưu = plan hẹn hò (UC-AI-03): /api/plans. Plan lưu theo chặng (địa điểm, giờ, ghi chú), không lưu nguyên JSON;
 * khi xem lại, dữ liệu lịch trình được dựng lại từ các chặng.
 */
import { api } from './apiClient';
import { buildItinerary, fromAiPlace, ItineraryData } from './recommendationApi';
import type { components } from '../api/schema';

type Plan = components['schemas']['PlanDto'];
type PageOfPlans = components['schemas']['PageResultOfPlanDto'];

export interface SavedItinerarySummary {
  id: string;
  title: string;
  trip_date?: string;
  start_time?: string;
  total_stops: number;
  total_cost_min?: number;
  total_cost_max?: number;
  total_distance_km?: number;
  created_at: string;
  /** Plan chung của Couple (BR-AI-17). */
  is_couple?: boolean;
  /** Đã chia sẻ lên trang cá nhân (BR-AI-16). */
  is_shared?: boolean;
  /** false: chỉ xem (Couple đã kết thúc). */
  can_edit?: boolean;
}

export interface SavedItineraryDetail extends SavedItinerarySummary {
  itinerary_data: ItineraryData;
  updated_at?: string;
}

export interface CreateSavedItineraryPayload {
  title: string;
  trip_date?: string;
  start_time?: string;
  total_stops?: number;
  total_cost_min?: number;
  total_cost_max?: number;
  total_distance_km?: number;
  itinerary_data: ItineraryData;
}

const toItinerary = (p: Plan): ItineraryData =>
  buildItinerary(
    p.id,
    p.planDate,
    p.items.map((it) => fromAiPlace(it.place, it.startTime ?? '18:00', it.note, false)),
    { title: p.title }
  );

const toSummary = (p: Plan): SavedItinerarySummary => {
  const data = toItinerary(p);
  return {
    id: p.id,
    title: p.title,
    trip_date: p.planDate ? new Date(p.planDate).toLocaleDateString('vi-VN') : undefined,
    start_time: data.start_time,
    total_stops: p.items.length,
    total_cost_min: data.total_cost_couple_min ?? undefined,
    total_cost_max: data.total_cost_couple_max ?? undefined,
    total_distance_km: data.total_haversine_distance_km,
    created_at: p.createdAt,
    is_couple: Boolean(p.coupleId),
    is_shared: p.isShared,
    can_edit: p.canEdit
  };
};

/** Plan cá nhân và plan chung của Couple. */
export async function getSavedItineraries(page = 1, size = 20): Promise<SavedItinerarySummary[]> {
  const res = await api<PageOfPlans>('GET', `/api/plans?page=${page}&pageSize=${Math.min(size, 50)}`);
  return res.items.map(toSummary);
}

export async function getSavedItineraryDetail(id: string): Promise<SavedItineraryDetail> {
  const p = await api<Plan>('GET', `/api/plans/${id}`);
  return { ...toSummary(p), itinerary_data: toItinerary(p), updated_at: p.updatedAt ?? undefined };
}

/** Lưu lịch trình thành plan của mình; AiRequestId đánh dấu plan do AI tạo. */
export async function createSavedItinerary(payload: CreateSavedItineraryPayload): Promise<SavedItineraryDetail> {
  const data = payload.itinerary_data;
  const planDate = data.date && /^\d{4}-\d{2}-\d{2}$/.test(data.date) ? data.date : null;
  const p = await api<Plan>('POST', '/api/plans', {
    title: payload.title.slice(0, 200),
    planDate,
    forCouple: false,
    aiRequestId: data.ai_request_id ?? null,
    items: data.stops.map((s) => ({
      placeId: s.restaurant_id,
      startTime: s.scheduled_start_time,
      note: s.note ?? null
    }))
  });
  return { ...toSummary(p), itinerary_data: toItinerary(p) };
}

export async function deleteSavedItinerary(id: string): Promise<void> {
  await api('DELETE', `/api/plans/${id}`);
}
