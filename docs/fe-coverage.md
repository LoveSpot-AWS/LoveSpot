# Đối chiếu use case SRS với code

Rà ngày 25/11/2026 trên `main` cộng PR 3 (`feature/admin-accounts-stats-audit`): backend `backend/src` (Api → Business → DataAccess),
web người dùng `web/`, web quản trị `admin/`, test `backend/tests` và `web/e2e`. Nguồn use case: `docs/Lovespot – SRS.md`; quy tắc:
`docs/Lovespot – Business Rules.md` (nguồn chuẩn khi hai tài liệu khác nhau).

**Ký hiệu.** Backend: **Có** (API và quy tắc đã có) · **Thiếu**. Giao diện: **Có** (màn hình nối API thật) · **Một phần** (thiếu bước
hoặc chưa nối đủ API) · **Thiếu** (chưa có màn hình) · **Trống** (route có nhưng không hiện gì) · **–** (không cần màn hình).
Test: file integration test (`backend/tests/Lovespot.IntegrationTests`) và e2e (`web/e2e`) chính phủ use case.

**Điều hướng.** `web/`: hash (`src/routing.ts`): `#home`, `#places`, `#place/<id>`, `#itinerary`, `#plan/<id>`, `#profile`,
`#love-corner`, `#chinh-sach`, `#login`, `#register`; `#feed` và `#account` có trong bộ định tuyến nhưng `App.tsx` không hiện gì
(trang trống). `admin/`: React Router dưới `/admin`, menu theo vai trò (`app/navigation.ts`).

## Tóm tắt

Không đếm việc định kỳ (UC-AI-07, UC-BKG-06, UC-MOD-08: backend có, không cần màn hình).

| Nhóm | Số UC | Backend có | Giao diện có | Một phần | Thiếu, trống | Bỏ qua (BR) |
| --- | --- | --- | --- | --- | --- | --- |
| UC-ACC | 7 | 7 | 2 | 2 | 3 | – |
| UC-MAT | 12 | 12 | 0 | 0 | 12 | – |
| UC-MSG | 4 | 4 | 0 | 0 | 4 | – |
| UC-PLC | 10 | 8 (UC-PLC-02 dùng link bản đồ) | 4 | 2 | 3 | UC-PLC-09 (nạp bằng script, BR-PLC-17) |
| UC-SOC | 11 | 11 | 0 | 0 | 11 | – |
| UC-AI (không tính UC-AI-07) | 7 | 6 | 2 | 2 | 1 | UC-AI-04, UC-AI-05 (BR-AI-18) |
| UC-LOV | 1 | – (chạy trên trình duyệt) | 1 | 0 | 0 | – |
| UC-BKG (không tính UC-BKG-06) | 5 | 5 | 0 | 0 | 5 | – |
| UC-MOD (không tính UC-MOD-08) | 7 | 7 | 6 | 0 | 1 | – |
| UC-ADM | 4 | 4 | 4 | 0 | 0 | – |
| **Tổng** | **68** | **64** | **19** | **6** | **40** | **3** |

Backend thiếu: UC-AI-08 (trợ lý chat AI, code ở nhánh `feature/ai-chat` cũ), UC-PLC-09 (không có API; nạp bằng `Lovespot.Tools`,
BR-PLC-17), ảnh bài tải lên kho riêng (BR-SOC-16), ẩn địa điểm của Shop đã chặn (BR-MAT-24). Mọi use case còn lại đã có API và
integration test; phần thiếu chủ yếu là giao diện web người dùng.

## Phần của Staff

Staff đăng nhập `/admin` thấy đúng 4 mục: **Báo cáo, xử phạt**, **Kháng nghị**, **Địa điểm**, **Địa điểm đề xuất** (mục chỉ Admin bị ẩn, gõ thẳng đường dẫn
thì về trang chủ; API trả 403; e2e `admin-shop-params`, `admin-accounts-stats-audit` kiểm). Đối chiếu việc BR giao cho Staff:

