import { test, expect, createMember, call, staffToken, authMode, type Account } from './fixtures';
import type { Page } from '@playwright/test';

/**
 * Web quản trị, chỉ Admin: Tài khoản và Staff (UC-ADM-01, BR-ADM-13, BR-MOD-21), Thống kê (UC-ADM-02, BR-ADM-14), Nhật ký và
 * khôi phục (UC-ADM-03, UC-ADM-04, BR-ADM-06). Staff không thấy ba menu này.
 * Đặt SCREENSHOT_DIR thì lưu ảnh chụp màn hình vào thư mục đó.
 */

const ADMIN = process.env.E2E_BASE_URL ? `${process.env.E2E_BASE_URL.replace(/\/$/, '')}/admin/` : 'http://localhost:4175/admin/';
const SHOTS = process.env.SCREENSHOT_DIR;

let member: Account;
let run: string;

test.beforeAll(async ({ request }) => {
  test.skip((await authMode(request)) !== 'dev', 'Đăng nhập thử web quản trị chỉ có ở môi trường Dev.');
  run = Date.now().toString(36);
  member = await createMember(request, 'adm-acc');
});

async function devSignIn(page: Page, sub: string, email: string) {
  await page.goto(ADMIN);
  const form = page.getByRole('form', { name: 'Đăng nhập thử' });
  await form.getByLabel('Sub').fill(sub);
  await form.getByLabel('Email').fill(email);
  await form.getByRole('button', { name: 'Đăng nhập thử' }).click();
  await expect(page.getByRole('navigation')).toBeVisible();
}

async function shot(page: Page, name: string) {
  if (SHOTS) await page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage: true });
}

test('Admin tìm tài khoản, xử phạt trực tiếp; tạo Staff, vô hiệu rồi mở lại', async ({ page }) => {
  await devSignIn(page, 'dev-admin', 'admin@lovespot.local');
  await page.getByRole('link', { name: 'Tài khoản và Staff' }).click();
  await page.getByLabel('Tìm tài khoản').fill(member.email.toLowerCase());
  await page.getByRole('button', { name: `Xem tài khoản ${member.email.toLowerCase()}` }).click();
  await expect(page.getByTestId('user-status')).toHaveText('Đang hoạt động');
  await expect(page.getByTestId('user-violations')).toHaveText('0');

  // BR-MOD-21: Admin xử phạt trực tiếp, bắt buộc loại lỗi và lý do.
  await page.getByRole('button', { name: 'Xử phạt trực tiếp' }).click();
  const form = page.getByRole('form', { name: 'Xử phạt trực tiếp' });
  const confirm = form.getByRole('button', { name: 'Xác nhận xử phạt' });
  await expect(confirm).toBeDisabled();
  const violation = form.getByLabel('Loại lỗi');
  // Danh mục loại lỗi tải khi mở form: chờ có lựa chọn rồi mới đọc.
  await expect(violation.locator('option', { hasText: /^Spam/ })).toHaveCount(1);
  const options = await violation.locator('option').allTextContents();
  await violation.selectOption({ label: options.find((o) => o.startsWith('Spam'))! });
  await expect(form.getByLabel('Mức xử phạt')).toHaveValue('warning');
  await form.getByLabel(/Lý do xử phạt/).fill(`Spam bình luận E2E ${run}`);
  await shot(page, '11-tai-khoan-xu-phat');
  await confirm.click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã xử phạt.' })).toBeVisible();
  await expect(page.getByTestId('sanction-row').filter({ hasText: `Spam bình luận E2E ${run}` })).toHaveCount(1);
  await expect(page.getByTestId('user-violations')).toHaveText('1');

  // BR-ADM-13: tạo Staff, vô hiệu, mở lại.
  await page.getByRole('button', { name: '← Danh sách tài khoản' }).click();
  await page.getByRole('button', { name: 'Tạo Staff' }).click();
  const email = `e2e-staff-${run}@test.lovespot`;
  const create = page.getByRole('form', { name: 'Tạo Staff' });
  await create.getByLabel('Email').fill(email);
  await create.getByLabel('Họ tên').fill(`E2E Staff ${run}`);
  await create.getByRole('button', { name: 'Tạo và gửi mật khẩu tạm' }).click();
  await expect(page.getByRole('status').filter({ hasText: `Đã tạo Staff E2E Staff ${run}` })).toBeVisible();

  await page.getByLabel('Tìm tài khoản').fill(email);
  await page.getByRole('button', { name: `Xem tài khoản ${email}` }).click();
  await expect(page.getByRole('heading', { name: `E2E Staff ${run} · Staff` })).toBeVisible();
  page.once('dialog', (d) => void d.accept());
  await page.getByRole('button', { name: 'Vô hiệu Staff' }).click();
  await expect(page.getByTestId('user-status')).toHaveText('Tự khóa');
  await shot(page, '12-tai-khoan-staff');
  await page.getByRole('button', { name: 'Mở lại Staff' }).click();
  await expect(page.getByTestId('user-status')).toHaveText('Đang hoạt động');

  // Chính mình (Admin): không có nút quản lý.
  await page.getByRole('button', { name: '← Danh sách tài khoản' }).click();
  await page.getByLabel('Tìm tài khoản').fill('admin@lovespot.local');
  await page.getByRole('button', { name: 'Xem tài khoản admin@lovespot.local' }).click();
  await expect(page.getByText('Đây là tài khoản của bạn.')).toBeVisible();
  await expect(page.getByRole('button', { name: /Vô hiệu|Xử phạt trực tiếp/ })).toHaveCount(0);
});

