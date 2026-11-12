/**
 * Hồ sơ của người đang đăng nhập (UC-ACC-04): GET /api/me, PATCH /api/me/profile.
 * Đổi mật khẩu do Cognito xử lý và tải ảnh cần S3: chưa có ở backend (chưa gắn), giao diện ẩn hai phần này.
 * Ảnh đại diện nhận URL.
 */
import { api, ApiError } from './apiClient';
import type { components } from '../api/schema';

type Account = components['schemas']['AccountDto'];

export interface UserProfile {
  id: string;
  email: string;
  fullName: string;
  displayName: string;
  bio: string;
  avatarUrl: string | null;
  phoneNumber?: string | null;
  role: string;
  status: string;
  policyVersion?: string | null;
  createdAt?: string;
}

export interface UpdateProfilePayload {
  displayName?: string;
  bio?: string;
  phoneNumber?: string;
  /** URL ảnh đại diện; chuỗi rỗng để xóa. */
  avatarUrl?: string;
}

export interface ChangePasswordPayload {
  oldPassword: string;
  newPassword: string;
  confirmPassword: string;
}

export interface AvatarUploadResponse {
  avatarUrl: string;
}

/** Đổi mật khẩu và tải ảnh lên: chưa có cho tới khi gắn Cognito và S3. */
export const PASSWORD_CHANGE_AVAILABLE = false;
export const AVATAR_UPLOAD_AVAILABLE = false;

const toProfile = (a: Account): UserProfile => ({
  id: a.id,
  email: a.email,
  fullName: a.fullName,
  displayName: a.fullName,
  bio: a.bio ?? '',
  avatarUrl: a.avatarUrl,
  phoneNumber: a.phone,
  role: a.role,
  status: a.status,
  policyVersion: a.policyVersion
});

export async function getProfile(): Promise<UserProfile> {
  return toProfile(await api<Account>('GET', '/api/me'));
}

export async function updateProfile(payload: UpdateProfilePayload): Promise<UserProfile> {
  const body: Record<string, string> = {};
  if (payload.displayName !== undefined) body.fullName = payload.displayName;
  if (payload.bio !== undefined) body.bio = payload.bio;
  if (payload.avatarUrl !== undefined) body.avatarUrl = payload.avatarUrl;
  return toProfile(await api<Account>('PATCH', '/api/me/profile', body));
}

export async function changePassword(_payload: ChangePasswordPayload): Promise<string> {
  throw new ApiError('Đổi mật khẩu sẽ có khi gắn đăng nhập Cognito.', 501, 'NOT_AVAILABLE');
}

export async function uploadAvatar(_file: File): Promise<AvatarUploadResponse> {
  throw new ApiError('Tải ảnh lên sẽ có khi gắn S3; tạm thời dán URL ảnh.', 501, 'NOT_AVAILABLE');
}
