/**
 * Quản lý plan (UC-AI-03): sửa tên, ngày, chia sẻ (BR-AI-16, chỉ người tạo), chặng (thêm, sửa giờ, ghi chú, địa điểm, xóa, đổi
 * thứ tự). Plan chung của Couple: hai người cùng sửa; Couple kết thúc thì chỉ xem (BR-AI-17). Mỗi thao tác trả về plan mới nhất.
 */
import { api } from './apiClient';
import type { components } from '../api/schema';

export type Plan = components['schemas']['PlanDto'];
export type PlanItem = components['schemas']['PlanItemDto'];
type PageOfPlans = components['schemas']['PageResultOfPlanDto'];

/** Tối đa 10 chặng mỗi plan. */
export const MAX_PLAN_ITEMS = 10;

/** Plan cá nhân và plan chung của Couple (scope bỏ trống là cả hai). */
export async function listMyPlans(page = 1, pageSize = 50): Promise<{ items: Plan[]; hasMore: boolean }> {
  const res = await api<PageOfPlans>('GET', `/api/plans?page=${page}&pageSize=${pageSize}`);
  return { items: res.items, hasMore: res.hasMore };
}

export const getPlan = (id: string) => api<Plan>('GET', `/api/plans/${id}`);

export interface PlanPatch {
  title?: string;
  planDate?: string | null;
  isShared?: boolean;
}

export function updatePlan(id: string, patch: PlanPatch): Promise<Plan> {
  const body: Record<string, unknown> = {};
  if (patch.title !== undefined) body.title = patch.title;
  if (patch.planDate !== undefined) {
    if (patch.planDate) body.planDate = patch.planDate;
    else body.clearPlanDate = true;
  }
  if (patch.isShared !== undefined) body.isShared = patch.isShared;
  return api<Plan>('PATCH', `/api/plans/${id}`, body);
}

export const deletePlan = (id: string) => api<void>('DELETE', `/api/plans/${id}`);

/** "18:30" → "18:30:00" (TimeOnly của API). */
export const toApiTime = (hhmm: string) => (hhmm.length === 5 ? `${hhmm}:00` : hhmm);
/** "18:30:00" → "18:30". */
export const fromApiTime = (t: string | null | undefined) => (t ? t.slice(0, 5) : '');

export const addPlanItem = (planId: string, placeId: string, startTime?: string, note?: string) =>
  api<Plan>('POST', `/api/plans/${planId}/items`, {
    placeId,
    startTime: startTime ? toApiTime(startTime) : null,
    note: note || null
  });

export interface ItemPatch {
  placeId?: string;
  /** Chuỗi rỗng = bỏ giờ. */
  startTime?: string;
  /** Chuỗi rỗng = bỏ ghi chú. */
  note?: string;
}

export function updatePlanItem(planId: string, itemId: string, patch: ItemPatch): Promise<Plan> {
  const body: Record<string, unknown> = {};
  if (patch.placeId) body.placeId = patch.placeId;
  if (patch.startTime !== undefined) {
    if (patch.startTime) body.startTime = toApiTime(patch.startTime);
    else body.clearStartTime = true;
  }
  if (patch.note !== undefined) {
    if (patch.note.trim()) body.note = patch.note.trim();
    else body.clearNote = true;
  }
  return api<Plan>('PATCH', `/api/plans/${planId}/items/${itemId}`, body);
}

export const deletePlanItem = (planId: string, itemId: string) =>
  api<Plan>('DELETE', `/api/plans/${planId}/items/${itemId}`);

export const reorderPlanItems = (planId: string, itemIds: string[]) =>
  api<Plan>('PUT', `/api/plans/${planId}/items/order`, { itemIds });
