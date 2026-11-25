import { test, expect, createMember, createPlace, call, authMode, type Account } from './fixtures';
import type { Locator, Page } from '@playwright/test';

/**
 * Web quản trị, việc của Staff ở mục Địa điểm: duyệt địa điểm đề xuất (UC-PLC-05; từ chối bắt buộc lý do, BR-PLC-10) và sửa, ẩn,
 * hiện địa điểm (BR-PLC-15; ẩn bắt buộc lý do, BR-PLC-16). Đặt SCREENSHOT_DIR thì lưu ảnh chụp màn hình vào thư mục đó.
 */

const ADMIN = process.env.E2E_BASE_URL ? `${process.env.E2E_BASE_URL.replace(/\/$/, '')}/admin/` : 'http://localhost:4175/admin/';
const SHOTS = process.env.SCREENSHOT_DIR;

let member: Account;
let run: string;
let category: number;

test.beforeAll(async ({ request }) => {
  test.skip((await authMode(request)) !== 'dev', 'Đăng nhập thử web quản trị chỉ có ở môi trường Dev.');
  run = Date.now().toString(36);
  member = await createMember(request, 'adm-staff-places');
  category = (await call<{ id: number }[]>(request, 'GET', '/api/categories'))[0].id;
});

async function devSignIn(page: Page) {
  await page.goto(ADMIN);
  const form = page.getByRole('form', { name: 'Đăng nhập thử' });
  await form.getByLabel('Sub').fill('dev-staff');
  await form.getByLabel('Email').fill('staff@lovespot.local');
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

test('Staff duyệt và từ chối địa điểm đề xuất (từ chối bắt buộc lý do)', async ({ page, request }) => {
  const rejectName = `E2E Đề xuất bị từ chối ${run}`;
  const approveName = `E2E Đề xuất được duyệt ${run}`;
  const rejected = await call<{ id: string }>(request, 'POST', '/api/place-proposals', member.token, {
    name: rejectName, address: '12 Lê Lợi, Quận 1', lat: 10.7769, lng: 106.7009, categoryId: category, phone: '0281234567'
  });
  const approved = await call<{ id: string }>(request, 'POST', '/api/place-proposals', member.token, {
    name: approveName, address: '1 Nguyễn Huệ, Quận 1', lat: 10.774, lng: 106.704, categoryId: category
  });

  await devSignIn(page);
  await expect(page.getByRole('navigation').getByRole('link', { name: 'Địa điểm đề xuất' })).toBeVisible();
  await page.getByRole('link', { name: 'Địa điểm đề xuất' }).click();
  const rows = page.getByTestId('proposal-row');

  let row = await findRow(page, rows, rejectName);
  await expect(row).toContainText(member.name);
  await expect(row).toContainText('Member đề xuất');
  await row.getByRole('button', { name: `Xem đề xuất ${rejectName}` }).click();
  await expect(page.getByText('0281234567')).toBeVisible();
  const form = page.getByRole('form', { name: 'Duyệt đề xuất' });
  await expect(form.getByRole('button', { name: 'Từ chối' })).toBeDisabled();
  await form.getByLabel(/Lý do từ chối/).fill('Trùng với quán đã có');
  await shot(page, '16-de-xuat-xem');
  await form.getByRole('button', { name: 'Từ chối' }).click();
  await expect(page.getByRole('status').filter({ hasText: `Đã từ chối ${rejectName}` })).toBeVisible();
  const mine = await call<{ items: { id: string; status: string; rejectReason: string }[] }>(
    request, 'GET', '/api/me/place-proposals?pageSize=50', member.token
  );
  expect(mine.items.find((p) => p.id === rejected.id)).toMatchObject({ status: 'rejected', rejectReason: 'Trùng với quán đã có' });

  await page.getByRole('button', { name: '← Địa điểm đề xuất' }).click();
  await page.getByRole('button', { name: 'Tải lại' }).click();
  row = await findRow(page, rows, approveName);
  await row.getByRole('button', { name: `Xem đề xuất ${approveName}` }).click();
  await page.getByRole('form', { name: 'Duyệt đề xuất' }).getByRole('button', { name: 'Duyệt' }).click();
  await expect(page.getByRole('status').filter({ hasText: `Đã duyệt ${approveName}` })).toBeVisible();
  expect((await request.get(`/api/places/${approved.id}`)).ok()).toBeTruthy();
});

test('Staff sửa thông tin, ẩn (bắt buộc lý do) rồi hiện lại địa điểm', async ({ page, request }) => {
  const name = `E2E Quán sửa ${run}`;
  const id = await createPlace(request, member, { name, categoryId: category });
  const newName = `${name} (đã sửa)`;

  await devSignIn(page);
  await page.getByRole('link', { name: 'Địa điểm', exact: true }).click();
  await page.getByLabel('Tìm quán').fill(name);
  await page.getByRole('button', { name: `Sửa ${name}` }).click();

  const info = page.getByRole('form', { name: 'Thông tin địa điểm' });
  await expect(info.getByRole('button', { name: 'Lưu thông tin' })).toBeDisabled();
  await info.getByLabel('Tên quán').fill(newName);
  await info.getByLabel(/^Số điện thoại/).fill('0909000111');
  await info.getByLabel(/^Giờ mở cửa/).fill('{"mon-sun": "08:00-22:00"}');
  await info.getByRole('button', { name: 'Lưu thông tin' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã lưu thông tin địa điểm.' })).toBeVisible();
  const publicPlace = await call<{ name: string; phone: string }>(request, 'GET', `/api/places/${id}`);
  expect(publicPlace).toMatchObject({ name: newName, phone: '0909000111' });

  const hide = page.getByRole('form', { name: 'Ẩn địa điểm' });
  await expect(hide.getByRole('button', { name: 'Ẩn địa điểm' })).toBeDisabled();
  await hide.getByLabel(/Lý do ẩn/).fill('Sai giờ mở cửa, chờ Shop sửa');
  await shot(page, '17-dia-diem-sua-an');
  await hide.getByRole('button', { name: 'Ẩn địa điểm' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã ẩn địa điểm.' })).toBeVisible();
  await expect(page.getByTestId('status-reason')).toContainText('Sai giờ mở cửa, chờ Shop sửa');
  expect((await request.get(`/api/places/${id}`)).status()).toBe(404);

  await page.getByRole('button', { name: '← Danh sách quán' }).click();
  await page.getByLabel('Trạng thái').selectOption('hidden');
  await page.getByLabel('Tìm quán').fill(newName);
  const row = page.getByTestId('place-row').filter({ hasText: newName });
  await expect(row).toContainText('Lý do: Sai giờ mở cửa, chờ Shop sửa');
  await shot(page, '18-dia-diem-da-an');
  await row.getByRole('button', { name: `Sửa ${newName}` }).click();
  await page.getByRole('form', { name: 'Hiện lại địa điểm' }).getByRole('button', { name: 'Hiện lại địa điểm' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã hiện lại địa điểm.' })).toBeVisible();
  expect((await request.get(`/api/places/${id}`)).ok()).toBeTruthy();
});
