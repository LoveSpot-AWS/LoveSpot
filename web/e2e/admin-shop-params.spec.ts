import { test, expect, createMember, createPlace, call, staffToken, tokenFor, uniqueEmail, authMode } from './fixtures';
import type { Locator, Page } from '@playwright/test';

/**
 * Web quản trị, màn Duyệt Shop (UC-PLC-07) và Gói, tham số (UC-AI-06, BR-ADM-12, BR-ADM-15), chỉ Admin:
 * từ chối Shop bắt buộc lý do, Shop nộp lại rồi được duyệt; sửa gói bắt buộc lý do, ô số lượt AI bị ẩn (BR-AI-10), ngừng bán và
 * bán lại; sửa tham số kiểm miền giá trị, hiện lần sửa gần nhất. Staff không thấy hai menu này, API trả 403.
 * Đặt SCREENSHOT_DIR thì lưu ảnh chụp màn hình vào thư mục đó.
 */

const ADMIN = process.env.E2E_BASE_URL ? `${process.env.E2E_BASE_URL.replace(/\/$/, '')}/admin/` : 'http://localhost:4175/admin/';
const SHOTS = process.env.SCREENSHOT_DIR;

let run: string;
let owner: { token: string; id: string };
let shopId: string;
let placeId: string;
let business: string;

test.beforeAll(async ({ request }) => {
  test.skip((await authMode(request)) !== 'dev', 'Đăng nhập thử web quản trị chỉ có ở môi trường Dev.');
  run = Date.now().toString(36);
  business = `Công ty E2E ${run}`;
  const member = await createMember(request, 'adm-shop-prop');
  const categories = await call<{ id: number }[]>(request, 'GET', '/api/categories');
  placeId = await createPlace(request, member, { name: `E2E Quán Shop ${run}`, categoryId: categories[0].id });

  // Tài khoản Shop (BR-PLC-11) rồi đơn nhận quản lý địa điểm (BR-PLC-03).
  const token = await tokenFor(request, uniqueEmail('adm-shop'));
  const policy = await call<{ version: string }>(request, 'GET', '/api/policy');
  const account = await call<{ userId: string }>(request, 'POST', '/api/shop/account', token, {
    fullName: `E2E Chủ quán ${run}`,
    policyVersion: policy.version
  });
  owner = { token, id: account.userId };
  shopId = (await call<{ id: string }>(request, 'POST', '/api/shop/registration', token, {
    placeId, businessName: business, licenseNo: 'GP-E2E-1'
  })).id;
});

async function devSignIn(page: Page, sub: string, email: string) {
  await page.goto(ADMIN);
  const form = page.getByRole('form', { name: 'Đăng nhập thử' });
  await form.getByLabel('Sub').fill(sub);
  await form.getByLabel('Email').fill(email);
  await form.getByRole('button', { name: 'Đăng nhập thử' }).click();
  await expect(page.getByRole('navigation')).toBeVisible();
}

/** Hàng đợi xếp cũ trước: lật trang tới khi thấy dòng cần tìm. */
async function findRow(page: Page, rows: Locator, text: string): Promise<Locator> {
  const label = page.locator('.pager span');
  for (let i = 0; i < 50; i++) {
    await expect(label).toBeVisible();
    const row = rows.filter({ hasText: text });
    if ((await row.count()) > 0) return row.first();
    const next = page.getByRole('button', { name: 'Trang sau' });
    if (await next.isDisabled()) break;
    const current = await label.textContent();
    await next.click();
    await expect(label).not.toHaveText(current!);
  }
  throw new Error(`Không thấy dòng có "${text}"`);
}

async function shot(page: Page, name: string) {
  if (SHOTS) await page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage: true });
}

