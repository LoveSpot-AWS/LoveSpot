# Backend ba lớp

```
Lovespot.Api          Presentation   Controller, xác thực JWT, SignalR hub, hẹn giờ việc định kỳ, đổi lỗi sang ProblemDetails
      │ chỉ gọi
      ▼
Lovespot.Business     Business Logic Service theo use case, quy tắc BR, DTO, validation, phân quyền, nội dung việc định kỳ
      │ chỉ gọi
      ▼
Lovespot.DataAccess   Data Access    Entity, AppDbContext, repository, IUnitOfWork, khóa advisory, dịch vụ ngoài
      │
      ▼
PostgreSQL, email, SMS, AI, cổng thanh toán
```

Quy tắc phụ thuộc, được test `LayerDependencyTests` kiểm tra:

- API chỉ dùng kiểu của Business. Không dùng entity, DbContext hay repository.
- Business chỉ dùng kiểu của Data Access. Không biết gì về HTTP.
- Data Access không dùng lớp nào khác của Lovespot.

## Mỗi lớp được làm gì

| | API | Business | Data Access |
| --- | --- | --- | --- |
| Nhận và trả | Request HTTP, DTO của Business | DTO vào, DTO ra | Entity |
| Quy tắc nghiệp vụ (BR-…) | Không | **Có**, ghi mã BR trong comment | Không |
| Kiểm tra quyền | Chặn thô bằng `[Authorize]` | **Kiểm tra đầy đủ** (chủ sở hữu, trạng thái chặn, vai trò) | Không |
| Validation | Không | FluentValidation | Ràng buộc cơ sở dữ liệu (unique, FK) |
| Transaction | Không | Gọi `IUnitOfWork.SaveChangesAsync` một lần cuối use case | Cung cấp transaction, trigger nhật ký |
| Lỗi | Đổi `AppException` sang ProblemDetails | Ném `AppException` có mã `MODULE_LY_DO` | Ném lỗi kỹ thuật |

## Module

Module là thư mục cùng tên ở cả ba lớp. `Places` là mẫu đầu-cuối nhỏ nhất; `Accounts` là mẫu có ghi dữ liệu, transaction và lỗi nghiệp vụ.

## Xác thực và phân quyền

- Token (dev hoặc Cognito) chỉ mang `sub`, `email`, `email_verified`. `AccountContextMiddleware` tra `users.cognito_sub`
  ở mỗi request rồi gắn id, vai trò, trạng thái; không đọc vai trò từ token.
- `[Authorize]` không ghi policy: tài khoản phải `active`. `Policies.SignedIn`: chỉ cần token (đăng nhập, hoàn tất hồ sơ).
  `Policies.AccountReadable`: có tài khoản, kể cả bị khóa (BR-MOD-09). Bị chặn thì trả 403 kèm `code`
  (`ACC_PROFILE_REQUIRED`, `ACC_DEACTIVATED`, `ACC_RESTRICTED`, `AUTH_FORBIDDEN`).
- Use case tạo dòng `users` (người dùng chưa có id) gọi `IAuditActorScope.ActAsUser` để nhật ký ghi đúng người tạo.
  Thông báo từ cổng thanh toán gọi `ActAsPaymentGateway`; thao tác cần lý do (Admin xác nhận hoàn tiền) gọi `WithReason`,
  lý do vào `audit_logs.reason`. Sửa `db/sql/001_audit_logs.sql` thì chạy lại file (chạy lại được nhiều lần).

