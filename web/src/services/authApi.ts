/**
 * Đăng nhập với backend LoveSpot. Chế độ chọn theo GET /api/auth/config:
 * - cognito: Amazon Cognito qua Amplify (services/cognitoAuth.ts); API nhận ID token.
 * - demo (chỉ Staging): POST /api/demo/token { email, accessCode } — ô "mật khẩu" trên form là mã truy cập chung.
 * - dev (máy local): POST /api/dev/token { sub: email, email } — không cần mật khẩu.
 * Sau khi có token: POST /api/me/sign-in cho biết đã có hồ sơ chưa và có phải đồng ý chính sách mới không.
 */
import { api, setAccessToken, clearAccessToken, fetchWithAuth, toApiError, setTokenProvider, onAuthEvent } from './apiClient';
import {
  configureCognito,
  cognitoSignIn,
  cognitoSignUp,
  cognitoConfirmSignUp,
  cognitoResendCode,
  cognitoCompleteNewPassword,
  cognitoForgotPassword,
  cognitoConfirmForgotPassword,
  cognitoSignOut,
  cognitoIdToken,
  type CognitoStep
} from './cognitoAuth';
import type { components } from '../api/schema';

export type SignInResult = components['schemas']['SignInResultDto'];
export type AuthMode = 'cognito' | 'demo' | 'dev';

export interface LoginPayload {
  email: string;
  /** Cognito: mật khẩu. Demo: mã truy cập chung. Dev: bỏ qua. */
  password: string;
}

export interface RegisterPayload {
  email: string;
  password: string;
  fullName: string;
}

/** Kết quả đăng nhập: xong (kèm sign-in) hoặc còn bước của Cognito (nhập mã xác nhận, đặt mật khẩu mới). */
export type LoginOutcome = { step: 'done'; result: SignInResult } | { step: Exclude<CognitoStep, 'done'> };

interface AuthConfig {
  mode: AuthMode;
  demo: boolean;
  region?: string | null;
  userPoolId?: string | null;
  clientId?: string | null;
}

let authConfig: Promise<AuthConfig> | null = null;

/** Cấu hình đăng nhập của môi trường; Cognito thì cấu hình Amplify và lấy token từ Amplify. */
export function getAuthConfig(): Promise<AuthConfig> {
  authConfig ??= fetch('/api/auth/config', { headers: { Accept: 'application/json' } })
    .then((r) => (r.ok ? r.json() : { mode: 'dev', demo: false }))
    .catch(() => ({ mode: 'dev', demo: false }))
    .then((c: AuthConfig) => {
      if (c.mode === 'cognito' && c.region && c.userPoolId && c.clientId) {
        configureCognito({ region: c.region, userPoolId: c.userPoolId, clientId: c.clientId });
        setTokenProvider(cognitoIdToken);
        // API trả 401 (token bị từ chối) thì xóa luôn phiên Amplify.
        onAuthEvent((e) => {
          if (e.type === 'LOGOUT') void cognitoSignOut();
        });
      }
      return c;
    });
  return authConfig;
}

/** Staging bật Demo: web hiện dải "DEMO – dữ liệu thử" (cả khi đăng nhập bằng Cognito). */
export async function isDemoMode(): Promise<boolean> {
  return (await getAuthConfig()).demo;
}

export async function getAuthMode(): Promise<AuthMode> {
  return (await getAuthConfig()).mode;
}

async function issueToken(email: string, password: string): Promise<string> {
  const demo = (await getAuthMode()) === 'demo';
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

async function finish(step: CognitoStep): Promise<LoginOutcome> {
  return step === 'done' ? { step, result: await signIn() } : { step };
}

/** Đăng nhập rồi gọi sign-in; trả về trạng thái hồ sơ, đồng ý chính sách, hoặc bước Cognito còn thiếu. */
export async function login(payload: LoginPayload): Promise<LoginOutcome> {
  if ((await getAuthMode()) === 'cognito') {
    return finish(await cognitoSignIn(payload.email.trim().toLowerCase(), payload.password));
  }
  setAccessToken(await issueToken(payload.email, payload.password));
  return { step: 'done', result: await signIn() };
}

/**
 * Đăng ký. Cognito: tạo tài khoản đăng nhập, Cognito gửi mã xác nhận tới email (bước confirmSignUp). Dev, Demo: như đăng nhập.
 * Hồ sơ Lovespot được tạo ở bước hoàn tất hồ sơ (POST /api/me/profile).
 */
export async function register(payload: RegisterPayload): Promise<LoginOutcome> {
  if ((await getAuthMode()) === 'cognito') {
    await cognitoSignUp(payload.email.trim().toLowerCase(), payload.password);
    return { step: 'confirmSignUp' };
  }
  return login({ email: payload.email, password: payload.password });
}

/** Nhập mã xác nhận email rồi đăng nhập luôn bằng mật khẩu vừa đặt. */
export async function confirmRegistration(email: string, code: string, password: string): Promise<LoginOutcome> {
  await cognitoConfirmSignUp(email.trim().toLowerCase(), code);
  return login({ email, password });
}

export const resendConfirmationCode = (email: string) => cognitoResendCode(email.trim().toLowerCase());

/** Staff đăng nhập lần đầu bằng mật khẩu tạm: đặt mật khẩu mới. */
export async function completeNewPassword(newPassword: string): Promise<LoginOutcome> {
  return finish(await cognitoCompleteNewPassword(newPassword));
}

/** Quên mật khẩu (chỉ Cognito, chỉ qua email). */
export const forgotPassword = (email: string) => cognitoForgotPassword(email.trim().toLowerCase());
export const confirmForgotPassword = (email: string, code: string, newPassword: string) =>
  cognitoConfirmForgotPassword(email.trim().toLowerCase(), code, newPassword);

export function signIn(): Promise<SignInResult> {
  return api<SignInResult>('POST', '/api/me/sign-in');
}

export async function logout(): Promise<void> {
  if ((await getAuthMode()) === 'cognito') {
    await cognitoSignOut();
  }
  clearAccessToken();
}

/** Dev, Demo: chưa có phiên trên máy chủ để thu hồi. Cognito: đăng xuất ở máy này (thu hồi refresh token của máy này). */
export async function logoutAll(): Promise<void> {
  await logout();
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
