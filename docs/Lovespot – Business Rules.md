# Lovespot – Business Rules

Oct 23, 2026 · @Dac

## Giới thiệu và quy ước

Tài liệu này gom toàn bộ quy tắc nghiệp vụ đã thống nhất cho Lovespot phase 1, làm căn cứ cho SRS, đặc tả use case, ERD và test case. Quy tắc nào thay đổi thì sửa tại đây trước, rồi mới sửa các tài liệu khác.

**Mã quy tắc** có dạng `BR-<nhóm>-<số>`:

| Nhóm | Phạm vi |
| --- | --- |
| ACC | Tài khoản, quyền riêng tư |
| MAT | Ghép đôi, Couple, kết nối, follow, chặn |
| MSG | Nhắn tin |
| PLC | Địa điểm và Shop |
| SOC | Mạng xã hội |
| AI | AI gợi ý và gói dịch vụ |
| BKG | Đặt chỗ |
| MOD | Báo cáo, xử phạt, kháng nghị |
| ADM | Quản trị, lịch sử và khôi phục dữ liệu |

**Trạng thái** của mỗi quy tắc:

- **Chốt**: đã được quyết định rõ ràng.
- **Đề xuất**: đã được nêu ra trong quá trình thiết kế nhưng chưa được xác nhận, cần duyệt trước khi đưa vào SRS.

**Actor:** Guest, Member (gồm Single và Couple), Shop, Staff, Admin (kế thừa quyền của Staff). Hệ thống bên ngoài: Map Service, Payment Gateway (chỉ dùng cho mua gói). AI gợi ý là module nội bộ, không phải actor.

**Ngoài phạm vi phase 1 (future):** khuyến mãi và quyền lợi riêng của gói Shop; hoàn tiền một phần (khi mở rộng sang khách sạn, nhà nghỉ); mức phạt riêng cho từng loại lỗi; nhiều tài khoản hoặc nhân viên cho một Shop; giới tính ngoài Nam và Nữ; giới hạn theo IP hoặc thiết bị.

## Tài khoản và quyền riêng tư

Người dùng phải đăng ký và đăng nhập mới dùng được AI, ghép đôi, đặt chỗ và đăng bài; dữ liệu tài chính luôn được giữ kể cả khi xóa tài khoản.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-ACC-01 | Guest chỉ được xem địa điểm, bản đồ và bài đăng. Dùng AI, ghép đôi, đặt chỗ, đăng bài phải đăng ký và đăng nhập. | Chốt |
| BR-ACC-02 | Đăng ký bắt buộc đồng ý điều khoản và chính sách dữ liệu; lưu phiên bản chính sách và thời điểm đồng ý. Người dùng được rút lại đồng ý. | Chốt |
| BR-ACC-03 | Phase 1 chỉ có giới tính Nam và Nữ; danh mục giới tính phải mở rộng được mà không sửa cấu trúc dữ liệu. | Chốt |
| BR-ACC-04 | Trạng thái tài khoản: `active`, `deactivated` (tự khóa), `suspended` (bị khóa có thời hạn), `banned` (bị khóa vĩnh viễn). | Chốt |
| BR-ACC-05 | Mỗi Shop có đúng một tài khoản riêng (`role = shop`). Tài khoản Shop không tham gia ghép đôi, kết nối hay Couple. | Chốt |
| BR-ACC-06 | Tự khóa tài khoản: chặn khi còn thanh toán gói đang `pending`; chặn nếu là tài khoản Shop còn đơn đặt chỗ của khách sắp tới; nếu có đơn đặt chỗ của mình sắp tới thì phải đồng ý hủy tất cả (áp dụng quy tắc hủy ở BR-BKG-07, BR-BKG-08). | Chốt |
| BR-ACC-07 | Khi tự khóa: gói trả phí vẫn chạy đến hết hạn, không hoàn tiền; hồ sơ và cuộc trò chuyện bị ẩn với người khác; người còn lại trong Couple thấy "tạm khóa". | Chốt |
| BR-ACC-08 | Tài khoản tự khóa được mở lại chỉ bằng cách đăng nhập lại. | Chốt |
| BR-ACC-09 | Xóa tài khoản: cùng các điều kiện chặn và hủy đơn như BR-ACC-06; thông tin cá nhân được ẩn danh hóa và đánh dấu xóa mềm; giao dịch thanh toán được giữ lại cho kế toán và đối soát. Gói trả phí đang dùng mất luôn, không hoàn tiền. | Chốt |
| BR-ACC-10 | Lịch sử thay đổi hồ sơ được lưu trong nhật ký chung (BR-ADM-02); mật khẩu cũ không bao giờ được lưu lại. | Chốt |
| BR-ACC-11 | Ngày sinh và giới tính chỉ được sửa một lần hoặc phải qua Staff duyệt; đổi email phải thông báo về email cũ. | Đề xuất |
| BR-ACC-12 | Quên mật khẩu: người dùng xác nhận qua email hoặc số điện thoại đã đăng ký, rồi đặt mật khẩu mới. | Chốt |
| BR-ACC-13 | Đăng ký và đăng nhập bằng email (bắt buộc) hoặc bằng tài khoản Google, Facebook. Số điện thoại là tùy chọn. Ngày sinh do người dùng tự khai khi đăng ký. | Chốt |
| BR-ACC-14 | Người dùng phải đủ 18 tuổi, tính theo ngày sinh tự khai; chưa đủ thì không tạo được tài khoản. Đăng ký không cần số điện thoại. | Chốt |
| BR-ACC-15 | Tài khoản Shop không khai giới tính và ngày sinh; Shop được xác minh qua giấy phép kinh doanh khi đăng ký nhận địa điểm (BR-PLC-03). Giới tính, ngày sinh và điều kiện đủ 18 tuổi (BR-ACC-14) chỉ áp dụng cho tài khoản Member. | Chốt |
| BR-ACC-16 | Người dùng tự sửa họ tên bất kỳ lúc nào, không giới hạn số lần; mỗi lần sửa được ghi nhật ký (BR-ACC-10). | Chốt |
| BR-ACC-17 | Người dùng rút lại đồng ý chính sách thì tài khoản bị chặn như chưa đồng ý (BR-ADM-15): chỉ còn đồng ý lại hoặc xóa tài khoản; trong thời gian đó hồ sơ bị ẩn như tự khóa (BR-ACC-07). | Chốt |
| BR-ACC-18 | Tài khoản Shop tự xóa thì quán ngừng hoạt động, không nhận đặt chỗ; địa điểm vẫn hiện như quán chưa có Shop và mở cho Shop khác đăng ký nhận (BR-PLC-09). Bài của quán ẩn theo tài khoản. | Chốt |
| BR-ACC-19 | Tài khoản đang bị ban vĩnh viễn vẫn được tự xóa. Hệ thống chỉ giữ bản băm (hash) của email và số điện thoại để chặn đăng ký lại, không giữ dữ liệu gốc. | Chốt |
| BR-ACC-20 | Đổi email: email cũ vẫn dùng để đăng nhập cho tới khi người dùng nhập mã xác nhận gửi tới email mới; chưa xác nhận thì email không đổi (Cognito: giữ thuộc tính gốc khi cập nhật đang chờ xác minh). | Chốt |

