# Việc còn treo

Việc đã quyết nhưng chưa làm, chờ một giai đoạn hoặc module khác. Làm xong thì xóa dòng tương ứng.

## Khi làm FE (sau khi xong 10 module backend)

- [ ] `web/` và `admin/`: đăng nhập thử gửi `{sub, email}` tới `POST /api/dev/token` (ví dụ `dev-admin`, `dev-staff`, một member thử) thay cho `{userId, role}`.
- [ ] Vai trò và trạng thái đọc từ `GET /api/me` (web) và `GET /api/admin/me` (admin), không đọc từ token.
- [ ] Web người dùng: sau mỗi lần đăng nhập gọi `POST /api/me/sign-in`; `profileCompleted: false` thì chuyển tới màn hình hoàn tất hồ sơ (`POST /api/me/profile`).
- [ ] Xử lý mã lỗi 403 theo `code`: `ACC_PROFILE_REQUIRED` (hoàn tất hồ sơ), `ACC_DEACTIVATED` (đăng nhập lại để mở), `ACC_RESTRICTED` (màn hình giới hạn, BR-MOD-09).

## Khi gắn Cognito

- [ ] Chốt chỉ nhận **access token**: kiểm tra `token_use = access` và `client_id` khớp `Auth:Audience`.
- [ ] Đọc email qua `/oauth2/userInfo` (access token không có claim email): thay `TokenClaimsIdentityProvider` bằng bản gọi userInfo, giữ interface `IExternalIdentityProvider`.
- [ ] Đặt `Auth__Mode=Cognito`, `Auth__Authority`, `Auth__Audience` trên môi trường AWS.

## Khi có module Notifications (làm cùng Relationships)

- [ ] Tự khóa tài khoản mà hủy đơn đặt chỗ sắp tới (UC-ACC-06) thì gửi thông báo `booking_update` cho Shop của từng đơn.
- [ ] BR-PLC-10: Staff duyệt hoặc từ chối địa điểm đề xuất thì gửi `place_review_result` (target `place`) cho người đề xuất
  (`PlaceProposalService.ApproveAsync`, `RejectAsync`).
- [ ] BR-PLC-10: Admin duyệt hoặc từ chối đơn Shop thì gửi `shop_review_result` (target `shop`) cho tài khoản Shop
  (`ShopService.ApproveAsync`, `RejectAsync`).

## Khi làm module AiPlans

- [ ] BR-AI-11: tài khoản Shop không dùng AI và không có gói; chặn ở mọi API của AiPlans bằng mã lỗi riêng
  (đề xuất `AI_SHOP_NOT_ALLOWED`), trước bước kiểm tra hạn mức (BR-AI-02).

## Khi có module Admin

- [ ] Admin đặt `accounts.policy_version` trong `system_settings` (môi trường thật chưa có; hoàn tất hồ sơ trả `SYS_SETTING_MISSING`).
- [ ] Admin tạo tài khoản Staff trên web quản trị (BR-ADM-01). Admin đầu tiên tạo bằng SQL.
