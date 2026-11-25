# Đối chiếu use case SRS với màn hình web

Rà ngày 15/11/2026 trên `web/` (web người dùng) và `admin/` (web quản trị), commit `dfad256`. Nguồn use case:
`docs/Lovespot – SRS.md`. Chỉ ghi hiện trạng và đề xuất thứ tự làm; chưa code màn hình mới.

**Trạng thái:** **Có** = có màn hình và đã nối API thật · **Một phần** = có màn hình nhưng thiếu bước hoặc chưa nối đủ API ·
**Chưa có** = chưa có màn hình (API backend đã có, trừ khi ghi khác).

**Điều hướng của `web/`:** không dùng router; `src/routing.ts` đọc và ghi hash, `App.tsx` đổi màn hình theo đó: `#home` (mặc định),
`#places`, `#place/<id>`, `#plan/<id>`, `#itinerary` (cũng `#recommend`), `#profile`, `#auth` hoặc `#login`, `#register`. Hoàn tất hồ sơ và đồng ý
chính sách mới hiện tự động sau khi đăng nhập (`OnboardingPage`), không có route riêng.

**E2E:** `web/e2e/*.spec.ts` (Playwright), chạy `npm run e2e` trong `web/`: tự bật API local (Development) và bản build qua
`vite preview` có CSP của staging ở chế độ chặn; test fail khi có vi phạm CSP.

## Tóm tắt

Đếm theo use case của SRS, gồm cả use case làm ở web quản trị (UC-PLC-05, 07, 09; UC-MOD-02..05, 07; UC-AI-06). Việc định kỳ
không cần màn hình nên không đếm.

| Nhóm | Có | Một phần | Chưa có | Ghi chú |
| --- | --- | --- | --- | --- |
| UC-ACC (7) | 2 | 2 | 3 | Thiếu rút đồng ý, tự khóa, xóa tài khoản |
| UC-PLC (9) | 3 | 1 | 5 | Duyệt Shop có ở web quản trị (25/11/2026); phía Shop, duyệt quán đề xuất chưa có |
| UC-AI (7, không tính UC-AI-07 định kỳ) | 2 | 2 | 3 | Quản lý plan có; cấu hình gói có ở web quản trị; AI gợi ý, tạo plan một phần; mua gói, chat AI chưa |
| UC-SOC (11) | 0 | 0 | 11 | Chưa có bảng tin; chỉ hiện review trong chi tiết quán |
| UC-MAT (12) | 0 | 0 | 12 | Chưa có ghép đôi, Couple, kết nối, follow, chặn, tìm người |
| UC-MSG (4) | 0 | 0 | 4 | Chưa có nhắn tin, chưa nối SignalR |
| UC-BKG (5, không tính UC-BKG-06 định kỳ) | 0 | 0 | 5 | Chưa có đặt chỗ |
| UC-MOD (7, không tính UC-MOD-08 định kỳ) | 6 | 0 | 1 | Màn hình giới hạn, kháng nghị; phía Staff, Admin có ở web quản trị (24/11/2026); người dùng gửi báo cáo chưa có |
| UC-ADM (4) | 0 | 0 | 4 | `admin/` mới có khung menu và danh sách địa điểm; chưa deploy |
| **Tổng (66)** | **6** | **5** | **55** | |

## Bản đồ hiện có

- **`components/itinerary/ItineraryMap.tsx`**: bản đồ Leaflet của **plan do AI tạo** trong trang `#itinerary` (`ItineraryPlanner`):
  marker đánh số theo chặng, popup tên quán, giá, link Google Maps. Dữ liệu là kết quả `POST /api/ai/plans`.
- **`components/itinerary/ManualRouteMapView.tsx`**: bản đồ Leaflet của **lộ trình tự chọn** trong `#itinerary` (giỏ quán người dùng
  chọn), có link mở chỉ đường trên Google Maps; mở dạng cửa sổ qua `RouteMapModal`.
- **`components/places/PlaceMap.tsx`** (UC-PLC-01, 16/11/2026): bản đồ địa điểm dùng chung cho `#places` (mọi quán theo bộ lọc,
  "Tìm trong khu vực này" lọc theo khung bản đồ) và `#place/<id>` (một quán). Marker là `circleMarker` (SVG), popup dựng bằng DOM:
  không cần ảnh marker, không chèn HTML từ dữ liệu quán.