## Ghép đôi, Couple, kết nối và chặn

Ghép đôi lọc hai chiều theo giới tính muốn tìm và hỗ trợ đồng tính; Couple chỉ hình thành từ một match, còn kết nối và follow là quan hệ mạng xã hội riêng.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-MAT-01 | Chỉ gợi ý người có giới tính nằm trong danh sách mình muốn tìm, **và** mình cũng nằm trong danh sách họ muốn tìm. Mỗi người chọn được một hoặc nhiều giới tính muốn tìm. Không phân biệt đồng tính. | Chốt |
| BR-MAT-02 | Hồ sơ đã quẹt (thích hoặc bỏ qua) không hiện lại; mỗi người chỉ quẹt một người một lần. | Chốt |
| BR-MAT-03 | Match được tạo khi hai người cùng thích nhau; mỗi cặp chỉ có một match. Cả hai nhận thông báo. | Chốt |
| BR-MAT-04 | Lời mời Couple chỉ gửi được cho người đã match, hoặc người từng là Couple với mình (BR-MAT-17); Couple hình thành khi người nhận chấp nhận. | Chốt |
| BR-MAT-05 | Couple chỉ hiện trên hồ sơ khi cả hai người cùng bật hiển thị công khai; mỗi người tự bật, tắt phần của mình, một người tắt là Couple ẩn. | Chốt |
| BR-MAT-06 | Người đã là Couple vẫn xuất hiện và vẫn dùng được ghép đôi. | Chốt |
| BR-MAT-07 | Kết nối là quan hệ hai chiều: gửi lời mời, người nhận chấp nhận hoặc từ chối. | Chốt |
| BR-MAT-08 | Follow là quan hệ một chiều, không cần đồng ý; follow được cả người dùng và trang Shop. | Chốt |
| BR-MAT-09 | Kết nối được chấp nhận thì hai người tự động follow nhau. | Chốt |
| BR-MAT-10 | Người dùng được chặn người khác. Khi chặn, nếu hai người đang là Couple thì Couple tự kết thúc. | Chốt |
| BR-MAT-11 | Khi chặn: hai người không còn thấy nhau (ghép đôi, hồ sơ, tìm kiếm); không nhắn tin được, cả hai vẫn thấy lịch sử cuộc trò chuyện nhưng không gửi được; match tự hủy, lời mời Couple và lời mời kết nối đang chờ tự hủy; kết nối và follow hai chiều bị gỡ; bài viết và bình luận của mỗi người bị ẩn với người kia. Người bị chặn không nhận thông báo. | Chốt |
| BR-MAT-12 | Mỗi người có tối đa một Couple đang active. Khi một lời mời được chấp nhận, mọi lời mời Couple đang chờ khác của hai người này tự hết hiệu lực. | Chốt |
| BR-MAT-13 | Mỗi cặp chỉ có một lời mời Couple đang chờ; người gửi thấy "Đã gửi" và không gửi trùng được. Người gửi được rút lại lời mời đang chờ. Người nhận từ chối thì phía người nhận ghi "Đã từ chối"; người gửi không nhận thông báo, nút mời chỉ trở về trạng thái ban đầu và được mời lại ngay. | Chốt |
| BR-MAT-14 | Một bên tự kết thúc Couple, không cần bên kia đồng ý. Người còn lại nhận thông báo. Couple bị gỡ khỏi hồ sơ của cả hai. | Chốt |
| BR-MAT-15 | Khi Couple kết thúc: match giữa hai người tự hủy; cuộc trò chuyện giữ nguyên lịch sử; nếu hai người còn kết nối thì vẫn nhắn tiếp, nếu không thì chỉ còn xem (BR-MSG-02, BR-MSG-03); plan chung giữ nguyên, cả hai chỉ còn xem; bài đã đăng giữ nguyên; đơn đặt chỗ giữ nguyên, người đặt tự hủy nếu muốn (BR-BKG-07, BR-BKG-08). | Chốt |
| BR-MAT-16 | Ngoài trường hợp chặn (BR-MAT-10), Couple tự kết thúc khi một bên xóa tài khoản hoặc bị ban vĩnh viễn. Tự khóa hoặc bị khóa có thời hạn thì Couple giữ nguyên. | Chốt |
| BR-MAT-17 | Hai người từng là Couple được gửi lời mời Couple trực tiếp cho nhau dù không còn match, từ hồ sơ tự tìm kiếm. Chấp nhận thì match cũ trở lại active và tạo Couple mới. Người cũ không hiện lại trong gợi ý ghép đôi (BR-MAT-02 giữ nguyên). | Chốt |
| BR-MAT-18 | Một bên tự hủy match sau khi xác nhận, không cần bên kia đồng ý. Người kia không nhận thông báo; match chỉ biến mất khỏi danh sách. | Chốt |
| BR-MAT-19 | Khi hủy match: lời mời Couple đang chờ giữa hai người tự hủy; nếu hai người đang là Couple thì Couple tự kết thúc (hộp xác nhận cảnh báo trước, người kia nhận thông báo như BR-MAT-14); kết nối và follow giữ nguyên; tin nhắn theo BR-MSG-02, BR-MSG-03. | Chốt |
| BR-MAT-20 | Hai người đã hủy match không match lại được (BR-MAT-02). Riêng cặp từng là Couple được mời lại theo BR-MAT-17. | Chốt |
| BR-MAT-21 | Một bên tự hủy kết nối, không cần bên kia đồng ý; người kia không nhận thông báo. Follow hai chiều giữ nguyên, mỗi người tự bỏ follow nếu muốn. Được kết nối lại bằng lời mời mới. | Chốt |
| BR-MAT-22 | Người gửi được rút lại lời mời kết nối đang chờ. Người nhận từ chối thì người gửi không nhận thông báo, nút trở về trạng thái ban đầu và được gửi lại ngay. | Chốt |
| BR-MAT-23 | Bỏ chặn thì hai người trở lại như chưa có quan hệ: match, Couple, kết nối và follow không tự khôi phục. Hai người tìm thấy nhau qua tìm kiếm và gửi lời mời kết nối, follow lại được, nhưng không hiện lại trong ghép đôi (BR-MAT-02). | Chốt |
| BR-MAT-24 | Người dùng được chặn tài khoản Shop, và Shop được chặn khách. Khi đó hai bên không thấy nhau: người dùng không thấy trang và bài đăng của Shop, không đặt chỗ được; Shop không thấy hồ sơ người dùng; không nhắn tin được, cả hai vẫn thấy lịch sử cuộc trò chuyện. Địa điểm gắn với Shop đó cũng bị ẩn với người dùng: không hiện trên bản đồ, tìm kiếm, quán nổi bật và gợi ý AI. | Chốt |
| BR-MAT-25 | Người dùng tìm người khác bằng tên, mã QR hoặc link hồ sơ. Người đã chặn nhau không tìm thấy nhau (BR-MAT-11). | Chốt |
| BR-MAT-26 | Gợi ý ghép đôi chỉ gồm Member đang active, xếp theo số sở thích chung giảm dần, rồi tài khoản mới hơn trước. | Chốt |
| BR-MAT-27 | Hồ sơ công khai (gợi ý, tìm kiếm, xem hồ sơ) hiện họ tên, ảnh, giới thiệu, giới tính, tuổi (không lộ ngày sinh), sở thích, và Couple nếu công khai theo BR-MAT-05. | Chốt |
| BR-MAT-28 | Follow gửi thông báo cho người dùng hoặc tài khoản Shop được follow; chỉ follow được Shop đã duyệt. | Chốt |
| BR-MAT-29 | Khách và Shop chặn nhau (BR-MAT-24) khi đang có đơn đặt chỗ chưa tới giờ (pending hoặc confirmed) thì đơn tự hủy, hủy bởi hệ thống. Tiền cọc do hai bên tự thỏa thuận (BR-BKG-04); lần hủy này không tính vào số lần Shop hủy đơn (BR-BKG-16). Cả hai vẫn xem đơn trong lịch sử. | Chốt |