test('Admin từ chối Shop (bắt buộc lý do), Shop nộp lại, Admin duyệt', async ({ page, request }) => {
  await devSignIn(page, 'dev-admin', 'admin@lovespot.local');
  await page.getByRole('link', { name: 'Duyệt Shop' }).click();
  await expect(page.getByRole('heading', { name: 'Duyệt Shop' })).toBeVisible();

  let row = await findRow(page, page.getByTestId('shop-row'), business);
  await expect(row).toContainText('GP-E2E-1');
  await expect(row).toContainText(`E2E Quán Shop ${run}`);
  await row.getByRole('button', { name: `Xem hồ sơ ${business}` }).click();
  const profile = page.getByRole('form', { name: 'Hồ sơ Shop' });
  await expect(profile.getByRole('button', { name: 'Từ chối' })).toBeDisabled();
  await profile.getByLabel(/Lý do từ chối/).fill('Ảnh giấy phép không rõ');
  await shot(page, '07-duyet-shop-ho-so');
  await profile.getByRole('button', { name: 'Từ chối' }).click();
  await expect(page.getByRole('status').filter({ hasText: `Đã từ chối ${business}` })).toBeVisible();
  const mine = await call<{ status: string; rejectReason: string }>(request, 'GET', '/api/shop', owner.token);
  expect(mine).toMatchObject({ status: 'rejected', rejectReason: 'Ảnh giấy phép không rõ' });

  // BR-PLC-12: Shop nộp lại trên đơn cũ.
  await call(request, 'PUT', '/api/shop/registration', owner.token, { placeId, businessName: business, licenseNo: 'GP-E2E-2' });
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/admin/shops?') && r.ok()),
    page.getByRole('button', { name: 'Tải lại' }).click()
  ]);
  row = await findRow(page, page.getByTestId('shop-row'), business);
  await expect(row).toContainText('GP-E2E-2');
  await row.getByRole('button', { name: `Xem hồ sơ ${business}` }).click();
  await profile.getByRole('button', { name: 'Duyệt' }).click();
  await expect(page.getByRole('status').filter({ hasText: `Đã duyệt ${business}` })).toBeVisible();
  expect((await call<{ status: string }>(request, 'GET', '/api/shop', owner.token)).status).toBe('approved');

  await page.getByLabel('Trạng thái').selectOption('approved');
  await expect(await findRow(page, page.getByTestId('shop-row'), business)).toContainText('Đã duyệt');
  await shot(page, '08-duyet-shop-da-duyet');
});