- Ô bản đồ của cả ba lấy từ `server.arcgisonline.com` (Esri), lỗi thì chuyển sang `tile.openstreetmap.fr` (OSM HOT); CSP đã cho phép.
- Góc cả ba bản đồ luôn ghi "© OpenStreetMap contributors" (BR-PLC-22, `components/map/attribution.ts`), không phụ thuộc nguồn ô
  bản đồ. Trang `#place/<id>` của quán có `dataProvider = osm` (cột `places.data_provider`, ERD bản 14) ghi thêm "Dữ liệu quán:
  © OpenStreetMap contributors"; e2e `e2e/osm-attribution.spec.ts`.
- **UC-PLC-01 đã có màn hình** (`#places`, `#place/<id>`): Guest xem được; lọc theo từ khóa, danh mục, tag (quán có tất cả tag đã
  chọn), khoảng giá; danh sách và bản đồ đồng bộ (điện thoại chuyển qua lại); chi tiết quán có ảnh, giờ mở, giá, tag, Shop, review,
  nút lưu, nút chỉ đường. `FilterBar` viết lại theo dữ liệu từ `GET /api/categories`, `GET /api/place-tags`.

## Theo thứ tự ưu tiên đề xuất

Thứ tự: luồng chính của người dùng (vào app, tìm quán, lên plan) → kết nối giữa người dùng → đặt chỗ và phía Shop → gói → quản trị.
Trong mỗi nhóm, use case xếp theo thứ tự nên làm.

### Ưu tiên 1 – Tài khoản và khám phá địa điểm (Guest → Member)

| UC | Tên | Trạng thái | Màn hình (route) | API đã nối | Còn thiếu |
| --- | --- | --- | --- | --- | --- |
| UC-ACC-01 | Đăng ký | Có | `#register` (`AuthPage`) → `OnboardingPage` | Cognito (Amplify) hoặc `POST /api/demo/token`, `/api/dev/token`; `POST /api/me/sign-in`; `GET /api/genders`, `/api/interests`, `/api/policy`; `POST /api/me/profile` | Google, Facebook (BR-ACC-13) |
| UC-ACC-02 | Đăng nhập | Có | `#login` (`AuthPage`) | Như trên; `POST /api/me/consents` (đồng ý chính sách mới) | Google, Facebook. Người bị khóa vào màn hình giới hạn (UC-MOD-06) |
| UC-PLC-01 | Xem bản đồ và địa điểm | Có | `#places` (`PlacesPage`: bộ lọc `FilterBar`, danh sách, `PlaceMap`), `#place/<id>` (`PlaceDetailPage`) | `GET /api/places` (lọc `q`, danh mục, tag, giá, khung bản đồ), `/api/categories`, `/api/place-tags`, `/api/places/{id}`, `/api/places/{id}/posts` | e2e `e2e/places.spec.ts` |
| UC-PLC-02 | Chỉ đường | Một phần | Nút "Chỉ đường" ở `#place/<id>`; `#itinerary`: `ManualRouteMapView`, `ItineraryMap` | Không (link Google Maps) | SRS ghi "Map Service trả lộ trình"; hiện mở chỉ đường của Google Maps tới tọa độ quán |
| UC-PLC-03 | Lưu địa điểm | Có | Nút lưu ở `#place/<id>` và `#itinerary`; tab "Yêu thích" ở `#profile` | `GET`, `PUT`, `DELETE /api/me/saved-places` | Nút lưu trong `DetailModal` của trang chủ |
| UC-AI-01 | AI gợi ý địa điểm | Một phần | `#itinerary` (`ItineraryPlanner`) | `POST /api/ai/place-suggestions` | Khu vực chọn theo quận cố định (`data/hcmLocations.ts`), chưa chọn trên bản đồ |
| UC-AI-02 | AI tạo plan hẹn hò | Một phần | `#itinerary` (`ItineraryPlanner`, `ItineraryMap`) | `POST /api/ai/plans`; lưu bằng `POST /api/plans` | Chọn plan cho Couple (`forCouple`) |
| UC-AI-03 | Quản lý plan | Có | Tab "Lịch trình đã lưu" ở `#profile` (plan cá nhân và plan chung Couple; nhãn plan chung, đã chia sẻ, chỉ xem) → `#plan/<id>` (`PlanPage`: tên, ngày, chặng, bản đồ) | `GET /api/plans`, `GET`, `PATCH`, `DELETE /api/plans/{id}`; `POST`, `PATCH`, `DELETE /api/plans/{id}/items`, `PUT .../items/order`; tìm quán `GET /api/places?q=` | Sửa giờ, ghi chú, đổi quán, thứ tự, thêm, xóa chặng; chia sẻ chỉ người tạo (BR-AI-16); Couple kết thúc thì chỉ xem (BR-AI-17); chặng có đơn không đổi quán, không xóa (BR-BKG-10). Đặt chỗ từ chặng chờ UC-BKG-01. e2e `e2e/plans.spec.ts` |
| UC-ACC-04 | Cập nhật hồ sơ | Một phần | `#profile` | `GET /api/me`, `PATCH /api/me/profile` | Chỉ sửa giới thiệu và ảnh đại diện (ô URL, biến tên là `editPhone`); thiếu sở thích, giới tính muốn tìm, số điện thoại; tải ảnh chờ S3 |
| UC-ACC-03 | Quên mật khẩu | Một phần | `#login` → "Quên mật khẩu?" | Cognito (`resetPassword`) | Chỉ khi bật Cognito (Demo ẩn nút); chỉ qua email |
| UC-MOD-06 | Gửi kháng nghị (màn hình giới hạn) | Có | Tự hiện khi tài khoản `suspended`, `banned` (`RestrictedPage`), mọi route khác bị thay | `POST /api/me/sign-in` (`restriction`), `GET /api/me/sanctions`, `POST /api/me/sanctions/{id}/appeals` | Bị khóa giữa lúc dùng: API trả `ACC_RESTRICTED` thì tự chuyển sang màn hình này. e2e `e2e/restricted.spec.ts` |
| UC-ACC-06 | Tự khóa tài khoản | Chưa có | – | – | `POST /api/me/deactivate` (hỏi đồng ý hủy đơn sắp tới) |
| UC-ACC-07 | Xóa tài khoản | Chưa có | – | – | `POST /api/me/delete` |
| UC-ACC-05 | Rút lại đồng ý | Chưa có | – | – | `POST /api/me/consents/revoke` |
| UC-SOC-01 | Xem bài đăng | Chưa có | – | Chỉ review trong `DetailModal` | Bảng tin `GET /api/feed` (tab Tất cả, Đang theo dõi), bài của một người, trang Shop |