## Nhắn tin

Nhắn tin chỉ có dạng 1-1, giữa hai người dùng hoặc giữa khách và Shop; quyền gửi tin được kiểm tra ở phía server.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-MSG-01 | Mỗi cặp người dùng có đúng một cuộc trò chuyện, dù vừa match vừa kết nối. Match hoặc kết nối lại thì tiếp tục đúng cuộc trò chuyện cũ. | Chốt |
| BR-MSG-02 | Hai người dùng chỉ được gửi tin khi có match đang `active` hoặc kết nối đã `accepted`. | Chốt |
| BR-MSG-03 | Khi không còn match hay kết nối nào, lịch sử tin nhắn vẫn xem được nhưng không gửi tiếp được. | Chốt |
| BR-MSG-04 | Khách được nhắn tin với Shop; mỗi khách có một cuộc trò chuyện với mỗi Shop. Tin do tài khoản Shop gửi hiển thị dưới tên và ảnh của quán. | Chốt |
| BR-MSG-05 | Server chỉ nhận tin khi người gửi thỏa quyền ở BR-MSG-02 hoặc thỏa quyền nhắn tin với Shop ở BR-MSG-08 đến BR-MSG-10; ẩn ô nhập trên giao diện là chưa đủ. | Chốt |
| BR-MSG-06 | Tin nhắn bị báo cáo được. Tin nhắn dùng xóa mềm nên không thể xóa để phi tang sau khi bị báo cáo. | Chốt |
| BR-MSG-07 | Khi xử lý báo cáo tin nhắn, Staff chỉ xem tin bị báo cáo và 5 tin trước, 5 tin sau, không mở toàn bộ cuộc trò chuyện. | Chốt |
| BR-MSG-08 | Mọi người dùng đã đăng nhập được bắt đầu nhắn tin với Shop, không cần đã đặt chỗ. | Chốt |
| BR-MSG-09 | Tài khoản Shop chỉ được gửi tin cho khách đã nhắn trước với quán, hoặc khách có đơn đặt chỗ với quán ở bất kỳ trạng thái nào, kể cả đơn đã hủy. | Chốt |
| BR-MSG-10 | Tài khoản Shop bị khóa (suspended hoặc banned) thì cuộc trò chuyện với khách chỉ còn xem, cả hai bên không gửi tiếp; mở khóa thì nhắn lại bình thường. Khách bị khóa thì cả hai bên cũng chỉ xem, không gửi tiếp; mở khóa thì nhắn lại bình thường; cuộc trò chuyện vẫn còn nguyên phía Shop. | Chốt |
| BR-MSG-11 | Mỗi cuộc trò chuyện tạo tối đa một thông báo tin nhắn chưa đọc cho người nhận; người nhận đọc cuộc trò chuyện thì thông báo đó cũng thành đã đọc. Từng tin vẫn đến ngay khi người nhận đang mở web. | Chốt |
| BR-MSG-12 | Người gửi xóa tin của mình lúc nào cũng được; cả hai bên thấy dòng "Tin nhắn đã bị xóa" đúng vị trí, nội dung bị ẩn (xóa mềm theo BR-MSG-06). | Chốt |
| BR-MSG-13 | Phase 1 tin nhắn chỉ có chữ, 1–2000 ký tự sau khi bỏ khoảng trắng đầu cuối; gửi ảnh làm sau khi chốt nơi lưu ảnh. | Chốt |

## Địa điểm và Shop

