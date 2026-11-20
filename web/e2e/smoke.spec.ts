import { test, expect, createMember, authMode, demoCode } from './fixtures';

test.describe('Khởi động và đăng nhập', () => {
  test('trang chủ mở được, không gọi đăng nhập Demo tự động @mobile', async ({ page }) => {
    const tokenCalls: string[] = [];
    page.on('request', (r) => {
      if (/\/api\/(demo|dev)\/token/.test(r.url())) tokenCalls.push(r.url());
    });
    await page.goto('/');
    // Giao diện đã chốt (1ecefd4): logo là trái tim, không có chữ thương hiệu.
    await expect(page.getByRole('button', { name: 'Về trang chủ' })).toBeVisible();
    await page.waitForLoadState('networkidle');
    expect(tokenCalls).toEqual([]);
  });

  test('trang chủ: quán nổi bật lấy từ API (BR-PLC-20), bấm mở chi tiết; tên Lovespot ở tiêu đề và chân trang', async ({ page, request }) => {
    const featured = (await (await request.get('/api/places/featured?limit=8')).json()) as { name: string }[];
    expect(featured.length).toBeGreaterThan(0);
    await page.goto('/');
    await expect(page).toHaveTitle(/^Lovespot/);
    await expect(page.locator('footer')).toContainText('© 2026 Lovespot');
    await expect(page.locator('footer')).not.toContainText('Couple Assistant');
    // Không còn tên cũ, không còn số quán cố định.
    await expect(page.locator('body')).not.toContainText('Couple Assistant');
    await expect(page.getByRole('button', { name: /Xem Toàn Bộ Quán/ })).toBeVisible();
    await expect(page.locator('body')).not.toContainText('853');
    const cards = page.getByRole('button', { name: /^Xem quán / });
    await expect(cards).toHaveCount(Math.min(4, featured.length));
    for (const [i, place] of featured.slice(0, 4).entries()) {
      await expect(cards.nth(i)).toHaveAccessibleName(`Xem quán ${place.name}`);
    }
    await page.goto('/#auth');
    await expect(page.locator('body')).toContainText('Lovespot');
    await expect(page.locator('body')).not.toContainText('Couple Assistant');
    await page.goto('/');
    await expect(cards.first()).toBeVisible();
    await cards.first().scrollIntoViewIfNeeded();
    await cards.first().click();
    await expect(page.getByRole('heading', { name: featured[0].name }).first()).toBeVisible();
  });

  test('đăng nhập bằng form rồi vào trang hồ sơ', async ({ page, request }) => {
    const member = await createMember(request, 'login');
    const mode = await authMode(request);
    await page.goto('/#login');
    await page.getByLabel('Địa chỉ Email').fill(member.email);
    if (mode === 'demo') {
      await page.getByLabel('Mã truy cập').fill(demoCode());
      await expect(page.getByLabel('Mã truy cập')).toHaveAttribute('autocomplete', 'off');
    }
    await page.getByRole('button', { name: 'Đăng Nhập', exact: true }).last().click();
    await expect(page.getByText(member.name).first()).toBeVisible();
  });
});
