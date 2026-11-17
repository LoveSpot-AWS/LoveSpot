# Lovespot

Monorepo cho Lovespot phase 1 (chỉ làm web, chưa có app mobile). Tài liệu nằm trong `docs/`: Business Rules (nguồn sự thật về nghiệp vụ), Bàn giao ngữ cảnh (ERD bản 12), SRS, Kiến trúc FE và BE.

| Thư mục | Nội dung | Công nghệ |
| --- | --- | --- |
| `backend/` | API, ba lớp: Api → Business → DataAccess | ASP.NET Core 10, EF Core, PostgreSQL |
| `web/` | Web người dùng cho Guest, Member, Shop (nguồn: frontend của nhóm, xem mục "Nguồn của web/") | React 19 + Vite, TypeScript, Tailwind CSS v4 |
| `admin/` | Web quản trị cho Staff, Admin | React + Vite, TypeScript |

## Chạy local

Cần: **.NET SDK 10.0.x** (cho khớp `backend/Dockerfile` dùng `sdk:10.0`), Node 22, và PostgreSQL 17+ (cài sẵn trên máy hoặc chạy bằng Docker).

### 1. Cơ sở dữ liệu

Cần database `lovespot`, user `lovespot`, mật khẩu `lovespot` ở `localhost:5432` (khớp `appsettings.Development.json`). Chọn một trong hai cách.

**Cách A: PostgreSQL cài sẵn (không cần Docker).** Một lần, bằng tài khoản quản trị `postgres`:

```powershell
& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U postgres -c "CREATE ROLE lovespot LOGIN PASSWORD 'lovespot';" -c "CREATE DATABASE lovespot OWNER lovespot;"
```

Rồi tạo bảng `audit_logs` và hàm trigger nhật ký (chạy từ thư mục `backend/`, một lần trước migration đầu tiên):

```powershell
$env:PGPASSWORD = 'lovespot'; $env:PGCLIENTENCODING = 'UTF8'
& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U lovespot -d lovespot -v ON_ERROR_STOP=1 -f db/sql/001_audit_logs.sql
```

**Cách B: Docker.** `docker compose up -d` ở thư mục gốc repo; lần đầu Postgres tự chạy `001_audit_logs.sql`.

### 2. Backend

Chạy trong thư mục `backend/`:

```powershell
dotnet tool restore                                                       # cài dotnet-ef theo dotnet-tools.json ở gốc repo
dotnet tool run dotnet-ef database update -p src/Lovespot.DataAccess -s src/Lovespot.Api
```

Công cụ EF lấy chuỗi kết nối `ConnectionStrings:Default` giống API (`DesignTimeDbContextFactory`), nguồn sau đè nguồn trước:
`appsettings.json`, `appsettings.Development.json` của `Lovespot.Api` (môi trường lấy từ `ASPNETCORE_ENVIRONMENT`, bỏ trống là
Development), user-secrets của API, biến môi trường `ConnectionStrings__Default`. Máy dev dùng mật khẩu khác thì đặt bằng
user-secrets, không sửa file trong repo:

```powershell
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=lovespot;Username=lovespot;Password=<mật khẩu>" --project src/Lovespot.Api
```

Sau mỗi lần `database update` có bảng mới, bật lại trigger nhật ký bằng `002_enable_audit.sql`:

```powershell
# Cách A
& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U lovespot -d lovespot -v ON_ERROR_STOP=1 -f db/sql/002_enable_audit.sql
# Cách B (từ thư mục gốc repo)
docker compose exec -T postgres psql -U lovespot -d lovespot < backend/db/sql/002_enable_audit.sql
```

> **Khi `001_audit_logs.sql` thay đổi** (ngày 08/11/2026: hàm trigger ghi thêm `audit_logs.reason`, dùng cho lý do hoàn tiền BR-AI-13;
> ngày 11/11/2026: ghi `action = restore` và `restored_from_log_id` khi Admin khôi phục từ nhật ký, BR-ADM-06),
> **mọi môi trường đã có cơ sở dữ liệu phải chạy lại file này** (local, Docker, AWS). File chạy lại được nhiều lần, không đụng dữ liệu:
> Cách A dùng lệnh ở trên với `001_audit_logs.sql`; Cách B: `docker compose exec -T postgres psql -U lovespot -d lovespot < backend/db/sql/001_audit_logs.sql`.
> Docker chỉ tự chạy file này lúc tạo cơ sở dữ liệu lần đầu.

Dữ liệu thử cho máy local (tài khoản `dev-admin`, `dev-staff`), chạy lại được nhiều lần:

```powershell
& "C:\Program Files\PostgreSQL\18\bin\psql.exe" -h localhost -U lovespot -d lovespot -v ON_ERROR_STOP=1 -f db/sql/dev_seed.sql
```

Chạy API và test:

