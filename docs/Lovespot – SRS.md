# Lovespot – SRS

Oct 27, 2026 · @Dac

Tài liệu mô tả yêu cầu phần mềm Lovespot phase 1 cho team: hệ thống làm gì, ai dùng, vận hành ra sao. Mọi quy tắc nghiệp vụ tham chiếu mã BR trong [Lovespot – Business Rules](https://claude.ai/artifact/8GUHqxBay9Bzi8AsKpjYFy); khi hai tài liệu khác nhau thì theo Business Rules.

## 1. Tổng quan và phạm vi

Lovespot là nền tảng web giúp cặp đôi tìm chỗ ăn uống, nghỉ ngơi để hẹn hò, kết hợp ghép đôi và một mạng xã hội kiểu LinkedIn chuyên recommend địa điểm. Phase 1 nhắm tới người dùng Việt Nam từ đủ 18 tuổi (BR-ACC-14), giờ hệ thống tính theo giờ Việt Nam, dữ liệu lưu UTC.

**Chức năng phase 1**

| Nhóm | Hệ thống làm gì |
| --- | --- |
| Tài khoản | Đăng ký bằng email hoặc Google, Facebook; quản lý hồ sơ, tự khóa, xóa tài khoản |
| Ghép đôi và quan hệ | Quẹt hồ sơ, match, Couple, kết nối, follow, chặn, tìm kiếm người dùng |
| Nhắn tin | Tin nhắn 1-1 giữa người dùng, và giữa khách với Shop |
| Địa điểm và Shop | Bản đồ, địa điểm thu thập sẵn, đề xuất địa điểm, Shop nhận quản lý quán |
| Mạng xã hội | Bài review, recommend, giới thiệu quán, repost; reaction, bình luận, nhắc tên |
| AI và gói | AI gợi ý địa điểm, tạo plan hẹn hò; không giới hạn lượt dùng AI, chỉ giới hạn tốc độ chống spam |
| Đặt chỗ | Đặt chỗ tại quán có Shop; cọc do khách và quán tự chuyển khoản |
| Kiểm duyệt | Báo cáo, cảnh cáo, khóa có thời hạn, ban, kháng nghị |
| Quản trị | Quản lý tài khoản, thống kê, nhật ký và khôi phục dữ liệu |

**Nguyên tắc vận hành chính**

- Lovespot không giữ tiền của người khác: chỉ thu tiền khi bán gói qua Payment Gateway; cọc đặt chỗ đi ngoài hệ thống (BR-BKG-04).
- Bài đăng hiển thị ngay, chỉ xử lý khi có báo cáo (BR-SOC-01).
- Mọi xử phạt do con người quyết; hệ thống chỉ gắn cờ hoặc cảnh cáo (BR-MOD-04).
- Mọi thay đổi dữ liệu quan trọng ghi vào một nhật ký chung, không ai sửa hay xóa được (BR-ADM-02, BR-ADM-04).

**Ngoài phạm vi phase 1:** khuyến mãi và quyền lợi riêng của gói Shop; hoàn tiền một phần; mức phạt riêng cho từng loại lỗi; nhiều tài khoản cho một Shop; giới tính ngoài Nam và Nữ; giới hạn theo IP hoặc thiết bị; xác minh tuổi bằng giấy tờ.

## 2. Actor và phân quyền

Có 6 actor nội bộ và 2 hệ thống ngoài; Member kế thừa Guest, Admin kế thừa Staff. AI gợi ý là module nội bộ, không phải actor.

| Actor | Là ai | Được làm |
| --- | --- | --- |
| Guest | Chưa đăng nhập | Xem bản đồ, địa điểm, bài đăng; đăng ký, đăng nhập (BR-ACC-01) |
| Member | Người dùng đã đăng nhập, gồm Single và Couple | Mọi quyền của Guest; ghép đôi, Couple, kết nối, follow, chặn; nhắn tin; đăng bài; dùng AI; mua gói; đặt chỗ; báo cáo, kháng nghị |
| Shop | Tài khoản riêng của một quán (`role = shop`), quản lý đúng một địa điểm (BR-ACC-05, BR-PLC-04) | Nhận quản lý địa điểm; cấu hình cọc; xử lý đơn đặt chỗ; nhắn tin với khách; đăng bài giới thiệu quán; mua gói; chặn khách. Không ghép đôi, kết nối hay lập Couple |
| Staff | Nhân viên nền tảng | Duyệt địa điểm đề xuất; xử lý báo cáo; cảnh cáo, khóa có thời hạn; xử lý kháng nghị cho khóa có thời hạn |
| Admin | Kế thừa Staff | Mọi quyền của Staff; ban vĩnh viễn; duyệt Shop; cấu hình gói và tham số; quản lý tài khoản và Staff; xem thống kê; xem nhật ký và khôi phục (BR-ADM-01) |
| Hệ thống định kỳ | Bộ hẹn giờ của hệ thống | Tự đóng đơn quá giờ (BR-BKG-09); tự mở khóa khi hết hạn (BR-MOD-08); đưa gói hết hạn về Free (BR-AI-03) |
| Map Service | Hệ thống ngoài | Cung cấp bản đồ và chỉ đường |
| Payment Gateway | Hệ thống ngoài | Thanh toán khi mua gói; chỉ dùng cho mua gói (BR-AI-08) |

Trạng thái tài khoản quyết định quyền thực tế (BR-ACC-04): `active` dùng đầy đủ; `deactivated` bị ẩn với người khác, đăng nhập lại là mở; `suspended` và `banned` chỉ vào được màn hình giới hạn để xem lý do và gửi kháng nghị (BR-MOD-09).

## 3. Use case nhóm 1 – Tài khoản

Người dùng đăng ký bằng email hoặc Google, Facebook, phải đủ 18 tuổi; xóa tài khoản thì ẩn danh hóa nhưng giữ dữ liệu thanh toán và nhật ký.

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-ACC-01 | Đăng ký | Guest | Nhập email, mật khẩu, họ tên, ngày sinh, giới tính, giới tính muốn tìm (hoặc chọn Google, Facebook) → đồng ý điều khoản và chính sách dữ liệu → xác thực email → tạo tài khoản, gán gói Free | Chưa đủ 18 tuổi thì từ chối; email đã tồn tại thì báo lỗi; số điện thoại không bắt buộc | BR-ACC-02, BR-ACC-13, BR-ACC-14, BR-AI-03 |
| UC-ACC-02 | Đăng nhập | Guest | Đăng nhập bằng email và mật khẩu, hoặc Google, Facebook | `deactivated` thì đăng nhập là mở lại; `suspended`, `banned` thì vào màn hình giới hạn | BR-ACC-08, BR-MOD-09 |
| UC-ACC-03 | Quên mật khẩu | Guest | Nhập email hoặc số điện thoại → nhận mã xác nhận → đặt mật khẩu mới | Số điện thoại chỉ dùng được khi đã xác thực | BR-ACC-12 |
| UC-ACC-04 | Cập nhật hồ sơ | Member, Shop | Sửa ảnh, giới thiệu, sở thích, giới tính muốn tìm; thêm và xác thực số điện thoại | Mọi thay đổi ghi nhật ký; mật khẩu cũ không lưu; quy định sửa ngày sinh, giới tính đang chờ duyệt (BR-ACC-11) | BR-ACC-10 |
| UC-ACC-05 | Rút lại đồng ý | Member, Shop | Chọn rút đồng ý chính sách dữ liệu → hệ thống ghi thời điểm rút | Tài khoản bị chặn như chưa đồng ý: chỉ còn đồng ý lại hoặc xóa tài khoản; hồ sơ bị ẩn như tự khóa | BR-ACC-02, BR-ACC-17 |
| UC-ACC-06 | Tự khóa tài khoản | Member, Shop | Chọn tự khóa → hệ thống kiểm tra điều kiện → nếu có đơn đặt chỗ sắp tới của mình thì người dùng đồng ý hủy hết → khóa | Chặn khi còn thanh toán `pending`; chặn tài khoản Shop còn đơn của khách sắp tới. Gói trả phí chạy tới hết hạn; hồ sơ, cuộc trò chuyện bị ẩn; Couple giữ nguyên, người kia thấy "tạm khóa" | BR-ACC-06, BR-ACC-07, BR-MAT-16 |
| UC-ACC-07 | Xóa tài khoản | Member, Shop | Như UC-ACC-06 → ẩn danh hóa thông tin cá nhân, xóa mềm | Giữ giao dịch thanh toán; gói trả phí mất luôn; Couple tự kết thúc; nhật ký không bị xóa | BR-ACC-09, BR-MAT-16, BR-ADM-10 |

## 4. Use case nhóm 2 – Ghép đôi và quan hệ

Có bốn quan hệ độc lập: match, Couple, kết nối, follow; chặn gỡ tất cả và bỏ chặn không khôi phục gì. Tài khoản Shop không ghép đôi, kết nối hay lập Couple.

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-MAT-01 | Quẹt hồ sơ | Member | Hệ thống gợi ý hồ sơ khớp giới tính hai chiều → thích hoặc bỏ qua → nếu hai người cùng thích thì tạo match, cả hai nhận thông báo | Mỗi người chỉ quẹt một người một lần, hồ sơ đã quẹt không hiện lại; người đã chặn nhau không hiện; Couple vẫn dùng được | BR-MAT-01, BR-MAT-02, BR-MAT-03, BR-MAT-06 |
| UC-MAT-02 | Xem danh sách match | Member | Xem các match `active`, mở cuộc trò chuyện |  | BR-MSG-01 |
| UC-MAT-03 | Hủy match | Member | Chọn hủy → xác nhận → match `unmatched` | Người kia không được báo; lời mời Couple đang chờ tự hủy; đang là Couple thì Couple tự kết thúc (cảnh báo trước, người kia được báo); không match lại được | BR-MAT-18, BR-MAT-19, BR-MAT-20 |
| UC-MAT-04 | Gửi, rút lời mời Couple | Member | Gửi lời mời cho người đã match, hoặc người từng là Couple (từ hồ sơ tìm được) → hiện "Đã gửi"; người gửi được rút lại | Mỗi cặp một lời mời đang chờ; bị từ chối thì gửi lại ngay được | BR-MAT-04, BR-MAT-13, BR-MAT-17 |
| UC-MAT-05 | Chấp nhận, từ chối lời mời Couple | Member | Chấp nhận → Couple `active`, các lời mời đang chờ khác của hai người hết hiệu lực; từ chối → ghi "Đã từ chối" phía người nhận | Mỗi người tối đa một Couple `active`; hai người chấp nhận cùng lúc thì người sau bị từ chối và thao tác lại; người gửi không được báo khi bị từ chối. Lập lại Couple thì match cũ trở lại `active` | BR-MAT-12, BR-MAT-13, BR-MAT-17 |
| UC-MAT-06 | Kết thúc Couple | Member | Chọn kết thúc → xác nhận → Couple `ended`, người kia nhận thông báo | Match tự hủy; plan chung chỉ còn xem; cuộc trò chuyện giữ lịch sử, còn kết nối thì vẫn nhắn; bài và đơn đặt chỗ giữ nguyên. Hệ thống tự kết thúc khi chặn, hủy match, xóa tài khoản, bị ban | BR-MAT-14, BR-MAT-15, BR-MAT-16 |
| UC-MAT-07 | Gửi, rút lời mời kết nối | Member | Gửi lời mời → người gửi được rút lại khi đang chờ | Bị từ chối thì người gửi không được báo, gửi lại ngay được | BR-MAT-07, BR-MAT-22 |
| UC-MAT-08 | Chấp nhận, từ chối kết nối | Member | Chấp nhận → kết nối `accepted`, hai người tự động follow nhau |  | BR-MAT-07, BR-MAT-09 |
| UC-MAT-09 | Hủy kết nối | Member | Chọn hủy → kết nối `removed` | Người kia không được báo; follow giữ nguyên; kết nối lại bằng lời mời mới | BR-MAT-21 |
| UC-MAT-10 | Follow, bỏ follow | Member | Follow người dùng hoặc trang Shop, không cần đồng ý |  | BR-MAT-08 |
| UC-MAT-11 | Chặn, bỏ chặn | Member, Shop | Chặn → hai bên không thấy nhau ở ghép đôi, hồ sơ, tìm kiếm; không nhắn tin, cả hai vẫn xem lịch sử; match, Couple, lời mời đang chờ, kết nối, follow bị gỡ; bài và bình luận ẩn hai chiều | Người bị chặn không được báo. Người dùng chặn được Shop và ngược lại; khi đó người dùng không đặt chỗ được, đơn chưa tới giờ tự hủy và địa điểm của Shop bị ẩn với người dùng (bản đồ, tìm kiếm, gợi ý AI). Bỏ chặn: không khôi phục gì, không hiện lại trong ghép đôi | BR-MAT-10, BR-MAT-11, BR-MAT-23, BR-MAT-24, BR-MAT-29 |
| UC-MAT-12 | Tìm kiếm người dùng | Member | Tìm bằng tên, quét mã QR hoặc mở link hồ sơ | Người đã chặn nhau không tìm thấy nhau | BR-MAT-25 |

## 5. Use case nhóm 3 – Nhắn tin

Chỉ có tin nhắn 1-1; quyền gửi luôn được kiểm tra ở server, ẩn ô nhập trên giao diện là chưa đủ (BR-MSG-05).

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-MSG-01 | Nhắn tin với người dùng | Member | Mở cuộc trò chuyện với người đã match hoặc đã kết nối → gửi tin → người nhận được thông báo, tin được đánh dấu đã đọc khi mở | Mỗi cặp đúng một cuộc trò chuyện. Chỉ gửi được khi có match `active` hoặc kết nối `accepted`; không còn cả hai thì chỉ xem lịch sử. Bị chặn thì không gửi được | BR-MSG-01, BR-MSG-02, BR-MSG-03, BR-MAT-11 |
| UC-MSG-02 | Nhắn tin với Shop | Member | Từ trang quán, mở cuộc trò chuyện với Shop → gửi tin | Mọi người dùng đã đăng nhập đều nhắn được, không cần đã đặt chỗ; mỗi khách một cuộc trò chuyện với mỗi Shop | BR-MSG-04, BR-MSG-08 |
| UC-MSG-03 | Shop nhắn với khách | Shop | Trả lời hoặc nhắn trước cho khách → tin hiện dưới tên và ảnh của quán | Chỉ nhắn được cho khách đã nhắn trước, hoặc khách có đơn đặt chỗ với quán (mọi trạng thái). Shop bị khóa thì chỉ xem; khách bị khóa thì khách không gửi được | BR-MSG-04, BR-MSG-09, BR-MSG-10 |
| UC-MSG-04 | Xóa tin nhắn | Member, Shop | Xóa tin của mình → tin bị ẩn (xóa mềm) | Tin đã bị báo cáo vẫn còn làm bằng chứng | BR-MSG-06 |

Báo cáo tin nhắn đi qua UC-MOD-01. Cách Staff xem tin bị báo cáo (chỉ tin đó và vài tin trước sau) đang chờ duyệt ở BR-MSG-07.

## 6. Use case nhóm 4 – Địa điểm và Shop

Địa điểm chủ yếu nạp từ bộ dữ liệu đã thu thập; Shop không tạo quán mới mà nhận quản lý một địa điểm có sẵn, và chỉ quán có Shop đã duyệt mới nhận đặt chỗ.

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-PLC-01 | Xem bản đồ và địa điểm | Guest | Xem bản đồ → xem chi tiết quán (ảnh, giờ mở, review) | Chỉ hiện địa điểm `active`; chưa có bộ lọc trên bản đồ (bỏ từ 20/11/2026 theo giao diện đã chốt) | BR-ACC-01 |
| UC-PLC-02 | Chỉ đường | Guest | Chọn "chỉ đường" → Map Service trả lộ trình |  | BR-PLC-05 |
| UC-PLC-03 | Lưu địa điểm | Member | Lưu hoặc bỏ lưu một địa điểm |  |  |
| UC-PLC-04 | Đề xuất địa điểm | Member, Shop | Nhập thông tin quán mới → địa điểm ở trạng thái `pending` | Chỉ hiển thị sau khi Staff duyệt. Shop không tìm thấy quán của mình thì đề xuất theo cách này | BR-PLC-02, BR-PLC-08 |
| UC-PLC-05 | Duyệt địa điểm đề xuất | Staff | Xem đề xuất → duyệt (`active`) hoặc từ chối |  | BR-PLC-02 |
| UC-PLC-06 | Đăng ký nhận quản lý địa điểm | Shop | Chọn địa điểm có sẵn → nhập tên doanh nghiệp, số giấy phép → Shop `pending` | Địa điểm đã có Shop thì không nhận được | BR-PLC-03, BR-PLC-04 |
| UC-PLC-07 | Duyệt Shop | Admin | Xem hồ sơ → duyệt (`approved`) hoặc từ chối (`rejected`) | Duyệt rồi quán mới nhận đặt chỗ và được nhắc tên | BR-PLC-03, BR-PLC-05, BR-SOC-05 |
| UC-PLC-08 | Cấu hình cọc | Shop | Bật hoặc tắt cọc; chọn cố định mỗi đơn hoặc theo số người; nhập mức tiền | Bật là áp dụng mọi ngày; đổi cấu hình không ảnh hưởng đơn đã đặt | BR-BKG-02, BR-BKG-03 |
| UC-PLC-09 | Nạp dữ liệu địa điểm | Admin | Chạy nạp bộ dữ liệu đã thu thập → thêm mới hoặc cập nhật theo mã gốc của nguồn | Nạp lại không tạo trùng; luồng chi tiết và danh sách trường dữ liệu chưa chốt | BR-PLC-01 |
| UC-PLC-10 | Quản lý ảnh quán | Staff, Admin, Shop | Mở quán (Staff, Admin trên web quản trị; Shop với quán của mình) → tải ảnh lên, xác nhận có quyền sử dụng ảnh → sắp xếp, chọn ảnh đại diện, xóa ảnh → ảnh hiện ngay ở trang quán | Tối đa 10 ảnh mỗi quán, JPG/PNG/WebP ≤ 5 MB; không dùng ảnh có bản quyền của nguồn khác; quán chưa có ảnh hiện ảnh minh họa có ghi chú; quán có ảnh thật được ưu tiên ở quán nổi bật; có nhật ký | BR-PLC-15, BR-PLC-20, BR-PLC-24 |

Báo cáo địa điểm sai thông tin đi qua UC-MOD-01; Staff sửa hoặc ẩn địa điểm, không xử phạt ai (BR-MOD-02).

## 7. Use case nhóm 5 – Mạng xã hội

Bài đăng hiển thị ngay, không cần duyệt trước; chỉ bài `review` của người dùng có chấm sao, và xóa bài là đưa vào thùng rác.

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-SOC-01 | Xem bài đăng | Guest | Xem bảng tin, bài của một người, trang Shop, bài về một địa điểm | Không hiện bài `hidden`, bài đã xóa, bài của người đã chặn nhau | BR-ACC-01, BR-MAT-11 |
| UC-SOC-02 | Đăng bài | Member | Chọn loại `review` (kèm sao) hoặc `recommend` → gắn địa điểm, tải ảnh lên, nội dung → đăng, hiển thị ngay | Ảnh tải lên kho riêng, không nhận URL ngoài; yêu cầu xác thực số điện thoại trước khi đăng lần đầu chưa chốt (giai đoạn này chưa bắt buộc vì chưa có nhà cung cấp SMS) | BR-SOC-01, BR-SOC-02, BR-SOC-16 |
| UC-SOC-03 | Shop đăng bài giới thiệu | Shop | Đăng bài `shop_intro` dưới danh nghĩa quán | Không chấm sao quán của mình | BR-PLC-06, BR-SOC-02 |
| UC-SOC-04 | Sửa, xóa bài | Member, Shop | Sửa nội dung; xóa → bài vào thùng rác (xóa mềm) | Thông báo khi sửa bài chỉ gửi cho người mới được nhắc tên đang chờ duyệt (BR-SOC-06) | BR-SOC-07 |
| UC-SOC-05 | Khôi phục bài từ thùng rác | Member, Shop | Mở thùng rác → khôi phục bài trong thời hạn | Bài bị Staff ẩn do vi phạm thì không tự khôi phục được; thời hạn là tham số | BR-SOC-07, BR-ADM-08 |
| UC-SOC-06 | Thả reaction | Member | Chọn loại reaction trên bài hoặc bình luận | Mỗi người một reaction mỗi bài hoặc bình luận; đổi loại thì cập nhật | BR-SOC-03 |
| UC-SOC-07 | Bình luận, trả lời | Member, Shop | Viết bình luận hoặc trả lời bình luận → chủ bài, người được trả lời nhận thông báo |  | BR-SOC-04 |
| UC-SOC-08 | Repost | Member | Chia sẻ lại bài kèm lời bình riêng |  | BR-SOC-04 |
| UC-SOC-09 | Lưu bài | Member | Lưu hoặc bỏ lưu bài |  | BR-SOC-04 |
| UC-SOC-10 | Nhắc tên | Member, Shop | Gõ @ chọn người dùng hoặc quán trong bài, bình luận → người được nhắc nhận thông báo | Chỉ nhắc được quán đã có Shop | BR-SOC-05 |
| UC-SOC-11 | Gỡ nhắc tên | Member, Shop | Người được nhắc chọn gỡ tên mình khỏi bài hoặc bình luận của người khác | Bài giữ nguyên; tên còn hiện dạng chữ thường, bỏ link, người đó không nhận thông báo từ bài nữa | BR-SOC-09 |

## 8. Use case nhóm 6 – AI và gói dịch vụ

Mọi tài khoản luôn thuộc một gói. Từ 20/11/2026 không giới hạn số lượt dùng AI; hệ thống chỉ giới hạn tốc độ để chống spam (BR-AI-02).

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-AI-01 | AI gợi ý địa điểm | Guest, Member | Nhập nhu cầu (khu vực, ngân sách, kiểu buổi hẹn) → hệ thống kiểm tra giới hạn tốc độ → AI trả danh sách địa điểm | Guest dùng được, sở thích nhập tay, không lưu kết quả; không giới hạn lượt, chỉ giới hạn tốc độ (Member theo tài khoản, Guest theo IP), vượt thì báo thử lại sau; AI lỗi thì báo lỗi; mô hình ngôn ngữ quá tải thì trả gợi ý dự phòng kèm thông báo; mỗi lần gọi được lưu lại | BR-AI-01, BR-AI-02, BR-AI-04, BR-AI-05, BR-AI-15, BR-AI-18, BR-AI-19 |
| UC-AI-02 | AI tạo plan hẹn hò | Guest, Member | Chọn ngày, khu vực → AI tạo plan nhiều chặng → người dùng xem và lưu | Plan cho Couple dùng sở thích của cả hai; giới hạn tốc độ như UC-AI-01; Guest chỉ xem, muốn lưu phải đăng nhập | BR-AI-02, BR-AI-06 |
| UC-AI-03 | Quản lý plan | Member | Sửa chặng, giờ, ghi chú; lưu; chia sẻ lên tường; đặt chỗ từ một chặng (UC-BKG-01) | Couple kết thúc thì plan chung chỉ còn xem | BR-AI-06, BR-MAT-15 |
| UC-AI-04 | Mua, nâng cấp gói | Member (Shop chưa dùng gói, BR-AI-11) | Chọn gói → chuyển sang Payment Gateway → cổng báo kết quả → thành công thì kích hoạt gói | Mỗi giao dịch từ cổng chỉ ghi nhận một lần; không hoàn tiền một phần | BR-AI-07, BR-AI-08, BR-AI-09, BR-AI-11, BR-AI-12 |
| UC-AI-05 | Thanh toán lại | Member | Giao dịch thất bại → chọn thanh toán lại |  | BR-AI-08 |
| UC-AI-06 | Cấu hình gói | Admin | Tạo gói, sửa giá, quyền lợi, thời hạn; ngừng bán gói | Gói không bị xóa, chỉ ngừng bán; mỗi lần tạo, sửa, ngừng bán hoặc bán lại gói bắt buộc nhập lý do; ô số lượt AI bị ẩn khi BR-AI-10 tạm không áp dụng; luồng chi tiết chưa chốt | BR-AI-07, BR-AI-10, BR-ADM-15 |
| UC-AI-07 | Gói hết hạn | Hệ thống định kỳ | Đến hạn → đăng ký chuyển `expired` → tài khoản về gói Free |  | BR-AI-03 |
| UC-AI-08 | Trợ lý chat AI | Guest, Member | Mở khung chat → hỏi về địa điểm, buổi hẹn → hệ thống kiểm tra giới hạn, lấy địa điểm phù hợp từ Lovespot → AI trả lời kèm địa điểm gợi ý; Member xem lại và xóa từng cuộc trò chuyện | Shop không dùng; Guest tối đa 10 tin/ngày mỗi IP, không lưu lịch sử trên server; Member tối đa 20 tin/phút; chỉ đếm lần AI trả lời được; không trừ lượt của UC-AI-01, UC-AI-02; không có địa điểm phù hợp thì trả lời từ chối, không bịa; xóa tài khoản thì xóa hẳn lịch sử chat | BR-AI-20, BR-AI-21, BR-AI-22, BR-AI-23 |
| UC-LOV-01 | Góc Tình Yêu: Tarot và Thần số học | Guest, Member | Mở Góc Tình Yêu → rút 1 hoặc 3 lá Tarot, hoặc nhập tên và ngày sinh (một người hoặc cặp đôi) → web tính và hiện kết quả kèm ghi chú "Chỉ mang tính giải trí" | Tính trên trình duyệt, không gửi tên/ngày sinh lên server, không lưu kết quả; không dùng AI, không trừ lượt AI; không tự lấy thông tin Couple hay người khác | BR-LOV-01, BR-LOV-02, BR-LOV-03, BR-LOV-04 |

## 9. Use case nhóm 7 – Đặt chỗ

Lovespot không thu, giữ hay hoàn tiền cọc: khách chuyển cọc trực tiếp cho quán, quán xác nhận khi đã nhận tiền, và Lovespot không phân xử tranh chấp cọc. Mỗi thay đổi trạng thái đơn đều báo cho bên còn lại (BR-BKG-13).

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-BKG-01 | Đặt chỗ | Member | Chọn quán có Shop đã duyệt → chọn giờ, số người, ghi chú → hệ thống tính và chốt mức cọc → đơn `pending`, Shop nhận thông báo → khách chuyển cọc qua tin nhắn với Shop | Người đặt phải `active`; không đặt được ở quán đã chặn nhau. Đặt từ chặng plan thì địa điểm phải trùng, mỗi chặng tối đa một đơn chưa hủy | BR-BKG-01, BR-BKG-03, BR-BKG-04, BR-BKG-10, BR-MAT-24 |
| UC-BKG-02 | Khách hủy đơn | Member | Chọn hủy → đơn `cancelled`, Shop nhận thông báo | Hủy khi `pending` thì được hoàn cọc; hủy khi `confirmed` thì mất cọc; hai bên tự chuyển khoản | BR-BKG-07, BR-BKG-08 |
| UC-BKG-03 | Xác nhận, từ chối đơn | Shop | Xác nhận (`confirmed`) hoặc từ chối (`rejected`) → khách nhận thông báo | Quán bật cọc thì chỉ xác nhận sau khi đã nhận cọc; không giới hạn thời gian | BR-BKG-05, BR-BKG-06 |
| UC-BKG-04 | Shop hủy đơn đã xác nhận | Shop | Trước giờ hẹn, nhập lý do bắt buộc → đơn `cancelled` → khách nhận thông báo kèm lý do | Lovespot không quy định nghĩa vụ hoàn cọc; số lần hủy là căn cứ để Staff xử phạt Shop; chặng plan được đặt lại | BR-BKG-14, BR-BKG-15, BR-BKG-16 |
| UC-BKG-05 | Ghi nhận khách đến, không đến | Shop | Sau giờ hẹn, đánh dấu `done` hoặc `no_show` | Số lần `no_show` là căn cứ để Staff cảnh cáo khách | BR-BKG-11 |
| UC-BKG-06 | Tự đóng đơn quá giờ | Hệ thống định kỳ | Quá giờ hẹn mà đơn vẫn `pending` → `cancelled`, hủy bởi hệ thống → khách nhận thông báo |  | BR-BKG-09 |

Báo cáo đơn đặt chỗ đi qua UC-MOD-01; Staff xem đơn kèm cuộc trò chuyện và chỉ xử phạt khi có dấu hiệu lừa đảo hoặc vi phạm khác (BR-BKG-12).

## 10. Use case nhóm 8 – Kiểm duyệt

Mọi xử phạt do con người xác nhận: Staff cảnh cáo và khóa có thời hạn, chỉ Admin ban vĩnh viễn; lịch sử xử phạt không bao giờ bị xóa.

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-MOD-01 | Báo cáo | Member, Shop | Chọn đối tượng (người dùng, bài, bình luận, địa điểm, tin nhắn, đơn đặt chỗ) → nhập lý do → báo cáo `open` |  | BR-MOD-01 |
| UC-MOD-02 | Xử lý báo cáo | Staff | Xem báo cáo kèm số lần vi phạm trước đó → xác minh → bác (`rejected`) hoặc xử lý (`resolved`) | Báo cáo địa điểm sai thì sửa hoặc ẩn địa điểm, không phạt ai; vi phạm trong tin nhắn hoặc bài của Shop thì phạt tài khoản Shop | BR-MOD-02, BR-MOD-06, BR-MOD-11 |
| UC-MOD-03 | Cảnh cáo, khóa có thời hạn | Staff, Admin | Từ báo cáo hoặc cờ hệ thống (Staff), hoặc từ màn tài khoản (chỉ Admin) → chọn loại lỗi, mức phạt, thời hạn, lý do → người bị phạt nhận thông báo | Hệ thống tự phát hiện (`no_show` nhiều lần, Shop hủy nhiều đơn, spam) chỉ gắn cờ hoặc cảnh cáo; khóa phải có Staff xác nhận; Staff không xử phạt trực tiếp khi không có báo cáo | BR-MOD-03, BR-MOD-04, BR-MOD-21, BR-BKG-11, BR-BKG-16 |
| UC-MOD-04 | Ban vĩnh viễn | Admin | Chọn ban kèm lý do → tài khoản `banned` | Lỗi rất nghiêm trọng (ví dụ lừa đảo) bị ban ngay, không qua các bậc; Couple tự kết thúc | BR-MOD-03, BR-MOD-05, BR-MAT-16 |
| UC-MOD-05 | Gỡ xử phạt | Staff, Admin | Chọn loại gỡ (Xử sai hoặc Gỡ sớm) và nhập lý do → ghi thời điểm, người gỡ | Giữ nguyên quyết định gốc; Xử sai không tính vào số lần vi phạm, Gỡ sớm vẫn tính; Staff không gỡ được ban | BR-MOD-06, BR-MOD-07 |
| UC-MOD-06 | Gửi kháng nghị | Member, Shop | Từ màn hình giới hạn, xem lý do và thời hạn → gửi kháng nghị | Mỗi lần xử phạt tối đa 3 lần kháng nghị | BR-MOD-09, BR-MOD-13 |
| UC-MOD-07 | Xử lý kháng nghị | Staff, Admin | Chấp nhận → gỡ xử phạt theo UC-MOD-05; hoặc từ chối → người gửi nhận kết quả | Khóa có thời hạn do Staff xử lý; ban vĩnh viễn do Admin xử lý | BR-MOD-10 |
| UC-MOD-08 | Tự mở khóa khi hết hạn | Hệ thống định kỳ | Hết thời hạn khóa → tài khoản trở lại `active` |  | BR-MOD-08 |

Thang xử phạt cụ thể là tham số chưa chốt (mục 12). Thông báo kết quả cho người báo cáo đang chờ duyệt ở BR-MOD-12.

## 11. Use case nhóm 9 – Quản trị

Chỉ Admin xem nhật ký và khôi phục dữ liệu; nhật ký chỉ ghi thêm, không ai sửa hay xóa, kể cả Admin.

| Mã | Use case | Actor | Luồng chính | Ràng buộc, ngoại lệ | Quy tắc |
| --- | --- | --- | --- | --- | --- |
| UC-ADM-01 | Quản lý tài khoản và Staff | Admin | Tìm tài khoản, xem chi tiết; tạo, sửa, vô hiệu tài khoản Staff | Trạng thái và vai trò tài khoản không đổi qua nhật ký mà qua quy trình nghiệp vụ | BR-ADM-01, BR-ADM-07 |
| UC-ADM-02 | Xem thống kê | Admin | Xem số liệu người dùng, bài đăng, đặt chỗ, doanh thu gói, số lần gọi AI | Danh sách chỉ số cụ thể chưa chốt | BR-ADM-01, BR-AI-05 |
| UC-ADM-03 | Xem nhật ký | Admin | Lọc theo bảng, bản ghi, người thực hiện, thời gian → xem dữ liệu trước và sau | Mật khẩu không bao giờ có trong nhật ký | BR-ADM-02, BR-ADM-03, BR-ADM-04, BR-ADM-05 |
| UC-ADM-04 | Khôi phục dữ liệu từ nhật ký | Admin | Chọn dòng nhật ký → xem bản so sánh → xử lý từng xung đột → nhập lý do → khôi phục trọn vẹn hoặc hủy toàn bộ | Không khôi phục: thanh toán, đăng ký gói, trạng thái và vai trò tài khoản, sự đồng ý chính sách, trạng thái đơn đặt chỗ, trạng thái Couple. Lần khôi phục cũng được ghi nhật ký | BR-ADM-06, BR-ADM-07, BR-ADM-11 |

**Ghi nhật ký.** Trigger trên cơ sở dữ liệu ghi mọi thay đổi và xóa vào `AUDIT_LOGS` (dữ liệu trước, sau dạng JSON; loại và mã người thực hiện: người dùng, hệ thống, cổng thanh toán, script nạp dữ liệu, AI). Nhật ký không có khóa ngoại để tồn tại sau khi dữ liệu gốc bị xóa, và không bị xóa hay ẩn danh khi người dùng xóa tài khoản (BR-ADM-10). Không ghi nhật ký cho lượt quẹt, reaction, tin nhắn, lần gọi AI vì bản thân các bảng này đã là dạng nhật ký (BR-ADM-09).

## 12. Tham số cấu hình

Các tham số dưới đây được lưu trong bảng `SYSTEM_SETTINGS` và do Admin chỉnh trên web quản trị, không cần triển khai lại; mọi lần chỉnh được ghi nhật ký (BR-ADM-12). Giá gói nằm ở bảng `PACKAGES`.

Các con số dưới đây không viết cứng trong code mà để Admin chỉnh; giá trị mặc định đều là **đề xuất, chưa chốt**, team duyệt trước khi ra mắt.

| Tham số | Mặc định đề xuất | Ai chỉnh | Quy tắc liên quan |
| --- | --- | --- | --- |
| Giới hạn tốc độ gọi AI gợi ý và tạo plan | 5 lần mỗi phút (Member theo tài khoản, Guest theo IP) | Admin | BR-AI-02, BR-AI-03 |
| Gói trả phí: giá, thời hạn, quyền lợi | Chưa đề xuất, cần khảo sát giá | Admin | BR-AI-07 |
| Thời hạn giữ bài trong thùng rác | 30 ngày | Admin | BR-SOC-07 |
| Danh sách loại reaction | Thích, Yêu thích, Ngon, Muốn thử, Haha | Admin | BR-SOC-03 |
| Ngưỡng gắn cờ khách `no_show` | 3 lần trong 90 ngày | Admin | BR-BKG-11, BR-MOD-04 |
| Ngưỡng gắn cờ Shop hủy đơn đã xác nhận | 3 lần trong 30 ngày | Admin | BR-BKG-16 |
| Thang xử phạt | Lần 1 cảnh cáo; lần 2 khóa 7 ngày; lần 3 khóa 30 ngày; lần 4 đề xuất ban (Admin quyết) | Admin | BR-MOD-03, BR-MOD-05 |
| Khoảng thời gian tính số lần vi phạm | 12 tháng gần nhất | Admin | BR-MOD-06 |
| Thời hạn lưu nhật ký | Tối thiểu 2 năm, theo nghĩa vụ lưu trữ của Nghị định 147/2024 | Admin, có giới hạn dưới | BR-ADM-10 |

Xử phạt được gỡ vì xử sai hoặc do kháng nghị được chấp nhận không tính vào số lần vi phạm; gỡ sớm vẫn tính (BR-MOD-07).

## 13. Yêu cầu phi chức năng

Mọi chỉ tiêu dưới đây là **đề xuất**, team duyệt rồi mới dùng làm tiêu chí kiểm thử; hệ thống chạy trên AWS với PostgreSQL.

| Nhóm | Yêu cầu đề xuất |
| --- | --- |
| Quy mô | Thiết kế dữ liệu chịu được 10 triệu người dùng (các truy vấn đếm vi phạm, kiểm tra quan hệ đều có index) |
| Hiệu năng | 95% yêu cầu API thường phản hồi dưới 500 ms; gọi AI trả kết quả dưới 15 giây, có hiển thị đang xử lý |
| Sẵn sàng | 99,5% mỗi tháng; cơ sở dữ liệu chạy Multi-AZ |
| Sao lưu | Sao lưu tự động hằng ngày, khôi phục về thời điểm bất kỳ (point-in-time) trong 7 ngày |
| Bảo mật | HTTPS cho mọi kết nối; mật khẩu băm bằng thuật toán chuyên dụng (bcrypt hoặc Argon2), không ghi vào nhật ký; mã hóa dữ liệu lưu trữ; mọi quyền kiểm tra ở server; giới hạn số lần gửi mã xác nhận và đăng nhập sai |
| Dữ liệu cá nhân | Lưu phiên bản chính sách và thời điểm đồng ý; ẩn danh hóa khi xóa tài khoản; tuân thủ Luật Bảo vệ dữ liệu cá nhân 2025 và Nghị định 356/2025 (cần người có chuyên môn pháp lý rà soát) |
| Thời gian | Lưu UTC; hiển thị và tính hạn mức AI theo giờ Việt Nam |
| Ngôn ngữ | Giao diện tiếng Việt |
| Giám sát | Ghi log ứng dụng và cảnh báo lỗi tập trung (ví dụ CloudWatch) |
| Tính nhất quán | Thao tác có thể chạy đồng thời (chấp nhận Couple, ghi nhận giao dịch từ cổng thanh toán, tạo match) dùng ràng buộc unique hoặc khóa dòng để không tạo trùng |

AWS region chưa chốt (đề xuất Singapore); cần kiểm tra yêu cầu lưu trữ dữ liệu người dùng Việt Nam trong nước trước khi chọn.

## 14. Hệ thống ngoài và lựa chọn chưa chốt

Lovespot dựa vào năm dịch vụ bên ngoài; nhà cung cấp cụ thể chưa chọn.

| Thành phần | Dùng cho | Nhà cung cấp |
| --- | --- | --- |
| Map Service | Bản đồ, chỉ đường | Chưa chọn |
| Payment Gateway | Thanh toán khi mua gói; báo kết quả giao dịch về hệ thống, mỗi giao dịch ghi nhận một lần | Chưa chọn |
| Mô hình AI | Gợi ý địa điểm, tạo plan hẹn hò | Chưa chọn |
| Đăng nhập bên thứ ba | Google, Facebook | Đã chốt (BR-ACC-13) |
| Gửi email, SMS | Xác thực email, mã quên mật khẩu, xác thực số điện thoại | Chưa chọn |

**Nền tảng và kênh thông báo:** phase 1 chỉ làm web, chưa có app mobile. Web người dùng (responsive) cho Guest, Member và Shop; web quản trị riêng cho Staff và Admin. Thông báo hiện trong web khi đang mở; email cho xác thực, lấy lại mật khẩu và thông báo khi không mở web; thông báo đẩy trên trình duyệt chưa làm.

## 15. Điểm còn mở

Các điểm dưới đây chưa chốt; chốt điểm nào thì ghi vào Business Rules trước, rồi mới sửa SRS.

**Nghiệp vụ**

- [ ] Có bắt buộc xác thực số điện thoại trước khi đăng bài, bình luận lần đầu theo Nghị định 147/2024 không.
- [ ] Luồng Admin cấu hình gói và luồng nạp dữ liệu địa điểm; danh sách trường của bộ dữ liệu quán.
- [ ] Giá trị các tham số ở mục 12.
- [ ] Năm quy tắc đang chờ duyệt: BR-ACC-11, BR-MSG-07, BR-SOC-06, BR-SOC-08, BR-MOD-12.

**Kỹ thuật**

- [ ] ERD cho đăng nhập Google, Facebook: cho `password_hash` rỗng và thêm bảng `USER_IDENTITIES`.
- [ ] Nhà cung cấp bản đồ, cổng thanh toán, mô hình AI, gửi email và SMS; AWS region.
- [ ] Các chỉ tiêu phi chức năng ở mục 13.

**Tài liệu**

- [ ] 9 sơ đồ use case chi tiết trên FigJam (đang chờ link file).
- [ ] State Transition, Sequence Diagram, Data Dictionary, API, Wireframe theo thứ tự đã thống nhất.
