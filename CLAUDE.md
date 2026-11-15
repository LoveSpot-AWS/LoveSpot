# Lovespot – quy tắc làm việc

## Nguồn sự thật

- `docs/Lovespot – Business Rules.md` là nguồn sự thật. Tài liệu khác hoặc code khác BR thì làm theo BR và báo lại.
- Chỉ dùng tài liệu trong `docs/`. Điểm chưa chốt thì hỏi, không tự đặt quy tắc nghiệp vụ; quy tắc "Đề xuất" chỉ dùng khi đã được duyệt.
- **Không tự sửa** bốn file `docs/Lovespot – Business Rules.md`, `docs/Lovespot – Bàn giao ngữ cảnh dự án.md`,
  `docs/Lovespot – SRS.md`, `docs/Lovespot – Kiến trúc FE và BE.md`, kể cả sửa link. Bốn file này do chủ dự án quản lý: cần sửa
  thì ghi rõ trong báo cáo đoạn nào, sửa thành gì; chủ dự án cập nhật bản gốc rồi đồng bộ xuống repo.

## Backend

- Ba lớp Api → Business → DataAccess (xem `backend/LAYERS.md`); `LayerDependencyTests` luôn phải qua.
- Quy tắc nghiệp vụ nằm ở Business, ghi mã BR trong comment. Lỗi nghiệp vụ ném `AppException` mã `MODULE_LY_DO`.
- Tên snake_case khớp ERD bản 13; đổi cấu trúc dữ liệu phải hỏi trước.
- Migration đã push thì không tạo lại hay sửa, chỉ thêm migration mới.
- Không ghi mật khẩu vào nhật ký.
- Lệnh có thể mất dữ liệu (xóa database, reset migration, `git push --force`) chỉ chạy khi được đồng ý.
- Sau mỗi việc: `dotnet build` và `dotnet test` đều qua rồi mới commit và push.
- Commit chỉ sửa file .md thì không bắt buộc build/test cục bộ.
- Trước lần chạy test cuối cùng trước khi commit: build lại toàn bộ (`dotnet build --no-incremental` hoặc `dotnet clean` trước).
  Chạy test và commit ở hai lệnh riêng; test hỏng thì không commit.

## Commit

- Message chỉ **một dòng** mô tả bằng tiếng Việt: không thân bài, không `Co-Authored-By`, không dòng attribution.
- Mỗi việc hoặc module một commit nhỏ. Người commit: Dac <vokindac@gmail.com>.
- Push sau khi build và test qua. Không `push --force`.
- Git hỏi đăng nhập thì dừng lại để người dùng đăng nhập qua trình duyệt; không xin token trong chat.
