# Lovespot

Monorepo cho Lovespot phase 1 (chỉ làm web, chưa có app mobile). Tài liệu nằm trong `docs/`: Business Rules (nguồn sự thật về nghiệp vụ), Bàn giao ngữ cảnh (ERD bản 12), SRS, Kiến trúc FE và BE.

| Thư mục | Nội dung | Công nghệ |
| --- | --- | --- |
| `backend/` | API, ba lớp: Api → Business → DataAccess | ASP.NET Core 10, EF Core, PostgreSQL |
| `web/` | Web người dùng cho Guest, Member, Shop | React + Vite, TypeScript |
| `admin/` | Web quản trị cho Staff, Admin | React + Vite, TypeScript |

## Chạy local

Cần: Docker, **.NET SDK 10.0.x** (cho khớp `backend/Dockerfile` dùng `sdk:10.0`), Node 22.

```bash
# 1. Cơ sở dữ liệu (lần đầu tự tạo bảng audit_logs và trigger nhật ký)
docker compose up -d

# 2. Backend
cd backend
dotnet tool install --global dotnet-ef           # một lần
dotnet ef migrations add Init -p src/Lovespot.DataAccess -s src/Lovespot.Api
dotnet ef database update -p src/Lovespot.DataAccess -s src/Lovespot.Api
docker compose exec -T postgres psql -U lovespot -d lovespot < db/sql/002_enable_audit.sql
dotnet run --project src/Lovespot.Api            # http://localhost:5080, OpenAPI ở /openapi/v1.json
dotnet test

# 3. Web người dùng
cd web && npm install && npm run dev             # http://localhost:5174

# 4. Web quản trị
cd admin && npm install && npm run dev           # http://localhost:5173
```

Lệnh `docker compose exec` ở bước 2 chạy từ thư mục gốc repo.

## Kiểm tra nhanh

- `GET http://localhost:5080/health` trả `Healthy`.
- `GET http://localhost:5080/api/places` trả danh sách rỗng (chưa nạp dữ liệu).
- Web người dùng: chưa đăng nhập chỉ thấy Khám phá, Bảng tin; đăng nhập thử Member hoặc Shop thì menu đổi (Shop không có Ghép đôi).
- Web quản trị: đăng nhập thử vai trò Admin hoặc Staff; menu đổi theo vai trò.

## Quy ước chính

- Backend ba lớp: API chỉ gọi Business, Business chỉ gọi DataAccess; test `LayerDependencyTests` kiểm tra. Xem `backend/LAYERS.md`.
- `Places` là mẫu đầu-cuối (entity → repository → service → controller → màn hình ở web người dùng và web quản trị).
- Lỗi API theo ProblemDetails kèm `code` (vd. `PLC_NOT_FOUND`).
- Nhật ký: trigger PostgreSQL ghi `audit_logs`; API gán người thay đổi qua `SET LOCAL` trong mỗi transaction.
- Ghi mã quy tắc (vd. `BR-BKG-09`) trong comment ở chỗ cài đặt quy tắc đó.
- `/api/dev/token` chỉ để thử khi chưa có đăng nhập thật; chỉ chạy ở môi trường Development.

## Bí mật và cấu hình

- `backend/src/Lovespot.Api/appsettings.Development.json` có chuỗi kết nối `lovespot/lovespot` và `Jwt:SigningKey` dạng `dev-only-...`. Đây là giá trị **chỉ dùng cho máy local**, cố ý commit để chạy được ngay; không dùng ở staging hay production.
- Môi trường AWS lấy chuỗi kết nối và khóa từ Secrets Manager qua biến môi trường (`ConnectionStrings__Default`, `Jwt__SigningKey`). Không commit file `.env` hay khóa thật.
