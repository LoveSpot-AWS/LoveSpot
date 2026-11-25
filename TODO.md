# Việc còn treo

Việc đã quyết nhưng chưa làm, chờ một giai đoạn hoặc module khác. Làm xong thì xóa dòng tương ứng.

## Khi làm FE (sau khi xong 10 module backend)

- [x] `web/` và `admin/`: đăng nhập thử gửi `{sub, email}` tới `POST /api/dev/token` (ví dụ `dev-admin`, `dev-staff`, một member thử) thay cho `{userId, role}`.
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
  Staging chạy thật (23/11/2026): đặt bằng `deploy/staging-real/01-settings.sql` (`staging-1`, URL trang `#chinh-sach` của web),
  `docs/deploy-staging.md` mục 12 bước 7. Admin, Staff đầu tiên của staging: `03-staff-account.sql` + `scripts/link-cognito-user.sh`.
- [ ] Chính sách bản sau (sau `staging-1`): ghi Unsplash là nơi tải ảnh minh họa (trình duyệt gửi IP tới Unsplash khi xem ảnh;
  ảnh hotlink từ `images.unsplash.com`, `web/src/data/placeholder-photos.json`). Đổi nội dung thì tăng `accounts.policy_version`.
- [x] Web quản trị `admin/` trên staging (nhánh riêng, làm SAU khi staging chạy thật ổn định; chưa bắt đầu, 23/11/2026): đăng nhập
  bằng Cognito (như `web/`: hỏi `GET /api/auth/config`, Amplify) thay cho `POST /api/dev/token`; build `admin/` thành image, phục vụ
  `/admin` qua Caddy (`deploy/Caddyfile`, compose staging). Hiện Admin, Staff staging chỉ dùng được API. Xong ở nhánh
  `feature/admin-staging-images` (`docs/deploy-staging.md` mục 13); các màn khác của web quản trị vẫn là trang giữ chỗ.
- [ ] Web quản trị, 7 màn còn trống, chia 3 PR (24/11/2026):
  - [x] PR 1 `feature/admin-moderation`: Báo cáo, xử phạt (UC-MOD-02..05), Kháng nghị (UC-MOD-07), danh mục loại lỗi (Admin,
    BR-MOD-15). `GET /api/admin/appeals` trả thêm người kháng nghị, xử phạt gốc và `canHandle` (BR-MOD-10). Bổ sung theo BR mới
    (24/11/2026): đếm vi phạm trong `moderation.violation_window_months` tháng (mặc định 12, BR-MOD-06); gỡ xử phạt có loại gỡ
    `wrong_decision`/`early_lift` (migration `SanctionLiftType`, BR-MOD-07); Staff không xử phạt trực tiếp (`MOD_REPORT_REQUIRED`,
    BR-MOD-21).
  - [x] PR 2 `feature/admin-shop-params`: Duyệt Shop (UC-PLC-07), Gói và tham số (UC-AI-06, gồm `ai.rate_limit_per_minute` và
    `moderation.violation_window_months`). Ẩn ô `aiQuota` trên màn Gói, giữ cột (BR-AI-10); sửa gói bắt buộc lý do (BR-ADM-15);
    `GET /api/admin/settings` trả thêm người sửa, lý do lần sửa gần nhất, miền giá trị.
  - [x] Mọi thao tác gói (tạo, sửa, ngừng bán, bán lại) bắt buộc lý do (BR-ADM-15, UC-AI-06 cập nhật 25/11/2026).
  - [x] PR 3 `feature/admin-accounts-stats-audit`: Tài khoản và Staff (UC-ADM-01, nút Admin xử phạt trực tiếp BR-MOD-21),
    Thống kê (UC-ADM-02: tách AI thành công, dự phòng theo `fallback_reason`, lỗi; chỉ số theo ngày `ai_success`, `ai_fallback`;
    đọc từ `ai_requests.response` jsonb, không thêm cột), Nhật ký và khôi phục (UC-ADM-03, UC-ADM-04; nhật ký có tên người thực
    hiện).
  - [x] PR 4 `feature/admin-staff-places`: Địa điểm đề xuất (UC-PLC-05, hàng đợi có tên người đề xuất); sửa, ẩn, hiện địa điểm
    (BR-PLC-15, BR-PLC-16). Staff làm được hết việc BR giao trên `/admin`.