### Ưu tiên 2 – Kết nối giữa người dùng

| UC | Tên | Trạng thái | Màn hình (route) | API đã nối | Còn thiếu |
| --- | --- | --- | --- | --- | --- |
| UC-MAT-01 | Quẹt hồ sơ | Chưa có | – | – | `GET /api/matching/suggestions`, `POST /api/matching/swipes` |
| UC-MAT-02 | Xem danh sách match | Chưa có | – | – | `GET /api/matches` |
| UC-MSG-01 | Nhắn tin với người dùng | Chưa có | – | – | `/api/conversations*`, SignalR `/hubs/chat` (web chưa có client SignalR) |
| UC-MAT-04 | Gửi, rút lời mời Couple | Chưa có | – | – | `/api/couples/invitations` |
| UC-MAT-05 | Chấp nhận, từ chối lời mời Couple | Chưa có | – | – | `.../accept`, `.../decline` |
| UC-MAT-06 | Kết thúc Couple | Chưa có | – | – | `GET`, `PATCH /api/couple`, `POST /api/couple/end`; hiện "Tạm khóa" khi `partnerDeactivated` |
| UC-MAT-03 | Hủy match | Chưa có | – | – | `DELETE /api/matches/{id}` |
| UC-MAT-12 | Tìm kiếm người dùng | Chưa có | – | – | `GET /api/users/search`, `GET /api/users/{id}` (QR, link hồ sơ) |
| UC-MAT-07 | Gửi, rút lời mời kết nối | Chưa có | – | – | `/api/connections` |
| UC-MAT-08 | Chấp nhận, từ chối kết nối | Chưa có | – | – | `.../accept`, `.../decline` |
| UC-MAT-09 | Hủy kết nối | Chưa có | – | – | `.../remove` |
| UC-MAT-10 | Follow, bỏ follow | Chưa có | – | – | `/api/follows/*`, `/api/me/following/*`, `/api/me/followers` |
| UC-MAT-11 | Chặn, bỏ chặn | Chưa có | – | – | `/api/blocks` |
| UC-MSG-04 | Xóa tin nhắn | Chưa có | – | – | `DELETE /api/messages/{id}` |
| (thông báo) | Danh sách thông báo | Chưa có | – | – | `/api/notifications*` và sự kiện realtime qua SignalR |
| UC-SOC-02 | Đăng bài | Chưa có | – | – | `POST /api/posts` (ảnh chờ S3) |
| UC-SOC-06 | Thả reaction | Chưa có | – | – | `PUT`, `DELETE /api/posts/{id}/reaction`, `/api/comments/{id}/reaction` |
| UC-SOC-07 | Bình luận, trả lời | Chưa có | – | – | `/api/posts/{id}/comments`, `/api/comments/{id}` |
| UC-SOC-04 | Sửa, xóa bài | Chưa có | – | – | `PATCH`, `DELETE /api/posts/{id}` |
| UC-SOC-05 | Khôi phục bài từ thùng rác | Chưa có | – | – | `POST /api/posts/{id}/restore` |
| UC-SOC-08 | Repost | Chưa có | – | – | `POST /api/posts` (`repost`) |
| UC-SOC-09 | Lưu bài | Chưa có | – | – | `/api/me/saved-posts` |
| UC-SOC-10 | Nhắc tên | Chưa có | – | – | `mentions` trong bài, bình luận |
| UC-SOC-11 | Gỡ nhắc tên | Chưa có | – | – | `GET /api/me/mentions`, `DELETE /api/mentions/{id}` |
| UC-MOD-01 | Báo cáo | Chưa có | – | – | `POST /api/reports`, `GET /api/me/reports` |

