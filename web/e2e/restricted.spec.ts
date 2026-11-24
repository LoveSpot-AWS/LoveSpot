import { test, expect, createMember, call, signInAs, staffToken, type Account } from './fixtures';
import type { APIRequestContext } from '@playwright/test';

/** UC-MOD-06, BR-MOD-09, BR-MOD-13, BR-MOD-16: màn hình giới hạn và kháng nghị. */

async function violation(request: APIRequestContext, action: 'suspend' | 'ban'): Promise<number> {
  const types = await call<{ id: number; defaultAction: string }[]>(
    request, 'GET', '/api/admin/violation-types', await staffToken(request)
  );
  return (types.find((t) => t.defaultAction === action) ?? types[0]).id;
}

async function sanction(request: APIRequestContext, member: Account, type: 'suspend' | 'ban', reason: string): Promise<string> {
  // BR-MOD-21: Staff chỉ xử phạt qua báo cáo; dựng dữ liệu thì Admin xử phạt trực tiếp.
  const token = await staffToken(request, 'admin');
  const body = type === 'ban'
    ? { violationTypeId: await violation(request, 'ban'), type, reason }
    : { violationTypeId: await violation(request, 'suspend'), type, durationDays: 7, reason };
  return (await call<{ id: string }>(request, 'POST', `/api/admin/users/${member.id}/sanctions`, token, body)).id;
}

test('bị khóa có thời hạn: chỉ thấy màn hình giới hạn, kháng nghị tối đa 3 lần, thấy phản hồi @mobile', async ({ page, request }) => {
  const member = await createMember(request, 'suspended');
  await sanction(request, member, 'suspend', 'Gửi tin quấy rối nhiều lần');
  await signInAs(page, member);

  // Mọi route đều chỉ ra màn hình giới hạn.
  for (const path of ['/', '/#places', '/#profile']) {
    await page.goto(path);
    await expect(page.getByRole('heading', { name: 'Tài khoản đang bị khóa có thời hạn' })).toBeVisible();
  }
  await expect(page.getByText('Gửi tin quấy rối nhiều lần').first()).toBeVisible();
  await expect(page.getByText('Kháng nghị do Staff xét. Đã dùng 0/3 lần, còn 3 lần.')).toBeVisible();

  const staff = await staffToken(request);
  for (let i = 1; i <= 3; i++) {
    await page.getByLabel('Nội dung kháng nghị').fill(`Kháng nghị lần ${i}`);
    await page.getByRole('button', { name: 'Gửi kháng nghị' }).click();
    await expect(page.getByText('Đang chờ xử lý')).toBeVisible();
    await expect(page.getByLabel('Nội dung kháng nghị')).toHaveCount(0);

    const appeals = await call<{ id: string; status: string }[]>(request, 'GET', '/api/me/appeals', member.token);
    const pending = appeals.find((a) => a.status === 'pending')!;
    await call(request, 'POST', `/api/admin/appeals/${pending.id}/reject`, staff, { response: `Từ chối lần ${i}` });
    await page.reload();
    await expect(page.getByText(`Từ chối lần ${i}`)).toBeVisible();
  }

  await expect(page.getByText('Đã kháng nghị đủ 3 lần cho xử phạt này.')).toBeVisible();
  await expect(page.getByLabel('Nội dung kháng nghị')).toHaveCount(0);
  await expect(page.getByText('MOD_APPEAL_LIMIT')).toHaveCount(0);
});

test('bị ban vĩnh viễn: kháng nghị do Admin xét', async ({ page, request }) => {
  const member = await createMember(request, 'banned');
  await sanction(request, member, 'ban', 'Lừa đảo khi đặt cọc');
  await signInAs(page, member);
  await page.goto('/');

  await expect(page.getByRole('heading', { name: 'Tài khoản bị khóa vĩnh viễn' })).toBeVisible();
  await expect(page.getByText('Vĩnh viễn', { exact: true })).toBeVisible();
  await expect(page.getByText(/Kháng nghị do Admin xét/)).toBeVisible();
});

test('bị khóa khi đang dùng: lần gọi API kế tiếp chuyển sang màn hình giới hạn', async ({ page, request }) => {
  const member = await createMember(request, 'midsession');
  await signInAs(page, member);
  await page.goto('/#places');
  await expect(page.getByRole('heading', { name: 'Bản đồ điểm hẹn' })).toBeVisible();

  await sanction(request, member, 'suspend', 'Spam bình luận');
  await page.getByRole('button', { name: 'Hồ Sơ', exact: true }).first().click();

  await expect(page.getByRole('heading', { name: 'Tài khoản đang bị khóa có thời hạn' })).toBeVisible();
});

test('đăng xuất từ màn hình giới hạn', async ({ page, request }) => {
  const member = await createMember(request, 'logout');
  await sanction(request, member, 'suspend', 'Spam');
  await signInAs(page, member);
  await page.goto('/');
  await page.getByRole('button', { name: 'Đăng xuất' }).click();
  await expect(page.getByRole('heading', { name: /bị khóa/ })).toHaveCount(0);
});
