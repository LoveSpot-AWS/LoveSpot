import { test, expect, createMember, call, staffToken, authMode, type Account } from './fixtures';
import type { Locator, Page } from '@playwright/test';

/**
 * Web quản trị, màn Báo cáo và xử phạt (UC-MOD-02..05), Kháng nghị (UC-MOD-07): Staff xử lý báo cáo kèm khóa có thời hạn,
 * từ chối (bắt buộc lý do) rồi chấp nhận kháng nghị; kháng nghị ban vĩnh viễn chỉ Admin xử lý; Staff không chọn được ban và
 * không thấy danh mục loại lỗi.
 * Đặt SCREENSHOT_DIR thì lưu ảnh chụp màn hình vào thư mục đó.
 */

const ADMIN = process.env.E2E_BASE_URL ? `${process.env.E2E_BASE_URL.replace(/\/$/, '')}/admin/` : 'http://localhost:4175/admin/';
const SHOTS = process.env.SCREENSHOT_DIR;

let reporter: Account;
let offender: Account;
let banned: Account;
let run: string;

type Violation = { id: number; name: string; defaultAction: string };

test.beforeAll(async ({ request }) => {
  test.skip((await authMode(request)) !== 'dev', 'Đăng nhập thử web quản trị chỉ có ở môi trường Dev.');
  run = Date.now().toString(36);
  reporter = await createMember(request, 'adm-mod-rep');
  offender = await createMember(request, 'adm-mod-off');
  banned = await createMember(request, 'adm-mod-ban');
  const staff = await staffToken(request);
  const admin = await staffToken(request, 'admin');
  // Staff không xử phạt trực tiếp (BR-MOD-21).
  const direct = await request.post(`/api/admin/users/${banned.id}/sanctions`, {
    headers: { Authorization: `Bearer ${staff}` },
    data: { violationTypeId: 1, type: 'warning', reason: 'x' }
  });
  expect(direct.status()).toBe(403);
  expect((await direct.json()).code).toBe('MOD_REPORT_REQUIRED');
  const violations = await call<Violation[]>(request, 'GET', '/api/admin/violation-types', staff);
  const byAction = (a: string) => violations.find((v) => v.defaultAction === a)!.id;

  // Một lần vi phạm trước đó (BR-MOD-06; Admin phạt trực tiếp, Staff thì không được, BR-MOD-21), rồi bị báo cáo.
  await call(request, 'POST', `/api/admin/users/${offender.id}/sanctions`, admin, {
    violationTypeId: byAction('warning'), type: 'warning', reason: 'Cảnh cáo lần trước'
  });
  await call(request, 'POST', '/api/reports', reporter.token, { targetType: 'user', targetId: offender.id, reason: `Quấy rối E2E ${run}` });

  // Người bị ban vĩnh viễn gửi kháng nghị.
  const ban = await call<{ id: string }>(request, 'POST', `/api/admin/users/${banned.id}/sanctions`, admin, {
    violationTypeId: byAction('ban'), type: 'ban', reason: `Lừa đảo E2E ${run}`
  });
  await call(request, 'POST', `/api/me/sanctions/${ban.id}/appeals`, banned.token, { content: `Xin gỡ ban E2E ${run}` });
});

async function devSignIn(page: Page, sub: string, email: string) {
  await page.goto(ADMIN);
  const form = page.getByRole('form', { name: 'Đăng nhập thử' });
  await form.getByLabel('Sub').fill(sub);
  await form.getByLabel('Email').fill(email);
  await form.getByRole('button', { name: 'Đăng nhập thử' }).click();
  await expect(page.getByRole('navigation')).toBeVisible();
}

/** Hàng đợi xếp cũ trước: lật trang tới khi thấy dòng cần tìm. */
async function findRow(page: Page, rows: Locator, text: string): Promise<Locator> {
  const label = page.locator('.pager span');
  for (let i = 0; i < 50; i++) {
    // Thanh trang chỉ hiện khi dữ liệu đã tải xong.
    await expect(label).toBeVisible();
    const row = rows.filter({ hasText: text });
    if ((await row.count()) > 0) return row.first();
    const next = page.getByRole('button', { name: 'Trang sau' });
    if (await next.isDisabled()) break;
    const current = await label.textContent();
    await next.click();
    await expect(label).not.toHaveText(current!);
  }
  throw new Error(`Không thấy dòng có "${text}"`);
}