Địa điểm chủ yếu đến từ bộ dữ liệu đã thu thập; Shop không tạo quán mới mà nhận quản lý một địa điểm có sẵn và phải được Admin duyệt.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-PLC-01 | Dữ liệu địa điểm đã thu thập được nạp sẵn vào hệ thống; mã gốc của nguồn được giữ để nạp lại không bị trùng. | Chốt |
| BR-PLC-02 | Member được đề xuất địa điểm mới; địa điểm ở trạng thái chờ và chỉ hiển thị sau khi Staff duyệt. | Chốt |
| BR-PLC-03 | Shop đăng ký bằng cách nhận quản lý một địa điểm có sẵn, kèm tên doanh nghiệp và giấy phép; Admin duyệt hoặc từ chối. | Chốt |
| BR-PLC-04 | Mỗi địa điểm có tối đa một Shop; địa điểm đã có Shop nhận thì Shop khác không nhận được. | Chốt |
| BR-PLC-05 | Chỉ quán có Shop đã được duyệt mới nhận đặt chỗ; quán chưa có Shop chỉ xem thông tin, chỉ đường và review. | Chốt |
| BR-PLC-06 | Shop đăng được bài giới thiệu quán ngay từ phase 1. | Chốt |
| BR-PLC-07 | Phí dành cho Shop ban đầu là 0 nhưng hệ thống vẫn thiết kế để thu phí về sau. | Chốt |
| BR-PLC-08 | Shop không tìm thấy địa điểm của quán trong dữ liệu có sẵn thì đề xuất địa điểm mới cho Staff duyệt (như BR-PLC-02); địa điểm được duyệt rồi thì Shop đăng ký nhận quản lý theo BR-PLC-03. | Chốt |
| BR-PLC-09 | Đơn đăng ký nhận địa điểm đang chờ duyệt giữ chỗ địa điểm đó: trong lúc chờ, Shop khác không đăng ký được. Đơn bị từ chối thì địa điểm mở lại cho Shop khác (bổ sung BR-PLC-04). | Chốt |
| BR-PLC-10 | Staff từ chối địa điểm đề xuất thì địa điểm chuyển sang trạng thái bị từ chối, kèm lý do. Người đề xuất nhận thông báo kết quả duyệt địa điểm (duyệt hoặc từ chối); Shop nhận thông báo kết quả duyệt đơn đăng ký Shop. | Chốt |
| BR-PLC-11 | Đăng ký Shop gồm hai bước: tạo tài khoản Shop (họ tên người đại diện, đồng ý chính sách theo BR-ACC-02), rồi nhận quản lý một địa điểm (BR-PLC-03). Giữa hai bước, Shop được đề xuất địa điểm của quán (BR-PLC-08). | Chốt |
| BR-PLC-12 | Admin từ chối đơn đăng ký Shop thì bắt buộc ghi lý do; Shop thấy lý do và nộp lại trên đơn cũ, được đổi địa điểm. | Chốt |
| BR-PLC-13 | Lọc địa điểm theo nhiều tag thì chỉ hiện quán có tất cả các tag đã chọn. | Chốt |
| BR-PLC-14 | Shop đang chờ duyệt được cấu hình tiền cọc trước; cọc chỉ áp dụng khi Shop đã được duyệt và nhận đặt chỗ. | Chốt |
| BR-PLC-15 | Staff và Admin sửa mọi thông tin địa điểm và ẩn địa điểm. Shop đã duyệt tự sửa giờ mở cửa, số điện thoại và ảnh của quán mình; tên, địa chỉ, tọa độ, danh mục phải qua Staff. | Chốt |
| BR-PLC-16 | Staff ẩn địa điểm đang có Shop thì quán không nhận đơn mới, nhưng các đơn đang mở vẫn giữ và xử lý bình thường. Shop nhận thông báo kèm lý do để sửa thông tin (BR-PLC-15); địa điểm hiện lại thì nhận đơn bình thường. | Chốt |
| BR-PLC-17 | Dữ liệu địa điểm có sẵn được nạp bằng script dòng lệnh do đội vận hành chạy. Chạy lại không tạo trùng (theo mã gốc, BR-PLC-01); mọi thay đổi được ghi nhật ký với người thực hiện là script nạp dữ liệu (BR-ADM-03). | Chốt |
| BR-PLC-18 | Chỉ nạp địa điểm từ file có đủ địa chỉ, tọa độ và danh mục; không tự điền giá trị giả. Đánh giá lấy từ nguồn ngoài không được nhập thành bài đăng của người dùng. | Chốt |
| BR-PLC-19 | Số sao trung bình và số đánh giá của địa điểm chỉ tính từ bài review của người dùng Lovespot đang hiển thị (BR-SOC-02); không hiện điểm hay phân tích cảm xúc từ nguồn ngoài. Quán chưa có review thì chưa có sao. | Chốt |
| BR-PLC-20 | Quán nổi bật ở trang chủ được chọn tự động theo hoạt động 30 ngày gần nhất (lượt lưu và review tốt); khi chưa đủ dữ liệu thì hiện quán mới cập nhật. Chỉ gồm địa điểm đang active. Từ 23/11/2026: trong các quán đủ điều kiện, quán có ảnh thật (BR-PLC-24) được xếp trước quán chỉ có ảnh minh họa. | Chốt |
| BR-PLC-21 | Review lấy từ nguồn bên ngoài (dữ liệu cào) chỉ lưu làm tín hiệu nội bộ cho AI xếp hạng địa điểm: không hiển thị cho người dùng, không tạo thành bài đăng (BR-PLC-18), không tính vào điểm sao của Lovespot (BR-PLC-19). Lý do gợi ý AI hiện cho người dùng chỉ dựa trên thông tin của địa điểm (danh mục, giá, khoảng cách, giờ mở cửa, tag món ăn), không nêu ý rút từ review ngoài (ví dụ "lãng mạn", "view đẹp"), không nêu điểm hay số đánh giá của nguồn ngoài. | Chốt |
| BR-PLC-22 | Địa điểm nhập từ OpenStreetMap phải ghi nguồn "© OpenStreetMap contributors" theo giấy phép ODbL: ở góc bản đồ và ở trang chi tiết của các địa điểm có nguồn OSM. | Chốt |
| BR-PLC-23 | Địa điểm nhập từ nguồn có giấy phép độc quyền (Foody, pilot directory) chỉ dùng ở môi trường phát triển, staging và demo. Production công khai chỉ có địa điểm từ nguồn có giấy phép cho dùng lại (OpenStreetMap) và địa điểm do người dùng hoặc Shop tạo, trừ khi đã xin được phép của chủ dữ liệu. Review của các nguồn này theo cùng giới hạn. | Chốt |
| BR-PLC-24 | Ảnh thật của quán do Staff, Admin (mọi quán, trên web quản trị) hoặc Shop đã duyệt (quán của mình, BR-PLC-15) tải lên. Mỗi quán tối đa 10 ảnh; ảnh đầu tiên là ảnh đại diện, đổi thứ tự được; mỗi ảnh JPG, PNG hoặc WebP, tối đa 5 MB. Người tải phải xác nhận ảnh do mình chụp hoặc có quyền sử dụng; không dùng ảnh lấy từ Foody, Google Maps hay nguồn có bản quyền khác. Ảnh lưu trong kho riêng của Lovespot. Quán có ảnh thật thì luôn hiện ảnh thật; quán chưa có thì hiện ảnh minh họa theo danh mục, ghi rõ "Ảnh minh họa". Member đề xuất quán mới không gửi kèm ảnh; ảnh được thêm sau khi quán được duyệt. Mọi lần thêm, xóa, đổi thứ tự được ghi nhật ký. | Chốt |

## Mạng xã hội

Mạng xã hội theo hướng LinkedIn, chuyên về giới thiệu và recommend địa điểm ăn uống; mọi bài đăng hiển thị ngay và chỉ bị xử lý khi có báo cáo.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-SOC-01 | Bài đăng của người dùng và của Shop đều hiển thị ngay, không cần Staff duyệt trước. | Chốt |
| BR-SOC-02 | Loại bài: `review`, `recommend`, `shop_intro`, `repost`. Chỉ bài `review` của người dùng có chấm sao (1–5 sao, số nguyên); Shop không chấm sao quán của mình. | Chốt |
| BR-SOC-03 | Bài và bình luận nhận được nhiều loại reaction; mỗi người chỉ có một reaction trên mỗi bài hoặc bình luận, đổi loại thì cập nhật reaction cũ. | Chốt |
| BR-SOC-04 | Người dùng được trả lời bình luận, chia sẻ lại (repost) kèm lời bình riêng, và lưu bài viết. | Chốt |
| BR-SOC-05 | Được nhắc tên (@) người dùng hoặc quán trong bài và bình luận; người được nhắc nhận thông báo. Chỉ nhắc được quán đã có Shop. | Chốt |
| BR-SOC-06 | Sửa bài hoặc bình luận thì chỉ gửi thông báo cho người **mới** được nhắc. | Chốt |
| BR-SOC-07 | Xóa bài là xóa mềm: bài vào thùng rác và khôi phục được trong 30 ngày (Admin chỉnh được thời hạn này); quá hạn thì không khôi phục được nữa. Bài bị Staff ẩn do vi phạm thì người dùng không tự khôi phục được. | Chốt |
| BR-SOC-08 | Bài, bình luận đã xóa hoặc bị ẩn không xuất hiện trong trang "được nhắc tới" của người dùng hay Shop. | Chốt |
| BR-SOC-09 | Người được nhắc tên tự gỡ nhắc tên của mình khỏi bài hoặc bình luận của người khác, như Facebook; bài vẫn giữ nguyên. Sau khi gỡ, tên vẫn hiện trong bài dạng chữ thường, không còn link tới trang cá nhân, và người đó không nhận thông báo từ bài hoặc bình luận ấy nữa. | Chốt |
| BR-SOC-10 | Bảng tin có hai tab: "Tất cả" (mọi bài, mới nhất trước; mặc định, Guest chỉ có tab này) và "Đang theo dõi" (bài của người và Shop mình follow cùng bài của mình). | Chốt |
| BR-SOC-11 | Bình luận xóa được bởi tác giả bình luận và chủ bài (với bình luận trên bài của mình); xóa mềm. Bình luận chỉ hai cấp; bình luận gốc đã xóa mà còn trả lời thì hiện dòng "Bình luận đã bị xóa". | Chốt |
| BR-SOC-12 | Bài và bình luận của tài khoản bị khóa có thời hạn vẫn hiện; của tài khoản bị ban vĩnh viễn hoặc tự khóa (BR-ACC-07) thì ẩn khỏi mọi danh sách. | Chốt |
| BR-SOC-13 | Tác giả bài gốc nhận thông báo khi bài được chia sẻ lại. Bài gốc bị xóa hoặc bị ẩn thì bài chia sẻ lại vẫn hiện, phần bài gốc ghi "Bài viết không còn". | Chốt |
| BR-SOC-14 | Các loại reaction ban đầu: Thích, Yêu thích, Ngon, Muốn thử, Haha. Admin quản lý danh sách này. | Chốt |
| BR-SOC-15 | Shop chỉ đăng được bài shop\_intro (giới thiệu quán của mình) và repost; không đăng review hay recommend, kể cả về quán khác, để tránh quảng cáo cạnh tranh và chê đối thủ. | Chốt |
| BR-SOC-16 | Ảnh bài đăng do người dùng tải lên kho ảnh riêng của Lovespot, không nhận đường dẫn ảnh từ trang khác. Định dạng và dung lượng như ảnh quán (JPG, PNG hoặc WebP, tối đa 5 MB mỗi ảnh, BR-PLC-24); người đăng chịu trách nhiệm về quyền sử dụng ảnh. Bài bị xóa hẳn thì ảnh của bài cũng bị xóa khỏi kho. | Chốt |