| Việc của Staff | Quy tắc | Backend | Giao diện `/admin` | Test |
| --- | --- | --- | --- | --- |
| Xử lý báo cáo, cờ hệ thống | UC-MOD-02, BR-MOD-02, 14, 16 | Có | Có (`/reports`, lọc nguồn hệ thống) | `AdminModerationTests`, `ModerationTests`; e2e `admin-moderation` |
| Cảnh cáo, khóa có thời hạn qua báo cáo | UC-MOD-03, BR-MOD-03, 21 | Có | Có (`/reports`) | như trên |
| Gỡ xử phạt (Xử sai, Gỡ sớm) | UC-MOD-05, BR-MOD-07 | Có | Có (`/reports`, lịch sử xử phạt) | như trên |
| Xử lý kháng nghị khóa có thời hạn | UC-MOD-07, BR-MOD-10 | Có | Có (`/appeals`) | như trên |
| Quản lý ảnh quán | UC-PLC-10, BR-PLC-24 | Có | Có (`/places`) | `PlaceImageTests`; e2e `admin-images` |
| Duyệt địa điểm đề xuất | UC-PLC-05, BR-PLC-02, 10 | Có (`/api/admin/place-proposals`, có tên người đề xuất) | Có (`/proposals`) | `AdminStaffPlacesTests`, `PlaceTests`; e2e `admin-staff-places` |
| Sửa, ẩn, hiện địa điểm | BR-PLC-15, 16 | Có (`GET`, `PATCH /api/admin/places/{id}`) | Có (`/places`: lọc trạng thái, Sửa) | `AdminStaffPlacesTests`; e2e `admin-staff-places` |
| Xem số lần không đến, Shop hủy đơn khi xử lý | BR-BKG-11, 16, BR-MOD-17 | Có | Có (chi tiết báo cáo) | `ModerationRuleTests` |

Kết luận (sau PR 4): Staff làm được hết việc BR giao trên `/admin`. Phần Admin còn thiếu giao diện: danh mục loại reaction
(BR-SOC-03, API `/api/admin/reaction-types` có). Danh mục địa điểm, tag địa điểm, sở thích chưa có API quản trị (TODO).

## Bỏ qua theo BR (không làm)

| Use case, chức năng | Lý do |
| --- | --- |
| UC-AI-04 Mua, nâng cấp gói; UC-AI-05 Thanh toán lại | BR-AI-18: giai đoạn miễn phí, không bán gói; cổng thanh toán chưa chọn (SRS mục 14). Backend vẫn có, đang tắt bằng `billing.sales_enabled` |
| Đối soát, hoàn tiền trên web quản trị (BR-AI-13) | Như trên: không có giao dịch khi không bán gói |
| Ô số lượt AI của gói | BR-AI-10 tạm không áp dụng (đã ẩn) |
| UC-PLC-09 Nạp dữ liệu địa điểm | BR-PLC-17: script dòng lệnh do đội vận hành chạy (`Lovespot.Tools`); SRS ghi luồng chưa chốt |
| Sửa ngày sinh, giới tính qua Staff duyệt | BR-ACC-11 còn ở trạng thái Đề xuất |
| Đăng nhập Google, Facebook | BR-ACC-13 chốt, nhưng ERD cho danh tính bên ngoài còn mở (SRS mục 15, kỹ thuật) |
| Quên mật khẩu bằng số điện thoại | Nhà cung cấp SMS chưa chọn (SRS mục 14); hiện chỉ qua email (Cognito) |
| Khuyến mãi gói Shop, hoàn tiền một phần, mức phạt riêng từng loại lỗi, nhiều nhân viên cho một Shop | Ngoài phạm vi phase 1 (BR, mục future) |

## Bảng đầy đủ

### UC-ACC – Tài khoản

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-ACC-01 Đăng ký | Guest | Có | Có (`#register` → `OnboardingPage`) | `AccountTests`, `CognitoAuthTests`; e2e `smoke` | Thiếu Google, Facebook (bỏ qua, xem trên) |
| UC-ACC-02 Đăng nhập | Guest | Có | Có (`#login`; bị khóa vào `RestrictedPage`) | `AccountTests`; e2e `smoke`, `restricted` | |
| UC-ACC-03 Quên mật khẩu | Guest | Có (Cognito) | Một phần (chỉ khi bật Cognito, chỉ email) | – | Số điện thoại: bỏ qua |
| UC-ACC-04 Cập nhật hồ sơ | Member, Shop | Có (`PATCH /api/me/profile`) | Một phần (`#profile`: giới thiệu, ảnh qua URL) | `AccountTests` | Thiếu họ tên, sở thích, giới tính muốn tìm, số điện thoại, tải ảnh |
| UC-ACC-05 Rút lại đồng ý | Member, Shop | Có (`POST /api/me/consents/revoke`) | Thiếu (`#account` trống) | `AccountTests` | Theo BR-ACC-17 |
| UC-ACC-06 Tự khóa tài khoản | Member, Shop | Có (`POST /api/me/deactivate`) | Thiếu (`#account` trống) | `AccountTests` | |
| UC-ACC-07 Xóa tài khoản | Member, Shop | Có (`POST /api/me/delete`) | Thiếu (`#account` trống) | `AccountTests` | |

