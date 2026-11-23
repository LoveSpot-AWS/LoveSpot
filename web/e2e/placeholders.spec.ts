import { test, expect, createMember, createPlace, call, type Account } from './fixtures';
import type { Page } from '@playwright/test';

/**
 * Ảnh minh họa theo danh mục cho quán chưa có ảnh thật (web/src/services/placeholders.ts): chọn cố định theo id quán, alt và nhãn
 * "Ảnh minh họa" nói rõ không phải ảnh của quán; quán có ảnh thật dùng ảnh thật, không có nhãn.
 */

const DIR = '/picture/placeholders';
const FILES = ['minh-hoa-mat-tien.webp', 'minh-hoa-ban-hien.webp', 'minh-hoa-loi-vao.webp'];
// Cùng danh sách, cùng thứ tự với BY_CATEGORY trong placeholders.ts.
const BY_CATEGORY: Record<string, string[]> = {
  'Nhà hàng': ['minh-hoa-mat-tien.webp', 'minh-hoa-loi-vao.webp', 'minh-hoa-ban-hien.webp'],
  'Cà phê': ['minh-hoa-ban-hien.webp', 'minh-hoa-mat-tien.webp', 'minh-hoa-loi-vao.webp']
};

function fnv1a(id: string): number {
  let h = 0x811c9dc5;
  for (let i = 0; i < id.length; i++) {
    h ^= id.charCodeAt(i);
    h = Math.imul(h, 0x01000193);
  }
  return h >>> 0;
}
const expected = (id: string, category: string) => `${DIR}/${BY_CATEGORY[category][fnv1a(id) % BY_CATEGORY[category].length]}`;

let prefix: string;
let member: Account;
let ids: { restaurant: string; cafe: string; real: string };
let realImage: string;

test.beforeAll(async ({ request, baseURL }) => {
  prefix = `E2E Ảnh ${Date.now().toString(36)}`;
  member = await createMember(request, 'placeholders');
  const categories = await call<{ id: number; name: string }[]>(request, 'GET', '/api/categories');
  const byName = (n: string) => categories.find((c) => c.name === n)!.id;
  realImage = new URL('/picture/auth-romance-art.jpg', baseURL).toString();
  ids = {
    restaurant: await createPlace(request, member, { name: `${prefix} Nhà hàng`, categoryId: byName('Nhà hàng') }),
    cafe: await createPlace(request, member, { name: `${prefix} Cà phê`, categoryId: byName('Cà phê') }),
    real: await createPlace(request, member, { name: `${prefix} Có ảnh`, categoryId: byName('Nhà hàng'), imageUrls: [realImage] })
  };
});

async function listItem(page: Page, name: string) {
  await page.goto('/#places');
  await page.getByLabel('Tìm theo tên quán').fill(prefix);
  await expect(page.getByTestId('place-list').getByRole('listitem')).toHaveCount(3);
  return page.getByTestId('place-list').getByRole('listitem').filter({ hasText: name });
}

test('Danh sách quán: ảnh minh họa theo danh mục, cố định theo id, có nhãn và alt; quán có ảnh thật dùng ảnh thật @mobile', async ({
  page
}) => {
  const restaurant = await listItem(page, `${prefix} Nhà hàng`);
  const img = restaurant.locator('img');
  await expect(img).toHaveAttribute('src', expected(ids.restaurant, 'Nhà hàng'));
  await expect(img).toHaveAttribute('alt', `Ảnh minh họa cho danh mục Nhà hàng, không phải ảnh thật của ${prefix} Nhà hàng`);
  await expect(restaurant.getByTestId('illustration-badge')).toHaveText('Ảnh minh họa');
  await expect.poll(() => img.evaluate((el: HTMLImageElement) => el.complete && el.naturalWidth)).toBe(960);

  const cafe = page.getByTestId('place-list').getByRole('listitem').filter({ hasText: `${prefix} Cà phê` });
  await expect(cafe.locator('img')).toHaveAttribute('src', expected(ids.cafe, 'Cà phê'));
  await expect(cafe.getByTestId('illustration-badge')).toBeVisible();

  const real = page.getByTestId('place-list').getByRole('listitem').filter({ hasText: `${prefix} Có ảnh` });
  await expect(real.locator('img')).toHaveAttribute('src', realImage);
  await expect(real.getByTestId('illustration-badge')).toHaveCount(0);

  // Tải lại: cùng quán vẫn cùng ảnh.
  const again = await listItem(page, `${prefix} Nhà hàng`);
  await expect(again.locator('img')).toHaveAttribute('src', expected(ids.restaurant, 'Nhà hàng'));
});

test('Trang chi tiết quán chưa có ảnh: ảnh minh họa có nhãn "Ảnh minh họa"; quán có ảnh thật không có nhãn', async ({ page }) => {
  await page.goto(`/#place/${ids.restaurant}`);
  const badge = page.getByTestId('illustration-badge');
  await expect(badge).toHaveText('Ảnh minh họa');
  await expect(page.getByRole('img', { name: /^Ảnh minh họa cho danh mục Nhà hàng, không phải ảnh thật/ })).toHaveAttribute(
    'src',
    expected(ids.restaurant, 'Nhà hàng')
  );

  await page.goto(`/#place/${ids.real}`);
  await expect(page.getByRole('img', { name: `${prefix} Có ảnh` })).toHaveAttribute('src', realImage);
  await expect(page.getByTestId('illustration-badge')).toHaveCount(0);
});

test('Ảnh minh họa là webp dưới 150 KB, tải được', async ({ request }) => {
  for (const f of FILES) {
    const res = await request.get(`${DIR}/${f}`);
    expect(res.status(), f).toBe(200);
    expect(res.headers()['content-type'], f).toContain('image/webp');
    expect((await res.body()).length, f).toBeLessThan(150 * 1024);
  }
});
