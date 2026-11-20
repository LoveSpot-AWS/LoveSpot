import { test, expect, createMember, createPlace, call, signInAs, type Account } from './fixtures';
import type { APIRequestContext, Page } from '@playwright/test';

/** UC-AI-03: quản lý plan. BR-AI-16 (chia sẻ, chỉ người tạo), BR-AI-17 (plan chung của Couple, Couple kết thúc thì chỉ xem). */

interface PlanDto {
  id: string;
  title: string;
  planDate: string | null;
  isShared: boolean;
  items: { id: string; startTime: string | null; note: string | null; place: { id: string; name: string } }[];
}

let prefix: string;
let owner: Account;
let alpha: string;
let beta: string;
let gamma: string;

test.beforeAll(async ({ request }) => {
  prefix = `Plan${Date.now().toString(36)}`;
  owner = await createMember(request, 'plan-places');
  const categories = await call<{ id: number }[]>(request, 'GET', '/api/categories');
  const place = (name: string) => createPlace(request, owner, { name: `${prefix} ${name}`, categoryId: categories[0].id });
  alpha = await place('Alpha');
  beta = await place('Beta');
  gamma = await place('Gamma');
});

async function newPlan(request: APIRequestContext, member: Account, title: string, forCouple = false): Promise<PlanDto> {
  return call<PlanDto>(request, 'POST', '/api/plans', member.token, {
    title,
    forCouple,
    items: [
      { placeId: alpha, startTime: '18:00:00', note: null },
      { placeId: beta, startTime: null, note: null }
    ]
  });
}

/** Bấm và chờ API sửa plan trả về (PATCH, POST, PUT, DELETE). */
async function mutate(page: Page, click: Promise<void>) {
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/plans/') && r.request().method() !== 'GET' && r.ok()),
    click
  ]);
}

const stops = (page: Page) => page.getByRole('region', { name: 'Các chặng' }).getByRole('listitem');

/** Không lộ mã lỗi thô dạng MODULE_LY_DO. */
async function expectNoRawCode(page: Page) {
  await expect(page.getByText(/\b[A-Z]{2,}_[A-Z_]{3,}\b/)).toHaveCount(0);
}