### UC-MAT – Ghép đôi và quan hệ

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-MAT-01 Quẹt hồ sơ | Member | Có (`/api/matching/suggestions`, `/swipes`) | Thiếu | `RelationshipTests`, `ConcurrencyTests` | |
| UC-MAT-02 Xem danh sách match | Member | Có (`GET /api/matches`) | Thiếu | `RelationshipTests` | |
| UC-MAT-03 Hủy match | Member | Có (`DELETE /api/matches/{id}`) | Thiếu | `RelationshipTests` | |
| UC-MAT-04 Gửi, rút lời mời Couple | Member | Có (`/api/couples/invitations`) | Thiếu | `RelationshipTests` | |
| UC-MAT-05 Chấp nhận, từ chối lời mời Couple | Member | Có | Thiếu | `RelationshipTests`, `ConcurrencyTests` | |
| UC-MAT-06 Kết thúc Couple | Member | Có (`/api/couple`, `/api/couple/end`) | Thiếu | `RelationshipTests`, `AccountTests` | |
| UC-MAT-07 Gửi, rút lời mời kết nối | Member | Có (`/api/connections`) | Thiếu | `RelationshipTests` | |
| UC-MAT-08 Chấp nhận, từ chối kết nối | Member | Có | Thiếu | `RelationshipTests` | |
| UC-MAT-09 Hủy kết nối | Member | Có | Thiếu | `RelationshipTests` | |
| UC-MAT-10 Follow, bỏ follow | Member | Có (`/api/follows/*`, `/api/me/following/*`) | Thiếu | `RelationshipTests` | |
| UC-MAT-11 Chặn, bỏ chặn | Member, Shop | Có (`/api/blocks`) | Thiếu | `RelationshipTests`, `ModerationRuleTests` | Chặn Shop (BR-MAT-24, 29): đơn chưa tới giờ tự hủy; địa điểm của Shop ẩn với người dùng ở bản đồ, tìm kiếm, quán nổi bật, gợi ý AI: **backend chưa làm phần ẩn địa điểm**, làm ở PR chặn, kết nối |
| UC-MAT-12 Tìm kiếm người dùng | Member | Có (`/api/users/search`, `/api/users/{id}`) | Thiếu | `RelationshipTests` | |

### UC-MSG – Nhắn tin

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-MSG-01 Nhắn tin với người dùng | Member | Có (`/api/conversations*`, SignalR `/hubs/chat`) | Thiếu | `MessagingTests` | Web chưa có client SignalR |
| UC-MSG-02 Nhắn tin với Shop | Member | Có (`POST /api/conversations/shop`) | Thiếu | `MessagingTests` | |
| UC-MSG-03 Shop nhắn với khách | Shop | Có (`POST /api/shop/conversations`) | Thiếu | `MessagingTests` | |
| UC-MSG-04 Xóa tin nhắn | Member, Shop | Có (`DELETE /api/messages/{id}`) | Thiếu | `MessagingTests` | |

