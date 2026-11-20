import { test, expect, createMember, signInAs, call } from './fixtures';
import type { Page, Request } from '@playwright/test';

/**
 * Màn "Lên Lịch Trình" (UC-AI-01) theo giao diện đã chốt, với các phần giữ lại:
 * - BR-AI-06: Member có "Gợi ý cho cả hai" (gửi forCouple), Guest không có.
 * - BR-AI-19: Guest chọn sở thích có sẵn trong ô thu gọn (gửi interests).
 * - BR-AI-02: không còn dòng lượt AI; gọi quá nhanh thì 429 AI_RATE_LIMITED, web hiện câu dễ hiểu.
 * - BR-AI-15: gợi ý dự phòng thì hiện "Gợi ý cơ bản do AI đang quá tải." (bản giả lập: ghi chú có [ai-fallback]).
 */

const SEARCH = 'Tìm Quán Phù Hợp';

function suggestionRequest(page: Page): Promise<Request> {
  return page.waitForRequest((r) => r.url().includes('/api/ai/place-suggestions') && r.method() === 'POST');
}

async function search(page: Page) {
  const response = page.waitForResponse((r) => r.url().includes('/api/ai/place-suggestions'));
  await page.getByRole('button', { name: SEARCH }).click();
  return response;
}

test('Guest: không có "Gợi ý cho cả hai", không có dòng lượt AI; sở thích có sẵn nằm trong ô thu gọn và được gửi đi', async ({ page }) => {
  await page.goto('/#itinerary');
  await expect(page.getByRole('button', { name: SEARCH })).toBeVisible();
  await expect(page.getByText('Gợi ý cho cả hai')).toHaveCount(0);
  await expect(page.getByText(/lượt AI|còn \d+\/\d+ lượt/)).toHaveCount(0);

  const toggle = page.getByRole('button', { name: /Chọn sở thích có sẵn/ });
  await expect(toggle).toHaveAttribute('aria-expanded', 'false');
  await toggle.click();
  const chip = page.locator('button[aria-pressed]').first();
  await expect(chip).toBeVisible();
  const interest = (await chip.textContent())!.trim();
  await chip.click();
  await expect(chip).toHaveAttribute('aria-pressed', 'true');
  await expect(toggle).toContainText('(đã chọn 1)');

  const sent = suggestionRequest(page);
  await page.getByRole('button', { name: SEARCH }).click();
  const body = (await sent).postDataJSON();
  expect(body.interests).toEqual([interest]);
  expect(body.forCouple).toBe(false);
});

test('Member trong Couple bật "Gợi ý cho cả hai" thì gửi forCouple và nhận kết quả (BR-AI-06)', async ({ page, request }) => {
  const a = await createMember(request, 'ai-couple-a');
  const b = await createMember(request, 'ai-couple-b', true);
  await call(request, 'POST', '/api/matching/swipes', a.token, { toUserId: b.id, action: 'like' });
  await call(request, 'POST', '/api/matching/swipes', b.token, { toUserId: a.id, action: 'like' });
  const invite = await call<{ id: string }>(request, 'POST', '/api/couples/invitations', a.token, { userId: b.id });
  await call(request, 'POST', `/api/couples/invitations/${invite.id}/accept`, b.token);

  await signInAs(page, a);
  await page.goto('/#itinerary');
  await expect(page.getByRole('button', { name: /Chọn sở thích có sẵn/ })).toHaveCount(0);
  const both = page.getByRole('checkbox', { name: /Gợi ý cho cả hai/ });
  await expect(both).not.toBeChecked();
  await both.check();

  const sent = suggestionRequest(page);
  const response = await search(page);
  expect((await sent).postDataJSON().forCouple).toBe(true);
  expect(response.status()).toBe(200);
});

test('Member: gợi ý dự phòng hiện câu báo; gọi quá 5 lần trong 1 phút thì hiện câu giới hạn tốc độ (BR-AI-15, BR-AI-02)', async ({
  page,
  request
}) => {
  const member = await createMember(request, 'ai-rate');
  await signInAs(page, member);
  await page.goto('/#itinerary');
  const note = page.locator('textarea').first();

  await note.fill('thử [ai-fallback]');
  expect((await search(page)).status()).toBe(200);
  await expect(page.getByTestId('ai-fallback-notice')).toHaveText('Gợi ý cơ bản do AI đang quá tải.');

  // Dự phòng vì chưa có mô hình (llm_unavailable): vẫn có kết quả nhưng không báo quá tải (quyết định 20/11/2026).
  await note.fill('thử [ai-no-llm]');
  expect((await search(page)).status()).toBe(200);
  await expect(page.getByTestId('ai-fallback-notice')).toHaveCount(0);

  await note.fill('');
  for (let i = 0; i < 3; i++) {
    expect((await search(page)).status()).toBe(200);
  }
  await expect(page.getByTestId('ai-fallback-notice')).toHaveCount(0);

  expect((await search(page)).status()).toBe(429);
  await expect(page.getByText('Bạn thao tác quá nhanh, thử lại sau ít phút.')).toBeVisible();
  await expect(page.getByText(/AI_RATE_LIMITED/)).toHaveCount(0);
});
