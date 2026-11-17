import { test, expect, createMember, createPlace, call } from './fixtures';
import type { APIRequestContext } from '@playwright/test';

/** BR-PLC-22: ghi "© OpenStreetMap contributors" (ODbL) ở góc bản đồ và ở trang chi tiết của quán có nguồn OSM. */

const OSM_COPYRIGHT = 'https://www.openstreetmap.org/copyright';

/**
 * Một quán active có data_provider = osm. API danh sách không lọc theo nguồn nên đọc chi tiết từng quán của vài trang đầu.
 * Database dev đã nạp bộ dữ liệu cào (2.149 quán OSM); môi trường chưa nạp thì bỏ qua test.
 */
async function findOsmPlace(request: APIRequestContext): Promise<string | undefined> {
  for (let page = 1; page <= 5; page++) {
    const list = await call<{ items: { id: string }[]; hasMore: boolean }>(request, 'GET', `/api/places?page=${page}&pageSize=50`);
    for (const { id } of list.items) {
      const detail = await call<{ dataProvider?: string | null }>(request, 'GET', `/api/places/${id}`);
      if (detail.dataProvider === 'osm') return id;
    }
    if (!list.hasMore) break;
  }
  return undefined;
}

test('bản đồ địa điểm và bản đồ trong chi tiết quán ghi nguồn OpenStreetMap @mobile', async ({ page, request }) => {
  const member = await createMember(request, 'osm-attr');
  const categories = await call<{ id: number }[]>(request, 'GET', '/api/categories');
  const placeId = await createPlace(request, member, { name: `OSM ${Date.now().toString(36)}`, categoryId: categories[0].id });

  for (const path of ['/#places', `/#place/${placeId}`]) {
    await page.goto(path);
    const attribution = page.locator('.leaflet-control-attribution').first();
    await expect(attribution).toContainText('© OpenStreetMap contributors');
    // Điện thoại: #places mặc định hiện danh sách, bản đồ ẩn nên tìm link theo CSS thay vì theo role.
    await expect(attribution.locator(`a[href="${OSM_COPYRIGHT}"]`)).toHaveText('OpenStreetMap');
  }
});

test('chi tiết quán có nguồn OSM ghi "© OpenStreetMap contributors"; quán người dùng đề xuất thì không @mobile', async ({ page, request }) => {
  const osmPlace = await findOsmPlace(request);
  test.skip(!osmPlace, 'Môi trường chưa nạp quán nguồn OSM (Lovespot.Tools import-places).');

  await page.goto(`/#place/${osmPlace}`);
  const credit = page.getByLabel('Nguồn dữ liệu');
  await expect(credit).toHaveText('Dữ liệu quán: © OpenStreetMap contributors');
  await expect(credit.getByRole('link', { name: 'OpenStreetMap' })).toHaveAttribute('href', OSM_COPYRIGHT);

  const member = await createMember(request, 'osm-none');
  const categories = await call<{ id: number }[]>(request, 'GET', '/api/categories');
  const userPlace = await createPlace(request, member, { name: `Không OSM ${Date.now().toString(36)}`, categoryId: categories[0].id });
  await page.goto(`/#place/${userPlace}`);
  await expect(page.getByRole('heading', { level: 1 })).toContainText('Không OSM');
  await expect(page.getByLabel('Nguồn dữ liệu')).toHaveCount(0);
});
