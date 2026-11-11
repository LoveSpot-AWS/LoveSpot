import { fetchWithAuth } from './apiClient';
import { ItineraryData } from './recommendationApi';

export interface SavedItinerarySummary {
  id: number;
  title: string;
  trip_date?: string;
  start_time?: string;
  total_stops: number;
  total_cost_min?: number;
  total_cost_max?: number;
  total_distance_km?: number;
  created_at: string;
}

export interface SavedItineraryDetail {
  id: number;
  title: string;
  trip_date?: string;
  start_time?: string;
  total_stops: number;
  total_cost_min?: number;
  total_cost_max?: number;
  total_distance_km?: number;
  itinerary_data: ItineraryData;
  created_at: string;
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
  itinerary_data: ItineraryData | Record<string, any>;
}

/**
 * Lấy danh sách lịch trình đã lưu của người dùng.
 */
export async function getSavedItineraries(page?: number, size?: number): Promise<SavedItinerarySummary[]> {
  const query = page !== undefined && size !== undefined ? `?page=${page}&size=${size}&sort=createdAt,desc` : '';
  const res: any = await fetchWithAuth(`/api/v1/users/itineraries${query}`);
  if (Array.isArray(res)) return res;
  return res?.data || [];
}

/**
 * Lấy chi tiết lịch trình đã lưu kèm toàn bộ dữ liệu snapshot JSON.
 */
export async function getSavedItineraryDetail(id: number): Promise<SavedItineraryDetail> {
  const res: any = await fetchWithAuth(`/api/v1/users/itineraries/${id}`);
  return res?.data || res;
}

/**
 * Lưu lịch trình mới vào tài khoản.
 */
export async function createSavedItinerary(payload: CreateSavedItineraryPayload): Promise<SavedItineraryDetail> {
  const res: any = await fetchWithAuth('/api/v1/users/itineraries', {
    method: 'POST',
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(payload)
  });
  return res?.data || res;
}

/**
 * Xóa lịch trình đã lưu theo ID.
 */
export async function deleteSavedItinerary(id: number): Promise<void> {
  await fetchWithAuth(`/api/v1/users/itineraries/${id}`, {
    method: 'DELETE'
  });
}