## AI gợi ý và gói dịch vụ

Mọi người dùng đều thuộc một gói; từ 20/11/2026 Lovespot không giới hạn số lượt dùng AI (BR-AI-02); Payment Gateway chỉ tham gia luồng mua gói.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-AI-01 | AI gợi ý địa điểm và tạo plan hẹn hò dùng được cả khi chưa đăng nhập, theo giới hạn ở BR-AI-19. Lưu, sửa, chia sẻ plan và đặt chỗ từ plan thì phải đăng nhập. | Chốt |
| BR-AI-02 | Từ 20/11/2026 Lovespot không giới hạn số lượt dùng AI gợi ý địa điểm và tạo plan; người dùng không thấy khái niệm lượt hay credit. Để chống spam, hệ thống chỉ giới hạn tốc độ: tối đa 5 yêu cầu mỗi phút cho mỗi tài khoản, Guest tính theo địa chỉ IP; Admin chỉnh được con số này (BR-ADM-12). | Chốt |
| BR-AI-03 | Người dùng mới đăng ký được tự động gán gói Free (giá 0). Gói trả phí hết hạn thì hết quyền lợi và quay về gói Free. Gói không còn quyết định số lượt AI (BR-AI-02). | Chốt |
| BR-AI-04 | Bỏ từ 20/11/2026: không còn trường hợp hết lượt (BR-AI-02). Vượt giới hạn tốc độ thì báo người dùng thử lại sau ít phút. | Chốt |
| BR-AI-05 | Mỗi lần gọi AI được lưu lại để giới hạn tốc độ (BR-AI-02), thống kê và làm dữ liệu phân tích người dùng. | Chốt |
| BR-AI-06 | Plan cho cặp đôi dùng sở thích của cả hai người; plan do AI tạo được chỉnh sửa, lưu và chia sẻ lên tường. | Chốt |
| BR-AI-07 | Gói dùng chung cho người dùng và Shop; giá 0 là miễn phí. Admin cấu hình gói và mức phí. Gói không bị xóa, chỉ ngừng bán. | Chốt |
| BR-AI-08 | Mua gói thanh toán qua cổng thanh toán; thanh toán thất bại thì được thanh toán lại. Mỗi giao dịch từ cổng chỉ được ghi nhận một lần. | Chốt |
| BR-AI-09 | Không có hoàn tiền một phần. | Chốt |
| BR-AI-10 | Tạm không áp dụng vì không giới hạn lượt AI (BR-AI-02). Khi có lại: Admin sửa số lượt AI của gói thì áp dụng ngay cho mọi người đang dùng gói đó, không giữ quyền lợi cũ đến hết kỳ. Trong thời gian tạm không áp dụng, web quản trị ẩn ô số lượt AI của gói; dữ liệu vẫn được giữ. | Chốt |
| BR-AI-11 | Tài khoản Shop không được gán gói và không dùng AI gợi ý hay tạo plan; gán gói cho Shop khi có gói thu phí Shop. | Chốt |
| BR-AI-12 | Mua lại gói đang dùng thì thời hạn được cộng dồn. Mua gói khác thì gói mới có hiệu lực ngay, gói cũ bị hủy, phần còn lại không hoàn (BR-AI-09). Không tự gia hạn; người dùng tự mua lại. | Chốt |
| BR-AI-13 | Admin được hoàn toàn bộ một giao dịch: hoàn tiền ngoài hệ thống rồi xác nhận trên web quản trị. Giao dịch chuyển sang đã hoàn, gói bị hủy và người dùng về gói Free. Gói đã được gia hạn (BR-AI-12) thì hoàn lần mua nào cũng chỉ trừ số ngày của lần mua đó; người dùng giữ các phần đã trả khác. Gói chỉ có một lần mua thì bị hủy và người dùng về gói Free. | Chốt |
| BR-AI-14 | Thanh toán đang chờ quá 30 phút thì hệ thống kiểm tra với cổng; cổng không báo thành công thì giao dịch chuyển thất bại. Người dùng thanh toán lại theo BR-AI-08. | Chốt |
| BR-AI-15 | AI service lỗi hoặc quá thời gian thì báo lỗi để người dùng thử lại. Khi mô hình ngôn ngữ quá tải hoặc hết hạn mức của nhà cung cấp, hệ thống vẫn trả gợi ý dự phòng (xếp hạng theo điểm, không qua mô hình ngôn ngữ) kèm thông báo cho người dùng. Mọi lần gọi vẫn được lưu (BR-AI-05). | Chốt |
| BR-AI-16 | Chia sẻ plan lên tường (BR-AI-06) là hiện plan ở trang cá nhân của người tạo: người đã đăng nhập xem được, chỉ đọc; không hiện với người đã chặn nhau. Plan không lên bảng tin. | Chốt |
| BR-AI-17 | Plan chung của Couple do cả hai người cùng xem và cùng sửa; Couple kết thúc thì cả hai chỉ còn xem (BR-MAT-15). | Chốt |
| BR-AI-18 | Giai đoạn hiện tại Lovespot miễn phí: không bán gói, mọi Member dùng gói Free và không giới hạn lượt AI (BR-AI-02). Việc bán gói bật lại bằng tham số vận hành do Admin chỉnh (BR-ADM-12); khi đó các quy tắc BR-AI-07 đến BR-AI-14 áp dụng trở lại và quyền lợi của gói trả phí phải chốt lại. | Chốt |
| BR-AI-19 | Người chưa đăng nhập được dùng AI gợi ý và tạo plan, không giới hạn lượt; chỉ áp dụng giới hạn tốc độ theo địa chỉ IP (BR-AI-02). AI dùng sở thích người dùng nhập tay; kết quả chỉ để xem, không được lưu. | Chốt |
| BR-AI-20 | Trợ lý chat AI: Guest và Member dùng được; Shop không dùng (như BR-AI-11). Tin chat có giới hạn riêng (BR-AI-21), tách khỏi giới hạn tốc độ của gợi ý địa điểm và tạo plan (BR-AI-02). | Chốt |
| BR-AI-21 | Guest chat tối đa 10 tin mỗi ngày (giờ Việt Nam) cho mỗi IP, tính theo client\_ip\_hash như BR-AI-19; chỉ đếm lần AI trả lời được. Tham số ai.guest\_chat\_daily\_limit, Admin chỉnh. Guest không có lịch sử chat trên server. | Chốt |
| BR-AI-22 | Member chat không giới hạn theo ngày, nhưng tối đa 20 tin mỗi phút cho mỗi người để chặn spam. Tham số ai.member\_chat\_per\_minute\_limit, Admin chỉnh. | Chốt |
| BR-AI-23 | Member có lịch sử chat, xem và xóa được từng cuộc trò chuyện. Khi xóa tài khoản (BR-ACC-09), mọi cuộc trò chuyện và tin chat bị xóa hẳn; ai\_requests vẫn giữ để thống kê (BR-AI-05). | Chốt |

