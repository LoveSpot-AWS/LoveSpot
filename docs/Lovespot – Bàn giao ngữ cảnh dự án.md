# Lovespot – Bàn giao ngữ cảnh dự án

Oct 26, 2026 · @Dac

## Cách dùng tài liệu này

Mở cuộc trò chuyện mới và dán link của **hai tài liệu** sau, kèm yêu cầu đọc trước khi làm tiếp:

1. **Tài liệu này** (Bàn giao ngữ cảnh): tổng quan, quyết định thiết kế dữ liệu, mã nguồn ERD bản 15, trạng thái tài liệu.
2. **[Lovespot – Business Rules](https://claude.ai/artifact/8GUHqxBay9Bzi8AsKpjYFy)**: toàn bộ quy tắc nghiệp vụ đã chốt và danh sách điểm chưa chốt. Đây là nguồn sự thật về quy tắc; khi hai tài liệu khác nhau thì theo Business Rules.

Câu mở đầu gợi ý cho chat mới:

```
Tôi đang làm dự án Lovespot. Hãy đọc hết hai tài liệu này trước khi làm tiếp:
- <link Bàn giao ngữ cảnh>
- <link Business Rules>
Bước tiếp theo là: <việc muốn làm>. Chỗ nào chưa chốt thì hỏi, không tự suy diễn.
```

Các file Figma (ERD, flow) nằm trong tài khoản Figma của bạn; Claude không giữ link của chúng. Nếu muốn chat mới sửa tiếp đúng file, hãy dán thêm link FigJam. Nếu không, chat mới có thể vẽ lại ERD từ mã nguồn ở phần dưới.

## Tổng quan dự án

Lovespot là app giúp cặp đôi tìm chỗ ăn uống, nghỉ ngơi để hẹn hò, kết hợp ghép đôi và một mạng xã hội theo hướng LinkedIn chuyên giới thiệu, recommend địa điểm.

**Chức năng chính phase 1:** ghép đôi và Couple; bản đồ và địa điểm (dữ liệu quán đã thu thập sẵn); AI gợi ý địa điểm và tạo plan hẹn hò; mạng xã hội (bài đăng, reaction, bình luận, repost, mention, kết nối, follow); nhắn tin (người với người, khách với Shop); đặt chỗ tại quán có Shop; gói dịch vụ và hạn mức AI; báo cáo, xử phạt, kháng nghị; nhật ký và khôi phục dữ liệu.

| Actor | Vai trò |
| --- | --- |
| Guest | Chưa đăng nhập, chỉ xem |
| Member | Kế thừa Guest; tách thành Single và Couple |
| Shop | Mỗi quán một tài khoản riêng, nhận quản lý một địa điểm có sẵn |
| Staff | Nhân viên nền tảng: kiểm duyệt, xử lý báo cáo, cảnh cáo, khóa có thời hạn |
| Admin | Kế thừa Staff; ban vĩnh viễn, duyệt Shop, cấu hình gói, xem và khôi phục từ nhật ký |
| Map Service | Bên ngoài: bản đồ, chỉ đường |
| Payment Gateway | Bên ngoài: chỉ dùng cho mua gói |

AI gợi ý là module nội bộ, **không phải actor**.

**Công nghệ đã chọn:** cơ sở dữ liệu PostgreSQL; hệ thống chạy trên AWS (RDS for PostgreSQL hoặc Aurora PostgreSQL, chưa chốt); backend ASP.NET Core (C#) theo kiến trúc ba lớp Api → Business → DataAccess; phase 1 chỉ làm web, chưa có app mobile: web người dùng React + Vite cho Guest, Member và Shop, web quản trị React + Vite riêng cho Staff và Admin. Chi tiết và các đề xuất chờ duyệt ở tài liệu Lovespot – Kiến trúc FE và BE.

## Trạng thái tài liệu và bước tiếp theo

Business Rules đã xong; bước kế tiếp là cập nhật Use Case Diagram rồi viết SRS.

| Tài liệu | Tình trạng |
| --- | --- |
| Business Rules | Xong, kèm 22 điểm chưa chốt và các quy tắc Đề xuất chờ duyệt |
| ERD | Bản 15: mã nguồn và bảng enum ở phần dưới; file Figma "Lovespot-ERD-v11" đã cập nhật lên bản 12 (nên đổi tên file); hai bảng chat AI của bản 13 chưa vẽ trên Figma; cột PLACES.data\_provider của bản 14 và USER\_SANCTIONS.lift\_type của bản 15 chưa vẽ trên Figma |
| Use Case Diagram | Có bản tổng quan nhưng đã cũ: thiếu mạng xã hội, kết nối, chặn, nhắn tin với Shop; vẫn có cổng thanh toán trong đặt chỗ |
| Swimlane flow | Có trên Figma; một số flow đã cũ (xem phần cuối) |
| SRS, đặc tả Use Case, Data Dictionary | Chưa có |
| State Transition, Sequence Diagram | Chưa có |
| Kiến trúc, sơ đồ triển khai AWS, API, Wireframe | Chưa có |
| Test Plan, Test Cases | Chưa có |

**Thứ tự đã thống nhất:**

1. Business Rules (xong)
2. Cập nhật Use Case Diagram theo phạm vi hiện tại
3. SRS kèm đặc tả Use Case, tham chiếu mã Business Rules
4. State Transition Diagram cho BOOKINGS, USERS, COUPLES, CONNECTIONS, SHOPS, REPORTS, APPEALS, SUBSCRIPTIONS, PAYMENTS
5. Kiến trúc và sơ đồ triển khai AWS, sau đó Sequence Diagram cho đặt chỗ, ghép đôi, AI gợi ý, nâng cấp gói
6. Data Dictionary, API Specification, Wireframe

**Cách làm việc đã thống nhất:** chỗ nào chưa chốt thì hỏi để chốt, không tự bịa; quyết định mới ghi vào Business Rules trước rồi mới cập nhật các tài liệu khác.

## Quyết định thiết kế dữ liệu

Những quyết định dưới đây giải thích vì sao ERD có hình dạng hiện tại; đừng thay đổi khi chưa bàn lại.

| Chủ đề | Quyết định | Lý do |
| --- | --- | --- |
| Lịch sử dữ liệu | Một bảng `AUDIT_LOGS` chung cho mọi lịch sử thay đổi và xóa, ghi bằng trigger, dữ liệu trước và sau dạng JSON | Không phải tạo bảng lịch sử riêng cho từng bảng; dựng lại dòng cũ bằng `jsonb_populate_record` |
| `AUDIT_LOGS` độc lập | Không có khóa ngoại nào; liên kết logic qua `table_name`, `record_id`, `actor_type`, `actor_id` | Log phải tồn tại sau khi dữ liệu gốc bị xóa; người thay đổi có thể là hệ thống, cổng thanh toán, script, AI |
| Bảng nhãn audit | Đã bỏ `AUDIT_FIELD_LABELS` | Không cần thiết ở phase 1 |
| Liên kết đa hình | `REPORTS` (`target_type` + `target_id`) và `AUDIT_LOGS` không dùng khóa ngoại cho đối tượng | Một cột không thể là khóa ngoại tới nhiều bảng |
| Xóa | Bảng chính dùng xóa mềm (`deleted_at`); xóa tài khoản thì ẩn danh hóa | Giữ bằng chứng vi phạm và dữ liệu tài chính |
| Thời gian | Mọi bảng có `created_at` (trừ `GENDERS`), bảng hay sửa có `updated_at`, mốc trạng thái riêng (`confirmed_at`, `paid_at`…); lưu UTC | Phân tích và truy vết |
| Đếm vi phạm | Không có cột đếm, đếm bằng truy vấn trên `USER_SANCTIONS` có index `(user_id, type)` | Tránh lệch dữ liệu; nhanh nhờ index, kể cả 10 triệu người dùng |
| Shop | Mỗi Shop một tài khoản (`SHOPS.owner_user_id`), không có bảng thành viên Shop | Đã cân nhắc `SHOP_MEMBERS` và bỏ vì phức tạp |
| Nhắn tin | `CONVERSATIONS` có `type` (`direct`, `shop`); mỗi cặp một cuộc trò chuyện; người nhận suy ra từ cuộc trò chuyện | Không cần cột người nhận, không cần `sent_as` |
| Tiền | `PAYMENTS` chỉ dùng cho mua gói, quan hệ một-nhiều với `SUBSCRIPTIONS`; cọc đặt chỗ đi ngoài hệ thống; không có ví | Lovespot không giữ tiền của người khác |
| Gói | `PACKAGES` dùng chung cho user và Shop; `ai_quota` giữ cột nhưng không dùng từ 20/11/2026 (không giới hạn lượt AI) | Bật thu phí chỉ cần đổi dữ liệu |
| Ghép đôi | `SWIPES` lưu từng chiều; `MATCHES` lưu kết quả, `user1_id` < `user2_id`, unique theo cặp | Kiểm tra chiều ngược lại và chống tạo trùng khi hai người cùng bấm |
| Enum | Giá trị enum ghi ở các bảng đặc tả `ENUM_<BẢNG>` trong ERD | Đọc nhanh các trạng thái |
| Couple | Mỗi lần mời là một dòng COUPLES; tối đa một lời mời pending mỗi cặp (unique index có điều kiện); tối đa một Couple active mỗi người (trigger có khóa dòng, bên chấp nhận sau bị từ chối và thao tác lại); lập lại Couple dùng lại dòng MATCHES cũ | Giữ lịch sử từng lần mời; không tạo hai Couple khi chấp nhận cùng lúc; không cần đếm số lần chia tay |
| Kết nối | Mỗi lời mời là một dòng CONNECTIONS; mỗi cặp tối đa một dòng pending hoặc accepted (unique index có điều kiện trên cặp đã sắp thứ tự) | Giữ lịch sử mời, từ chối, hủy; cho phép kết nối lại |
| Đăng nhập | Amazon Cognito giữ mật khẩu và liên kết Google, Facebook; USERS có cognito\_sub (unique), bỏ password\_hash, không dùng bảng USER\_IDENTITIES. Vai trò và trạng thái tài khoản vẫn đọc từ USERS | Theo kiến trúc AWS đã duyệt; khóa tài khoản có hiệu lực ngay, không phụ thuộc token |
| Tham số vận hành | Bảng SYSTEM\_SETTINGS dạng key–value (value là JSON) cho các tham số ở SRS mục 12: thời hạn thùng rác, ngưỡng no\_show, ngưỡng Shop hủy đơn, bậc xử phạt, thời hạn lưu nhật ký. Giá gói vẫn nằm ở PACKAGES; giới hạn tốc độ AI là tham số ai.rate\_limit\_per\_minute (mặc định 5). Bật ghi nhật ký cho bảng này | BR-ADM-12: Admin chỉnh trên web quản trị, không cần triển khai lại |
| Tạo dòng USERS | Backend tạo dòng USERS ở lần gọi API hoàn tất hồ sơ đầu tiên (ngày sinh, giới tính), kiểm tra đủ 18 tuổi tại đây. Không dùng Lambda Post Confirmation | BR-ACC-14; bớt một Lambda phải quản lý |
| Kiểm tra lượt AI | Từ 20/11/2026 bỏ đếm lượt theo ngày (nhóm AI chốt không giới hạn lượt): backend chỉ giới hạn tốc độ, đếm AI\_REQUESTS trong 1 phút theo user\_id hoặc client\_ip\_hash và so với ai.rate\_limit\_per\_minute. AI\_service trả fallback và fallback\_reason khi LLM lỗi hoặc hết hạn mức OpenRouter, chỉ để web hiện thông báo và để thống kê. Từ 17/11/2026 (thay quyết định 15/11): AiPlans lấy địa điểm ứng viên từ database rồi gọi service FastAPI riêng (AI\_service, TOPSIS + LLM) qua HTTP nội bộ bằng HttpAiClient có khóa nội bộ; backend loại mọi place\_id ngoài danh sách. LLM: OpenRouter (NVIDIA Nemotron) cho cả dev và production, không dùng Amazon Bedrock (18/11/2026). Review cào chỉ là tín hiệu nội bộ cho AI (BR-PLC-21). | BR-AI-02; khác bước 5 của PDF AWS |
| Giao diện web (20/11/2026) | Web theo bản nhóm AI đã chốt (6a8a529 + 1ecefd4): bỏ bộ lọc trên Bản đồ và dòng lượt AI còn lại; vẫn giữ 'Gợi ý cho cả hai' cho Couple và ô sở thích cho Guest dạng thu gọn. Thêm Góc Tình Yêu (Tarot, Thần số học), ẩn với Shop. Dark mode các trang còn lại để sau. Ảnh Tarot Rider-Waite-Smith lấy từ Steve-P.org, cần ghi nguồn trước khi deploy. | BR-AI-06, BR-AI-19, BR-LOV-01..04; UC-PLC-01 |
| Staging chạy thật (23/11/2026) | Thứ tự: staging thật trước, production sau. Staging tắt Demo, đăng nhập Cognito thật, chạy AI\_service + OpenRouter thật trên cùng máy EC2, dữ liệu quán v5 đầy đủ. Production giữ BR-PLC-23: chỉ quán OSM, không review cào. Sửa tận gốc lỗi 403 ảnh: script deploy dùng umask 022 khi git checkout. | BR-PLC-23, BR-AI-02, BR-AI-15 |
| Admin kiểm duyệt (24/11/2026) | Làm đủ 7 màn admin trước khi quay video, chia 3 PR. Đếm vi phạm trong 12 tháng gần nhất; gỡ xử phạt chọn Xử sai (không tính) hoặc Gỡ sớm (vẫn tính); Staff chỉ xử phạt qua báo cáo, Admin xử phạt trực tiếp được; ô lượt AI của gói ẩn trên web quản trị; mọi thao tác gói (tạo, sửa, ngừng bán, bán lại) bắt buộc lý do. ERD bản 15: thêm USER\_SANCTIONS.lift\_type (wrong\_decision, early\_lift); tham số moderation.violation\_window\_months = 12. | BR-MOD-06, BR-MOD-07, BR-MOD-21, BR-AI-10; UC-MOD-03, UC-MOD-05, UC-AI-06 |
| Web còn thiếu (25/11/2026) | Khảo sát 68 use case: backend gần đủ, thiếu chủ yếu giao diện web người dùng. Làm theo thứ tự: 2 màn Staff (duyệt địa điểm đề xuất; sửa, ẩn, hiện địa điểm), danh mục reaction, rồi trợ lý chat AI (UC-AI-08) làm sớm ngay sau đó, sau mới tới các màn web Member và Shop. Gỡ nhắc tên: tên còn hiện dạng chữ thường. Chặn Shop: ẩn luôn địa điểm của Shop. Ảnh bài đăng tải lên kho riêng (S3 + CloudFront), không nhận URL. Xác thực số điện thoại trước khi đăng bài chưa bắt buộc ở giai đoạn này. | BR-SOC-09, BR-SOC-16, BR-MAT-24, BR-ACC-17; UC-AI-08, UC-SOC-02, UC-SOC-11 |
| Nhập dữ liệu quán cào (17/11/2026) | PLACES.id = UUID v5 từ external\_id (nhập lại không nhân đôi, không đổi cấu trúc bảng). Danh mục: restaurant, fast\_food, food\_court → Nhà hàng; cafe → Cà phê; bakery, ice\_cream → danh mục mới "Bánh & tráng miệng". Tag: chỉ nhập tag món ăn tiếng Việt; tag hẹn hò suy từ review và slug tiếng Anh không nhập (chỉ FastAPI dùng nội bộ). Chưa tạo bảng review trong database: review ở file của FastAPI; tạo bảng khi FastAPI chuyển sang đọc database. File dữ liệu cào không nằm trong git: nhóm AI xóa bằng commit thường, mọi PR liên quan merge vào main bằng Squash and merge (không force push; viết lại lịch sử chỉ khi bắt buộc). Dữ liệu phát hành dạng gói zip có phiên bản + data/manifest.json (sha256), để ở bucket S3 riêng tư, chia sẻ bằng link có hạn; tải bằng scripts/fetch-data. Gói chốt cho giai đoạn test local: v5 (18/11/2026, 3.024 quán / 20.517 review; đã loại Foody HCM và 5 quán sai tọa độ qua data/exclude-venues.json). Không làm gói mới cho tới khi cào thêm dữ liệu; các lỗi dữ liệu còn lại (3 quán Thảo Điền nghi sai tọa độ, khoảng 17 quán OSM thuộc Bình Dương bị xếp vào quận TP.HCM) sửa sau. Chỉ chia sẻ gói đã làm sạch (lệnh Lovespot.Tools sanitize-reviews): bỏ cột author, che số điện thoại, email, link, tên Instagram, số tài khoản ngân hàng trong nội dung review; gói v1, v2 không chia sẻ. Toàn bộ 20.542 review thuộc quán Foody nên dữ liệu production theo BR-PLC-23 sẽ không có review; TOPSIS chấm quán OSM chủ yếu theo giá, khoảng cách, danh mục. Thực thi BR-PLC-23: làm ngay bộ nhập từ chối nguồn không được phép theo cấu hình môi trường; trước khi lên production làm thêm: cấu hình Places:AllowedDataProviders bắt buộc ở Production, kiểm lúc khởi động API không có quán nguồn cấm, gói dữ liệu production riêng chỉ có OSM. Quán và review giấy phép độc quyền (prod\_r, pilot\_p) chỉ dùng dev/staging/demo (BR-PLC-23). District và AnchorPlaceId trong API gợi ý: để PR sau. Trạng thái 17/11: DB dev đã nạp 3.030 quán (OSM 2.149, prod\_r 811, pilot\_p 70; Nhà hàng 1.823, Cà phê 939, Bánh & tráng miệng 268); nhánh feature/ai-service-integration chờ PR của nhóm AI. Nhóm AI còn nợ: kiểm X-Api-Key, gỡ CSV khỏi lịch sử git, bỏ CORS \* và /demo, prompt và câu dự phòng không trích review ngoài. Ghi nguồn OSM: BR-PLC-22. | BR-PLC-17, BR-PLC-21 |
| Nguồn dữ liệu quán (17/11/2026) | Thêm PLACES.data\_provider (chuỗi, ví dụ osm, prod\_r, pilot\_p): nhà cung cấp dữ liệu của quán nhập vào; để trống với quán do người dùng hoặc Shop tạo. Khác PLACES.source (đường vào hệ thống: imported, user, shop). Bộ nhập điền cột này; quán đã nhập được điền lại theo tiền tố external\_id một lần trong migration. Dùng để ghi nguồn OSM (BR-PLC-22) và đếm theo nguồn. ERD bản 14. | BR-PLC-17, BR-PLC-22 |
| Phạm vi nhật ký | Không bật trigger nhật ký cho SWIPES, REACTIONS, MESSAGES, AI\_REQUESTS, NOTIFICATIONS | BR-ADM-09 |
| Khóa bản ghi trong nhật ký | AUDIT\_LOGS.record\_id đổi từ uuid sang text: uuid và số ghi nguyên dạng chuỗi (ví dụ SYSTEM\_SETTINGS ghi key, CATEGORIES ghi "5"); khóa ghép ghi JSON các cột khóa theo thứ tự cột, ví dụ {"user\_id":"…","place\_id":"…"}. Trigger đọc khóa chính của bảng, không giả định cột id. Có index (table\_name, record\_id) | BR-ADM-02; các bảng khóa số, khóa chuỗi và khóa ghép vẫn tìm và khôi phục được; đổi lại là mất kiểm tra kiểu uuid |
| Hồ sơ tài khoản Shop | USERS.gender\_id và birth\_date cho phép trống; CHECK: role = member thì bắt buộc có cả hai | BR-ACC-15 |
| Shop giữ chỗ địa điểm | Unique có điều kiện SHOPS(place\_id) cho các dòng chưa bị từ chối (tính cả pending) | BR-PLC-04, BR-PLC-09 |
| Từ chối địa điểm | PLACES.status thêm rejected, thêm cột reject\_reason; NOTIFICATIONS.type thêm place\_review\_result, shop\_review\_result; target\_type thêm place | BR-PLC-10 |
| Cờ tự động | REPORTS thêm cột source (user, system); reporter\_id cho phép trống; CHECK: source = user thì bắt buộc có reporter\_id. target\_type có sẵn user và booking | BR-MOD-14 |
| Ràng buộc bổ sung (việc 3) | BOOKINGS: unique plan\_item\_id chỉ tính đơn chưa cancelled và chưa rejected. POSTS.rating CHECK 1–5 (số nguyên). SUBSCRIPTIONS: mỗi user tối đa một dòng active. GENDERS seed Nam, Nữ. SHOPS.owner\_user\_id unique, Shop bị từ chối nộp lại trên dòng cũ. CONVERSATIONS CHECK: type shop thì có shop\_id và user2\_id trống, type direct thì ngược lại. COUPLES: user1\_public và user2\_public thay is\_public, chỉ công khai khi cả hai true (BR-MAT-05) | BR-BKG-10, BR-SOC-02, BR-AI-02/03, BR-ACC-03, ERD USERS–SHOPS 1–0..1 |
| Xóa tài khoản | SHOPS.status thêm closed (Shop tự xóa); unique place\_id chỉ tính pending và approved. BANNED\_IDENTIFIERS (type: email, phone; value\_hash là băm có khóa bí mật) chặn đăng ký lại của tài khoản bị ban đã xóa; không FK, không lưu dữ liệu gốc. ck\_users\_member\_profile cho phép trống ngày sinh, giới tính khi deleted\_at có giá trị | BR-ACC-09, BR-ACC-18, BR-ACC-19 |
| Trợ lý chat AI | Thêm AI\_CHAT\_CONVERSATIONS (xóa mềm, có nhật ký) và AI\_CHAT\_MESSAGES (role user/assistant, place\_ids là mảng uuid các địa điểm AI gợi ý, ai\_request\_id trỏ về lần gọi AI; không ghi nhật ký như MESSAGES). Chỉ Member có dữ liệu; Guest không lưu. Xóa tài khoản thì xóa hẳn cả hai bảng của người đó. ERD bản 13. | BR-AI-20, BR-AI-21, BR-AI-22, BR-AI-23 |
| AI cho Guest | AI\_REQUESTS.user\_id cho phép trống với lượt gọi của Guest; thêm client\_ip\_hash (HMAC của IP, không lưu IP gốc) để đếm giới hạn theo IP. CHECK: có user\_id hoặc có client\_ip\_hash. Miễn phí: tham số billing.sales\_enabled = false, ai.guest\_daily\_quota bỏ từ 20/11/2026, thay bằng ai.rate\_limit\_per\_minute = 5 (Guest tính theo IP) | BR-AI-01, BR-AI-18, BR-AI-19 |

## Mã nguồn ERD bản 15

Đây là bản ERD mới nhất, dạng Mermaid; dán vào chat mới hoặc công cụ hỗ trợ Mermaid để vẽ lại. Các bảng `ENUM_` chỉ là ghi chú giá trị, không phải bảng thật.

```mermaid
erDiagram
  GENDERS ||--o{ USERS : "co"
  USERS ||--o{ USER_SEEKING_GENDERS : "muon tim"
  GENDERS ||--o{ USER_SEEKING_GENDERS : "la"
  USERS ||--o{ USER_INTERESTS : "thich"
  TAGS ||--o{ USER_INTERESTS : "la"
  USERS ||--o{ CONSENTS : "dong y"
  USERS ||--o{ USER_SANCTIONS : "bi xu phat"
  VIOLATION_TYPES ||--o{ USER_SANCTIONS : "theo loi"
  REPORTS |o--o{ USER_SANCTIONS : "dan den"
  USER_SANCTIONS ||--o{ APPEALS : "bi khang nghi"
  USERS ||--o{ APPEALS : "gui"
  USERS ||--o{ BLOCKS : "chan / bi chan"
  USERS ||--o{ SWIPES : "thuc hien"
  USERS ||--o{ MATCHES : "tham gia"
  USERS ||--o{ COUPLES : "tham gia"
  USERS ||--o{ CONNECTIONS : "ket noi"
  USERS ||--o{ CONVERSATIONS : "tham gia"
  SHOPS |o--o{ CONVERSATIONS : "tro chuyen voi khach"
  CONVERSATIONS ||--o{ MESSAGES : "chua"
  USERS ||--o{ MESSAGES : "gui"
  USERS ||--o{ FOLLOWS : "theo doi"
  USERS |o--o{ FOLLOWS : "duoc theo doi"
  SHOPS |o--o{ FOLLOWS : "duoc theo doi"
  USERS ||--o{ NOTIFICATIONS : "nhan"
  USERS |o--o{ NOTIFICATIONS : "gay ra"
  CATEGORIES ||--o{ PLACES : "phan loai"
  PLACES ||--o{ PLACE_TAGS : "gan"
  TAGS ||--o{ PLACE_TAGS : "la"
  PLACES ||--o{ PLACE_IMAGES : "co"
  USERS ||--o{ SAVED_PLACES : "luu"
  PLACES ||--o{ SAVED_PLACES : "duoc luu"
  USERS ||--o{ POSTS : "dang"
  SHOPS |o--o{ POSTS : "dang duoi danh nghia"
  PLACES |o--o{ POSTS : "duoc nhac toi"
  POSTS |o--o{ POSTS : "duoc chia se lai"
  POSTS ||--o{ POST_IMAGES : "co"
  POSTS |o--o{ REACTIONS : "nhan"
  COMMENTS |o--o{ REACTIONS : "nhan"
  USERS ||--o{ REACTIONS : "tha"
  REACTION_TYPES ||--o{ REACTIONS : "loai"
  POSTS ||--o{ COMMENTS : "nhan"
  USERS ||--o{ COMMENTS : "viet"
  COMMENTS |o--o{ COMMENTS : "tra loi"
  USERS ||--o{ SAVED_POSTS : "luu"
  POSTS ||--o{ SAVED_POSTS : "duoc luu"
  POSTS |o--o{ MENTIONS : "chua"
  COMMENTS |o--o{ MENTIONS : "chua"
  USERS |o--o{ MENTIONS : "duoc nhac"
  SHOPS |o--o{ MENTIONS : "duoc nhac"
  USERS ||--o{ REPORTS : "gui"
  USERS ||--o{ AI_REQUESTS : "goi"
  USERS ||--o{ DATE_PLANS : "tao"
  COUPLES |o--o{ DATE_PLANS : "so huu"
  DATE_PLANS ||--o{ PLAN_ITEMS : "gom"
  PLACES ||--o{ PLAN_ITEMS : "nam trong"
  USERS ||--o| SHOPS : "la tai khoan cua"
  PLACES ||--o| SHOPS : "duoc nhan"
  USERS ||--o{ BOOKINGS : "dat"
  SHOPS ||--o{ BOOKINGS : "xac nhan"
  PLAN_ITEMS |o--o| BOOKINGS : "dat tu plan"
  PACKAGES ||--o{ SUBSCRIPTIONS : "duoc dang ky"
  USERS ||--o{ SUBSCRIPTIONS : "dang ky"
  USERS ||--o{ PAYMENTS : "thanh toan"
  SUBSCRIPTIONS ||--o{ PAYMENTS : "duoc tra boi"
  USERS ||--o{ AI_CHAT_CONVERSATIONS : "tro chuyen voi AI"
  AI_CHAT_CONVERSATIONS ||--o{ AI_CHAT_MESSAGES : "chua"
  AI_REQUESTS |o--o| AI_CHAT_MESSAGES : "sinh ra"
  USERS |o--o{ SYSTEM_SETTINGS : "cap nhat"
  AUDIT_LOGS { bigint id PK string table_name text record_id enum action json old_data json new_data enum actor_type uuid actor_id bigint restored_from_log_id text reason datetime created_at }
  USERS { uuid id PK string cognito_sub UK string email UK datetime email_verified_at string phone UK datetime phone_verified_at string full_name string avatar_url int gender_id FK date birth_date text bio enum role enum status datetime deactivated_at datetime created_at datetime updated_at datetime deleted_at }
  GENDERS { int id PK string name }
  USER_SEEKING_GENDERS { uuid user_id PK int gender_id PK datetime created_at }
  TAGS { int id PK string name enum type datetime created_at }
  USER_INTERESTS { uuid user_id PK int tag_id PK datetime created_at }
  CONSENTS { uuid id PK uuid user_id FK string policy_version datetime created_at datetime revoked_at }
  VIOLATION_TYPES { int id PK string name enum severity enum default_action datetime created_at }
  USER_SANCTIONS { uuid id PK uuid user_id FK int violation_type_id FK uuid report_id FK enum type text reason uuid issued_by FK datetime start_at datetime end_at datetime lifted_at uuid lifted_by FK enum lift_type text lift_reason datetime created_at }
  APPEALS { uuid id PK uuid sanction_id FK uuid user_id FK text content enum status uuid handled_by FK datetime handled_at text response datetime created_at }
  BLOCKS { uuid blocker_id PK uuid blocked_id PK datetime created_at }
  SWIPES { uuid id PK uuid from_user_id FK uuid to_user_id FK enum action datetime created_at }
  MATCHES { uuid id PK uuid user1_id FK uuid user2_id FK enum status datetime created_at datetime unmatched_at }
  COUPLES { uuid id PK uuid user1_id FK uuid user2_id FK uuid requested_by FK enum status bool user1_public bool user2_public datetime created_at datetime started_at datetime ended_at uuid ended_by FK enum end_reason }
  CONNECTIONS { uuid id PK uuid requester_id FK uuid addressee_id FK enum status datetime created_at datetime responded_at datetime ended_at uuid ended_by FK }
  CONVERSATIONS { uuid id PK enum type uuid user1_id FK uuid user2_id FK uuid shop_id FK datetime last_message_at datetime created_at }
  MESSAGES { uuid id PK uuid conversation_id FK uuid sender_id FK text content datetime created_at datetime read_at datetime deleted_at }
  FOLLOWS { uuid id PK uuid follower_id FK uuid following_user_id FK uuid following_shop_id FK datetime created_at }
  NOTIFICATIONS { uuid id PK uuid recipient_id FK uuid actor_id FK enum type enum target_type uuid target_id datetime read_at datetime created_at }
  PLACES { uuid id PK string external_id UK string name string address decimal lat decimal lng int category_id FK int price_min int price_max json open_hours string phone enum source string data_provider enum status uuid created_by FK text reject_reason datetime source_updated_at datetime created_at datetime updated_at datetime deleted_at }
  CATEGORIES { int id PK string name datetime created_at }
  PLACE_TAGS { uuid place_id PK int tag_id PK datetime created_at }
  PLACE_IMAGES { uuid id PK uuid place_id FK string url int sort_order datetime created_at }
  SAVED_PLACES { uuid user_id PK uuid place_id PK datetime created_at }
  POSTS { uuid id PK uuid user_id FK uuid shop_id FK uuid place_id FK uuid original_post_id FK enum post_type text content int rating enum status datetime created_at datetime updated_at datetime deleted_at }
  POST_IMAGES { uuid id PK uuid post_id FK string url datetime created_at }
  REACTION_TYPES { int id PK string code string name string icon_url bool is_active datetime created_at }
  REACTIONS { uuid id PK uuid user_id FK uuid post_id FK uuid comment_id FK int reaction_type_id FK datetime created_at datetime updated_at }
  COMMENTS { uuid id PK uuid post_id FK uuid user_id FK uuid parent_comment_id FK text content datetime created_at datetime updated_at datetime deleted_at }
  SAVED_POSTS { uuid user_id PK uuid post_id PK datetime created_at }
  MENTIONS { uuid id PK uuid post_id FK uuid comment_id FK uuid mentioned_user_id FK uuid mentioned_shop_id FK datetime created_at datetime removed_at }
  REPORTS { uuid id PK uuid reporter_id FK enum source enum target_type uuid target_id text reason enum status uuid handled_by FK datetime created_at datetime resolved_at text resolution_note }
  AI_REQUESTS { uuid id PK uuid user_id FK string client_ip_hash enum type text prompt json response int tokens_used datetime created_at }
  DATE_PLANS { uuid id PK uuid created_by FK uuid couple_id FK string title date plan_date bool generated_by_ai bool is_shared datetime created_at datetime updated_at }
  PLAN_ITEMS { uuid id PK uuid plan_id FK uuid place_id FK int sort_order time start_time text note datetime created_at }
  SHOPS { uuid id PK uuid owner_user_id FK uuid place_id FK string business_name string license_no enum status text reject_reason bool deposit_required enum deposit_type int deposit_amount uuid approved_by FK datetime approved_at datetime created_at datetime updated_at }
  BOOKINGS { uuid id PK uuid user_id FK uuid shop_id FK uuid plan_item_id FK datetime booking_time int party_size int deposit_amount enum status enum cancelled_by text cancel_reason text note datetime confirmed_at datetime cancelled_at datetime created_at datetime updated_at }
  PACKAGES { int id PK string name enum target int price int duration_days int ai_quota bool is_active datetime created_at datetime updated_at }
  SUBSCRIPTIONS { uuid id PK uuid user_id FK int package_id FK datetime start_at datetime end_at enum status datetime created_at }
  PAYMENTS { uuid id PK uuid user_id FK uuid subscription_id FK int amount string gateway string gateway_txn_id UK enum status datetime paid_at datetime refunded_at datetime created_at datetime updated_at }
  SYSTEM_SETTINGS { string key PK json value text description uuid updated_by FK datetime updated_at }
  BANNED_IDENTIFIERS { bigint id PK enum type string value_hash UK datetime created_at }
  AI_CHAT_CONVERSATIONS { uuid id PK uuid user_id FK string title datetime created_at datetime updated_at datetime deleted_at }
  AI_CHAT_MESSAGES { uuid id PK uuid conversation_id FK enum role text content uuid_array place_ids uuid ai_request_id FK datetime created_at }
```

**Giá trị enum:**

| Bảng.cột | Giá trị |
| --- | --- |
| USERS.role | member, shop, staff, admin |
| USERS.status | active, deactivated, suspended, banned |
| TAGS.type | interest, place |
| VIOLATION\_TYPES.severity | low, medium, high, critical |
| VIOLATION\_TYPES.default\_action, USER\_SANCTIONS.type | warning, suspend, ban |
| USER\_SANCTIONS.lift\_type | wrong\_decision, early\_lift (chỉ có khi đã gỡ) |
| APPEALS.status | pending, accepted, rejected |
| SWIPES.action | like, skip |
| MATCHES.status | active, unmatched |
| COUPLES.status | pending, active, declined, cancelled, ended |
| COUPLES.end\_reason | user\_ended, blocked, account\_deleted, banned, unmatched, superseded |
| CONNECTIONS.status | pending, accepted, declined, cancelled, removed |
| CONVERSATIONS.type | direct, shop |
| NOTIFICATIONS.type | reaction, comment, reply, mention, follow, connection\_request, connection\_accepted, message, match, couple\_invite, couple\_ended, booking\_update, sanction, appeal\_result, place\_review\_result, shop\_review\_result, repost, report\_result, place\_hidden |
| NOTIFICATIONS.target\_type | post, comment, user, shop, connection, conversation, match, couple, booking, sanction, appeal, place, report |
| PLACES.source | imported, user, shop |
| PLACES.status | pending, active, hidden, rejected |
| POSTS.post\_type | review, recommend, shop\_intro, repost |
| POSTS.status | visible, hidden |
| REPORTS.target\_type | user, post, comment, place, message, booking |
| REPORTS.status | open, resolved, rejected |
| REPORTS.source | user, system |
| AI\_REQUESTS.type | place, plan |
| SHOPS.status | pending, approved, rejected, closed |
| SHOPS.deposit\_type | per\_booking, per\_person |
| BOOKINGS.status | pending, confirmed, rejected, cancelled, done, no\_show |
| BOOKINGS.cancelled\_by | user, shop, system |
| PACKAGES.target | user, shop |
| SUBSCRIPTIONS.status | pending, active, expired, cancelled |
| PAYMENTS.status | pending, success, failed, refunded |
| AUDIT\_LOGS.action | insert, update, delete, restore |
| AUDIT\_LOGS.actor\_type | user, system, payment\_gateway, import, ai |

## Các flow đã vẽ

File Figma "Lovespot - Toàn bộ flow" gồm main flow và 12 flow swimlane, nhưng ba flow đã cũ so với Business Rules hiện tại.

| Flow | Tình trạng |
| --- | --- |
| 0. Main flow | Còn đúng |
| 1. Đăng ký, đăng nhập | Còn đúng |
| 2. Ghép đôi và Couple | Còn đúng; chưa có chặn người dùng |
| 3. AI gợi ý và nâng cấp gói | Còn đúng |
| 4. Đặt chỗ và đặt cọc | **Đã cũ**: còn cổng thanh toán và tự hủy theo thời hạn. Bản đúng là file riêng "Lovespot - Flow đặt chỗ (bản mới)" |
| 5. Shop đăng ký nhận địa điểm | Còn đúng |
| 6. Đề xuất địa điểm | Còn đúng |
| 7. Bài đăng, báo cáo, xử phạt | Còn đúng; chưa có báo cáo tin nhắn và đơn đặt chỗ |
| 8. Kháng nghị và tự mở khóa | Còn đúng |
| 9. Tự khóa tài khoản | **Đã cũ**: còn ghi hoàn cọc qua hệ thống |
| 10. Xóa tài khoản | **Đã cũ**: còn ghi hoàn cọc qua hệ thống |
| 11. Admin khôi phục dữ liệu | Còn đúng |
| 12. Khôi phục bài đã xóa | Còn đúng; thời hạn thùng rác chưa chốt |

Chưa có flow cho: kết nối và follow, Shop đăng bài, nhắn tin (kể cả với Shop), thông báo, chặn người dùng, quên mật khẩu, Admin cấu hình gói, nạp dữ liệu địa điểm.