- [ ] Các PR tiếp theo (khảo sát 25/11/2026, `docs/fe-coverage.md`), mỗi PR một nhánh mới từ `main` sau khi PR trước merge:
  5 danh mục loại reaction (Admin, BR-SOC-03); 6 trợ lý chat AI (UC-AI-08, mang code từ `feature/ai-chat` sang, khớp BR-AI-02,
  fallback, `OPENROUTER_*`); 7 `#account` (UC-ACC-04..07, BR-ACC-17); 8 thông báo, báo cáo (UC-MOD-01); 9 ghép đôi; 10 nhắn tin;
  11 Couple; 12 kết nối, follow, chặn, tìm người (kèm ẩn địa điểm của Shop đã chặn, BR-MAT-24); 13 bảng tin (kèm ảnh bài tải lên
  kho riêng, BR-SOC-16, quyền IAM `posts/*`); 14 repost, lưu bài, nhắc tên; 15 đặt chỗ; 16 Shop thiết lập; 17 Shop vận hành.

## AI trong backend (module AiPlans)

AI là service FastAPI riêng `AI_service` (quyết định 17/11/2026, thay quyết định 15/11): AiPlans kiểm giới hạn tốc độ (BR-AI-02, 20/11/2026), lấy ứng viên, gọi
`AI_service` qua `HttpAiClient` (khóa `X-Api-Key`), bỏ `place_id` lạ. Contract: `docs/ai-prompt-contract.md` mục 2a. Development mặc
định `Ai:Client = Fake`; chạy với `AI_service` theo README mục "Chạy trên máy mới".

- [ ] Nhóm AI (`AI_service`, 20/11/2026): không có model ngôn ngữ (không đặt `OPENROUTER_API_KEY`) thì đang trả `fallback: true`,
  `fallback_reason: "llm_unavailable"`. Web đã lọc (chỉ báo quá tải với `llm_rate_limited`, `llm_timeout`, `llm_http_error`), nhưng
  nên cân nhắc trả `fallback: false` khi chưa cấu hình model để thống kê dự phòng (BR-ADM-14) không bị đếm sai.
- [x] Nhóm AI: `llm_client` dùng chung giữa các request chạy song song (endpoint `def`), `last_failure_reason` là thuộc tính của
  client nên hai request cùng lúc có thể nhận lẫn lý do dự phòng; nên trả lý do theo từng lần gọi. Thêm: `service.py` gọi
  `profile.finish` hai lần; `test_offline_performance_benchmark_scenarios` có ngưỡng 500 ms dễ fail tùy máy. Đã sửa ở `42081f5` (`LLMResult` theo từng
  request, `profile.finish` một lần, ngưỡng 2000 ms), vào main qua PR #8.

- [ ] Ứng viên AI so sở thích với tag và danh mục của quán theo tên. Nếu kết quả kém thì cân nhắc thêm bảng ánh xạ sở thích sang tag quán.
- [ ] Lọc ứng viên theo giờ mở cửa khi chốt cấu trúc `open_hours`.
- [ ] Bedrock cho production: `AI_service` gọi (IAM role của task AI service, quyền `bedrock:InvokeModel`), backend không gọi trực
  tiếp. Chọn model sau khi kiểm tra model có ở Singapore và giá.
- [x] ~~Bỏ `HttpAiClient`~~: hủy (17/11/2026). `HttpAiClient` là client chính thức gọi `AI_service`.
- [ ] Chờ PR của nhóm AI: `AI_service` kiểm `X-Api-Key` (`AI_SERVICE_API_KEY`), gỡ dữ liệu cào khỏi git, tắt `/demo`, giới hạn CORS
  ngoài dev. PR tích hợp `feature/ai-service-integration` phụ thuộc PR này.