## Đặt chỗ

Lovespot không giữ tiền cọc: khách chuyển cọc trực tiếp cho quán, quán xác nhận khi đã nhận tiền, không giới hạn thời gian xác nhận.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-BKG-01 | Chỉ đặt được ở quán có Shop đã được duyệt (BR-PLC-05); người đặt phải đăng nhập và đang `active`. | Chốt |
| BR-BKG-02 | Shop tự cấu hình cọc: bật hoặc tắt (bật là áp dụng mọi ngày), cách tính cố định mỗi đơn hoặc theo số người, và mức tiền. | Chốt |
| BR-BKG-03 | Mức cọc của mỗi đơn được tính và chốt lúc đặt; Shop đổi cấu hình sau đó không ảnh hưởng đơn đã đặt. | Chốt |
| BR-BKG-04 | Tiền cọc được khách và quán trao đổi trực tiếp (qua tin nhắn với Shop); Lovespot không thu, giữ hay hoàn tiền cọc, không có ví riêng. | Chốt |
| BR-BKG-05 | Với quán đang bật cọc, Shop chỉ xác nhận đơn sau khi đã nhận cọc. | Chốt |
| BR-BKG-06 | Shop xác nhận hoặc từ chối đơn bất kỳ lúc nào, không có thời hạn; nếu cần thì Shop tự liên hệ khách. | Chốt |
| BR-BKG-07 | Khách hủy khi đơn còn `pending` thì được hoàn cọc; việc hoàn do khách và quán tự xử lý. | Chốt |
| BR-BKG-08 | Khách hủy sau khi đơn đã `confirmed` thì mất cọc. | Chốt |
| BR-BKG-09 | Quá giờ hẹn mà đơn vẫn `pending` thì hệ thống tự đóng đơn (`cancelled`, hủy bởi hệ thống). | Chốt |
| BR-BKG-10 | Đặt chỗ từ một chặng trong plan thì đơn gắn với chặng đó; mỗi chặng có tối đa một đơn đang hiệu lực (chưa hủy và chưa bị Shop từ chối); đơn bị hủy hoặc bị Shop từ chối thì chặng được đặt lại. Địa điểm của chặng phải trùng địa điểm của Shop. | Chốt |
| BR-BKG-11 | Sau giờ hẹn, Shop ghi nhận khách đã đến (`done`) hoặc không đến (`no_show`). Số lần `no_show` là căn cứ để Staff cảnh cáo. | Chốt |
| BR-BKG-12 | Lovespot không phân xử tranh chấp tiền cọc; hai bên tự giải quyết. Khách vẫn báo cáo được đơn đặt chỗ; Staff xem đơn kèm cuộc trò chuyện giữa khách và quán làm bằng chứng, và chỉ xử phạt khi có dấu hiệu lừa đảo (BR-MOD-05) hoặc vi phạm khác. | Chốt |
| BR-BKG-13 | Mỗi thay đổi trạng thái đơn đều gửi thông báo cho bên còn lại (đơn mới cho Shop; xác nhận, từ chối, tự đóng cho khách; khách hủy cho Shop; Shop hủy cho khách). | Chốt |
| BR-BKG-14 | Shop được hủy đơn đã confirmed trước giờ hẹn, bắt buộc nhập lý do và khách thấy lý do này. Sau giờ hẹn Shop chỉ ghi nhận done hoặc no\_show (BR-BKG-11). Đơn bị hủy thì chặng plan gắn với đơn được đặt lại (BR-BKG-10). | Chốt |
| BR-BKG-15 | Shop hủy đơn đã xác nhận thì Lovespot không quy định nghĩa vụ hoàn cọc; việc hoàn cọc do hai bên tự thỏa thuận và tự chuyển khoản (BR-BKG-04). | Chốt |
| BR-BKG-16 | Số lần Shop hủy đơn đã xác nhận là căn cứ để Staff xử phạt Shop; hệ thống chỉ gắn cờ, Staff quyết định (BR-MOD-04). Ngưỡng cụ thể nằm trong thang xử phạt chưa chốt. | Chốt |
| BR-BKG-17 | Giờ hẹn phải sau thời điểm đặt ít nhất 30 phút và không quá 90 ngày tới; hai mốc này Admin chỉnh được (BR-ADM-12). | Chốt |
| BR-BKG-18 | Shop từ chối đơn đang chờ thì được ghi lý do tùy ý; có lý do thì khách thấy. | Chốt |

## Báo cáo, xử phạt và kháng nghị

