import { readFileSync } from 'node:fs';
import { test, expect, call, signInAs, tokenFor, uniqueEmail } from './fixtures';

/**
 * Trang điều khoản và chính sách dữ liệu #chinh-sach (BR-ACC-02, staging-1): xem được khi chưa đăng nhập, có link ở chân trang,
 * chữ khớp NGUYÊN VĂN docs/policy/chinh-sach-staging-1.md (chỉ bỏ cú pháp markdown), đọc được cả khi đang ở bước hoàn tất hồ sơ.
 */

const SOURCE = readFileSync(new URL('../../docs/policy/chinh-sach-staging-1.md', import.meta.url), 'utf8');

/** Các đoạn chữ của file .md, bỏ cú pháp markdown (#, -, **, ô bảng); bảng thì mỗi ô một đoạn. */
function sourceFragments(md: string): string[] {
  const out: string[] = [];
  for (const raw of md.split(/\r?\n/)) {
    const line = raw.trim();
    if (!line || /^\|\s*-+/.test(line)) continue;
    const parts = line.startsWith('|') ? line.split('|').map((c) => c.trim()).filter(Boolean) : [line];
    for (const p of parts) out.push(p.replace(/^#+\s*/, '').replace(/^-\s+/, '').replace(/\*\*/g, ''));
  }
  return out;
}

const squash = (s: string) => s.replace(/\s+/g, ' ').trim();

test('Guest mở trang chính sách từ chân trang; chữ khớp nguyên văn file chính sách staging-1 @mobile', async ({ page }) => {
  await page.goto('/');
  const link = page.getByRole('contentinfo').getByRole('link', { name: 'Điều Khoản và Chính Sách' });
  await expect(link).toHaveAttribute('href', '#chinh-sach');
  await link.click();
  await expect(page).toHaveURL(/#chinh-sach$/);

  const article = page.getByTestId('policy-page');
  await expect(article.getByRole('heading', { level: 1 })).toHaveText(
    'Điều khoản sử dụng và Chính sách dữ liệu – Lovespot (bản thử nghiệm)'
  );
  const text = squash(await article.innerText());
  const fragments = sourceFragments(SOURCE);
  expect(fragments.length).toBeGreaterThan(30);
  for (const f of fragments) {
    expect(text, `Trang thiếu đoạn: ${f}`).toContain(squash(f));
  }
  // Chỗ email liên hệ chưa có trong file nguồn: giữ nguyên dấu giữ chỗ.
  await expect(article).toContainText('gửi email tới <EMAIL_LIEN_HE>.');
});

test('Mở thẳng #chinh-sach khi chưa đăng nhập: có trang chính sách, không chuyển sang đăng nhập; Quay lại về trang chủ', async ({ page }) => {
  await page.goto('/#chinh-sach');
  await expect(page.getByTestId('policy-page')).toBeVisible();
  await expect(page.getByText('Phiên bản: staging-1 · Áp dụng từ: 23/11/2026')).toBeVisible();
  await page.getByRole('button', { name: 'Quay lại' }).click();
  await expect(page.getByTestId('policy-page')).toHaveCount(0);
});

test('Đang ở bước hoàn tất hồ sơ: có link "Đọc toàn văn"; #chinh-sach vẫn mở được trang chính sách', async ({ page, request }) => {
  const email = uniqueEmail('policy-onboarding');
  const token = await tokenFor(request, email);
  const signIn = await call<{ profileCompleted?: boolean }>(request, 'POST', '/api/me/sign-in', token);
  expect(signIn.profileCompleted ?? false).toBe(false);
  await signInAs(page, { token, email, id: '', name: '' });

  await page.goto('/');
  await expect(page.getByText('Hoàn tất hồ sơ của bạn')).toBeVisible();
  const read = page.getByRole('link', { name: /Đọc toàn văn/ });
  await expect(read).toBeVisible();
  await expect(read).toHaveAttribute('target', '_blank');

  await page.goto('/#chinh-sach');
  await expect(page.getByTestId('policy-page')).toBeVisible();
  await expect(page.getByText('Hoàn tất hồ sơ của bạn')).toHaveCount(0);
});
