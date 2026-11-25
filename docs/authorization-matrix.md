# Ma trận phân quyền (kết quả dò thật)

Sinh lại ngày 11/11/2026 (sau khi chặn Staff, Admin ở các API người dùng) bằng cách gọi thật mọi endpoint (trừ `/api/dev/*` và IPN của cổng thanh toán) với 10 kiểu tài khoản trên
backend local. Thân request luôn là `[]` (sai kiểu), nên endpoint có thân dừng ở bước kiểm dữ liệu ngay sau bước phân quyền và
không ghi gì; vì vậy ✓ chỉ có nghĩa là **qua được lớp phân quyền của API**, quyền theo vai trò trong Business được kiểm riêng
(xem báo cáo phần B).

Kiểu tài khoản: **G** Guest · **N** đã đăng nhập, chưa hoàn tất hồ sơ · **M** Member · **S** Shop đã duyệt · **ST** Staff ·
**AD** Admin · **SU** bị khóa có thời hạn · **BA** bị ban · **DE** tự khóa · **CP** chưa đồng ý phiên bản chính sách hiện hành.

Ký hiệu: ✓ qua · **401** chưa đăng nhập · **D** lớp API chặn (403 `AUTH_FORBIDDEN`, `ACC_*`) · **B** Business chặn theo vai trò (403 mã module).

**Cập nhật 12/11/2026 (sửa tay, đã chạy thử đầu-cuối; integration test `AuthorizationMatrixTests` kiểm lại ở phần C):**

- AI cho Guest (BR-AI-01, BR-AI-19): `POST /api/ai/place-suggestions`, `POST /api/ai/plans` dùng policy
  `GuestOrActiveAccount`: không gửi token là Guest (giới hạn tốc độ theo IP, 429 `AI_RATE_LIMITED`, BR-AI-02; `GET /api/ai/quota` đã gỡ
  ngày 20/11/2026 vì không còn giới hạn lượt); gửi token thì token phải hợp lệ
  (sai, hết hạn: 401, không lặng lẽ thành Guest) và tài khoản active đã đồng ý chính sách như policy mặc định. Shop: `AI_SHOP_NOT_ALLOWED`,
  Staff, Admin: `AI_MEMBER_ONLY`. Lưu plan (`POST /api/plans`) vẫn phải đăng nhập; requestId của lượt Guest bị từ chối (`AI_INVALID_REQUEST`).
- Miễn phí (BR-AI-18, `billing.sales_enabled = false`): `GET /api/packages` trả danh sách rỗng; Member gọi checkout, retry nhận 403
  `BILL_SALES_DISABLED` (sau bước kiểm vai trò: Shop vẫn nhận `BILL_SHOP_NOT_ALLOWED`). IPN của cổng, đối soát, hoàn tiền không đổi.

Kết luận rà soát (phần B3):
- Lớp phân quyền API không có chỗ lọt: Guest, chưa hoàn tất hồ sơ, bị khóa, bị ban, tự khóa, chưa đồng ý chính sách đều bị chặn đúng mã.
- Staff, Admin bị chặn ở các API của web người dùng: `/api/me/reports`, `/api/me/sanctions`, `/api/me/appeals` (`MOD_ROLE_NOT_ALLOWED`),
  `/api/me/place-proposals` (`PLC_ROLE_NOT_ALLOWED`), `/api/notifications/*` (`NTF_ROLE_NOT_ALLOWED`); các API `/api/me/*` khác đã chặn
  từ trước. Giữ `GET /api/me` và sign-in cho luồng đăng nhập.
- Ảnh quán (UC-PLC-10, BR-PLC-24, 23/11/2026): Staff, Admin quản lý ảnh mọi quán qua `/api/admin/places/{placeId}/images`; Shop
  chỉ quán của mình qua `/api/shop/place/images`, Business chặn Shop chưa duyệt (`PLC_SHOP_NOT_APPROVED`). `/api/dev/media` (kho ảnh giả)
  chỉ có ở Development.
- Gói (BR-ADM-15, 25/11/2026): tạo, sửa, ngừng bán, bán lại (`/api/admin/packages`, `.../deactivate`, `.../activate`) đều có thân
  request bắt buộc `reason`, ghi vào `audit_logs.reason`.