### UC-PLC – Địa điểm và Shop

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-PLC-01 Xem bản đồ và địa điểm | Guest | Có | Có (`#places`, `#place/<id>`) | `PlaceTests`, `PlaceDataProviderTests`; e2e `places`, `osm-attribution`, `placeholders` | |
| UC-PLC-02 Chỉ đường | Guest | – (link Google Maps) | Một phần | e2e `places` | SRS ghi Map Service trả lộ trình; nhà cung cấp chưa chọn |
| UC-PLC-03 Lưu địa điểm | Member | Có | Có (nút lưu; tab Yêu thích ở `#profile`) | `PlaceTests`; e2e `places` | |
| UC-PLC-04 Đề xuất địa điểm | Member, Shop | Có (`/api/place-proposals`, không kèm ảnh) | Thiếu | `PlaceTests`, `PlaceImageTests` | |
| UC-PLC-05 Duyệt địa điểm đề xuất | Staff | Có | Có (`/admin/proposals`) | `AdminStaffPlacesTests`, `PlaceTests`; e2e `admin-staff-places` | |
| UC-PLC-06 Đăng ký nhận quản lý địa điểm | Shop | Có (`/api/shop/account`, `/registration`) | Thiếu | `PlaceTests`, `AdminShopParamsTests` | |
| UC-PLC-07 Duyệt Shop | Admin | Có | Có (`/admin/shops`) | `AdminShopParamsTests`, `PlaceTests`; e2e `admin-shop-params` | |
| UC-PLC-08 Cấu hình cọc | Shop | Có (`PUT /api/shop/deposit`) | Thiếu | `BookingTests` | |
| UC-PLC-09 Nạp dữ liệu địa điểm | Admin | – (script `Lovespot.Tools`) | – | `ScrapedPlaceImportTests`, `PlaceImportProviderPolicyTests` | Bỏ qua (BR-PLC-17) |
| UC-PLC-10 Quản lý ảnh quán | Staff, Admin, Shop | Có | Một phần (Staff, Admin có ở `/admin/places`; Shop chưa có màn trên web) | `PlaceImageTests`; e2e `admin-images` | Staff sửa, ẩn địa điểm (BR-PLC-15, 16): có ở `/admin/places` |

### UC-SOC – Mạng xã hội

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-SOC-01 Xem bài đăng | Guest | Có (`/api/feed`, `/api/posts/{id}`, bài theo người, quán) | Thiếu (`#feed` trống; chi tiết quán chỉ có review) | `SocialTests` | |
| UC-SOC-02 Đăng bài | Member | Có (`POST /api/posts`) | Thiếu | `SocialTests` | Không bắt buộc xác thực số điện thoại giai đoạn này. Ảnh bài: BR-SOC-16 tải lên kho riêng (prefix `posts/`), **backend còn nhận URL**, cần sửa |
| UC-SOC-03 Shop đăng bài giới thiệu | Shop | Có | Thiếu | `SocialTests`, `BusinessRoleTests` | |
| UC-SOC-04 Sửa, xóa bài | Member, Shop | Có | Thiếu | `SocialTests` | |
| UC-SOC-05 Khôi phục bài từ thùng rác | Member, Shop | Có (`/api/me/trash`, `/restore`) | Thiếu | `SocialTests` | |
| UC-SOC-06 Thả reaction | Member | Có | Thiếu | `SocialTests` | Admin sửa loại reaction (BR-SOC-03): API có, màn admin thiếu |
| UC-SOC-07 Bình luận, trả lời | Member, Shop | Có | Thiếu | `SocialTests` | |
| UC-SOC-08 Repost | Member | Có | Thiếu | `SocialTests`, `BusinessRoleTests` | |
| UC-SOC-09 Lưu bài | Member | Có (`/api/me/saved-posts`) | Thiếu | `SocialTests` | |
| UC-SOC-10 Nhắc tên | Member, Shop | Có | Thiếu | `SocialTests`, `NotificationTests` | |
| UC-SOC-11 Gỡ nhắc tên | Member, Shop | Có (`/api/me/mentions`, `DELETE /api/mentions/{id}`) | Thiếu | `SocialTests` | BR-SOC-09: tên còn hiện dạng chữ thường, bỏ link, không nhận thông báo từ bài, bình luận đó nữa |

### UC-AI, UC-LOV – AI, gói, Góc Tình Yêu

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-AI-01 AI gợi ý địa điểm | Guest, Member | Có | Một phần (`#itinerary`: khu vực theo quận có sẵn) | `AiGuestTests`, `AiRateLimitTests`, `AiHttpClientTests`; e2e `ai-planner` | |
| UC-AI-02 AI tạo plan hẹn hò | Guest, Member | Có | Một phần (chưa chọn plan cho Couple) | `PlanTests`, `AiGuestTests`; e2e `ai-planner` | Cần màn Couple trước |
| UC-AI-03 Quản lý plan | Member | Có | Có (`#profile`, `#plan/<id>`) | `PlanTests`; e2e `plans` | |
| UC-AI-04 Mua, nâng cấp gói | Member | Có (đang tắt) | – | unit `BillingTests` | Bỏ qua (BR-AI-18) |
| UC-AI-05 Thanh toán lại | Member | Có (đang tắt) | – | unit `BillingTests` | Bỏ qua (BR-AI-18) |
| UC-AI-06 Cấu hình gói | Admin | Có | Có (`/admin/packages`) | `AdminShopParamsTests`; e2e `admin-shop-params` | |
| UC-AI-08 Trợ lý chat AI | Guest, Member | **Thiếu** trên `main` (code ở nhánh `feature/ai-chat` cũ) | Thiếu | – | Làm sớm (PR 6): nhánh mới từ `main`, mang code sang và sửa cho khớp |
| UC-LOV-01 Tarot, Thần số học | Guest, Member | – (tính trên trình duyệt) | Có (`#love-corner`) | e2e `love-corner` | |