### Ưu tiên 3 – Đặt chỗ và phía Shop

| UC | Tên | Trạng thái | Màn hình (route) | API đã nối | Còn thiếu |
| --- | --- | --- | --- | --- | --- |
| UC-BKG-01 | Đặt chỗ | Chưa có | – | – | `POST /api/bookings` (từ chi tiết quán hoặc từ chặng plan) |
| UC-BKG-02 | Khách hủy đơn | Chưa có | – | – | `GET /api/me/bookings`, `POST /api/bookings/{id}/cancel` |
| UC-MSG-02 | Nhắn tin với Shop | Chưa có | – | – | `POST /api/conversations/shop` |
| UC-PLC-04 | Đề xuất địa điểm | Chưa có | – | – | `POST /api/place-proposals`, `GET /api/me/place-proposals` |
| UC-PLC-06 | Đăng ký nhận quản lý địa điểm | Chưa có | – | – | `POST /api/shop/account`, `POST`, `PUT /api/shop/registration` |
| UC-BKG-03 | Xác nhận, từ chối đơn | Chưa có | – | – | `/api/shop/bookings/{id}/confirm`, `/reject` |
| UC-BKG-04 | Shop hủy đơn đã xác nhận | Chưa có | – | – | `/api/shop/bookings/{id}/cancel` |
| UC-BKG-05 | Ghi nhận khách đến, không đến | Chưa có | – | – | `/api/shop/bookings/{id}/done`, `/no-show` |
| UC-MSG-03 | Shop nhắn với khách | Chưa có | – | – | `POST /api/shop/conversations` |
| UC-PLC-08 | Cấu hình cọc | Chưa có | – | – | `PUT /api/shop/deposit` |
| UC-SOC-03 | Shop đăng bài giới thiệu | Chưa có | – | – | `POST /api/posts` (`shop_intro`) |

### Ưu tiên 4 – Gói và AI mở rộng

| UC | Tên | Trạng thái | Màn hình (route) | API đã nối | Còn thiếu |
| --- | --- | --- | --- | --- | --- |
| UC-AI-04 | Mua, nâng cấp gói | Chưa có | – | – | Đang tắt bán gói; `/api/billing/*`, cổng thanh toán thật chưa chốt |
| UC-AI-05 | Thanh toán lại | Chưa có | – | – | Như trên |
| UC-AI-08 | Trợ lý chat AI | Chưa có | – | – | Code ở PR `feature/ai-chat` chưa merge |

### Việc định kỳ (không cần màn hình)

UC-AI-07 (gói hết hạn), UC-BKG-06 (tự đóng đơn quá giờ), UC-MOD-08 (tự mở khóa khi hết hạn): chạy ở backend; người dùng chỉ thấy kết
quả qua thông báo (khi có màn hình thông báo).