| Module | Use case (SRS) | Bảng chính | Trạng thái |
| --- | --- | --- | --- |
| Accounts | UC-ACC-01..07 | users, consents, genders, user_seeking_genders, user_interests | **Có service**: hoàn tất hồ sơ, đăng nhập (mở lại tài khoản tự khóa), xem và sửa hồ sơ, tự khóa. Chưa có: rút đồng ý, xóa tài khoản, xác thực số điện thoại. Đăng nhập qua Cognito (users.cognito_sub), không có bảng user_identities |
| Relationships | UC-MAT-01..12 | swipes, matches, couples, connections, follows, blocks | **Có service**: gợi ý và quẹt (khóa theo cặp để hai người thích nhau cùng lúc vẫn tạo match), match, Couple (công khai theo từng người, BR-MAT-05), kết nối, follow người dùng và trang Shop, chặn, tìm kiếm và hồ sơ công khai |
| Messaging | UC-MSG-01..04 | conversations, messages | **Có service**: mở cuộc trò chuyện (direct, khách với Shop, Shop với khách), gửi tin có kiểm tra quyền ở mỗi lần gửi (BR-MSG-05), đọc, xóa mềm; realtime message, message_deleted, conversation_read qua ChatHub. Chưa có: gửi ảnh (BR-MSG-13) |
| Places | UC-PLC-01..09 | places, categories, tags, place_tags, place_images, saved_places, shops | **Có service**: xem, lọc, lưu địa điểm; đề xuất và Staff duyệt; Shop đăng ký hai bước (BR-PLC-11), Admin duyệt; cấu hình cọc. Chưa có: nạp dữ liệu (UC-PLC-09), chỉ đường (web gọi Map Service) |
| Social | UC-SOC-01..11 | posts, post_images, comments, reactions, reaction_types, mentions, saved_posts | **Có service**: bảng tin (all, following), bài của người, Shop, địa điểm; đăng review, recommend, shop_intro, repost; sửa, xóa mềm, thùng rác 30 ngày; bình luận hai cấp; reaction; nhắc tên, gỡ nhắc tên; lưu bài. Chưa có: Staff ẩn bài (module Moderation) |
| AiPlans | UC-AI-01..03 | ai_requests, date_plans, plan_items, ai_chat_conversations, ai_chat_messages | **Có service**: lượt AI theo ngày (khóa theo người dùng, AI lỗi không tính lượt), gợi ý địa điểm, bản nháp plan, lưu và sửa plan cá nhân, plan Couple, chia sẻ plan. Gọi AI qua IAiClient theo docs/couple-ai-api-contract.md; Development dùng bản giả lập; `Ai:Client = Ollama` gọi model chạy nội bộ (mục 7 của hợp đồng, ai/README.md). Trợ lý chat (BR-AI-20..23): POST /api/ai/chat, lịch sử Member ở ai_chat_conversations, ai_chat_messages (mục 8). Chưa có: profiles, ai_suggestion_results |
| Billing | UC-AI-04..07 | packages, subscriptions, payments | **Có service**: mua gói qua cổng (IPaymentGateway: tạo link, kiểm chữ ký IPN, tra trạng thái, hoàn tiền), thanh toán lại, gia hạn cộng dồn, đổi gói, hết hạn về Free, thanh toán chờ quá hạn thành failed, Admin cấu hình gói và xác nhận hoàn tiền. Cổng thật chưa chọn: Development dùng cổng giả lập |
| Bookings | UC-BKG-01..06 | bookings | **Có service**: đặt chỗ (cọc chốt lúc đặt, mốc giờ hẹn trong system_settings, đặt từ chặng plan, chặn nhau), khách hủy, Shop xác nhận / từ chối / hủy / ghi done, no_show; việc định kỳ tự đóng đơn pending quá giờ. Chưa có: kiểm giờ mở cửa (open_hours chưa chốt) |
| Moderation | UC-MOD-01..08 | reports, user_sanctions, violation_types, appeals | **Có service**: báo cáo, hàng đợi chung với cờ hệ thống, chi tiết kèm người vi phạm và ngữ cảnh, xử lý (ẩn nội dung, xử phạt) hoặc bác có ghi chú, cảnh cáo / khóa / ban, gỡ sớm, kháng nghị, tự mở khóa, quét cờ mỗi ngày, danh mục loại lỗi |
| Admin | UC-ADM-01..04 | system_settings, audit_logs (chỉ đọc), thống kê | Có entity system_settings; chưa có service |
| Notifications | Dùng chung | notifications | **Có service**: `INotifier.NotifyAsync` ghi trong cùng transaction của use case, bỏ qua khi hai người chặn nhau; sau khi request thành công, `DispatchNotificationsFilter` đẩy qua SignalR (sự kiện `notification`). Danh sách theo con trỏ, đếm chưa đọc, đánh dấu đã đọc. Chưa có: gửi email |

## Thêm một use case, theo mẫu Places

1. **Data Access**: entity trong `Entities/<Module>.cs`, cấu hình bảng trong `Persistence/<Module>Configurations.cs`,
   `DbSet` trong `AppDbContext` (tên bảng lấy theo tên DbSet), repository trong `Repositories/` và đăng ký trong
   `DataAccessRegistration`. Đổi cấu trúc thì thêm migration mới, không sửa migration đã push:
   `dotnet tool run dotnet-ef migrations add <Tên> -p src/Lovespot.DataAccess -s src/Lovespot.Api`.
   Bảng mới thêm vào `db/sql/002_enable_audit.sql` (trừ bảng thuộc BR-ADM-09) và vào danh sách trong `SchemaTests`.
   Mọi khóa ngoại là Restrict (đặt chung trong `AppDbContext`). Ràng buộc EF không mô tả được (unique theo cặp
   không phân biệt thứ tự, trigger) viết bằng `migrationBuilder.Sql` trong migration.
   Repository chỉ đọc ghi; điều kiện nghiệp vụ truyền xuống bằng tham số.
2. **Business**: DTO, validator, service trong `<Module>/`; đăng ký trong `BusinessRegistration`.
   Đổi entity sang DTO ở đây; entity không được trả lên API.
   Cần thông báo thì gọi `INotifier.NotifyAsync` trước `SaveChangesAsync` (cùng transaction); request thành công thì
   thông báo được đẩy realtime. Việc định kỳ cũng tự đẩy sau khi commit (ScheduledJobRunner).
3. **API**: controller mỏng trong `Controllers/`. API cho web quản trị đặt dưới `/api/admin`.
4. **Test**: quy tắc nghiệp vụ trong `tests/Lovespot.UnitTests`.
5. **File `.http`**: thêm `backend/http/<module>.http` chạy được từ trên xuống cho các endpoint của module
   (lấy token dev, các ca thành công và vài ca lỗi chính). Trang thử API ở `/scalar` (Development).