Mọi xử phạt đều do con người xác nhận: Staff cảnh cáo và khóa có thời hạn, chỉ Admin được ban vĩnh viễn; lịch sử xử phạt không bao giờ bị xóa.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-MOD-01 | Đối tượng báo cáo được: người dùng, bài viết, bình luận, địa điểm, tin nhắn, đơn đặt chỗ. | Chốt |
| BR-MOD-02 | Staff xác minh mọi báo cáo. Không vi phạm thì báo cáo bị bác; báo cáo địa điểm sai thông tin thì sửa hoặc ẩn địa điểm, không xử phạt ai. | Chốt |
| BR-MOD-03 | Mức xử phạt: cảnh cáo, khóa có thời hạn (Staff quyết), ban vĩnh viễn (chỉ Admin quyết). | Chốt |
| BR-MOD-04 | Hệ thống tự phát hiện vi phạm (ví dụ `no_show` nhiều lần, spam) chỉ được gắn cờ hoặc cảnh cáo; khóa tài khoản phải có Staff xác nhận. | Chốt |
| BR-MOD-05 | Loại lỗi có mức độ rất nghiêm trọng (ví dụ lừa đảo) bị ban ngay, không qua các bậc. | Chốt |
| BR-MOD-06 | Số lần vi phạm được đếm từ lịch sử xử phạt trong 12 tháng gần nhất (Admin chỉnh được khoảng này, BR-ADM-12) và hiển thị cho Staff khi xử lý báo cáo. Xử phạt được gỡ vì xử sai hoặc do kháng nghị được chấp nhận thì không tính; gỡ sớm vẫn tính (BR-MOD-07). Mức phạt riêng cho từng loại lỗi là future. | Chốt |
| BR-MOD-07 | Lịch sử xử phạt không bị xóa. Gỡ xử phạt thì ghi thời điểm, người gỡ, loại gỡ và lý do, giữ nguyên quyết định gốc. Loại gỡ gồm Xử sai (không tính vào số lần vi phạm) và Gỡ sớm (vẫn tính); kháng nghị được chấp nhận được ghi là Xử sai. | Chốt |
| BR-MOD-08 | Khóa có thời hạn hết hạn thì tài khoản tự động trở lại `active`. | Chốt |
| BR-MOD-09 | Người bị khóa vẫn đăng nhập được vào màn hình giới hạn, thấy lý do, thời hạn và gửi kháng nghị từ đó. | Chốt |
| BR-MOD-10 | Kháng nghị cho khóa có thời hạn do Staff xử lý; cho ban vĩnh viễn do Admin xử lý. Chấp nhận thì gỡ xử phạt theo BR-MOD-07. | Chốt |
| BR-MOD-11 | Xử phạt từ tin nhắn hoặc bài viết của Shop rơi vào tài khoản của Shop. | Chốt |
| BR-MOD-12 | Người báo cáo nhận thông báo khi báo cáo của họ có kết quả. | Chốt |
| BR-MOD-13 | Mỗi lần xử phạt được kháng nghị tối đa 3 lần. | Chốt |
| BR-MOD-14 | Cờ do hệ thống tự phát hiện (BR-MOD-04, BR-BKG-16) vào cùng hàng đợi với báo cáo của người dùng, ghi rõ nguồn là hệ thống; Staff xử lý như một báo cáo. | Chốt |
| BR-MOD-15 | Danh mục loại lỗi ban đầu (Admin sửa được): Spam (thấp, cảnh cáo); Nội dung không phù hợp (trung bình, cảnh cáo); Quấy rối (trung bình, khóa có thời hạn); Giả mạo (cao, khóa có thời hạn); Không đến nhiều lần (thấp, cảnh cáo); Shop hủy đơn nhiều lần (trung bình, cảnh cáo); Lừa đảo (nghiêm trọng, ban). | Chốt |
| BR-MOD-16 | Staff ghi chú kết quả khi xử lý hoặc bác báo cáo, và ghi lý do khi từ chối kháng nghị. Người kháng nghị thấy lý do bị từ chối; người báo cáo thấy ghi chú kết quả, không thấy hình phạt cụ thể của người bị báo cáo. | Chốt |
| BR-MOD-17 | Ngưỡng tự gắn cờ (BR-MOD-04, BR-MOD-14): khách không đến 3 lần trong 90 ngày; Shop hủy đơn đã xác nhận 3 lần trong 30 ngày. Hệ thống chỉ gắn cờ, Staff quyết định xử phạt. Admin chỉnh được các ngưỡng (BR-ADM-12). | Chốt |
| BR-MOD-18 | Bị ban vĩnh viễn: Couple kết thúc (BR-MAT-16) và người còn lại nhận thông báo Couple đã kết thúc, không nêu lý do; đơn đặt chỗ chưa tới giờ của người bị ban (là khách hoặc là Shop) tự hủy bởi hệ thống, bên kia nhận thông báo, tiền cọc do hai bên tự thỏa thuận (BR-BKG-04). | Chốt |
| BR-MOD-19 | Hai người đã chặn nhau vẫn báo cáo được tài khoản của nhau và tin nhắn trong lịch sử trò chuyện (BR-MAT-11); bài và bình luận đã bị ẩn với nhau thì không báo cáo được. | Chốt |
| BR-MOD-20 | Người đang tự khóa tài khoản mà bị khóa có thời hạn: khi hết hạn hoặc được gỡ, tài khoản trở về tự khóa, không tự mở; đăng nhập lại thì mở theo BR-ACC-08. | Chốt |
| BR-MOD-21 | Staff chỉ xử phạt khi xử lý một báo cáo hoặc cờ hệ thống (BR-MOD-02, BR-MOD-14), để mọi xử phạt của Staff đều có bằng chứng đi kèm. Admin được xử phạt trực tiếp từ màn tài khoản, vẫn bắt buộc chọn loại lỗi và nhập lý do. | Chốt |

## Góc Tình Yêu

Góc Tình Yêu gồm Tarot (rút 1 hoặc 3 lá) và Thần số học (cá nhân, cặp đôi), chỉ mang tính giải trí. Thêm vào phase 1 ngày 20/11/2026.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-LOV-01 | Guest và Member dùng được Góc Tình Yêu; Shop không dùng. Không gọi AI service. | Chốt |
| BR-LOV-02 | Mọi kết quả Tarot và Thần số học ghi rõ "Chỉ mang tính giải trí"; không đưa lời khuyên về sức khỏe, tài chính, pháp lý hay quyết định chia tay, kết hôn. | Chốt |
| BR-LOV-03 | Tính toán chạy trên trình duyệt. Tên, ngày sinh nhập vào (của mình hoặc của người kia) không gửi lên server, không lưu vào database; kết quả không được lưu. | Chốt |
| BR-LOV-04 | Thần số học cặp đôi không tự lấy thông tin của Couple hay người dùng khác; người dùng tự nhập. | Chốt |

## Quản trị, lịch sử và khôi phục dữ liệu

Mọi thay đổi dữ liệu quan trọng được ghi vào một nhật ký chung, độc lập với các bảng khác; chỉ Admin xem và khôi phục từ nhật ký này.

