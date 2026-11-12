# Việc còn treo

Việc đã quyết nhưng chưa làm, chờ một giai đoạn hoặc module khác. Làm xong thì xóa dòng tương ứng.

## Khi làm FE (sau khi xong 10 module backend)

- [ ] `web/` và `admin/`: đăng nhập thử gửi `{sub, email}` tới `POST /api/dev/token` (ví dụ `dev-admin`, `dev-staff`, một member thử) thay cho `{userId, role}`.
- [ ] Vai trò và trạng thái đọc từ `GET /api/me` (web) và `GET /api/admin/me` (admin), không đọc từ token.
- [ ] Web người dùng: sau mỗi lần đăng nhập gọi `POST /api/me/sign-in`; `profileCompleted: false` thì chuyển tới màn hình hoàn tất hồ sơ (`POST /api/me/profile`).
- [ ] Xử lý mã lỗi 403 theo `code`: `ACC_PROFILE_REQUIRED` (hoàn tất hồ sơ), `ACC_DEACTIVATED` (đăng nhập lại để mở), `ACC_RESTRICTED` (màn hình giới hạn, BR-MOD-09),
  `ACC_CONSENT_REQUIRED` (màn hình đồng ý chính sách, BR-ADM-15), `ACC_DISABLED` (Staff bị vô hiệu, BR-ADM-13).
- [ ] Sign-in trả `consentRequired`, `policyVersion`: hiện màn hình đồng ý rồi gọi `POST /api/me/consents`.
- [ ] Web quản trị: khôi phục từ nhật ký theo luồng xem trước → chọn cách xử lý từng xung đột → nhập lý do → khôi phục (gửi `planVersion`);
  gặp `ADM_RESTORE_STALE` thì xem trước lại.

## Triển khai

- [ ] Mọi môi trường đã có cơ sở dữ liệu (Docker của từng người, AWS) chạy lại `backend/db/sql/001_audit_logs.sql`:
  hàm trigger đổi ngày 08/11/2026 để ghi `audit_logs.reason` (lý do hoàn tiền, BR-AI-13) và ngày 11/11/2026 để ghi
  `action = restore`, `restored_from_log_id` khi khôi phục từ nhật ký (BR-ADM-06). Local của máy dev đã chạy cả hai lần.
- [ ] Admin đầu tiên của môi trường thật do đội vận hành tạo trực tiếp (BR-ADM-13): tạo user ở Cognito, rồi thêm dòng `users`
  (`role = admin`, `cognito_sub` lấy từ Cognito) bằng SQL.
- [ ] Đặt `Security__IdentifierHashKey` (tối thiểu 32 ký tự, giữ trong Secrets Manager, không đổi sau khi dùng) trên mọi môi trường thật:
  thiếu khóa thì hoàn tất hồ sơ, tạo tài khoản Shop trả lỗi cấu hình (BR-ACC-19). Đổi khóa làm mất tác dụng các bản băm đã lưu.
- [ ] Đặt `accounts.policy_version` trên môi trường thật bằng `PUT /api/admin/settings/accounts.policy_version` (chưa có dòng thì tạo mới);
  trước khi đặt, hoàn tất hồ sơ trả `SYS_SETTING_MISSING`.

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
- [ ] Viết bản Cognito của `IIdentityAdmin` (AdminCreateUser gửi mật khẩu tạm, AdminDisableUser, AdminEnableUser, AdminDeleteUser),
  cấp quyền IAM tương ứng cho API, đặt `Identity__Admin=Cognito` và user pool id. Hiện Development dùng bản giả
  (`Identity:Admin = Fake`, không chạy được ở môi trường khác); chưa cấu hình thì tạo Staff báo lỗi.

## Khi chốt nơi lưu ảnh (S3)

- [ ] BR-MSG-13: gửi ảnh trong tin nhắn (phase 1 chỉ có chữ).
- [ ] Ảnh bài đăng: hiện nhận URL (tối đa 10), giống đề xuất địa điểm; đổi sang tải lên S3.

## Thông báo

- [ ] Kênh email khi người dùng không mở web: chưa có nhà cung cấp (SES). Gắn vào `Notifier` khi chọn xong.

## Quản trị danh mục

- [ ] API quản trị danh mục địa điểm, tag địa điểm, sở thích (thêm, sửa, ngừng dùng). Loại reaction đã có (BR-SOC-14).

## Nếu thêm CHECK cho cột enum

- [ ] Các cột enum (lưu varchar snake_case) hiện không có CHECK trong database, ví dụ `notifications.type`.
  Nếu quyết định thêm thì làm chung cho mọi bảng trong một migration (sinh từ enum C#), không thêm lẻ từng cột.

## Phần C – testing backend (tạm dừng 12/11/2026, làm tiếp sau khi deploy staging)

- [x] Khung `backend/tests/Lovespot.IntegrationTests`: API chạy trong tiến trình test (WebApplicationFactory) trên PostgreSQL thật; mỗi lần
  chạy xóa và dựng lại schema của `lovespot_test`, chạy migration, `001`, `002`, `dev_seed.sql`; chỉ chạy trên database tên `*_test`;
  chuỗi kết nối qua biến môi trường `LOVESPOT_TEST_DB`. Test đầu: mọi endpoint khai báo quyền, ma trận phân quyền 10 kiểu tài khoản.
- [ ] **Chưa chạy lần nào**: máy dev chưa có database `lovespot_test` (cần `CREATE DATABASE lovespot_test OWNER lovespot;` bằng tài khoản
  postgres). Project chưa có trong `Lovespot.slnx` để `dotnet test` toàn bộ vẫn chạy được; thêm lại khi có database và test đạt.
- [ ] Test vai trò ở Business bằng dữ liệu hợp lệ (Staff, Admin, Shop gọi chức năng Member).
- [ ] Chuyển script e2e chạy tay của từng module thành integration test, tên test ghi mã BR (bảng truy vết đang có 109 BR chưa có test).
- [ ] Test đồng thời: match, Couple, follow, reaction, đặt chỗ, thanh toán, hạn mức AI.
- [ ] Test trigger nhật ký (người thực hiện, lý do, chỉ ghi thêm) và khôi phục (5 loại xung đột).
- [ ] GitHub Actions: build, unit, integration (service container PostgreSQL 16 và 18), khóa giả qua biến môi trường của workflow.
- [ ] Báo cáo độ phủ (coverlet) theo module.

## FE web/ (frontend nhóm, đã nối API 12/11/2026)

- [ ] Màn hình chưa có, làm sau: ghép đôi, Couple, kết nối, follow, chặn, tìm người dùng; nhắn tin và thông báo (SignalR);
  bảng tin, bài viết, bình luận, reaction; đặt chỗ; gói và thanh toán; phía Shop; báo cáo, xử phạt, kháng nghị; tự khóa, rút đồng ý,
  xóa tài khoản; toàn bộ web quản trị `admin/`.
- [ ] Đổi mật khẩu, quên mật khẩu, tải ảnh lên: đang ẩn; làm khi gắn Cognito và S3 (ảnh đại diện tạm nhận URL).
- [ ] Đăng nhập thật bằng Cognito thay cho đăng nhập dev/Demo (token giữ trong sessionStorage chỉ dùng cho dev/Demo).
- [ ] Sinh lại kiểu `web/src/api/schema.d.ts` (`npm run gen:api`, cần API chạy ở 5080) mỗi khi đổi API.
- [ ] Thương hiệu trên giao diện vẫn là "Couple Assistant" (của frontend gốc): đổi khi nhóm chốt.
