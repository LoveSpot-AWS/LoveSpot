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