```powershell
dotnet run --project src/Lovespot.Api            # http://localhost:5080; trang thử API ở /scalar (Development)
dotnet test
```

Migration nằm trong `src/Lovespot.DataAccess/Migrations` và đã commit. Không tạo lại migration đã push; thay đổi cấu trúc thì thêm migration mới: `dotnet tool run dotnet-ef migrations add <Tên> -p src/Lovespot.DataAccess -s src/Lovespot.Api`.

### 3. Web

> **Tạm thời `web/` và `admin/` không đăng nhập được** cho tới giai đoạn làm FE (sau khi xong cả 10 module backend): hai web vẫn gửi `{userId, role}` tới `/api/dev/token`, còn backend giờ nhận `{sub, email}`. Thử API bằng trang Scalar hoặc file `.http` ở mục dưới.

```bash
cd web && npm install && npm run dev             # Web người dùng, http://localhost:5174
cd admin && npm install && npm run dev           # Web quản trị, http://localhost:5173
```

## Nguồn của web/

`web/` lấy từ thư mục `frontend/` của repo nhóm [LNTruongg/couple-assistant](https://github.com/LNTruongg/couple-assistant) (tác giả
LNTruongg), đưa vào ngày 12/11/2026 bằng `git subtree` (không squash, giữ lịch sử commit của tác giả). Phần `ai-service/` của repo đó
không đưa vào. Lấy bản mới từ repo nhóm (tách lại thư mục `frontend/` rồi kéo vào):

```powershell
# trong bản clone couple-assistant
git subtree split --prefix=frontend -b fe-split
# trong repo LoveSpot
git subtree pull --prefix=web <đường dẫn bản clone> fe-split
```

Các sửa đổi để nối với API LoveSpot (bỏ dữ liệu giả, đăng nhập dev và Demo, gọi /api/*) nằm trong các commit sau của repo này.

## Kiểm tra nhanh

- `GET http://localhost:5080/health` trả `Healthy`.
- `GET http://localhost:5080/api/places` trả danh sách rỗng (chưa nạp dữ liệu).
- Trigger nhật ký đã bật: `SELECT tgrelid::regclass, tgname FROM pg_trigger WHERE NOT tgisinternal;` có `audit_users`, `audit_places`, `audit_logs_no_update_delete`.
- Trang thử API: mở `http://localhost:5080/scalar`, gọi `POST /api/dev/token` với `{"sub":"dev-admin","email":"admin@lovespot.local"}`, dán `accessToken` vào ô Bearer, rồi gọi `GET /api/admin/me`.
- File `.http` trong `backend/http/` (VS Code cài extension REST Client, hoặc Visual Studio, Rider): mỗi module một file, chạy lần lượt từ trên xuống. Hiện có `auth.http`, `accounts.http`, `places.http`, `relationships.http`, `notifications.http`, `messaging.http`, `social.http`, `billing.http`, `aiplans.http`, `bookings.http`, `moderation.http`.

Việc còn treo cho các giai đoạn sau ghi ở `TODO.md`.

## Quy ước chính

- Backend ba lớp: API chỉ gọi Business, Business chỉ gọi DataAccess; test `LayerDependencyTests` kiểm tra. Xem `backend/LAYERS.md`.
- `Places` là mẫu đầu-cuối (entity → repository → service → controller → màn hình ở web người dùng và web quản trị).
- Lỗi API theo ProblemDetails kèm `code` (vd. `PLC_NOT_FOUND`).
- Nhật ký: trigger PostgreSQL ghi `audit_logs`; API gán người thay đổi qua `SET LOCAL` trong mỗi transaction.
- Ghi mã quy tắc (vd. `BR-BKG-09`) trong comment ở chỗ cài đặt quy tắc đó.
- Đăng nhập: token chỉ chứng minh danh tính (`sub`, `email`); vai trò và trạng thái đọc từ bảng `users` theo `cognito_sub` ở mỗi request. `Auth:Mode = Dev` dùng token tự ký qua `POST /api/dev/token {"sub","email"}` (chỉ ở Development); `Auth:Mode = Cognito` kiểm tra token của Amazon Cognito.

## Bí mật và cấu hình

- `backend/src/Lovespot.Api/appsettings.Development.json` có chuỗi kết nối `lovespot/lovespot` và `Auth:Dev:SigningKey` dạng `dev-only-...`. Đây là giá trị **chỉ dùng cho máy local**, cố ý commit để chạy được ngay; không dùng ở staging hay production.
- Môi trường AWS lấy chuỗi kết nối từ Secrets Manager qua biến môi trường `ConnectionStrings__Default`, và cấu hình Cognito qua `Auth__Authority` (issuer của user pool) và `Auth__Audience` (app client id). Mode mặc định là Cognito; thiếu hai giá trị này thì API không khởi động. Không commit file `.env` hay khóa thật.