## Web quản trị `admin/` (Staff, Admin)

Hiện trạng: React Router, menu theo vai trò (`app/navigation.ts`), đăng nhập **chỉ bằng `POST /api/dev/token`** (chạy được ở máy dev),
`GET /api/admin/me` để biết vai trò. Chỉ mục **Địa điểm** có trang thật (`features/places/PlacesPage.tsx`: danh sách, tìm kiếm qua
`GET /api/places`); các mục khác là trang giữ chỗ (`ModulePlaceholder`). **Chưa deploy** lên staging (compose không có service
`admin`, Caddy không có đường dẫn). Trước khi làm từng màn hình cần: đăng nhập Cognito (Staff đổi mật khẩu tạm), cách deploy.

| UC | Tên | Vai trò | Trạng thái | Route | Còn thiếu |
| --- | --- | --- | --- | --- | --- |
| UC-MOD-02 | Xử lý báo cáo | Staff | Có | `/reports` | `GET /api/admin/reports`, `.../resolve`, `.../reject` (kèm số lần vi phạm, 5 tin trước, 5 tin sau) |
| UC-MOD-03 | Cảnh cáo, khóa có thời hạn | Staff | Có | `/reports` | `POST /api/admin/users/{id}/sanctions` |
| UC-MOD-04 | Ban vĩnh viễn | Admin | Có | `/reports` | Như trên, `type = ban` |
| UC-MOD-05 | Gỡ xử phạt | Staff, Admin | Có | `/reports` | `POST /api/admin/sanctions/{id}/lift` |
| UC-MOD-07 | Xử lý kháng nghị | Staff, Admin | Có | `/appeals` | `GET /api/admin/appeals`, `.../accept`, `.../reject` |
| UC-PLC-05 | Duyệt địa điểm đề xuất | Staff | Chưa có | `/places` | `GET /api/admin/place-proposals`, `.../approve`, `.../reject` |
| (Staff sửa, ẩn địa điểm) | Quản lý địa điểm | Staff | Một phần | `/places` | Đã có danh sách, tìm kiếm; thiếu sửa, ẩn (`GET`, `PATCH /api/admin/places/{id}`) |
| UC-PLC-07 | Duyệt Shop | Admin | Có | `/shops` | `GET /api/admin/shops`, `.../approve`, `.../reject` (từ chối bắt buộc lý do) |
| UC-PLC-09 | Nạp dữ liệu địa điểm | Admin | Chưa có | – | Hiện chạy bằng công cụ dòng lệnh (`Lovespot.Tools`); chưa có mục menu |
| UC-AI-06 | Cấu hình gói | Admin | Có | `/packages` | `/api/admin/packages` (tạo, sửa, ngừng bán, bán lại đều bắt buộc lý do; ẩn ô lượt AI); tham số vận hành `GET`, `PUT /api/admin/settings` (bắt buộc lý do) |
| (loại lỗi, reaction) | Danh mục loại lỗi, loại reaction | Admin | Chưa có | – | `/api/admin/violation-types`, `/api/admin/reaction-types`; chưa có mục menu |
| UC-ADM-01 | Quản lý tài khoản và Staff | Admin | Chưa có | `/users` | `GET /api/admin/users`, `POST /api/admin/staff`, vô hiệu, mở lại |
| UC-ADM-02 | Xem thống kê | Admin | Chưa có | `/stats` | `GET /api/admin/stats/overview`, `/series` |
| UC-ADM-03 | Xem nhật ký | Admin | Chưa có | `/audit` | `GET /api/admin/audit-logs`, `/tables`, `/{id}` |
| UC-ADM-04 | Khôi phục dữ liệu từ nhật ký | Admin | Chưa có | `/audit` | `.../restore/preview`, `.../restore` (xử lý 5 loại xung đột, bắt buộc lý do) |

## Thành phần web có sẵn mà chưa dùng

- `components/recommendation/FairnessStudio.tsx`: không được import ở đâu. (`FilterBar` đã dùng cho `#places`.)
- `profileApi.changePassword`, `uploadAvatar`: tắt (`PASSWORD_CHANGE_AVAILABLE`, `AVATAR_UPLOAD_AVAILABLE` = `false`), chờ màn hình
  đổi mật khẩu (Cognito `updatePassword`) và S3.
- `components/demo/*`: phòng thử thiết kế, chỉ mở ở máy dev (`/demo`), không vào bản build staging.
