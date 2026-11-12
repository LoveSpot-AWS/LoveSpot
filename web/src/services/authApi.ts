/**
 * Đăng nhập với backend LoveSpot.
 *
 * Chưa gắn Cognito: có hai chế độ, chọn theo GET /api/demo/status.
 * - Demo (chỉ môi trường Staging): POST /api/demo/token { email, accessCode } — ô "mật khẩu" trên form là mã truy cập chung.
 * - Dev (máy local): POST /api/dev/token { sub: email, email } — không cần mật khẩu.
 * Sau khi có token: POST /api/me/sign-in cho biết đã có hồ sơ chưa và có phải đồng ý chính sách mới không.
 */
import { api, setAccessToken, clearAccessToken, fetchWithAuth, toApiError } from './apiClient';
import type { components } from '../api/schema';

export type SignInResult = components['schemas']['SignInResultDto'];

export interface LoginPayload {
  email: string;
  /** Chế độ Demo: mã truy cập chung. Chế độ dev: bỏ qua. */
  password: string;
}

export interface RegisterPayload {
  email: string;
  password: string;
  fullName: string;
}

let demoStatus: Promise<boolean> | null = null;

/** Staging bật Demo: đăng nhập cần mã truy cập và web hiện dải "DEMO – dữ liệu thử". */
export function isDemoMode(): Promise<boolean> {
  demoStatus ??= fetch('/api/demo/status', { headers: { Accept: 'application/json' } })
    .then((r) => (r.ok ? r.json() : { enabled: false }))
    .then((b) => Boolean(b?.enabled))
    .catch(() => false);
  return demoStatus;
}

async function issueToken(email: string, password: string): Promise<string> {
  const demo = await isDemoMode();
  const url = demo ? '/api/demo/token' : '/api/dev/token';
  const body = demo
    ? { email: email.trim(), accessCode: password }
    : { sub: email.trim().toLowerCase(), email: email.trim().toLowerCase() };
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
    body: JSON.stringify(body)
  });
  if (!res.ok) {
    if (res.status === 404) {
      throw new Error('Môi trường này chưa mở đăng nhập thử.');
    }
    throw await toApiError(res);
  }
  const { accessToken } = await res.json();
  return accessToken as string;
}

/** Đăng nhập rồi gọi sign-in; trả về trạng thái hồ sơ, đồng ý chính sách. */
export async function login(payload: LoginPayload): Promise<SignInResult> {
  setAccessToken(await issueToken(payload.email, payload.password));
  return signIn();
}

/** Đăng ký: cùng bước đăng nhập; hồ sơ được tạo ở bước hoàn tất hồ sơ (POST /api/me/profile). */
export async function register(payload: RegisterPayload): Promise<SignInResult> {
  return login({ email: payload.email, password: payload.password });
}

export function signIn(): Promise<SignInResult> {
  return api<SignInResult>('POST', '/api/me/sign-in');
}

export async function logout(): Promise<void> {
  clearAccessToken();
}

/** Chưa có phiên trên máy chủ để thu hồi; đăng xuất ở tab này. */
export async function logoutAll(): Promise<void> {
  clearAccessToken();
}

export type Policy = components['schemas']['PolicyDto'];
export type Gender = components['schemas']['GenderDto'];
export type Interest = components['schemas']['InterestDto'];

export const getPolicy = () => fetchWithAuth<Policy>('/api/policy');
export const getGenders = () => fetchWithAuth<Gender[]>('/api/genders');
export const getInterests = () => fetchWithAuth<Interest[]>('/api/interests');

export interface CompleteProfilePayload {
  fullName: string;
  birthDate: string;
  genderId: number;
  seekingGenderIds: number[];
  interestTagIds: number[];
  policyVersion: string;
}

/** Hoàn tất hồ sơ lần đầu (BR-ACC-01, 02, 14, 15): tạo tài khoản Member, lưu phiên bản chính sách đã đồng ý. */
export const completeProfile = (payload: CompleteProfilePayload) => api('POST', '/api/me/profile', payload);

/** Đồng ý phiên bản chính sách hiện hành (BR-ADM-15). */
export const acceptPolicy = (policyVersion: string) => api('POST', '/api/me/consents', { policyVersion });