async function shot(page: Page, name: string) {
  if (SHOTS) await page.screenshot({ path: `${SHOTS}/${name}.png`, fullPage: true });
}

test('Staff xử lý báo cáo kèm khóa có thời hạn; từ chối rồi chấp nhận kháng nghị; kháng nghị ban chỉ Admin', async ({ page, request }) => {
  await devSignIn(page, 'dev-staff', 'staff@lovespot.local');
  await page.getByRole('link', { name: 'Báo cáo, xử phạt' }).click();
  await expect(page.getByRole('heading', { name: 'Báo cáo, xử phạt' })).toBeVisible();
  // Danh mục loại lỗi chỉ Admin thấy (BR-MOD-15).
  await expect(page.getByRole('heading', { name: /Loại lỗi/ })).toHaveCount(0);
  await page.getByLabel('Đối tượng').selectOption('user');
  await shot(page, '01-bao-cao-danh-sach');

  const row = await findRow(page, page.getByTestId('report-row'), `Quấy rối E2E ${run}`);
  await row.getByRole('button', { name: /^Xử lý báo cáo:/ }).click();
  await expect(page.getByRole('heading', { name: `Người vi phạm: ${offender.name}` })).toBeVisible();
  await expect(page.getByTestId('violation-count')).toHaveText('1 lần vi phạm trước đó');
  await expect(page.getByTestId('sanction-row')).toHaveCount(1);

  const form = page.getByRole('form', { name: 'Xử lý báo cáo' });
  await form.getByLabel(`Xử phạt ${offender.name}`).check();
  // Staff không chọn được ban vĩnh viễn (BR-MOD-03).
  await expect(form.getByRole('option', { name: /Ban vĩnh viễn/ })).toBeDisabled();
  // BR-MOD-15: "Quấy rối" mặc định khóa có thời hạn; chọn loại lỗi thì mức xử phạt được chọn sẵn.
  const violation = form.getByLabel('Loại lỗi');
  const options = await violation.locator('option').allTextContents();
  await violation.selectOption({ label: options.find((o) => o.startsWith('Quấy rối'))! });
  await expect(form.getByLabel('Mức xử phạt')).toHaveValue('suspend');
  await form.getByLabel('Số ngày khóa (1–365)').fill('3');
  await form.getByLabel(/Lý do xử phạt/).fill('Nhắn tin quấy rối nhiều lần');
  const resolve = form.getByRole('button', { name: 'Xử lý báo cáo' });
  await expect(resolve).toBeDisabled();
  await form.getByLabel(/Ghi chú kết quả/).fill('Đã xác minh, xử lý theo quy định');
  await shot(page, '02-bao-cao-xu-ly');
  await resolve.click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã xử lý báo cáo.' })).toBeVisible();
  await expect(page.getByRole('heading', { name: /Đã xử lý$/ })).toBeVisible();
  await expect(page.getByTestId('sanction-row')).toHaveCount(2);
  await expect(page.getByTestId('sanction-row').filter({ hasText: 'Khóa có thời hạn' })).toContainText('Đang hiệu lực');
  await shot(page, '03-bao-cao-da-xu-ly');

  // Gỡ cảnh cáo cũ: bắt buộc chọn loại gỡ và nhập lý do (BR-MOD-07).
  const warnRow = page.getByTestId('sanction-row').filter({ hasText: 'Cảnh cáo lần trước' });
  await warnRow.getByRole('button', { name: 'Gỡ xử phạt' }).click();
  const liftForm = page.getByRole('form', { name: 'Gỡ xử phạt' });
  await liftForm.getByLabel(/Lý do gỡ/).fill('Đã nhắc nhở, không tái phạm');
  await expect(liftForm.getByRole('button', { name: 'Xác nhận gỡ' })).toBeDisabled();
  await liftForm.getByLabel(/^Gỡ sớm/).check();
  await shot(page, '03b-go-xu-phat');
  await liftForm.getByRole('button', { name: 'Xác nhận gỡ' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã gỡ xử phạt.' })).toBeVisible();
  await expect(warnRow).toContainText('Gỡ sớm');
  await expect(warnRow).toContainText('vẫn tính vào số lần vi phạm');

  // Người bị khóa kháng nghị (BR-MOD-09).
  const sanctions = await call<{ id: string; type: string }[]>(request, 'GET', '/api/me/sanctions', offender.token);
  const suspend = sanctions.find((s) => s.type === 'suspend')!;
  await call(request, 'POST', `/api/me/sanctions/${suspend.id}/appeals`, offender.token, { content: `Tôi xin lỗi E2E ${run}` });

  await page.getByRole('link', { name: 'Kháng nghị' }).click();
  const appealRows = page.getByTestId('appeal-row');
  let appeal = await findRow(page, appealRows, `Tôi xin lỗi E2E ${run}`);
  await expect(appeal).toContainText('Lần kháng nghị 1/3');
  await expect(appeal).toContainText('Bị khóa có thời hạn');
  await appeal.getByRole('button', { name: /Xử lý kháng nghị/ }).click();
  const handle = page.getByRole('form', { name: 'Xử lý kháng nghị' });
  await expect(handle.getByRole('button', { name: 'Từ chối' })).toBeDisabled();
  await handle.getByLabel(/Phản hồi cho người kháng nghị/).fill('Vi phạm rõ ràng');
  await shot(page, '04-khang-nghi-xu-ly');
  await handle.getByRole('button', { name: 'Từ chối' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã từ chối kháng nghị.' })).toBeVisible();
  const mine = await call<{ status: string; response: string }[]>(request, 'GET', '/api/me/appeals', offender.token);
  expect(mine[0]).toMatchObject({ status: 'rejected', response: 'Vi phạm rõ ràng' });

  // Lần 2: chấp nhận, xử phạt được gỡ, tài khoản mở lại.
  await call(request, 'POST', `/api/me/sanctions/${suspend.id}/appeals`, offender.token, { content: `Lần hai E2E ${run}` });
  // Hàng đợi không tự tải lại (token dev chỉ ở bộ nhớ nên không tải lại cả trang): bấm "Tải lại".
  await Promise.all([
    page.waitForResponse((r) => r.url().includes('/api/admin/appeals?') && r.ok()),
    page.getByRole('button', { name: 'Tải lại' }).click(),
  ]);
  appeal = await findRow(page, appealRows, `Lần hai E2E ${run}`);
  await expect(appeal).toContainText('Lần kháng nghị 2/3');
  await appeal.getByRole('button', { name: /Xử lý kháng nghị/ }).click();
  await handle.getByRole('button', { name: 'Chấp nhận, gỡ xử phạt' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã chấp nhận kháng nghị' })).toBeVisible();
  const after = await call<{ id: string; liftedAt: string | null; liftType: string | null }[]>(
    request, 'GET', '/api/me/sanctions', offender.token
  );
  // Kháng nghị được chấp nhận ghi là Xử sai, không tính vào số lần vi phạm (BR-MOD-07).
  expect(after.find((s) => s.id === suspend.id)).toMatchObject({ liftType: 'wrong_decision' });
  expect(after.find((s) => s.id === suspend.id)!.liftedAt).not.toBeNull();

  // Kháng nghị ban vĩnh viễn: Staff chỉ xem (BR-MOD-10).
  const banRow = await findRow(page, appealRows, `Xin gỡ ban E2E ${run}`);
  await expect(banRow).toContainText('Chỉ Admin xử lý (ban vĩnh viễn)');
  await expect(banRow.getByRole('button')).toHaveCount(0);
  await shot(page, '05-khang-nghi-danh-sach');
});

test('Admin xử lý kháng nghị ban và thấy danh mục loại lỗi', async ({ page }) => {
  await devSignIn(page, 'dev-admin', 'admin@lovespot.local');
  await page.getByRole('link', { name: 'Kháng nghị' }).click();
  const banRow = await findRow(page, page.getByTestId('appeal-row'), `Xin gỡ ban E2E ${run}`);
  await banRow.getByRole('button', { name: /Xử lý kháng nghị/ }).click();
  const handle = page.getByRole('form', { name: 'Xử lý kháng nghị' });
  await handle.getByLabel(/Phản hồi cho người kháng nghị/).fill('Bằng chứng lừa đảo rõ ràng');
  await handle.getByRole('button', { name: 'Từ chối' }).click();
  await expect(page.getByRole('status').filter({ hasText: 'Đã từ chối kháng nghị.' })).toBeVisible();

  await page.getByRole('link', { name: 'Báo cáo, xử phạt' }).click();
  await expect(page.getByRole('heading', { name: 'Loại lỗi (chỉ Admin sửa)' })).toBeVisible();
  await expect(page.getByRole('table', { name: 'Danh mục loại lỗi' }).getByRole('row')).not.toHaveCount(1);
  await shot(page, '06-loai-loi-admin');
});
