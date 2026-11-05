-- Chạy SAU khi `dotnet ef database update` đã tạo bảng.
-- Thêm một dòng cho mỗi bảng nghiệp vụ mới (khóa uuid, số, chuỗi hay khóa ghép đều được).
-- Không bật cho bảng vốn đã là nhật ký (lượt quẹt, reaction, tin nhắn, lần gọi AI) nếu BR-ADM-09 được duyệt.

SELECT lovespot_enable_audit('users');
SELECT lovespot_enable_audit('places');
