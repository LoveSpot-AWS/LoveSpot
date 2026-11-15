import { test, expect, createMember, createPlace, call, signInAs, type Account } from './fixtures';

/**
 * UC-PLC-01 Bản đồ và địa điểm, UC-PLC-02 chỉ đường, UC-PLC-03 lưu địa điểm.
 * Mỗi lần chạy tạo 3 quán có tên chung một tiền tố không trùng, rồi lọc theo tiền tố đó để không phụ thuộc dữ liệu có sẵn.
 */
let prefix: string;
let ids: { a: string; b: string; c: string };
let member: Account;
let category: { id: number; name: string };
let otherCategory: { id: number; name: string };
let tag1: { id: number; name: string };
let tag2: { id: number; name: string };

test.beforeAll(async ({ request }) => {
  prefix = `E2E Quán ${Date.now().toString(36)}`;
  member = await createMember(request, 'places');
  const categories = await call<{ id: number; name: string }[]>(request, 'GET', '/api/categories');
  const tags = await call<{ id: number; name: string }[]>(request, 'GET', '/api/place-tags');
  [category, otherCategory] = categories;
  [tag1, tag2] = tags;
  ids = {
    // A: rẻ, có cả hai tag. B: đắt, một tag. C: danh mục khác.
    a: await createPlace(request, member, {
      name: `${prefix} Alpha`, categoryId: category.id, tagIds: [tag1.id, tag2.id], priceMin: 50_000, priceMax: 90_000,
      openHours: { daily: '08:00-22:00' }
    }),
    b: await createPlace(request, member, {
      name: `${prefix} Beta`, categoryId: category.id, tagIds: [tag1.id], priceMin: 400_000, priceMax: 600_000, lat: 10.79, lng: 106.69
    }),
    c: await createPlace(request, member, { name: `${prefix} Gamma`, categoryId: otherCategory.id, lat: 10.76, lng: 106.71 })
  };
});

async function searchPrefix(page: import('@playwright/test').Page) {
  await page.goto('/#places');
  await page.getByLabel('Tìm theo tên quán').fill(prefix);
  await expect(page.getByTestId('place-list').getByRole('listitem')).toHaveCount(3);
}

const names = (page: import('@playwright/test').Page) =>
  page.getByTestId('place-list').getByRole('heading').allTextContents();

test('Guest xem danh sách, bản đồ và lọc theo danh mục, tag, giá', async ({ page }) => {
  await searchPrefix(page);
  await expect(page.getByRole('region', { name: 'Bản đồ địa điểm' })).toBeVisible();
  // 3 marker trên bản đồ (circleMarker là path SVG).
  await expect(page.locator('.leaflet-interactive')).toHaveCount(3);

  await page.getByRole('group', { name: 'Danh mục' }).getByRole('button', { name: otherCategory.name, exact: true }).click();
  await expect.poll(() => names(page)).toEqual([`${prefix} Gamma`]);
  await page.getByRole('group', { name: 'Danh mục' }).getByRole('button', { name: 'Tất cả' }).click();

  // BR-PLC-13: chọn hai tag thì chỉ còn quán có cả hai.
  const tagGroup = page.getByRole('group', { name: 'Tag' });
  await tagGroup.getByRole('button', { name: tag1.name, exact: true }).click();
  await expect.poll(async () => (await names(page)).sort()).toEqual([`${prefix} Alpha`, `${prefix} Beta`]);
  await tagGroup.getByRole('button', { name: tag2.name, exact: true }).click();
  await expect.poll(() => names(page)).toEqual([`${prefix} Alpha`]);

  await page.getByRole('button', { name: 'Bỏ lọc' }).click();
  await page.getByLabel('Tìm theo tên quán').fill(prefix);
  await page.getByLabel('Khoảng giá').selectOption('300-700');
  await expect.poll(() => names(page)).toEqual([`${prefix} Beta`]);
});

test('Guest mở chi tiết quán: giờ mở, giá, tag, chỉ đường; lưu thì được mời đăng nhập', async ({ page }) => {
  await searchPrefix(page);
  await page.getByRole('button', { name: `${prefix} Alpha` }).click();
  await expect(page).toHaveURL(new RegExp(`#place/${ids.a}$`));

  await expect(page.getByRole('heading', { level: 1 })).toHaveText(`${prefix} Alpha`);
  await expect(page.getByText('Hằng ngày: 08:00-22:00')).toBeVisible();
  await expect(page.getByText(tag1.name, { exact: true })).toBeVisible();
  await expect(page.getByText('Quán chưa có Shop: chỉ xem thông tin, chỉ đường và review.')).toBeVisible();
  await expect(page.getByText('Chưa có review nào cho quán này.')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Chỉ đường' })).toHaveAttribute(
    'href', 'https://www.google.com/maps/dir/?api=1&destination=10.776900,106.700900'
  );

  await page.getByRole('button', { name: 'Đăng nhập để lưu' }).click();
  await expect(page).toHaveURL(/#auth$/);
});

test('Member lưu và bỏ lưu địa điểm; review hiện trên trang chi tiết', async ({ page, request }) => {
  const reviewer = await createMember(request, 'reviewer');
  await call(request, 'POST', '/api/posts', reviewer.token, {
    postType: 'review', placeId: ids.b, rating: 4, content: 'Không gian đẹp, phục vụ nhanh.'
  });
  await signInAs(page, member);

  await page.goto(`/#place/${ids.b}`);
  await expect(page.getByText('Không gian đẹp, phục vụ nhanh.')).toBeVisible();
  await expect(page.getByText('(1 review)')).toBeVisible();

  await page.getByRole('button', { name: 'Lưu địa điểm' }).click();
  await expect(page.getByRole('button', { name: 'Đã lưu' })).toBeVisible();
  const saved = await call<{ items: { id: string }[] }>(request, 'GET', '/api/me/saved-places?pageSize=50', member.token);
  expect(saved.items.map((p) => p.id)).toContain(ids.b);

  await page.reload();
  await page.getByRole('button', { name: 'Đã lưu' }).click();
  await expect(page.getByRole('button', { name: 'Lưu địa điểm' })).toBeVisible();
});

test('địa điểm không tồn tại hiện thông báo, không hiện mã lỗi', async ({ page }) => {
  await page.goto('/#place/00000000-0000-4000-8000-000000000999');
  await expect(page.getByRole('alert')).toHaveText('Không tìm thấy địa điểm, hoặc địa điểm không còn hiển thị.');
  await expect(page.getByText('PLC_NOT_FOUND')).toHaveCount(0);
});

test('điện thoại: chuyển giữa danh sách và bản đồ @mobile-only', async ({ page }) => {
  await searchPrefix(page);
  await expect(page.getByRole('region', { name: 'Bản đồ địa điểm' })).toBeHidden();
  await page.getByRole('button', { name: 'Bản đồ', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Bản đồ địa điểm' })).toBeVisible();
  await page.getByRole('button', { name: 'Danh sách', exact: true }).click();
  await expect(page.getByTestId('place-list')).toBeVisible();
});
