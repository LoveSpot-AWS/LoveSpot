/**
 * Xử phạt của tôi và kháng nghị (UC-MOD-06). Tài khoản bị khóa vẫn gọi được (BR-MOD-09).
 */
import { api } from './apiClient';
import type { components } from '../api/schema';

export type Sanction = components['schemas']['SanctionDto'];
export type Appeal = components['schemas']['AppealDto'];

/** Mỗi xử phạt được kháng nghị tối đa 3 lần (BR-MOD-13). */
export const MAX_APPEALS = 3;
export const APPEAL_MAX_LENGTH = 2000;

export const getMySanctions = () => api<Sanction[]>('GET', '/api/me/sanctions');

export const appealSanction = (sanctionId: string, content: string) =>
  api<Appeal>('POST', `/api/me/sanctions/${sanctionId}/appeals`, { content });
