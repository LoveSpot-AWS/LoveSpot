/**
 * Fixture chung cho e2e:
 * - Mọi test tự fail khi console có vi phạm Content-Security-Policy (bản preview gửi CSP của staging ở chế độ chặn thật).
 * - Tạo tài khoản thử qua API theo chế độ đăng nhập của môi trường (GET /api/auth/config): dev dùng /api/dev/token; demo dùng
 *   /api/demo/token với mã trong biến môi trường DEMO_ACCESS_CODE (không ghi vào code); cognito thì bỏ qua test cần tài khoản.
 */
import { test as base, expect, type APIRequestContext, type Page } from '@playwright/test';

export interface Account {
  token: string;
  email: string;
  id: string;
  name: string;
}

type Mode = 'dev' | 'demo' | 'cognito';

let cachedMode: Mode | undefined;

export async function authMode(request: APIRequestContext): Promise<Mode> {
  cachedMode ??= (await (await request.get('/api/auth/config')).json()).mode as Mode;
  return cachedMode;
}

/** Token của một email (sub = email viết thường, như tài khoản seed). */
export async function tokenFor(request: APIRequestContext, email: string): Promise<string> {
  const mode = await authMode(request);
  test.skip(mode === 'cognito', 'Môi trường đăng nhập bằng Cognito: e2e chưa tạo tài khoản thử được.');
  const res =
    mode === 'demo'
      ? await request.post('/api/demo/token', { data: { email, accessCode: demoCode() } })
      : await request.post('/api/dev/token', { data: { sub: email.toLowerCase(), email: email.toLowerCase() } });
  expect(res.ok(), `Không lấy được token cho ${email}: ${res.status()}`).toBeTruthy();
  return (await res.json()).accessToken;
}

export function demoCode(): string {
  const code = process.env.DEMO_ACCESS_CODE;
  test.skip(!code, 'Cần biến môi trường DEMO_ACCESS_CODE để đăng nhập Demo.');
  return code!;
}

let seq = 0;

/** Email thử không trùng giữa các lần chạy. */
export function uniqueEmail(name: string): string {
  return `e2e-${name}-${Date.now().toString(36)}${(seq++).toString(36)}@test.lovespot`;
}

export async function call<T = any>(
  request: APIRequestContext, method: string, path: string, token?: string, data?: unknown
): Promise<T> {
  const res = await request.fetch(path, {
    method,
    headers: token ? { Authorization: `Bearer ${token}` } : {},
    data
  });
  expect(res.ok(), `${method} ${path} → ${res.status()}: ${await res.text()}`).toBeTruthy();
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** Member đã hoàn tất hồ sơ, đồng ý chính sách hiện hành. */
export async function createMember(request: APIRequestContext, name: string, female = false): Promise<Account> {
  const email = uniqueEmail(name);
  const token = await tokenFor(request, email);
  const genders = await call<{ id: number }[]>(request, 'GET', '/api/genders');
  const policy = await call<{ version: string }>(request, 'GET', '/api/policy');
  const fullName = `E2E ${name}`;
  const me = await call<{ id: string }>(request, 'POST', '/api/me/profile', token, {
    fullName,
    birthDate: '2000-01-01',
    genderId: female ? genders[1].id : genders[0].id,
    seekingGenderIds: [female ? genders[0].id : genders[1].id],
    policyVersion: policy.version
  });
  return { token, email, id: me.id, name: fullName };
}

/** Token Staff, Admin của dữ liệu nền: dev_seed (sub dev-staff, dev-admin) hoặc staging_seed (*.demo@lovespot.vn). */
export async function staffToken(request: APIRequestContext, role: 'staff' | 'admin' = 'staff'): Promise<string> {
  if ((await authMode(request)) === 'dev') {
    const res = await request.post('/api/dev/token', {
      data: { sub: `dev-${role}`, email: `${role}@lovespot.local` }
    });
    expect(res.ok()).toBeTruthy();
    return (await res.json()).accessToken;
  }
  return tokenFor(request, `${role}.demo@lovespot.vn`);
}

export interface NewPlace {
  name: string;
  categoryId: number;
  tagIds?: number[];
  priceMin?: number;
  priceMax?: number;
  lat?: number;
  lng?: number;
  openHours?: Record<string, string>;
  /** URL ảnh http(s) đầy đủ (ProposePlaceRequest.ImageUrls). */
  imageUrls?: string[];
}

/** Địa điểm active: Member đề xuất, Staff duyệt. Trả id. */
export async function createPlace(request: APIRequestContext, proposer: Account, place: NewPlace): Promise<string> {
  const proposal = await call<{ id: string }>(request, 'POST', '/api/place-proposals', proposer.token, {
    address: '12 Lê Lợi, Quận 1, TP.HCM',
    lat: 10.7769,
    lng: 106.7009,
    ...place
  });
  await call(request, 'POST', `/api/admin/place-proposals/${proposal.id}/approve`, await staffToken(request));
  return proposal.id;
}

/** Mở web như đã đăng nhập bằng tài khoản này (token Dev, Demo nằm ở sessionStorage của tab). */
export async function signInAs(page: Page, account: Account): Promise<void> {
  await page.addInitScript((t) => sessionStorage.setItem('lovespot.accessToken', t), account.token);
}

export const test = base.extend<{ cspGuard: void }>({
  cspGuard: [
    async ({ page }, use) => {
      const violations: string[] = [];
      page.on('console', (m) => {
        if (/Content[- ]Security[- ]Policy/i.test(m.text())) violations.push(m.text());
      });
      await use();
      expect(violations, 'Có vi phạm Content-Security-Policy').toEqual([]);
    },
    { auto: true }
  ]
});

export { expect };
