import { test, expect, createMember, createPlace, authMode, type Account } from './fixtures';
import type { Page } from '@playwright/test';

/**
 * Web quản trị (admin/, /admin): chỉ Staff, Admin vào được; quản lý ảnh quán (UC-PLC-10, BR-PLC-24) với kho ảnh giả của
 * Development (link tải lên /api/dev/media, thay cho presigned URL của S3); web người dùng hiện ảnh thật, không ghi "Ảnh minh họa".
 */

const ADMIN = process.env.E2E_BASE_URL ? `${process.env.E2E_BASE_URL.replace(/\/$/, '')}/admin/` : 'http://localhost:4175/admin/';

// PNG 1x1, đủ để trình duyệt hiện ảnh.
const PNG = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==', 'base64');
const file = (name: string, mimeType = 'image/png', buffer: Buffer = PNG) => ({ name, mimeType, buffer });

let member: Account;
let placeName: string;
let placeId: string;

test.beforeAll(async ({ request }) => {
  test.skip((await authMode(request)) !== 'dev', 'Đăng nhập thử web quản trị chỉ có ở môi trường Dev.');
  member = await createMember(request, 'admin-img');
  placeName = `E2E Ảnh thật ${Date.now().toString(36)}`;
  const categories = await (await request.get('/api/categories')).json();
  placeId = await createPlace(request, member, { name: placeName, categoryId: categories[0].id });
});

async function devSignIn(page: Page, sub: string, email: string) {
  await page.goto(ADMIN);
  const form = page.getByRole('form', { name: 'Đăng nhập thử' });
  await form.getByLabel('Sub').fill(sub);
  await form.getByLabel('Email').fill(email);
  await form.getByRole('button', { name: 'Đăng nhập thử' }).click();
}

test('Member không vào được web quản trị: báo không có quyền', async ({ page }) => {
  await devSignIn(page, member.email.toLowerCase(), member.email.toLowerCase());
  await expect(page.getByRole('alert')).toHaveText('Tài khoản này không có quyền vào web quản trị (chỉ dành cho Staff và Admin).');
  await expect(page.getByRole('navigation')).toHaveCount(0);
});

test('Staff tải nhiều ảnh (cần xác nhận quyền sử dụng), đổi ảnh đại diện, xóa; web người dùng hiện ảnh thật', async ({ page, browser }) => {
  await devSignIn(page, 'dev-staff', 'staff@lovespot.local');
  await page.getByRole('link', { name: 'Địa điểm', exact: true }).click();
  await page.getByLabel('Tìm quán').fill(placeName);
  await page.getByRole('button', { name: `Quản lý ảnh ${placeName}` }).click();
  await expect(page.getByRole('heading', { name: `Ảnh quán: ${placeName}` })).toBeVisible();

  const input = page.locator('input[type=file]');
  await expect(input).toBeDisabled();
  await page.getByLabel(/Tôi xác nhận ảnh do tôi chụp/).check();
  await expect(input).toBeEnabled();

  // Loại file sai bị chặn ngay ở trình duyệt, không gửi gì.
  await input.setInputFiles([file('a.png'), file('b.gif', 'image/gif')]);
  await expect(page.getByRole('alert')).toContainText('b.gif: chỉ nhận JPG, PNG hoặc WebP.');
  await expect(page.getByTestId('place-image')).toHaveCount(0);

  await input.setInputFiles([file('mot.png'), file('hai.png'), file('ba.png')]);
  await expect(page.getByRole('status').filter({ hasText: 'Đã thêm 3 ảnh.' })).toBeVisible();
  const images = page.getByTestId('place-image');
  await expect(images).toHaveCount(3);
  await expect(images.first()).toContainText('Ảnh đại diện');
  for (const img of await images.locator('img').all()) {
    await expect.poll(() => img.evaluate((el: HTMLImageElement) => el.complete && el.naturalWidth)).toBe(1);
  }

  const srcs = await images.locator('img').evaluateAll((els) => els.map((e) => e.getAttribute('src')));
  // Ảnh thứ ba lên đầu làm ảnh đại diện, lưu thứ tự.
  await page.getByRole('button', { name: 'Đưa ảnh 3 lên trước' }).click();
  await page.getByRole('button', { name: 'Đưa ảnh 2 lên trước' }).click();
  await page.getByRole('button', { name: 'Lưu thứ tự' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã lưu thứ tự ảnh.' })).toBeVisible();
  await expect(images.locator('img').first()).toHaveAttribute('src', srcs[2]!);

  // Xóa ảnh cuối (hộp xác nhận).
  page.once('dialog', (d) => void d.accept());
  await page.getByRole('button', { name: 'Xóa ảnh 3' }).click();
  await expect(images).toHaveCount(2);

  // Web người dùng: ảnh đại diện là ảnh thật vừa chọn, không có ghi chú "Ảnh minh họa".
  const web = await browser.newPage({ baseURL: test.info().project.use.baseURL });
  await web.goto(`/#place/${placeId}`);
  await expect(web.getByRole('img', { name: placeName })).toHaveAttribute('src', srcs[2]!);
  await expect(web.getByTestId('illustration-badge')).toHaveCount(0);
  await web.close();
});