- [ ] PR sau: thêm `district`, `anchor_venue_id` vào API gợi ý (quyết định 17/11/2026 để sau); `places` chưa có cột quận.
- [ ] `AI_service`: câu lý do không trích review, điểm của nguồn ngoài (BR-PLC-19, BR-PLC-21); trao đổi với nhóm AI.
- [ ] Bảng `profiles`, `ai_suggestion_results` chưa có trong ERD bản 12 (cấu trúc chưa chốt); làm khi chốt dữ liệu phân tích người dùng.

## Dữ liệu quán (sau gói v5)

Gói v5 (3.024 quán, 20.517 review) chốt cho giai đoạn test (18/11/2026): không lọc thêm, không đóng gói bản mới. Các quán dưới
đây nghi sai tọa độ hoặc nằm ngoài TP.HCM; chờ nhóm AI kiểm rồi gom một lượt vào bản sau (thêm vào `data/exclude-venues.json` kèm lý
do, hoặc sửa tọa độ ở nguồn). Máy đã nạp gói thì ẩn bằng chức năng Staff như 6 quán của v5.

- [ ] 3 quán Thảo Điền (Quận 2, nay TP. Thủ Đức), tọa độ cách tọa độ dự phòng sát 244 Cống Quỳnh, Quận 1 khoảng 213–287 m:
  `prod_r_757ecb714966` (Ngon Restaurant - Thảo Điền Village), `prod_r_28c98843b807` (Village Romaine - Thảo Điền Village),
  `prod_r_5355560380a0` (Lubu Restaurant - Thảo Điền). Hai quán đầu đã hiện trong gợi ý khu vực Quận 1 khi chạy thử web (18/11/2026),
  plan tính đường đi 0,1 km từ quán Quận 1 sang quán Quận 2. **Đã ẩn bằng Staff trên DB dev (18/11/2026)**; README ghi lệnh ẩn cho máy
  khác. Vẫn còn trong gói v5: loại ở bản sau.
- [ ] Phát hiện 18/11/2026, **đã ẩn bằng Staff trên DB dev (20/11/2026)**, README có lệnh ẩn: `prod_r_61c9171f634e` (Bánh Mì Ngon - Lẩu
  Đuôi Bò), địa chỉ 3 Thái Thuận,
  P. An Phú, Quận 2 nhưng tọa độ 10.7771, 106.7023 nằm ở Quận 1, cùng cụm tọa độ dự phòng. Đã hiện trong gợi ý Quận 1 trên web. Quét
  toàn bộ v5 (địa chỉ Quận 2, 9, Thủ Đức, Bình Thạnh, Quận 3, 7 mà tọa độ trong cụm này): chỉ có quán này cùng 3 quán Thảo Điền.
- [ ] 15 quán OSM ở thị trấn Dầu Tiếng, Bình Dương (tên có "TT.Dầu Tiếng-Bình Dương", gán nhầm Huyện Củ Chi, vĩ độ 11,16–11,18):
  `osm_7404133785`, `osm_7404149485`, `osm_7404149785`, `osm_7404189985`, `osm_7404193685`, `osm_7404193785`, `osm_7404232085`,
  `osm_7404282687`, `osm_7404282987`, `osm_7404282988`, `osm_7404283185`, `osm_7404329385`, `osm_7404329685`, `osm_7404329885`,
  `osm_7404336185`.
- [ ] 3 quán OSM nghi thuộc Bình Dương (vĩ độ 10,98–10,99, địa chỉ "Đại lộ Bình Dương" hoặc tên có "Bình Dương"):
  `osm_11841770551` (gán Huyện Hóc Môn), `osm_4092040193`, `osm_5333193823` (gán Quận 12).
- [ ] Khi đóng gói bản sau: `test_data_integrity.py`, `data_manifest.py` của nhóm AI (`e31d5de`) đọc `files` trong `manifest.json` như
  object theo tên file, còn `data/manifest.json` là mảng `{path, ...}`: 4 bài kiểm dữ liệu lỗi `'list' object has no attribute 'get'`.
  Thống nhất một định dạng với nhóm AI trước khi đóng gói.

## Khi chốt cấu trúc open_hours

- [ ] Đặt chỗ: kiểm giờ hẹn nằm trong giờ mở cửa của quán (hiện chỉ kiểm BR-BKG-17).

## Cổng thanh toán