| Mã | Quy tắc | Trạng thái |
| --- | --- | --- |
| BR-ADM-01 | Admin có toàn bộ quyền của Staff, cộng thêm: quản lý tài khoản người dùng và Staff, duyệt Shop, cấu hình gói và mức phí, xem thống kê, ban vĩnh viễn, xem và khôi phục từ nhật ký. | Chốt |
| BR-ADM-02 | Mọi lịch sử thay đổi và xóa dữ liệu được ghi tự động vào một bảng nhật ký chung (bảng và khóa của bản ghi, dữ liệu trước và sau dạng JSON, ai thực hiện, lúc nào). Mọi bảng bật nhật ký đều phải ghi được khóa bản ghi, dù khóa là uuid, số, chuỗi hay khóa ghép. Bảng này không có khóa ngoại tới bảng nào để còn tồn tại sau khi dữ liệu gốc bị xóa. | Chốt |
| BR-ADM-03 | Người thực hiện thay đổi có thể là người dùng, hệ thống, cổng thanh toán, script nạp dữ liệu hoặc AI. | Chốt |
| BR-ADM-04 | Nhật ký chỉ được ghi thêm, không ai được sửa hoặc xóa, kể cả Admin. Mật khẩu không bao giờ được ghi vào nhật ký. | Chốt |
| BR-ADM-05 | Chỉ Admin xem được nhật ký và chọn khôi phục. | Chốt |
| BR-ADM-06 | Khôi phục phải: xem trước bản so sánh; xử lý từng xung đột (đã bị sửa tiếp, trùng giá trị duy nhất, thiếu dữ liệu cha, đổi cấu trúc, mâu thuẫn nghiệp vụ); chạy trọn vẹn hoặc hủy toàn bộ; bắt buộc nhập lý do. Bản thân lần khôi phục cũng được ghi nhật ký. | Chốt |
| BR-ADM-07 | Không khôi phục qua nhật ký: thanh toán và đăng ký gói (nguồn sự thật là cổng thanh toán), trạng thái và vai trò tài khoản, sự đồng ý chính sách, trạng thái đơn đặt chỗ. Các thay đổi này đi qua quy trình nghiệp vụ riêng. | Chốt |
| BR-ADM-08 | Người dùng thường không khôi phục từ nhật ký; họ chỉ lấy lại bài đã xóa qua thùng rác (BR-SOC-07). | Chốt |
| BR-ADM-09 | Không bật ghi nhật ký cho dữ liệu vốn đã là dạng nhật ký: lượt quẹt, reaction, tin nhắn, lần gọi AI, thông báo. | Chốt |
| BR-ADM-10 | Dữ liệu trong nhật ký không bị xóa hay ẩn danh, kể cả khi người dùng xóa tài khoản (thống nhất với BR-ADM-04). Thời hạn lưu nhật ký là tham số chưa chốt. | Chốt |
| BR-ADM-11 | Thay đổi trạng thái Couple chỉ được ghi nhật ký, không được khôi phục qua nhật ký. Nếu Couple bị kết thúc do lỗi hệ thống, hai người tự mời lại (BR-MAT-17). | Chốt |
| BR-ADM-12 | Các tham số vận hành (giá gói, giới hạn tốc độ gọi AI, thời hạn thùng rác, ngưỡng no\_show, ngưỡng Shop hủy đơn, bậc xử phạt…) được lưu trong hệ thống và do Admin chỉnh trên web quản trị, không cần triển khai lại. Mọi lần chỉnh được ghi nhật ký. | Chốt |
| BR-ADM-13 | Admin tạo Staff: hệ thống tạo tài khoản đăng nhập và gửi mật khẩu tạm, Staff đổi mật khẩu ở lần đầu. Admin vô hiệu hoặc mở lại Staff; Staff bị vô hiệu không tự mở bằng cách đăng nhập (khác BR-ACC-08). Admin không tạo, sửa, vô hiệu Admin khác và không tự vô hiệu mình; Admin mới do đội vận hành tạo trực tiếp. | Chốt |
| BR-ADM-14 | Thống kê của Admin gồm: người dùng mới theo vai trò và trạng thái; Couple mới; bài mới; đơn đặt chỗ theo trạng thái; báo cáo; doanh thu gói (thanh toán thành công trừ hoàn tiền); số gói đang hiệu lực theo từng gói; số lần gọi AI thành công và số lần trả gợi ý dự phòng. | Chốt |
| BR-ADM-15 | Mỗi lần chỉnh tham số vận hành bắt buộc nhập lý do; với gói, mọi thao tác tạo, sửa, ngừng bán và bán lại đều tính là chỉnh tham số. Đổi phiên bản chính sách thì mọi người dùng phải đồng ý lại ở lần đăng nhập kế tiếp; chưa đồng ý thì chỉ vào được màn hình đồng ý (BR-ACC-02). | Chốt |
| BR-ADM-16 | Khôi phục từ nhật ký chỉ đưa dữ liệu đã sửa hoặc đã xóa về lại, không hoàn tác việc thêm mới. Khôi phục được: hồ sơ người dùng (không gồm trạng thái, vai trò), sở thích, giới tính muốn tìm, danh mục, tag, giới tính, địa điểm cùng ảnh và tag, Shop (không gồm trạng thái duyệt), bài, ảnh bài, bình luận, nhắc tên, bài và địa điểm đã lưu, follow, plan và chặng, gói, loại lỗi, loại reaction, tham số, đơn đặt chỗ (không gồm trạng thái). Không khôi phục: chặn, match, kết nối, báo cáo, xử phạt, kháng nghị, cuộc trò chuyện, cùng các phần ở BR-ADM-07 và BR-ADM-11. | Chốt |

## Điểm chưa chốt

Còn 13 điểm cần quyết trước khi viết SRS, cùng với việc duyệt các quy tắc đang ở trạng thái Đề xuất.

**Tài khoản**

- [ ] Số điện thoại có bắt buộc xác thực trước khi đăng bài, bình luận lần đầu theo Nghị định 147/2024 không.
- [x] Gói trả phí đang dùng khi xóa tài khoản: mất luôn hay hoàn phần còn lại (lưu ý BR-AI-09: không hoàn một phần).

**Ghép đôi và quan hệ**

- [ ] Đã bỏ qua một hồ sơ thì có được thích lại không.
- [x] Quy trình hủy kết nối chưa được bàn chi tiết.
- [x] Tìm kiếm người dùng: ai được tìm, ai hiện trong kết quả, người bị chặn có hiện không.
- [x] Sau khi người được nhắc tên tự gỡ, tên trong bài còn hiện dạng chữ thường hay mất hẳn.
- [ ] Chặn giữa người dùng và Shop: địa điểm của quán còn hiện trên bản đồ với người dùng không; đơn đặt chỗ đang có giữa hai bên xử lý thế nào.

**Nhắn tin với Shop**

- [x] Ai được bắt đầu nhắn với Shop: mọi người dùng hay chỉ người đã đặt chỗ.
- [x] Shop có được nhắn trước cho khách không.
- [x] Shop bị khóa thì cuộc trò chuyện chỉ xem, không gửi tiếp?

**Địa điểm và mạng xã hội**

- [x] Shop không tìm thấy địa điểm của quán trong dữ liệu có sẵn thì làm gì.
- [ ] Danh sách các trường trong bộ dữ liệu quán đã thu thập.
- [x] Thời hạn giữ bài trong thùng rác.
- [x] Danh sách loại reaction cụ thể.

**AI và gói**

- [ ] Giá và quyền lợi của từng gói trả phí (khi bật lại bán gói).
- [x] Admin sửa số lượt của gói thì người đang dùng bị ảnh hưởng ngay, hay giữ quyền lợi cũ đến hết kỳ.

**Đặt chỗ**

- [x] Shop hủy một đơn đã xác nhận thì xử lý cọc và thông báo thế nào.

**Xử phạt**

- [ ] Thang xử phạt cụ thể: bao nhiêu lần thì khóa, khóa bao lâu, mấy lần thì ban.
- [x] Đếm vi phạm trong toàn bộ lịch sử hay chỉ một khoảng gần đây (Meta dùng một năm, YouTube dùng 90 ngày).
- [x] Xử phạt đã được gỡ vì xử sai có tính vào số lần vi phạm không.
- [x] Mỗi lần xử phạt được kháng nghị mấy lần.

**Dữ liệu**

- [ ] Thời hạn lưu nhật ký.
- [ ] Các flow chưa bàn: Admin cấu hình gói, nạp dữ liệu địa điểm.