test('Thống kê: số liệu khớp API, tách AI thành công và dự phòng, biểu đồ theo ngày có tooltip', async ({ page, request }) => {
  // Một lần gọi AI trả gợi ý dự phòng (AI giả của Dev, BR-AI-15) để chắc có số liệu dự phòng hôm nay.
  await call(request, 'POST', '/api/ai/place-suggestions', member.token, { note: `[ai-fallback] E2E ${run}` });
  const today = new Date(Date.now() + 7 * 3600_000).toISOString().slice(0, 10);
  const admin = await staffToken(request, 'admin');

  await devSignIn(page, 'dev-admin', 'admin@lovespot.local');
  await page.getByRole('link', { name: 'Thống kê' }).click();
  await page.getByLabel('Từ ngày').fill(today);
  await expect(page.getByTestId('stats-overview')).toBeVisible();
  const overview = await call<{ aiSuccess: number; aiFallback: number; newUsers: { count: number }[] }>(
    request, 'GET', `/api/admin/stats/overview?from=${today}&to=${today}`, admin
  );
  expect(overview.aiFallback).toBeGreaterThanOrEqual(1);
  const n = (v: number) => new Intl.NumberFormat('vi-VN').format(v);
  await expect(page.getByTestId('stat-ai-fallback')).toHaveText(n(overview.aiFallback));
  await expect(page.getByTestId('stat-ai-success')).toHaveText(n(overview.aiSuccess));
  await expect(page.getByTestId('stat-new-users')).toHaveText(n(overview.newUsers.reduce((s, r) => s + r.count, 0)));
  await expect(page.getByText('Mô hình quá tải (429) (llm_rate_limited)')).toBeVisible();

  await page.getByLabel('Từ ngày').fill(new Date(Date.now() + 7 * 3600_000 - 13 * 86_400_000).toISOString().slice(0, 10));
  await page.getByLabel('Chỉ số').selectOption('ai_fallback');
  // Bảng số liệu đủ 14 ngày (kèm dòng tiêu đề) nghĩa là biểu đồ đã vẽ xong với khoảng ngày mới.
  await page.getByText('Bảng số liệu').click();
  await expect(page.getByRole('table', { name: 'Bảng Gợi ý dự phòng' }).getByRole('row')).toHaveCount(15);
  const chart = page.getByRole('img', { name: 'Gợi ý dự phòng theo ngày' });
  await chart.scrollIntoViewIfNeeded();
  const box = (await chart.boundingBox())!;
  await chart.hover({ position: { x: box.width / 2, y: box.height / 2 } });
  await chart.hover({ position: { x: box.width - 20, y: box.height / 2 } });
  await expect(page.locator('.chart .tooltip')).toBeVisible();
  await expect(page.locator('.chart .tooltip strong')).toHaveText(n(overview.aiFallback));
  await shot(page, '13-thong-ke');
});

test('Nhật ký: lọc, xem trước và sau, xem trước khôi phục, bắt buộc lý do, khôi phục', async ({ page, request }) => {
  const admin = await staffToken(request, 'admin');
  const key = 'social.trash_retention_days';
  type S = { key: string; value: number };
  const original = (await call<S[]>(request, 'GET', '/api/admin/settings', admin)).find((s) => s.key === key)!.value;
  const changed = original === 30 ? 31 : 30;
  await call(request, 'PUT', `/api/admin/settings/${key}`, admin, { value: changed, reason: `Thử nhật ký E2E ${run}` });

  await devSignIn(page, 'dev-admin', 'admin@lovespot.local');
  await page.getByRole('link', { name: 'Nhật ký và khôi phục' }).click();
  await page.getByLabel('Bảng').selectOption('system_settings');
  await page.getByLabel('Bản ghi').fill(key);
  await page.getByLabel('Thao tác').selectOption('update');
  const row = page.getByTestId('audit-row').filter({ hasText: `Thử nhật ký E2E ${run}` });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText('Dev Admin');
  await shot(page, '14-nhat-ky-danh-sach');
  await row.getByRole('button', { name: /Xem nhật ký/ }).click();

  await expect(page.getByTestId('diff-changed').filter({ hasText: 'value' })).toContainText(String(changed));
  await page.getByRole('button', { name: 'Xem trước khôi phục' }).click();
  const plan = page.getByTestId('restore-plan');
  await expect(plan.getByTestId('restore-change').filter({ hasText: 'value' })).toContainText(String(original));
  const restore = plan.getByRole('button', { name: 'Khôi phục' });
  await expect(restore).toBeDisabled();
  await plan.getByLabel(/Lý do khôi phục/).fill(`Trả lại sau E2E ${run}`);
  await shot(page, '15-nhat-ky-khoi-phuc');
  await restore.click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã khôi phục 1 bản ghi.' })).toBeVisible();
  expect((await call<S[]>(request, 'GET', '/api/admin/settings', admin)).find((s) => s.key === key)!.value).toBe(original);

  // Lần khôi phục cũng được ghi nhật ký (BR-ADM-06).
  await page.getByRole('button', { name: '← Nhật ký' }).click();
  await page.getByLabel('Thao tác').selectOption('restore');
  await expect(page.getByTestId('audit-row').filter({ hasText: `Trả lại sau E2E ${run}` })).toHaveCount(1);
});

test('Staff không thấy Tài khoản, Thống kê, Nhật ký; API trả 403', async ({ page, request }) => {
  await devSignIn(page, 'dev-staff', 'staff@lovespot.local');
  const nav = page.getByRole('navigation');
  for (const name of ['Tài khoản và Staff', 'Thống kê', 'Nhật ký và khôi phục']) {
    await expect(nav.getByRole('link', { name })).toHaveCount(0);
  }
  const staff = await staffToken(request);
  for (const path of ['/api/admin/users', '/api/admin/stats/overview', '/api/admin/audit-logs']) {
    expect((await request.get(path, { headers: { Authorization: `Bearer ${staff}` } })).status(), path).toBe(403);
  }
});