- [ ] Chọn nhà cung cấp (VNPay, MoMo hoặc PayOS) rồi viết bản cài đặt `IPaymentGateway` (tạo link, kiểm chữ ký IPN, tra trạng thái,
  hoàn tiền); chốt định dạng IPN (query string, form hay JSON) ở `POST /api/billing/gateway/ipn`. Đặt `Payments__Gateway` và khóa bí mật
  trên AWS. Hiện Development dùng cổng giả lập (`Payments:Gateway = Fake`, không chạy được ở môi trường khác).

## Khi gắn Cognito

Cấu hình trên AWS: `deploy/cognito-setup.md`. Đã chốt: web dùng Amplify v6 với form của nhóm (SRP), gửi **ID token** lên API,
token lưu `localStorage` (kèm Content-Security-Policy, rà chèn HTML thô).

- [x] Chỉ nhận **ID token**: kiểm `token_use = id` và `aud` khớp `Auth:Audience` (app client id); bỏ cách cũ dành cho access token
  (`ValidateAudience = false` rồi so `client_id`/`aud` trong `AuthSetup`). Email, `email_verified` đọc thẳng từ claim của ID token:
  giữ `TokenClaimsIdentityProvider`, không gọi `/oauth2/userInfo`.
- [x] `GET /api/auth/config` (chế độ đăng nhập, region, pool id, client id) để web cấu hình Amplify lúc chạy, không có biến build.
  Đăng nhập bằng mã Demo tắt khi `Auth:Mode = Cognito` (Demo vẫn bật cho thanh toán, AI giả và dải banner).
- [x] Compose staging dựng `Auth__Mode`, `Auth__Authority`, `Auth__Audience`, `Identity__Admin`, `Identity__Cognito__*` từ `AUTH_MODE`,
  `IDENTITY_ADMIN`, `COGNITO_REGION`, `COGNITO_USER_POOL_ID`, `COGNITO_APP_CLIENT_ID` trong `.env.staging`; chưa có các biến này thì vẫn Demo.
- [x] Viết bản Cognito của `IIdentityAdmin` (AdminCreateUser gửi mật khẩu tạm, AdminDisableUser, AdminEnableUser, AdminDeleteUser),
  gọi với username = `sub` (pool đăng nhập bằng email nên username là UUID trùng `sub`; kiểm tra bằng AdminGetUser, nếu khác thì
  cần thêm quyền ListUsers: báo trước). Credential lấy từ role của máy qua IMDSv2, quyền ở inline policy
  `lovespot-staging-cognito-admin`. Hiện Development dùng bản giả (`Identity:Admin = Fake`, không chạy được ở môi trường khác).
- [x] `scripts/link-cognito-user.sh`: liên kết Staff/Admin seed với tài khoản Cognito (AdminCreateUser hoặc AdminGetUser, rồi ghi
  `cognito_sub`). Cần AWS CLI trên máy (`sudo snap install aws-cli --classic`).
- [x] Web: đăng ký, xác nhận mã email (gửi lại mã), đăng nhập SRP, quên mật khẩu (chỉ qua email), đổi mật khẩu tạm lần đầu (Staff);
  lỗi báo chung chung. Chế độ lấy từ `GET /api/auth/config`; Dev, Demo giữ như cũ.
- [ ] Web: đổi mật khẩu khi đã đăng nhập (màn hình tài khoản chưa có).
- [ ] Content-Security-Policy: đang gửi ở chế độ `Report-Only` từ Caddy (15/11/2026, `docs/deploy-staging.md` mục 11). Chuyển sang
  chặn thật khi chủ dự án duyệt, sau khi console không còn vi phạm; có S3 thì thu hẹp `img-src` (đang là `https:`).
- [ ] Tách Amplify khỏi bundle chính (bundle 1 MB, cảnh báo của Vite): nạp `services/cognitoAuth.ts` bằng `import()` động khi
  `GET /api/auth/config` trả `cognito`, và `React.lazy` cho `AuthPage`; đã đề xuất, chưa làm.

## Khi chốt nơi lưu ảnh (S3)

Ảnh quán đã dùng S3 + CloudFront, presigned PUT (BR-PLC-24, UC-PLC-10, 23/11/2026). Còn lại:

