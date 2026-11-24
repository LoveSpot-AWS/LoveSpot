import { readFileSync } from 'node:fs';
import { test, expect, createMember, createPlace, addPlaceImage, call, type Account } from './fixtures';
import type { Page } from '@playwright/test';

/**
 * Ảnh minh họa theo danh mục cho quán chưa có ảnh thật (web/src/services/placeholders.ts):
 * - Nhà hàng, Cà phê, Bánh & tráng miệng, Trà sữa: ảnh Unsplash (hotlink), ghi "Ảnh minh họa · Ảnh: <tác giả> / Unsplash" có link;
 * - danh mục khác: ảnh minh họa của nhóm, ghi "Ảnh minh họa";
 * - chọn cố định theo id quán; quán có ảnh thật dùng ảnh thật, không có ghi chú.
 * Test không tải ảnh thật từ Unsplash: request tới images.unsplash.com trả ảnh local (không phụ thuộc mạng, không tính lượt xem).
 */

const PHOTOS = JSON.parse(readFileSync(new URL('../src/data/placeholder-photos.json', import.meta.url), 'utf8')) as {
  unsplash_url: string;
  categories: Record<string, { id: string; url: string; author: string; author_url: string; photo_url: string }[]>;
};
const DEFAULT = '/picture/placeholders/minh-hoa-mat-tien.webp';
const LOCAL_WEBP = readFileSync(new URL('../public/picture/placeholders/minh-hoa-mat-tien.webp', import.meta.url));

function fnv1a(id: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < id.length; i++) {
    h ^= id.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}
const photoFor = (id: string, category: string) => {
  const list = PHOTOS.categories[category];
  return list[fnv1a(id) % list.length];
};

let prefix: string;
let member: Account;
let ids: { restaurant: string; cafe: string; bar: string; real: string };
let realImage: string;

test.beforeEach(async ({ page }) => {
  await page.route('https://images.unsplash.com/**', (route) =>
    route.fulfill({ status: 200, contentType: 'image/webp', body: LOCAL_WEBP })
  );
});

test.beforeAll(async ({ request }) => {
  prefix = `E2E Ảnh ${Date.now().toString(36)}`;
  member = await createMember(request, 'placeholders');
  const categories = await call<{ id: number; name: string }[]>(request, 'GET', '/api/categories');
  const byName = (n: string) => categories.find((c) => c.name === n)!.id;
  ids = {
    restaurant: await createPlace(request, member, { name: `${prefix} Nhà hàng`, categoryId: byName('Nhà hàng') }),
    cafe: await createPlace(request, member, { name: `${prefix} Cà phê`, categoryId: byName('Cà phê') }),
    bar: await createPlace(request, member, { name: `${prefix} Quán bar`, categoryId: byName('Quán bar') }),
    real: await createPlace(request, member, { name: `${prefix} Có ảnh`, categoryId: byName('Nhà hàng') })
  };
  // Ảnh thật thêm sau khi quán được duyệt (BR-PLC-24), qua chức năng quản lý ảnh.
  realImage = await addPlaceImage(request, ids.real, readFileSync(new URL('../public/picture/auth-romance-art.jpg', import.meta.url)));
});

async function openList(page: Page) {
  await page.goto('/#places');
  await page.getByLabel('Tìm theo tên quán').fill(prefix);
  await expect(page.getByTestId('place-list').getByRole('listitem')).toHaveCount(4);
}
const item = (page: Page, name: string) => page.getByTestId('place-list').getByRole('listitem').filter({ hasText: name });