### UC-BKG – Đặt chỗ

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-BKG-01 Đặt chỗ | Member | Có (`POST /api/bookings`, từ chi tiết quán hoặc chặng plan) | Thiếu | `BookingTests` | |
| UC-BKG-02 Khách hủy đơn | Member | Có | Thiếu | `BookingTests` | |
| UC-BKG-03 Xác nhận, từ chối đơn | Shop | Có (`/api/shop/bookings/*`) | Thiếu | `BookingTests` | |
| UC-BKG-04 Shop hủy đơn đã xác nhận | Shop | Có | Thiếu | `BookingTests`, `ModerationRuleTests` | |
| UC-BKG-05 Ghi nhận khách đến, không đến | Shop | Có | Thiếu | `BookingTests`, `ModerationRuleTests` | |

### UC-MOD – Kiểm duyệt

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-MOD-01 Báo cáo | Member, Shop | Có (`POST /api/reports`, `GET /api/me/reports`) | Thiếu (không có nút báo cáo ở web) | `ModerationTests`, `ModerationRuleTests` | |
| UC-MOD-02 Xử lý báo cáo | Staff | Có | Có (`/admin/reports`) | `AdminModerationTests`; e2e `admin-moderation` | |
| UC-MOD-03 Cảnh cáo, khóa có thời hạn | Staff, Admin | Có | Có (qua báo cáo; Admin trực tiếp ở `/admin/users`) | `AdminModerationTests`, `ModerationTests` | |
| UC-MOD-04 Ban vĩnh viễn | Admin | Có | Có | `ModerationRuleTests` | |
| UC-MOD-05 Gỡ xử phạt | Staff, Admin | Có | Có | `AdminModerationTests` | |
| UC-MOD-06 Gửi kháng nghị | Member, Shop | Có | Có (`RestrictedPage`) | `ModerationTests`; e2e `restricted` | |
| UC-MOD-07 Xử lý kháng nghị | Staff, Admin | Có | Có (`/admin/appeals`) | `AdminModerationTests`; e2e `admin-moderation` | |

### UC-ADM – Quản trị

| Use case | Tác nhân | Backend | Giao diện | Test | Ghi chú |
| --- | --- | --- | --- | --- | --- |
| UC-ADM-01 Quản lý tài khoản và Staff | Admin | Có | Có (`/admin/users`) | `AdminAccountsStatsAuditTests`; e2e `admin-accounts-stats-audit` | |
| UC-ADM-02 Xem thống kê | Admin | Có | Có (`/admin/stats`) | như trên | |
| UC-ADM-03 Xem nhật ký | Admin | Có | Có (`/admin/audit`) | như trên, `AuditLogTests` | |
| UC-ADM-04 Khôi phục dữ liệu từ nhật ký | Admin | Có | Có (`/admin/audit`) | `AdminTests`, `AuditLogTests` | |

### Chức năng phụ không có mã use case

| Chức năng | Backend | Giao diện | Ghi chú |
| --- | --- | --- | --- |
| Thông báo (danh sách, đã đọc, realtime) | Có (`/api/notifications*`, SignalR) | Thiếu | Cần cho hầu hết luồng Member, Shop (BR-MOD-12, BR-PLC-10, đặt chỗ) |
| Danh mục loại reaction (Admin) | Có | Thiếu | BR-SOC-03 |
| Danh mục địa điểm, tag, sở thích (Admin) | Thiếu | Thiếu | TODO mục "Quản trị danh mục" |

## Thành phần web có sẵn mà chưa dùng

- `components/recommendation/FairnessStudio.tsx`: không được import ở đâu.
- `profileApi.changePassword`, `uploadAvatar`: đang tắt, chờ màn đổi mật khẩu và tải ảnh đại diện.
- `components/demo/*`: phòng thử thiết kế, chỉ mở ở máy dev.