- [ ] Dọn object S3 mồ côi bằng job định kỳ: object xin link tải lên mà không xác nhận, hoặc xóa object lỗi sau khi đã xóa dòng
  `place_images`. Job so `places/*` trong bucket với `place_images`, chỉ xóa object cũ hơn thời hạn link tải lên (10 phút) để không
  đụng ảnh đang tải; cần thêm quyền `s3:ListBucket` (prefix `places/`) cho role máy.
- [ ] Màn quản lý ảnh cho Shop trên web người dùng (API `/api/shop/place/images` đã có).
- [ ] Ảnh đã xóa còn trong cache CloudFront tới khi hết hạn; cần thì gọi invalidation khi xóa.
- [ ] Kho ảnh giả của Development giữ ảnh trong bộ nhớ: khởi động lại API thì ảnh đã tải mất (dòng `place_images` vẫn còn).
- [ ] BR-MSG-13: gửi ảnh trong tin nhắn (phase 1 chỉ có chữ).
- [ ] Ảnh bài đăng: hiện nhận URL (tối đa 10), giống đề xuất địa điểm; đổi sang tải lên S3.

## Thông báo

- [ ] Kênh email khi người dùng không mở web: chưa có nhà cung cấp (SES). Gắn vào `Notifier` khi chọn xong.

## Quản trị danh mục

- [ ] API quản trị danh mục địa điểm, tag địa điểm, sở thích (thêm, sửa, ngừng dùng). Loại reaction đã có (BR-SOC-14).

## Nếu thêm CHECK cho cột enum