test('Danh sách quán: ảnh Unsplash theo danh mục, cố định theo id, ghi công tác giả có link; danh mục khác ảnh của nhóm; ảnh thật không ghi chú @mobile', async ({
  page
}) => {
  await openList(page);

  const photo = photoFor(ids.restaurant, 'Nhà hàng');
  const restaurant = item(page, `${prefix} Nhà hàng`);
  await expect(restaurant.locator('img')).toHaveAttribute('src', photo.url);
  await expect(restaurant.locator('img')).toHaveAttribute('alt', `Ảnh minh họa cho danh mục Nhà hàng, không phải ảnh thật của ${prefix} Nhà hàng`);
  const note = restaurant.getByTestId('illustration-badge');
  await expect(note).toHaveText(`Ảnh minh họa · Ảnh: ${photo.author} / Unsplash`);
  await expect(note.getByRole('link', { name: photo.author })).toHaveAttribute('href', photo.author_url);
  await expect(note.getByRole('link', { name: 'Unsplash' })).toHaveAttribute('href', PHOTOS.unsplash_url);
  await expect(note.getByRole('link', { name: 'Unsplash' })).toHaveAttribute('target', '_blank');
  await expect.poll(() => restaurant.locator('img').evaluate((el: HTMLImageElement) => el.complete && el.naturalWidth > 0)).toBe(true);

  const cafe = photoFor(ids.cafe, 'Cà phê');
  await expect(item(page, `${prefix} Cà phê`).locator('img')).toHaveAttribute('src', cafe.url);
  await expect(item(page, `${prefix} Cà phê`).getByTestId('illustration-badge')).toContainText(cafe.author);

  const bar = item(page, `${prefix} Quán bar`);
  await expect(bar.locator('img')).toHaveAttribute('src', DEFAULT);
  await expect(bar.getByTestId('illustration-badge')).toHaveText('Ảnh minh họa');

  const real = item(page, `${prefix} Có ảnh`);
  await expect(real.locator('img')).toHaveAttribute('src', realImage);
  await expect(real.getByTestId('illustration-badge')).toHaveCount(0);

  // Tải lại: cùng quán vẫn cùng ảnh.
  await openList(page);
  await expect(item(page, `${prefix} Nhà hàng`).locator('img')).toHaveAttribute('src', photo.url);
});

test('Trang chi tiết quán chưa có ảnh: ảnh minh họa kèm ghi công; quán có ảnh thật không có ghi chú', async ({ page }) => {
  const photo = photoFor(ids.restaurant, 'Nhà hàng');
  await page.goto(`/#place/${ids.restaurant}`);
  await expect(page.getByRole('img', { name: /^Ảnh minh họa cho danh mục Nhà hàng, không phải ảnh thật/ })).toHaveAttribute('src', photo.url);
  await expect(page.getByTestId('illustration-badge')).toHaveText(`Ảnh minh họa · Ảnh: ${photo.author} / Unsplash`);

  await page.goto(`/#place/${ids.real}`);
  await expect(page.getByRole('img', { name: `${prefix} Có ảnh` })).toHaveAttribute('src', realImage);
  await expect(page.getByTestId('illustration-badge')).toHaveCount(0);
});

test('Dữ liệu ảnh: 4 danh mục x 3 ảnh, hotlink images.unsplash.com cỡ w=800 q=70 webp, link có utm; ảnh của nhóm là webp < 150 KB', async ({
  request
}) => {
  expect(Object.keys(PHOTOS.categories).sort()).toEqual(['Bánh & tráng miệng', 'Cà phê', 'Nhà hàng', 'Trà sữa']);
  for (const [category, list] of Object.entries(PHOTOS.categories)) {
    expect(list, category).toHaveLength(3);
    for (const p of list) {
      const u = new URL(p.url);
      expect(u.host, p.id).toBe('images.unsplash.com');
      expect([u.searchParams.get('w'), u.searchParams.get('q'), u.searchParams.get('fm')], p.id).toEqual(['800', '70', 'webp']);
      for (const link of [p.author_url, p.photo_url]) expect(link, p.id).toContain('utm_source=lovespot&utm_medium=referral');
    }
  }
  const res = await request.get(DEFAULT);
  expect(res.status()).toBe(200);
  expect(res.headers()['content-type']).toContain('image/webp');
  expect((await res.body()).length).toBeLessThan(150 * 1024);
});
