import { test, expect, createMember, createPlace, call } from './fixtures';

/** BR-PLC-22: góc bản đồ ghi "© OpenStreetMap contributors" (ODbL), có link tới trang bản quyền của OSM. */

test('bản đồ địa điểm và bản đồ trong chi tiết quán ghi nguồn OpenStreetMap @mobile', async ({ page, request }) => {
  const member = await createMember(request, 'osm-attr');
  const categories = await call<{ id: number }[]>(request, 'GET', '/api/categories');
  const placeId = await createPlace(request, member, { name: `OSM ${Date.now().toString(36)}`, categoryId: categories[0].id });

  for (const path of ['/#places', `/#place/${placeId}`]) {
    await page.goto(path);
    const attribution = page.locator('.leaflet-control-attribution').first();
    await expect(attribution).toContainText('© OpenStreetMap contributors');
    // Điện thoại: #places mặc định hiện danh sách, bản đồ ẩn nên tìm link theo CSS thay vì theo role.
    await expect(attribution.locator('a[href="https://www.openstreetmap.org/copyright"]')).toHaveText('OpenStreetMap');
  }
});
