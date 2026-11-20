import { test, expect, createMember, signInAs, tokenFor, uniqueEmail, call, authMode } from './fixtures';
import type { Page, Request } from '@playwright/test';

/**
 * UC-LOV-01 Góc Tình Yêu (F7 trong docs/joint-test-checklist.md); menu tên "Tarot / Thần Số Học" theo giao diện đã chốt.
 * BR-LOV-01: Guest, Member dùng được; Shop không thấy menu, vào URL trực tiếp thì bị chuyển về trang chủ; không gọi AI.
 * BR-LOV-02: mọi kết quả có dòng "Chỉ mang tính giải trí".
 * BR-LOV-03: tính trên trình duyệt; ngày sinh không gửi lên server, không lưu vào storage.
 * BR-LOV-04: thần số học cặp đôi không tự điền thông tin của người khác.
 */

const DOB1 = '14/02/1999';
const DOB2 = '21/09/2000';
const notice = (page: Page) => page.getByTestId('entertainment-notice');
const MENU = 'Tarot / Thần Số Học';

/** Request gửi đi trong lúc chạy fn, trừ tài nguyên tĩnh (ảnh lá bài, font, mã nguồn). */
async function requestsDuring(page: Page, fn: () => Promise<void>): Promise<Request[]> {
  const seen: Request[] = [];
  const onRequest = (r: Request) => {
    if (!['image', 'font', 'stylesheet', 'script'].includes(r.resourceType())) seen.push(r);
  };
  page.on('request', onRequest);
  await fn();
  await page.waitForTimeout(500);
  page.off('request', onRequest);
  return seen;
}

function mentionsBirthDate(r: Request): boolean {
  const text = `${r.url()} ${r.postData() ?? ''}`;
  return /1999|2000|14\/02|21\/09|14-02|21-09/.test(text);
}

async function openLoveCorner(page: Page) {
  await page.goto('/#love-corner');
  await expect(page.getByRole('button', { name: 'Khám phá', exact: true })).toBeVisible();
}

async function useTarot(page: Page) {
  await page.getByRole('button', { name: 'Khám phá', exact: true }).click();
  await page.getByRole('button', { name: /^Rút 1 Lá Bài/ }).click();
  await expect(notice(page)).toContainText('Chỉ mang tính giải trí');
  await page.getByRole('button', { name: /3 Lá Bài/ }).first().click();
  await page.getByRole('button', { name: /^Rút 3/ }).click();
  await expect(notice(page)).toContainText('Chỉ mang tính giải trí');
  await expect(page.getByLabel(/^Lá bài \d+:/)).toHaveCount(3);
  await expect(page.getByTestId('tarot-credit')).toHaveText('Tranh Rider-Waite-Smith (1909) của Pamela Colman Smith');
  await page.getByLabel('Quay lại Góc Tình Yêu').click();
}

async function useNumerology(page: Page) {
  await page.getByRole('button', { name: 'Tìm hiểu' }).click();
  await page.locator('#single-birthdate-input').fill(DOB1);
  await page.getByRole('button', { name: 'Khám phá con số chủ đạo' }).click();
  await expect(notice(page)).toContainText('Chỉ mang tính giải trí');

  await page.getByRole('button', { name: /Cặp Đôi/ }).first().click();
  // BR-LOV-04: không tự điền ngày sinh của ai.
  await expect(page.locator('#couple-birthdate-1')).toHaveValue('');
  await expect(page.locator('#couple-birthdate-2')).toHaveValue('');
  await page.locator('#couple-birthdate-1').fill(DOB1);
  await page.locator('#couple-birthdate-2').fill(DOB2);
  await page.getByRole('button', { name: 'Xem năng lượng gắn kết của hai người' }).click();
  await expect(notice(page)).toContainText('Chỉ mang tính giải trí');
}

test('Guest dùng Tarot 1 lá, 3 lá và Thần số học: có dòng giải trí, không gửi request nào, không lưu ngày sinh @mobile', async ({ page }) => {
  await openLoveCorner(page);

  const requests = await requestsDuring(page, async () => {
    await useTarot(page);
    await useNumerology(page);
  });

  expect(requests.map((r) => r.url()), 'Không được gửi request khi tính').toEqual([]);
  expect(requests.filter(mentionsBirthDate)).toEqual([]);
  const storage = await page.evaluate(() => JSON.stringify({ ...localStorage }) + JSON.stringify({ ...sessionStorage }));
  expect(storage).not.toMatch(/1999|2000|14\/02|21\/09/);
});

test('Member thấy menu Tarot / Thần Số Học, dùng được, không gọi AI', async ({ page, request }) => {
  const member = await createMember(request, 'love-member');
  await signInAs(page, member);
  await page.goto('/');
  await page.getByRole('button', { name: MENU, exact: true }).first().click();
  await expect(page).toHaveURL(/#love-corner$/);

  const requests = await requestsDuring(page, async () => {
    await useNumerology(page);
  });

  expect(requests.filter((r) => r.url().includes('/api/ai'))).toEqual([]);
  expect(requests.filter(mentionsBirthDate)).toEqual([]);
});

test('Shop không thấy menu Tarot / Thần Số Học; vào #love-corner trực tiếp thì về trang chủ', async ({ page, request }) => {
  test.skip((await authMode(request)) === 'cognito', 'Môi trường Cognito: e2e chưa tạo được tài khoản Shop.');
  const email = uniqueEmail('love-shop');
  const token = await tokenFor(request, email);
  const policy = await call<{ version: string }>(request, 'GET', '/api/policy');
  const shop = await call<{ userId: string; role: string }>(request, 'POST', '/api/shop/account', token, {
    fullName: 'E2E Shop Quán Thử',
    policyVersion: policy.version
  });
  expect(shop.role).toBe('shop');
  await signInAs(page, { token, email, id: shop.userId, name: 'E2E Shop Quán Thử' });

  await page.goto('/');
  await expect(page.getByRole('button', { name: 'Bản Đồ' }).first()).toBeVisible();
  await expect(page.getByRole('button', { name: 'Về trang chủ' })).toBeVisible();
  await expect(page.getByRole('button', { name: MENU, exact: true })).toHaveCount(0);

  // Menu điện thoại cũng không có mục này.
  await page.setViewportSize({ width: 390, height: 844 });
  await page.getByRole('button', { name: 'Mở menu điều hướng' }).click();
  const drawer = page.getByLabel('Menu điều hướng di động');
  await expect(drawer.getByRole('button', { name: 'Bản Đồ' })).toBeVisible();
  await expect(drawer.getByRole('button', { name: MENU })).toHaveCount(0);
  await expect(drawer).toContainText('Lovespot');

  await page.goto('/#love-corner');
  await expect(page).not.toHaveURL(/#love-corner/);
  await expect(page.getByRole('button', { name: 'Khám phá', exact: true })).toHaveCount(0);
});