- [ ] Các cột enum (lưu varchar snake_case) hiện không có CHECK trong database, ví dụ `notifications.type`.
  Nếu quyết định thêm thì làm chung cho mọi bảng trong một migration (sinh từ enum C#), không thêm lẻ từng cột.

## Phần C – testing backend (chạy lại từ 15/11/2026)

- [x] Khung `backend/tests/Lovespot.IntegrationTests`: API chạy trong tiến trình test (WebApplicationFactory) trên PostgreSQL thật; mỗi lần
  chạy xóa và dựng lại schema của `lovespot_test`, chạy migration, `001`, `002`, `dev_seed.sql`; chỉ chạy trên database tên `*_test`;
  chuỗi kết nối qua biến môi trường `LOVESPOT_TEST_DB`. Test đầu: mọi endpoint khai báo quyền, ma trận phân quyền 10 kiểu tài khoản.
- [x] Chạy lần đầu trên `lovespot_test` (15/11/2026): 2/2 test đạt sau khi sửa ba lỗi của chính test (API trong test trỏ nhầm database
  dev vì chuỗi kết nối truyền quá muộn, nay dùng `UseSetting` và kiểm tên database trước khi migrate; helper Shop đọc `id` thay cho
  `userId`; ma trận gọi `sign-in` trước `revoke`, `delete` nên tài khoản tự khóa đã được mở lại). Project đã có trong `Lovespot.slnx`:
  `dotnet test` toàn bộ cần PostgreSQL local có `lovespot_test`.
- [x] Test vai trò ở Business bằng dữ liệu hợp lệ (`BusinessRoleTests`): Staff, Admin gọi 19 chức năng Member đều nhận 403 mã module;
  Shop bị chặn ghép đôi, kết nối, Couple, follow, AI, plan, đặt chỗ, reaction, chấm sao; Shop vẫn chặn khách, đề xuất địa điểm,
  báo cáo, bình luận.
- [ ] Chuyển script e2e chạy tay của từng module thành integration test, tên test ghi mã BR. Đã có (15/11/2026): Bookings, Messaging,
  Social (follow, reaction), Moderation, AI Guest, Relationships (match, Couple, kết nối, follow, chặn, tìm người), Accounts, Places, Notifications, Admin (tham số, khôi phục). Còn: Billing (chờ mở bán gói).
- [ ] Test đồng thời: đã có đặt cùng chặng plan, gửi tin (một thông báo chưa đọc), follow, reaction, giới hạn tốc độ AI Guest và Member,
  hai người thích nhau cùng lúc (một match), quẹt trùng, hai người mời Couple nhau cùng lúc. Còn: thanh toán (chờ mở bán gói).
- [x] Lỗi nghiệp vụ do test lộ ra, đã sửa (15/11/2026): BR-MAT-12, chấp nhận hai lời mời Couple cùng lúc nay khóa theo cả hai người;
  BR-SOC-15, Shop repost được, review và recommend của Shop luôn 403 SOC_POST_TYPE_NOT_ALLOWED.
- [x] Test trigger nhật ký (`AuditLogTests`): người thực hiện user và system, khóa bản ghi (uuid, key), lý do, chỉ ghi thêm, chỉ Admin
  xem; khôi phục ghi `action = restore`, `restored_from_log_id`, lý do.
- [x] Test khôi phục với 5 loại xung đột (đã bị sửa tiếp, trùng giá trị duy nhất, thiếu dữ liệu cha, đổi cấu trúc, mâu thuẫn nghiệp vụ)
  và kế hoạch cũ phải xem trước lại (`AdminTests`). Đổi cấu trúc mô phỏng bằng một dòng nhật ký chèn thêm.
- [ ] GitHub Actions: build, unit, integration (service container PostgreSQL 16 và 18), khóa giả qua biến môi trường của workflow.
- [x] Báo cáo độ phủ Business theo module: `docs/coverage-business.md`, sinh bằng `scripts/coverage-business.js` (15/11/2026: dòng 79.2%,
  nhánh 62.6%; Jobs 90%, Moderation 79%, AiPlans 95%). Thấp nhất: Billing (chờ mở bán gói), Admin/AdminUserService, Messaging.
- [ ] Tạm dừng Phần C (15/11/2026). 35 quy tắc ⚠️ trong `docs/BR-traceability.md` (có cài đặt, chưa có test nhắc mã BR), chia nhóm:
  - **(a) Test được bằng integration test, chưa làm (29):**
    - Tài khoản: BR-ACC-03 (danh mục giới tính mở rộng được), BR-ACC-04 (bốn trạng thái tài khoản).
    - Nhắn tin: BR-MSG-04 (một cuộc trò chuyện mỗi khách mỗi Shop, tin của Shop mang tên quán), BR-MSG-05 (server từ chối tin khi
      thiếu quyền), BR-MSG-06 (xóa mềm, tin đã báo cáo vẫn còn), BR-MSG-07 (Staff chỉ xem 5 tin trước, 5 tin sau), BR-MSG-08 (nhắn
      Shop không cần đặt chỗ), BR-MSG-09 (Shop chỉ nhắn khách đã nhắn trước hoặc có đơn), BR-MSG-10 (Shop hoặc khách bị khóa thì chỉ
      xem), BR-MSG-12 (API trả tin đã xóa đúng vị trí, ẩn nội dung).
    - Địa điểm, bảng tin: BR-PLC-20 (quán nổi bật theo hoạt động 30 ngày), BR-SOC-01 (bài hiện ngay), BR-SOC-07 (thùng rác 30 ngày,
      bài bị Staff ẩn không tự khôi phục), BR-SOC-10 (scope `all`, `following` của bảng tin), BR-SOC-11 (ai xóa được bình luận,
      hai cấp, gốc đã xóa còn trả lời).
    - AI: BR-AI-05 (mọi lần gọi được lưu); BR-AI-04, BR-AI-07, BR-AI-10 (thuộc module Billing: nhắc nâng cấp khi mở bán, gói không
      xóa chỉ ngừng bán, sửa lượt AI áp dụng ngay) làm cùng Billing.
    - Đặt chỗ: BR-BKG-01 (người đặt phải active), BR-BKG-03 (mức cọc chốt lúc đặt), BR-BKG-06 (Shop xác nhận không thời hạn),
      BR-BKG-11 (done, no_show chỉ sau giờ hẹn), BR-BKG-12 (báo cáo đơn, Staff xem đơn kèm cuộc trò chuyện).
    - Kiểm duyệt, quản trị: BR-MOD-02 (báo cáo địa điểm sai thì sửa hoặc ẩn, không phạt ai), BR-MOD-06 (số lần vi phạm cho Staff),
      BR-MOD-11 (xử phạt từ tin, bài của Shop rơi vào tài khoản Shop), BR-MOD-15 (danh mục loại lỗi ban đầu), BR-ADM-01 (Admin có
      mọi quyền của Staff).
  - **(b) Chỉ test được ở giao diện hoặc e2e web (1):** BR-BKG-04 (không có chức năng thu, giữ, hoàn cọc; kiểm bằng rà màn hình).
    Phần hiển thị của BR-MSG-05 (ẩn ô nhập), BR-MSG-12 (dòng "Tin nhắn đã bị xóa"), BR-SOC-10 (tab mặc định, Guest chỉ có tab "Tất
    cả"), BR-SOC-11 (dòng "Bình luận đã bị xóa") cũng cần e2e web; phần API của chúng ở nhóm (a).
  - **(c) Phụ thuộc dịch vụ chưa có (5):** BR-ACC-13 (đăng nhập Google, Facebook qua Cognito); BR-AI-08, BR-AI-09, BR-AI-12, BR-AI-14
    (cổng thanh toán thật: thanh toán lại, không hoàn một phần, cộng dồn thời hạn, kiểm tra giao dịch chờ quá 30 phút).

## FE web/ (frontend nhóm, đã nối API 12/11/2026)

- [ ] Màn hình Couple (khi làm): hiện nhãn "Tạm khóa" cạnh người kia khi `GET /api/couple` trả `partnerDeactivated = true` (BR-ACC-07);
  bị khóa có thời hạn hay vĩnh viễn thì API không lộ, hiện như bình thường.
- [ ] Màn hình chưa có, làm sau: ghép đôi, Couple, kết nối, follow, chặn, tìm người dùng; nhắn tin và thông báo (SignalR);
  bảng tin, bài viết, bình luận, reaction; đặt chỗ; gói và thanh toán; phía Shop; báo cáo, xử phạt, kháng nghị; tự khóa, rút đồng ý,
  xóa tài khoản; toàn bộ web quản trị `admin/`.
- [ ] Đổi mật khẩu, quên mật khẩu, tải ảnh lên: đang ẩn; làm khi gắn Cognito và S3 (ảnh đại diện tạm nhận URL).
- [x] Đăng nhập thật bằng Cognito (Amplify v6); token sessionStorage chỉ còn cho dev/Demo.
- [ ] Thống kê Admin (BR-ADM-14, 20/11/2026): thêm số lần trả gợi ý dự phòng (`ai_requests.response` có `"fallback": true`); hiện chỉ
  có số lần gọi AI có kết quả (gồm cả dự phòng).
- [ ] Sinh lại kiểu `web/src/api/schema.d.ts` (`npm run gen:api`, cần API chạy ở 5080) mỗi khi đổi API.
- [x] Thương hiệu trên giao diện vẫn là "Couple Assistant" (của frontend gốc): đổi khi nhóm chốt. Đã đổi thành Lovespot (PR #11).
- [ ] Màn lịch trình AI trên web (`ItineraryPlanner`, sau khi bấm "Lập lịch trình từ quán này", trước khi lưu) chưa hiện lý do từng
  chặng (`note` của `POST /api/ai/plans`); lý do chỉ thấy ở ô "Ghi chú" của màn plan sau khi lưu. Chặng 1 (quán neo) web ghi
  "Quán bạn đã chọn" thay cho lý do AI. Phát hiện ở F4 (18/11/2026); chưa sửa.
- [ ] Dark mode các trang còn lại (quyết định 20/11/2026: để sau): thanh menu, Bản đồ, Lịch trình, Hồ sơ và các trang khác của web.
  Hiện chỉ Góc Tình Yêu và chân trang có kiểu tối.
- [ ] Nguồn ảnh Tarot (`web/public/picture/tarot/`) và `web/public/picture/love-corner/Cover.jpg`: chờ nhóm AI xác nhận nguồn bản scan
  và giấy phép. Web đã ghi "Tranh Rider-Waite-Smith (1909) của Pamela Colman Smith"; bổ sung nguồn bản scan trước khi deploy.