- Xử phạt trực tiếp (BR-MOD-21, 24/11/2026): `POST /api/admin/users/{userId}/sanctions` chỉ Admin; Staff nhận 403
  `MOD_REPORT_REQUIRED` (trước cả bước kiểm dữ liệu) và chỉ xử phạt khi xử lý báo cáo hoặc cờ hệ thống
  (`POST /api/admin/reports/{id}/resolve`). Gỡ xử phạt bắt buộc loại gỡ `wrong_decision` hoặc `early_lift` (BR-MOD-07).
- Theo quyết định: Shop không dùng gói (BR-AI-11, `BILL_SHOP_NOT_ALLOWED`); Staff, Admin xem được plan đã chia sẻ (BR-AI-16).
- Ô ✓ ở endpoint có thân request mà vai trò không được dùng (ví dụ Staff gọi `POST /api/posts`) là do request dừng ở bước kiểm dữ liệu
  trước bước kiểm vai trò của Business; code đã được đọc lại để xác nhận có kiểm vai trò. Integration test (phần C) gọi với dữ liệu
  hợp lệ để kiểm trực tiếp.

| Endpoint | Policy | G | N | M | S | ST | AD | SU | BA | DE | CP |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| GET /api/admin/users | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/users/{id:guid} | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/staff | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| PATCH /api/admin/staff/{id:guid} | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/staff/{id:guid}/disable | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/staff/{id:guid}/enable | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/settings | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| PUT /api/admin/settings/{key} | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/stats/overview | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/stats/series | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/audit-logs | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/audit-logs/tables | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/audit-logs/{id:long} | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/audit-logs/{id:long}/restore/preview | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/audit-logs/{id:long}/restore | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/places | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/places/{id:guid} | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| PATCH /api/admin/places/{id:guid} | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/places/{placeId:guid}/images | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/places/{placeId:guid}/images | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/places/{placeId:guid}/images/uploads | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| PUT /api/admin/places/{placeId:guid}/images/order | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| DELETE /api/admin/places/{placeId:guid}/images/{imageId:guid} | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/reaction-types | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/reaction-types | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| PATCH /api/admin/reaction-types/{id:int} | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/reaction-types/{id:int}/deactivate | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/reaction-types/{id:int}/activate | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/ai/place-suggestions | GuestOrActiveAccount | ✓ | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/ai/plans | GuestOrActiveAccount | ✓ | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/plans | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/plans | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/plans/{id:guid} | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| PATCH /api/plans/{id:guid} | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| DELETE /api/plans/{id:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/plans/{id:guid}/items | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| PATCH /api/plans/{id:guid}/items/{itemId:guid} | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| DELETE /api/plans/{id:guid}/items/{itemId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PUT /api/plans/{id:guid}/items/order | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/users/{userId:guid}/plans | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/packages | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/me/subscription | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/subscriptions | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/billing/checkout | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/billing/payments/{id:guid}/retry | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/payments | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/payments/{id:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/admin/packages | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/packages | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| PATCH /api/admin/packages/{id:int} | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/packages/{id:int}/deactivate | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/packages/{id:int}/activate | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/admin/payments | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/payments/{id:guid}/refund | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/bookings | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/me/bookings | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/bookings/{id:guid} | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/bookings/{id:guid}/cancel | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/shop/bookings | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/bookings/{id:guid}/confirm | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/bookings/{id:guid}/reject | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/bookings/{id:guid}/cancel | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/bookings/{id:guid}/done | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/bookings/{id:guid}/no-show | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/me/profile | SignedIn | 401 | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/me | AccountReadableConsentPending | 401 | D | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | D | ✓ |
| POST /api/me/consents | AccountReadableConsentPending | 401 | D | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | D | ✓ |
| PATCH /api/me/profile | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/me/deactivate | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/admin/me | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/genders | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/interests | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/policy | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/conversations | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/conversations/unread-count | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/conversations/direct | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/conversations/shop | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/shop/conversations | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| GET /api/conversations/{id:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/conversations/{id:guid}/messages | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/conversations/{id:guid}/messages | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/conversations/{id:guid}/read | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| DELETE /api/messages/{id:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/reports | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/me/reports | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/me/sanctions | AccountReadable | 401 | D | ✓ | ✓ | B | B | ✓ | ✓ | D | D |
| POST /api/me/sanctions/{id:guid}/appeals | AccountReadable | 401 | D | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | D | D |
| GET /api/me/appeals | AccountReadable | 401 | D | ✓ | ✓ | B | B | ✓ | ✓ | D | D |
| GET /api/admin/reports | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/reports/{id:guid} | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/reports/{id:guid}/resolve | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/reports/{id:guid}/reject | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/users/{userId:guid}/sanctions | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/users/{userId:guid}/sanctions | StaffOrAdmin | 401 | D | D | D | B | ✓ | D | D | D | D |
| POST /api/admin/sanctions/{id:guid}/lift | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/appeals | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/appeals/{id:guid}/accept | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/appeals/{id:guid}/reject | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/admin/violation-types | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/violation-types | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| PATCH /api/admin/violation-types/{id:int} | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| GET /api/notifications | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/notifications/unread-count | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/notifications/{id:guid}/read | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/notifications/read-all | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/places | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/places/{id:guid} | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/categories | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/place-tags | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/me/saved-places | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PUT /api/me/saved-places/{placeId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| DELETE /api/me/saved-places/{placeId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/place-proposals | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/me/place-proposals | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/admin/place-proposals | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/place-proposals/{id:guid}/approve | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/admin/place-proposals/{id:guid}/reject | StaffOrAdmin | 401 | D | D | D | ✓ | ✓ | D | D | D | D |
| POST /api/shop/account | SignedIn | 401 | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| POST /api/shop/registration | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| PUT /api/shop/registration | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| GET /api/shop | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| PUT /api/shop/deposit | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| GET /api/shop/place | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| PATCH /api/shop/place | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| GET /api/shop/place/images | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/place/images | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| POST /api/shop/place/images/uploads | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| PUT /api/shop/place/images/order | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| DELETE /api/shop/place/images/{imageId:guid} | ShopOnly | 401 | D | D | ✓ | D | D | D | D | D | D |
| GET /api/admin/shops | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/shops/{id:guid}/approve | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| POST /api/admin/shops/{id:guid}/reject | AdminOnly | 401 | D | D | D | D | ✓ | D | D | D | D |
| GET /api/matching/suggestions | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/matching/swipes | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/matches | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| DELETE /api/matches/{id:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/couples/invitations | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/couples/invitations | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/couples/invitations/{id:guid}/cancel | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/couples/invitations/{id:guid}/decline | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/couples/invitations/{id:guid}/accept | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/couple | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PATCH /api/couple | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| POST /api/couple/end | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/connections | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/connections | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/connections/{id:guid}/cancel | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/connections/{id:guid}/decline | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/connections/{id:guid}/accept | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/connections/{id:guid}/remove | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PUT /api/follows/users/{userId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| DELETE /api/follows/users/{userId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PUT /api/follows/shops/{shopId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| DELETE /api/follows/shops/{shopId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/following/users | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/following/shops | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/followers | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/blocks | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| PUT /api/blocks/{userId:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| DELETE /api/blocks/{userId:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/users/search | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| GET /api/users/{id:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/feed | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/posts/{id:guid} | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/users/{userId:guid}/posts | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/shops/{shopId:guid}/posts | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/places/{placeId:guid}/posts | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/posts/{id:guid}/comments | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/comments/{id:guid}/replies | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| GET /api/reaction-types | Anonymous | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| POST /api/posts | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| PATCH /api/posts/{id:guid} | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| DELETE /api/posts/{id:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/me/trash | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/posts/{id:guid}/restore | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| PUT /api/me/saved-posts/{postId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| DELETE /api/me/saved-posts/{postId:guid} | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| GET /api/me/saved-posts | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PUT /api/posts/{id:guid}/reaction | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| DELETE /api/posts/{id:guid}/reaction | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| PUT /api/comments/{id:guid}/reaction | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| DELETE /api/comments/{id:guid}/reaction | Default | 401 | D | ✓ | B | B | B | D | D | D | D |
| POST /api/posts/{id:guid}/comments | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| PATCH /api/comments/{id:guid} | Default | 401 | D | ✓ | ✓ | ✓ | ✓ | D | D | D | D |
| DELETE /api/comments/{id:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| GET /api/me/mentions | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| DELETE /api/mentions/{id:guid} | Default | 401 | D | ✓ | ✓ | B | B | D | D | D | D |
| POST /api/me/sign-in | SignedIn | 401 | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| POST /api/me/consents/revoke | AccountReadableConsentPending | 401 | D | ✓ | ✓ | B | B | ✓ | ✓ | D | ✓ |
| POST /api/me/delete | AccountReadableConsentPending | 401 | D | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | D | ✓ |