test('sửa tên, ngày, chặng (giờ, ghi chú, thứ tự, thêm, đổi quán, xóa), chia sẻ, xóa plan @mobile', async ({ page, request }) => {
  const member = await createMember(request, 'plan-edit');
  const plan = await newPlan(request, member, 'Tối thứ bảy');
  await signInAs(page, member);

  // Mở từ danh sách plan ở trang cá nhân.
  await page.goto('/#profile');
  await page.getByRole('button', { name: /Lịch trình đã lưu/i }).click();
  await expect(page.getByText('Tối thứ bảy')).toBeVisible();
  await page.getByRole('button', { name: 'Xem Chi Tiết' }).click();
  await expect(page).toHaveURL(new RegExp(`#plan/${plan.id}$`));
  await expect(page.getByLabel('Tên plan')).toHaveValue('Tối thứ bảy');
  await expect(stops(page)).toHaveCount(2);

  // Tên và ngày.
  await page.getByLabel('Tên plan').fill('Tối chủ nhật');
  await page.getByLabel('Ngày hẹn').fill('2026-12-20');
  await mutate(page, page.getByRole('button', { name: 'Lưu', exact: true }).click());
  let saved = await call<PlanDto>(request, 'GET', `/api/plans/${plan.id}`, member.token);
  expect([saved.title, saved.planDate]).toEqual(['Tối chủ nhật', '2026-12-20']);

  // Giờ và ghi chú của chặng 2.
  const betaName = `${prefix} Beta`;
  await page.getByLabel(`Giờ: ${betaName}`).fill('20:30');
  await page.getByLabel(`Ghi chú: ${betaName}`).fill('Ngồi tầng thượng');
  await mutate(page, page.getByRole('listitem', { name: `Chặng 2: ${betaName}` }).getByRole('button', { name: 'Lưu chặng' }).click());
  saved = await call<PlanDto>(request, 'GET', `/api/plans/${plan.id}`, member.token);
  expect([saved.items[1].startTime?.slice(0, 5), saved.items[1].note]).toEqual(['20:30', 'Ngồi tầng thượng']);

  // Đổi thứ tự.
  await page.getByRole('button', { name: `Đưa lên: ${betaName}` }).click();
  await expect(page.getByRole('listitem', { name: `Chặng 1: ${betaName}` })).toBeVisible();

  // Thêm chặng bằng tìm kiếm.
  await page.getByRole('button', { name: 'Thêm chặng' }).click();
  await page.getByLabel('Thêm chặng').fill(`${prefix} Gam`);
  await page.getByRole('listbox', { name: 'Kết quả: Thêm chặng' }).getByRole('button', { name: new RegExp(`${prefix} Gamma`) }).click();
  await expect(stops(page)).toHaveCount(3);
  await expect(page.getByRole('listitem', { name: `Chặng 3: ${prefix} Gamma` })).toBeVisible();

  // Đổi quán của chặng 3 sang Alpha, rồi xóa chặng đó.
  const third = page.getByRole('listitem', { name: `Chặng 3: ${prefix} Gamma` });
  await third.getByRole('button', { name: 'Đổi quán' }).click();
  await page.getByLabel(`Đổi quán: ${prefix} Gamma`).fill(`${prefix} Alp`);
  await page.getByRole('listbox').getByRole('button', { name: new RegExp(`${prefix} Alpha`) }).click();
  await expect(page.getByRole('listitem', { name: `Chặng 3: ${prefix} Alpha` })).toBeVisible();
  await page.getByRole('button', { name: `Xóa chặng: ${prefix} Alpha` }).last().click();
  await expect(stops(page)).toHaveCount(2);

  // Chia sẻ lên trang cá nhân (BR-AI-16).
  // Checkbox chỉ đổi sau khi API trả plan mới (controlled), nên bấm rồi chờ response thay vì check().
  await mutate(page, page.getByRole('switch', { name: 'Chia sẻ plan' }).click());
  await expect(page.getByRole('switch', { name: 'Chia sẻ plan' })).toBeChecked();
  await expect(page.getByText('Đang chia sẻ')).toBeVisible();
  saved = await call<PlanDto>(request, 'GET', `/api/plans/${plan.id}`, member.token);
  expect(saved.isShared).toBe(true);
  expect(saved.items.map((i) => i.place.id)).toEqual([beta, alpha]);
  await expectNoRawCode(page);

  // Xóa plan: quay về trang cá nhân.
  page.once('dialog', (d) => d.accept());
  await page.getByRole('button', { name: 'Xóa plan' }).click();
  await expect(page).toHaveURL(/#profile$/);
  const res = await request.get(`/api/plans/${plan.id}`, { headers: { Authorization: `Bearer ${member.token}` } });
  expect(res.status()).toBe(404);
});

test('plan còn một chặng thì không xóa được chặng đó', async ({ page, request }) => {
  const member = await createMember(request, 'plan-one');
  const plan = await call<PlanDto>(request, 'POST', '/api/plans', member.token, {
    title: 'Một chặng',
    forCouple: false,
    items: [{ placeId: gamma, startTime: null, note: null }]
  });
  await signInAs(page, member);
  await page.goto(`/#plan/${plan.id}`);
  await expect(page.getByRole('button', { name: `Xóa chặng: ${prefix} Gamma` })).toBeDisabled();
});

test('plan chung của Couple: hai người cùng sửa, chỉ người tạo chia sẻ; Couple kết thúc thì chỉ xem (BR-AI-17)', async ({ page, request }) => {
  const a = await createMember(request, 'plan-couple-a');
  const b = await createMember(request, 'plan-couple-b', true);
  await call(request, 'POST', '/api/matching/swipes', a.token, { toUserId: b.id, action: 'like' });
  await call(request, 'POST', '/api/matching/swipes', b.token, { toUserId: a.id, action: 'like' });
  const invite = await call<{ id: string }>(request, 'POST', '/api/couples/invitations', a.token, { userId: b.id });
  await call(request, 'POST', `/api/couples/invitations/${invite.id}/accept`, b.token);
  const plan = await newPlan(request, a, 'Kỷ niệm 1 tháng', true);

  // B (không phải người tạo) sửa được tên, không bật được chia sẻ.
  await signInAs(page, b);
  await page.goto(`/#plan/${plan.id}`);
  await expect(page.getByText('Plan chung của Couple')).toBeVisible();
  await expect(page.getByText(`Tạo bởi ${a.name}`)).toBeVisible();
  await expect(page.getByRole('switch', { name: 'Chia sẻ plan' })).toBeDisabled();
  await expect(page.getByText('Chỉ người tạo plan bật hoặc tắt được.')).toBeVisible();
  await page.getByLabel('Tên plan').fill('Kỷ niệm của hai đứa');
  await mutate(page, page.getByRole('button', { name: 'Lưu', exact: true }).click());
  expect((await call<PlanDto>(request, 'GET', `/api/plans/${plan.id}`, a.token)).title).toBe('Kỷ niệm của hai đứa');

  // Couple kết thúc: plan chung chỉ còn xem với cả hai.
  await call(request, 'POST', '/api/couple/end', a.token);
  await page.getByRole('button', { name: 'Tải lại' }).click();
  await expect(page.getByText('Chỉ xem')).toBeVisible();
  await expect(page.getByText('Couple đã kết thúc nên plan chung chỉ còn xem.')).toBeVisible();
  await expect(page.getByLabel('Tên plan')).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Thêm chặng' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Xóa plan' })).toHaveCount(0);
  await expect(page.getByRole('heading', { name: 'Kỷ niệm của hai đứa' })).toBeVisible();
  await expectNoRawCode(page);
});

test('plan không tồn tại hoặc của người khác: báo lỗi dễ hiểu, không lộ mã lỗi', async ({ page, request }) => {
  const stranger = await createMember(request, 'plan-stranger');
  const other = await createMember(request, 'plan-other');
  const plan = await newPlan(request, other, 'Plan riêng');
  await signInAs(page, stranger);

  await page.goto(`/#plan/${plan.id}`);
  await expect(page.getByRole('alert')).toBeVisible();
  await expect(page.getByLabel('Tên plan')).toHaveCount(0);
  await expectNoRawCode(page);

  await page.getByRole('button', { name: 'Danh sách plan' }).click();
  await expect(page).toHaveURL(/#profile$/);
});