test('Admin tạo, sửa, ngừng bán, bán lại gói (đều bắt buộc lý do, không có ô lượt AI); sửa tham số', async ({ page, request }) => {
  const name = `Gói E2E ${run}`;
  await devSignIn(page, 'dev-admin', 'admin@lovespot.local');
  await page.getByRole('link', { name: 'Gói và tham số' }).click();
  await expect(page.getByRole('heading', { name: 'Gói và tham số' })).toBeVisible();

  // BR-AI-18: trạng thái bán gói hiện theo tham số billing.sales_enabled.
  const settings = await call<{ key: string; value: unknown }[]>(request, 'GET', '/api/admin/settings', await staffToken(request, 'admin'));
  const sales = settings.find((s) => s.key === 'billing.sales_enabled')!.value;
  await expect(page.getByTestId('sales-disabled')).toHaveCount(sales === false ? 1 : 0);

  await page.getByRole('button', { name: 'Tạo gói mới' }).click();
  const create = page.getByRole('form', { name: 'Tạo gói' });
  await expect(create.getByText(/lượt AI/i)).toHaveCount(0);
  await create.getByLabel('Tên gói').fill(name);
  await create.getByLabel(/^Giá/).fill('49000');
  await create.getByLabel(/^Thời hạn/).fill('30');
  await expect(create.getByRole('button', { name: 'Tạo gói' })).toBeDisabled();
  await create.getByLabel(/Lý do tạo gói/).fill('Mở gói tháng E2E');
  await create.getByRole('button', { name: 'Tạo gói' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã tạo gói.' })).toBeVisible();
  const row = page.getByTestId('package-row').filter({ hasText: name });
  await expect(row).toContainText('49.000 đ');

  await row.getByRole('button', { name: `Sửa gói ${name}` }).click();
  const edit = page.getByRole('form', { name: 'Sửa gói' });
  await expect(edit.getByText(/lượt AI/i)).toHaveCount(0);
  await edit.getByLabel(/^Giá/).fill('59000');
  await expect(edit.getByRole('button', { name: 'Lưu' })).toBeDisabled();
  await edit.getByLabel(/Lý do sửa/).fill('Điều chỉnh giá E2E');
  await shot(page, '09-goi-sua');
  await edit.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã lưu gói.' })).toBeVisible();
  await expect(row).toContainText('59.000 đ');

  // Ngừng bán, bán lại: bắt buộc lý do (BR-ADM-15).
  async function toggle(action: 'Ngừng bán' | 'Bán lại', reason: string) {
    await row.getByRole('button', { name: `${action} gói ${name}` }).click();
    const form = page.getByRole('form', { name: `${action} gói` });
    const submit = form.getByRole('button', { name: `Xác nhận ${action.toLowerCase()}` });
    await expect(submit).toBeDisabled();
    await form.getByLabel(/^Lý do/).fill(reason);
    if (reason === 'Tạm dừng E2E') await shot(page, '09b-goi-ngung-ban');
    await submit.click();
    await expect(page.getByRole('status').filter({ hasText: `Đã ${action.toLowerCase()} gói ${name}.` })).toBeVisible();
  }
  await toggle('Ngừng bán', 'Tạm dừng E2E');
  await expect(row).toContainText('Ngừng bán');
  await toggle('Bán lại', 'Bán lại E2E');
  await expect(row).toContainText('Đang bán');
  await toggle('Ngừng bán', 'Dọn gói thử E2E');
  await expect(row.getByRole('button', { name: `Bán lại gói ${name}` })).toBeVisible();

  // Tham số: kiểm miền giá trị, bắt buộc lý do, hiện lần sửa gần nhất (giữ nguyên giá trị 12 để không ảnh hưởng test khác).
  const key = 'moderation.violation_window_months';
  const settingRow = page.getByTestId('setting-row').filter({ hasText: key });
  await expect(settingRow).toContainText('Miền giá trị: Số nguyên từ 1 đến 120');
  await settingRow.getByRole('button', { name: `Sửa ${key}` }).click();
  const form = page.getByRole('form', { name: `Sửa ${key}` });
  await form.getByLabel(/Giá trị mới/).fill('0');
  await expect(form.getByRole('button', { name: 'Lưu' })).toBeDisabled();
  await form.getByLabel('Lý do (bắt buộc)').fill(`Kiểm tra E2E ${run}`);
  await form.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.getByRole('alert')).toContainText('Phải là số nguyên từ 1 đến 120.');
  await form.getByLabel(/Giá trị mới/).fill('12');
  await form.getByRole('button', { name: 'Lưu' }).click();
  await expect(page.getByRole('status').filter({ hasText: `Đã lưu ${key}.` })).toBeVisible();
  await expect(settingRow).toContainText(`Lý do: Kiểm tra E2E ${run}`);
  await expect(page.getByTestId('setting-row').filter({ hasText: 'ai.rate_limit_per_minute' })).toContainText('Số nguyên từ 1 đến 100');
  await shot(page, '10-goi-va-tham-so');
});

test('Staff không thấy Duyệt Shop, Gói và tham số; API trả 403', async ({ page, request }) => {
  await devSignIn(page, 'dev-staff', 'staff@lovespot.local');
  const nav = page.getByRole('navigation');
  await expect(nav.getByRole('link', { name: 'Báo cáo, xử phạt' })).toBeVisible();
  await expect(nav.getByRole('link', { name: 'Duyệt Shop' })).toHaveCount(0);
  await expect(nav.getByRole('link', { name: 'Gói và tham số' })).toHaveCount(0);

  const staff = await staffToken(request);
  for (const path of ['/api/admin/shops', '/api/admin/packages', '/api/admin/settings']) {
    const res = await request.get(path, { headers: { Authorization: `Bearer ${staff}` } });
    expect(res.status(), path).toBe(403);
  }
});
