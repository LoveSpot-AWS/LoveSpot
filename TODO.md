# Việc còn treo

Việc đã quyết nhưng chưa làm, chờ một giai đoạn hoặc module khác. Làm xong thì xóa dòng tương ứng.

## Khi làm FE (sau khi xong 10 module backend)

- [ ] `web/` và `admin/`: đăng nhập thử gửi `{sub, email}` tới `POST /api/dev/token` (ví dụ `dev-admin`, `dev-staff`, một member thử) thay cho `{userId, role}`.
- [ ] Vai trò và trạng thái đọc từ `GET /api/me` (web) và `GET /api/admin/me` (admin), không đọc từ token.
- [ ] Web người dùng: sau mỗi lần đăng nhập gọi `POST /api/me/sign-in`; `profileCompleted: false` thì chuyển tới màn hình hoàn tất hồ sơ (`POST /api/me/profile`).
- [ ] Xử lý mã lỗi 403 theo `code`: `ACC_PROFILE_REQUIRED` (hoàn tất hồ sơ), `ACC_DEACTIVATED` (đăng nhập lại để mở), `ACC_RESTRICTED` (màn hình giới hạn, BR-MOD-09).

## Triển khai

- [ ] Mọi môi trường đã có cơ sở dữ liệu (Docker của từng người, AWS) chạy lại `backend/db/sql/001_audit_logs.sql`:
  hàm trigger đổi ngày 08/11/2026 để ghi `audit_logs.reason` (lý do hoàn tiền, BR-AI-13). Local của máy dev đã chạy.

## Dịch vụ AI (couple-ai-api)

- [ ] Ứng viên AI so sở thích với tag và danh mục của quán theo tên. Nếu kết quả kém thì cân nhắc thêm bảng ánh xạ sở thích sang tag quán.
- [ ] Đưa `docs/couple-ai-api-contract.md` cho nhóm làm dịch vụ AI; khi dịch vụ chạy thì đặt `Ai__Client=Http`, `Ai__BaseUrl`, `Ai__ApiKey`
  trên AWS. Hiện Development dùng bản giả lập (`Ai:Client = Fake`, không chạy được ở môi trường khác).
- [ ] Bảng `profiles`, `ai_suggestion_results` chưa có trong ERD bản 12 (cấu trúc chưa chốt); làm khi chốt dữ liệu phân tích người dùng.

## Khi chốt cấu trúc open_hours

- [ ] Đặt chỗ: kiểm giờ hẹn nằm trong giờ mở cửa của quán (hiện chỉ kiểm BR-BKG-17).

## Cổng thanh toán

- [ ] Chọn nhà cung cấp (VNPay, MoMo hoặc PayOS) rồi viết bản cài đặt `IPaymentGateway` (tạo link, kiểm chữ ký IPN, tra trạng thái,
  hoàn tiền); chốt định dạng IPN (query string, form hay JSON) ở `POST /api/billing/gateway/ipn`. Đặt `Payments__Gateway` và khóa bí mật
  trên AWS. Hiện Development dùng cổng giả lập (`Payments:Gateway = Fake`, không chạy được ở môi trường khác).

## Khi gắn Cognito

- [ ] Chốt chỉ nhận **access token**: kiểm tra `token_use = access` và `client_id` khớp `Auth:Audience`.
- [ ] Đọc email qua `/oauth2/userInfo` (access token không có claim email): thay `TokenClaimsIdentityProvider` bằng bản gọi userInfo, giữ interface `IExternalIdentityProvider`.
- [ ] Đặt `Auth__Mode=Cognito`, `Auth__Authority`, `Auth__Audience` trên môi trường AWS.

## Khi chốt nơi lưu ảnh (S3)

- [ ] BR-MSG-13: gửi ảnh trong tin nhắn (phase 1 chỉ có chữ).
- [ ] Ảnh bài đăng: hiện nhận URL (tối đa 10), giống đề xuất địa điểm; đổi sang tải lên S3.

## Thông báo

- [ ] Kênh email khi người dùng không mở web: chưa có nhà cung cấp (SES). Gắn vào `Notifier` khi chọn xong.

## Khi làm module Moderation / xóa tài khoản

- [ ] Staff ẩn bài vi phạm (posts.status = hidden); bài bị ẩn không tự khôi phục được (BR-SOC-07, đã kiểm tra ở API khôi phục).
- [ ] BR-MSG-07 (còn Đề xuất): khi xử lý báo cáo tin nhắn, Staff chỉ xem tin bị báo cáo và vài tin trước sau.
- [ ] BR-MAT-16: ban vĩnh viễn hoặc xóa tài khoản thì Couple active kết thúc (`end_reason` = `banned` / `account_deleted`).

## Khi có module Admin

- [ ] Admin đặt `accounts.policy_version` trong `system_settings` (môi trường thật chưa có; hoàn tất hồ sơ trả `SYS_SETTING_MISSING`).
- [ ] Admin tạo tài khoản Staff trên web quản trị (BR-ADM-01). Admin đầu tiên tạo bằng SQL.

## Nếu thêm CHECK cho cột enum

- [ ] Các cột enum (lưu varchar snake_case) hiện không có CHECK trong database, ví dụ `notifications.type`.
  Nếu quyết định thêm thì làm chung cho mọi bảng trong một migration (sinh từ enum C#), không thêm lẻ từng cột.
