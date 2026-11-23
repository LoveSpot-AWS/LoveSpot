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

> Đăng nhập thử ở máy local: web quản trị có form "Đăng nhập thử" gửi `{sub, email}` tới `/api/dev/token` (mặc định `dev-admin`,
> `admin@lovespot.local`; Staff: `dev-staff`, `staff@lovespot.local`). Staging đăng nhập bằng Cognito (`docs/deploy-staging.md` mục 13).
> Ảnh quán ở máy local dùng kho ảnh giả trong bộ nhớ (`Media:Storage = Fake`): khởi động lại API thì ảnh đã tải mất.

```bash
cd web && npm install && npm run dev             # Web người dùng, http://localhost:5174
cd admin && npm install && npm run dev           # Web quản trị, http://localhost:5173/admin/
```

## Chạy trên máy mới (backend + AI_service + dữ liệu quán)

Cho máy chưa cài gì, chạy đủ: PostgreSQL, API, AI_service (FastAPI), 3.024 quán nạp sẵn. Không có khóa model ngôn ngữ thì
AI_service xếp hạng bằng TOPSIS. Model ngôn ngữ dùng **OpenRouter (NVIDIA Nemotron) ở mọi môi trường**; khóa OpenRouter chỉ đặt
trong `.env` hoặc kho bí mật, không ghi vào code.

Dữ liệu cào **không có trong git** (quyết định 17/11/2026): tải một file zip theo `data/manifest.json` (bản v5: review đã làm sạch, đã loại quán rác và quán sai tọa độ;
chỉ dùng cho dev, staging, demo theo BR-PLC-23), script kiểm sha256 rồi giải nén vào `data/`. Chi tiết: [data/README.md](data/README.md).

Hai cách chạy AI_service, chọn một:

- **(a) Docker Compose**: Postgres và AI_service chạy trong container. Cần Docker Desktop, không cần Python.
- **(b) Python venv, không cần Docker**: AI_service chạy bằng `uvicorn` trong venv; PostgreSQL cài trên máy (hoặc vẫn dùng
  container `postgres` của compose).

**Cài trước:** Git, **.NET SDK 10.0.x**, Node 22 (chỉ khi chạy web). Cách (a): Docker Desktop. Cách (b): Python 3.12
(`winget install Python.Python.3.12`, hoặc python.org; Linux, macOS: trình quản lý gói) và PostgreSQL 16 trở lên. Cần **một**
trong hai nguồn dữ liệu, hỏi người giữ dữ liệu:

- `LOVESPOT_DATA_URL`: link tải thẳng file zip (link chia sẻ, presigned URL của S3, hoặc `file:///...`). Không cần AWS.
- `LOVESPOT_DATA_BUCKET`: bucket S3 riêng tư; cần AWS CLI v2 và quyền đọc bucket (`aws configure` hoặc `aws sso login`).

### Biến môi trường và cấu hình

| Biến | Ai đọc | Giá trị | Đặt ở đâu |
| --- | --- | --- | --- |
| `LOVESPOT_DATA_URL` hoặc `LOVESPOT_DATA_BUCKET` | `scripts/fetch-data.*` | Nguồn gói zip | `.env` ở gốc repo |
| `AI_DATA_DIR` | AI_service | Thư mục có `venues_master.csv`, `reviews.csv`. Compose đặt `/data`; venv đặt `<repo>/data`. Bỏ trống là `AI_service/data` | compose; biến môi trường khi chạy venv |
| `AI_SERVICE_API_KEY` | AI_service | Khóa nội bộ, tự sinh (64 ký tự hex). Backend gửi cùng giá trị ở header `X-Api-Key`; sai hoặc thiếu thì 401 | `.env` (compose đọc); biến môi trường khi chạy venv |
| `APP_ENV` | AI_service | `development` (mặc định), `staging`, `production`. Ngoài development: tắt `/demo`, CORS chỉ nhận origin khai báo. Từ bản `ecfca0a` của nhóm AI: thiếu `AI_SERVICE_API_KEY` thì từ chối (401) ở mọi môi trường, CORS không nhận `*` | biến môi trường |
| `OPENROUTER_API_KEY` | AI_service | Trống: TOPSIS, không gọi model | `.env`; kho bí mật ở staging, production |
| `Ai:Client` (`Ai__Client`) | API | `Http`: gọi AI_service; bỏ trống là `Fake` (AI giả lập) | user-secrets hoặc biến môi trường |
| `Ai:BaseUrl` (`Ai__BaseUrl`) | API | `http://localhost:8000/` | user-secrets hoặc biến môi trường |
| `Ai:ApiKey` (`Ai__ApiKey`) | API | Bằng `AI_SERVICE_API_KEY` | user-secrets hoặc biến môi trường |
| `ConnectionStrings:Default` | API, `dotnet-ef` | Mặc định trong `appsettings.Development.json` khớp Postgres của compose (user, mật khẩu `lovespot`). Postgres khác mật khẩu thì đặt bằng user-secrets | user-secrets của API |
| `DOTNET_ENVIRONMENT` | `Lovespot.Tools` | `Development` khi nạp quán ở máy dev. Bỏ trống thì .NET coi là Production | biến môi trường |

Trên Windows, user-secrets nằm ở `%APPDATA%\Microsoft\UserSecrets\lovespot-api\secrets.json`, ngoài repo.

**Số kiểm tra mong đợi:** `data/` có 3 file đúng sha256; `/health` của AI_service báo `status` = `healthy`, `total_venues` =
**3024**, `total_reviews` = **20517**, `districts_covered` = 22, `active_provider` = `topsis_fallback` (khi không có khóa
OpenRouter); gọi AI_service không có khóa hoặc sai khóa trả **401**; lần nạp đầu tạo **3024** quán, chạy lại thì 0 tạo mới, bỏ qua
3024; gợi ý qua API trả 5 quán, tạo plan trả 3 chặng, mọi `place.id` đều mở được bằng `GET /api/places/{id}`.

### PowerShell (Windows)

```powershell
# 0. Lấy code, tạo .env (không commit), sinh khóa nội bộ giữa API và AI_service
git clone https://github.com/LoveSpot-AWS/LoveSpot.git; cd LoveSpot
Copy-Item .env.example .env
$key = -join ((1..32) | ForEach-Object { '{0:x2}' -f (Get-Random -Maximum 256) })
(Get-Content .env) -replace '^AI_SERVICE_API_KEY=.*', "AI_SERVICE_API_KEY=$key" | Set-Content .env -Encoding utf8
notepad .env    # điền LOVESPOT_DATA_URL (hoặc LOVESPOT_DATA_BUCKET, AWS_PROFILE)
# Cửa sổ mới thì đọc lại khóa từ .env:
# $key = (Select-String -Path .env -Pattern '^AI_SERVICE_API_KEY=(.+)$').Matches[0].Groups[1].Value

# 1. Tải dữ liệu: kiểm sha256 của zip và từng file; đã có đúng phiên bản thì bỏ qua
powershell -ExecutionPolicy Bypass -File scripts/fetch-data.ps1

# 2a. Cách (a) Docker Compose: PostgreSQL và AI_service (cổng 127.0.0.1:8000), đợi ai-service "healthy"
docker compose --profile ai up -d --build
docker compose ps

# 2b. Cách (b) Python venv (cửa sổ riêng, để chạy). venv để NGOÀI repo; PostgreSQL: cài trên máy hoặc "docker compose up -d postgres"
py -3.12 -m venv ..\lovespot-ai-venv
..\lovespot-ai-venv\Scripts\python -m pip install -r AI_service\requirements.txt
$env:AI_DATA_DIR = (Resolve-Path data).Path
$env:AI_SERVICE_API_KEY = $key
$env:APP_ENV = 'development'
..\lovespot-ai-venv\Scripts\python -m uvicorn main:app --app-dir AI_service --host 127.0.0.1 --port 8000

# 3. Kiểm AI_service (cửa sổ khác)
Invoke-RestMethod http://localhost:8000/health        # healthy, total_venues 3024, total_reviews 20517
foreach ($k in @($null, 'sai-khoa')) {                 # không khóa, sai khóa: cả hai phải là 401
  $h = @{}; if ($k) { $h['X-Api-Key'] = $k }
  try { Invoke-WebRequest -UseBasicParsing -Method Post http://localhost:8000/v1/place-suggestions -Headers $h -ContentType 'application/json' -Body '{}' | Out-Null; 'KHÔNG CHẶN' }
  catch { $_.Exception.Response.StatusCode.value__ }
}

# 4. Tạo bảng (migration), bật trigger nhật ký, dữ liệu nền dev
cd backend
dotnet tool restore
# Postgres khác mật khẩu mặc định: dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=lovespot;Username=lovespot;Password=<mật khẩu>" --project src/Lovespot.Api
$env:ConnectionStrings__Default = 'Host=localhost;Port=5432;Database=lovespot;Username=lovespot;Password=lovespot'
dotnet tool run dotnet-ef database update -p src/Lovespot.DataAccess -s src/Lovespot.Api
Remove-Item Env:ConnectionStrings__Default
cd ..
# Cách (a):
Get-Content backend/db/sql/002_enable_audit.sql -Raw | docker compose exec -T postgres psql -U lovespot -d lovespot
Get-Content backend/db/sql/dev_seed.sql -Raw | docker compose exec -T postgres psql -U lovespot -d lovespot
# Cách (b), Postgres cài trên máy: chạy 001 trước migration, 002 và dev_seed sau migration
# psql -h localhost -U lovespot -d lovespot -f backend/db/sql/001_audit_logs.sql   (tương tự với 002_enable_audit.sql, dev_seed.sql)

# 5. Nạp quán (BR-PLC-17): chạy thử rồi nạp thật; chạy lại không nhân đôi
cd backend
$env:DOTNET_ENVIRONMENT = 'Development'
dotnet run --project src/Lovespot.Tools -- import-places ../data/postgres_import/places_seed_valid_3030.csv --map scraped --dry-run
dotnet run --project src/Lovespot.Tools -- import-places ../data/postgres_import/places_seed_valid_3030.csv --map scraped   # tạo mới 3024

# 6. API dùng AI_service: khóa giữ ở user-secrets, không ghi vào repo
#    (hoặc chỉ cho phiên này: $env:Ai__Client='Http'; $env:Ai__BaseUrl='http://localhost:8000/'; $env:Ai__ApiKey=$key)
dotnet user-secrets set "Ai:Client" "Http" --project src/Lovespot.Api
dotnet user-secrets set "Ai:BaseUrl" "http://localhost:8000/" --project src/Lovespot.Api
dotnet user-secrets set "Ai:ApiKey" $key --project src/Lovespot.Api
dotnet run --project src/Lovespot.Api                   # http://localhost:5080

# 7. Gọi thử qua API (cửa sổ khác; Guest, không cần đăng nhập; không giới hạn lượt, tối đa 5 lần mỗi phút mỗi IP)
$area = @{ minLat = 10.76; maxLat = 10.79; minLng = 106.69; maxLng = 106.71 }
$s = Invoke-RestMethod -Method Post http://localhost:5080/api/ai/place-suggestions -ContentType 'application/json' -Body (@{ area = $area; limit = 5 } | ConvertTo-Json)
$s.places | Select-Object rank, @{ n = 'name'; e = { $_.place.name } }, reason          # 5 quán trong khung Quận 1
$p = Invoke-RestMethod -Method Post http://localhost:5080/api/ai/plans -ContentType 'application/json' -Body (@{ planDate = (Get-Date).AddDays(3).ToString('yyyy-MM-dd'); area = $area; stops = 3; startTime = '18:00' } | ConvertTo-Json)
$p.items | Select-Object startTime, @{ n = 'name'; e = { $_.place.name } }              # 3 chặng
@($s.places.place.id) + @($p.items.place.id) | ForEach-Object { (Invoke-WebRequest -UseBasicParsing "http://localhost:5080/api/places/$_").StatusCode }   # toàn 200
```

### bash (Linux, macOS, Git Bash)

```bash
# 0. Lấy code, tạo .env và khóa nội bộ
git clone https://github.com/LoveSpot-AWS/LoveSpot.git && cd LoveSpot
cp .env.example .env
key="$(openssl rand -hex 32 | tr -d '\r\n')"
sed -i.bak "s/^AI_SERVICE_API_KEY=.*/AI_SERVICE_API_KEY=$key/" .env && rm .env.bak
"${EDITOR:-nano}" .env    # điền LOVESPOT_DATA_URL (hoặc LOVESPOT_DATA_BUCKET, AWS_PROFILE)
# Terminal mới thì đọc lại khóa: key="$(sed -n 's/^AI_SERVICE_API_KEY=//p' .env | tr -d '\r')"

# 1. Tải dữ liệu (cần curl, unzip, sha256sum hoặc shasum)
bash scripts/fetch-data.sh

# 2a. Cách (a) Docker Compose
docker compose --profile ai up -d --build

# 2b. Cách (b) Python venv (terminal riêng). Git Bash trên Windows: thay bin/ bằng Scripts/
python3.12 -m venv ../lovespot-ai-venv
../lovespot-ai-venv/bin/python -m pip install -r AI_service/requirements.txt
AI_DATA_DIR="$PWD/data" AI_SERVICE_API_KEY="$key" APP_ENV=development \
  ../lovespot-ai-venv/bin/python -m uvicorn main:app --app-dir AI_service --host 127.0.0.1 --port 8000

# 3. Kiểm AI_service (terminal khác)
curl -s http://localhost:8000/health                  # healthy, total_venues 3024, total_reviews 20517
curl -s -o /dev/null -w '%{http_code}\n' -X POST http://localhost:8000/v1/place-suggestions -H 'Content-Type: application/json' -d '{}'                         # 401
curl -s -o /dev/null -w '%{http_code}\n' -X POST http://localhost:8000/v1/place-suggestions -H 'Content-Type: application/json' -H 'X-Api-Key: sai' -d '{}'   # 401

# 4. Migration, trigger nhật ký, dữ liệu nền (Postgres khác mật khẩu: đặt ConnectionStrings:Default bằng user-secrets như bản PowerShell)
( cd backend && dotnet tool restore && \
  ConnectionStrings__Default='Host=localhost;Port=5432;Database=lovespot;Username=lovespot;Password=lovespot' \
  dotnet tool run dotnet-ef database update -p src/Lovespot.DataAccess -s src/Lovespot.Api )
docker compose exec -T postgres psql -U lovespot -d lovespot < backend/db/sql/002_enable_audit.sql   # cách (b): psql -h localhost -U lovespot -d lovespot -f ...
docker compose exec -T postgres psql -U lovespot -d lovespot < backend/db/sql/dev_seed.sql

# 5. Nạp quán: chạy thử rồi nạp thật
( cd backend && export DOTNET_ENVIRONMENT=Development && \
  dotnet run --project src/Lovespot.Tools -- import-places ../data/postgres_import/places_seed_valid_3030.csv --map scraped --dry-run && \
  dotnet run --project src/Lovespot.Tools -- import-places ../data/postgres_import/places_seed_valid_3030.csv --map scraped )

# 6. API dùng AI_service (hoặc chỉ cho lệnh này: Ai__Client=Http Ai__BaseUrl=http://localhost:8000/ Ai__ApiKey="$key" dotnet run ...)
cd backend
dotnet user-secrets set "Ai:Client" "Http" --project src/Lovespot.Api
dotnet user-secrets set "Ai:BaseUrl" "http://localhost:8000/" --project src/Lovespot.Api
dotnet user-secrets set "Ai:ApiKey" "$key" --project src/Lovespot.Api
dotnet run --project src/Lovespot.Api

# 7. Gọi thử qua API (terminal khác). Git Bash trên Windows: nội dung JSON có dấu tiếng Việt thì ghi vào file rồi --data-binary @file
area='"area":{"minLat":10.76,"maxLat":10.79,"minLng":106.69,"maxLng":106.71}'
curl -s -X POST http://localhost:5080/api/ai/place-suggestions -H 'Content-Type: application/json' -d "{$area,\"limit\":5}"            # 5 quán
curl -s -X POST http://localhost:5080/api/ai/plans -H 'Content-Type: application/json' \
  -d "{$area,\"planDate\":\"$(date -d '+3 days' +%F 2>/dev/null || date -v+3d +%F)\",\"stops\":3,\"startTime\":\"18:00\"}"             # 3 chặng
# Kiểm id: curl -s -o /dev/null -w '%{http_code}\n' http://localhost:5080/api/places/<place.id>   # 200
```

**Ghi chú:**

- Bước 1 dừng và báo lỗi rõ khi: chưa đặt biến nguồn, link hỏng hoặc hết hạn, sha256 của zip hay của một file không khớp manifest,
  bucket không có hoặc không có quyền, chưa đăng nhập AWS. Lỗi thì không ghi gì vào `data/`. Kiểm script:
  `powershell -ExecutionPolicy Bypass -File scripts/tests/fetch-data.test.ps1`, `bash scripts/tests/fetch-data.test.sh`.
- AI_service đọc `AI_DATA_DIR` và kiểm `X-Api-Key` từ bản của nhóm AI ngày 18/11/2026 (commit `4350a42`, nhánh
  `feature/frontend-data-ai-review`). Bản AI_service đang có trong nhánh này cũ hơn: đọc cứng `AI_service/data` và không kiểm khóa;
  vì vậy compose tạm mount thêm `./data` vào `/app/data`, bỏ khi gộp bản mới.
- `total_venues` = 0 hoặc `status` = `degraded`: AI_service không thấy dữ liệu (log ghi đường dẫn đang tìm). Chạy lại bước 1, kiểm
  `AI_DATA_DIR`, rồi khởi động lại (`docker compose --profile ai restart ai-service` hoặc chạy lại `uvicorn`).
- Bước 4 ở nhánh này đặt `ConnectionStrings__Default` vì `dotnet-ef` ở đây chưa đọc user-secrets; trên `main` đã sửa
  (`DesignTimeDbContextFactory` đọc appsettings, user-secrets, biến môi trường như API).
- Bước 5 in số quán tạo mới, bỏ qua (đã có), dòng lỗi kèm lý do, tag nguồn không nhập. `--map scraped` đổi danh mục
  (restaurant, fast_food, food_court → Nhà hàng; cafe → Cà phê; bakery, ice_cream → Bánh & tráng miệng) và chỉ giữ tag món ăn
  tiếng Việt. Id quán = UUID v5 của `external_id` (namespace `uuid5(NAMESPACE_DNS, "lovespot.app")`, xem `PlaceIds`), trùng với
  `uuid` trong `venues_master.csv` của AI_service. Trên `main`, bộ nhập chỉ nạp nguồn trong `Places:AllowedDataProviders` của môi
  trường (BR-PLC-23): quên `DOTNET_ENVIRONMENT=Development` thì chỉ nạp được quán OSM. Tên file nhập vẫn là
  `places_seed_valid_3030.csv` (tên bản xuất của nhóm AI) dù từ v5 có 3.024 dòng; số dòng thật ghi ở `rows` trong `data/manifest.json`.
- **Ẩn quán sau khi nạp (mọi máy):** các quán bị loại ở v4, v5 (danh sách và lý do: `data/exclude-venues.json`) vẫn nằm trong
  database của máy đã nạp gói cũ (v1–v4); nạp lại gói mới không xóa quán đã có. Ngoài ra 3 quán Thảo Điền (dòng "chưa loại" trong
  bảng) và 1 quán An Phú có tọa độ sai nhưng **vẫn nằm trong gói v5** (gói v5 đã chốt, không đóng gói lại; loại ở bản sau, xem TODO.md
  mục dữ liệu), nên máy mới nạp v5 cũng phải ẩn 4 quán này. Ẩn quán bằng chức năng Staff ẩn địa điểm (BR-PLC-16, có nhật ký), **không xóa bằng
  SQL**. Quán ẩn không hiện ở danh sách, bản đồ, chi tiết và không được gửi cho AI_service làm ứng viên. Quán cần ẩn (id quán = `uuid`):

  | Id quán | external_id | Tên | Lý do | Gói |
  | --- | --- | --- | --- | --- |
  | `6a7915a4-27dd-5071-bcdb-2e8dffcda412` | `prod_r_721119cc3541` | Foody HCM | Dòng rác khi cào: văn phòng Foody, không phải quán | v4 |
  | `fdd408f1-8a28-595c-aa16-36ea1d0ded8c` | `prod_r_11e530115ea7` | Bếp Nhà Thỏ - Xuân Thủy (Quận 2) | Tọa độ sai, trùng tọa độ dự phòng khi cào | v5 |
  | `f19b0272-eff1-53e4-8187-8807ba2c30fe` | `prod_r_36952e7df204` | Essence - Cake & Coffee (Quận 9) | Như trên | v5 |
  | `1104b723-d04f-534d-a665-8fb32a9f271e` | `prod_r_6bb59fe83ef1` | Nhà Hàng Long Phụng - Suối Tiên (Quận 9) | Như trên | v5 |
  | `03ee4c65-920a-5789-8347-1830f47f91af` | `prod_r_a94e452424e0` | Sawadee - Nhà Hàng Thái (Quận 2) | Như trên | v5 |
  | `a843f0e1-fa55-5e52-8beb-879cc3689702` | `prod_r_b82885efa999` | Kitchen Japan - Cantavil Premier (Quận 2) | Như trên | v5 |
  | `2ed1511c-7557-54d4-9e73-e3ec20fd9f5e` | `prod_r_28c98843b807` | Village Romaine - Thảo Điền Village (Quận 2) | Tọa độ sai: địa chỉ Quận 2, tọa độ ở Quận 1 | chưa loại |
  | `38373dc9-74a1-5d24-865e-95cbc469aa2a` | `prod_r_5355560380a0` | Lubu Restaurant - Thảo Điền (Quận 2) | Như trên | chưa loại |
  | `9d91ceac-9ccf-5aa9-9fc8-78781a985e2e` | `prod_r_757ecb714966` | Ngon Restaurant - Thảo Điền Village (Quận 2) | Như trên | chưa loại |
  | `332dfa19-cbb8-5693-927c-b639da9bd79c` | `prod_r_61c9171f634e` | Bánh Mì Ngon - Lẩu Đuôi Bò (An Phú, Quận 2) | Như trên | chưa loại |

  Ở máy dev (API đang chạy, Development), mỗi dòng một quán: `id|lý do`. Máy mới nạp v5 chỉ giữ 4 dòng cuối (6 quán đầu không có
  trong v5). Máy đã nạp v4 thì bỏ dòng đầu (Foody HCM đã ẩn); máy đã ẩn các quán trước đó thì chỉ chạy các dòng còn thiếu.

  ```powershell
  $t = (Invoke-RestMethod -Method Post http://localhost:5080/api/dev/token -ContentType 'application/json' -Body '{"sub":"dev-staff","email":"staff@lovespot.local"}').accessToken
  $hide = @(
    '6a7915a4-27dd-5071-bcdb-2e8dffcda412|Dòng rác khi cào: văn phòng Foody, không phải quán (loại khỏi gói dữ liệu v4).'
    'fdd408f1-8a28-595c-aa16-36ea1d0ded8c|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).'
    'f19b0272-eff1-53e4-8187-8807ba2c30fe|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).'
    '1104b723-d04f-534d-a665-8fb32a9f271e|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).'
    '03ee4c65-920a-5789-8347-1830f47f91af|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).'
    'a843f0e1-fa55-5e52-8beb-879cc3689702|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).'
    '2ed1511c-7557-54d4-9e73-e3ec20fd9f5e|Tọa độ sai: địa chỉ Thảo Điền, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).'
    '38373dc9-74a1-5d24-865e-95cbc469aa2a|Tọa độ sai: địa chỉ Thảo Điền, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).'
    '9d91ceac-9ccf-5aa9-9fc8-78781a985e2e|Tọa độ sai: địa chỉ Thảo Điền, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).'
    '332dfa19-cbb8-5693-927c-b639da9bd79c|Tọa độ sai: địa chỉ An Phú, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).'
  )
  foreach ($line in $hide) {
    $id, $why = $line -split '\|', 2
    $body = [Text.Encoding]::UTF8.GetBytes((@{ status = 'hidden'; hiddenReason = $why } | ConvertTo-Json -Compress))
    Invoke-RestMethod -Method Patch "http://localhost:5080/api/admin/places/$id" -Headers @{ Authorization = "Bearer $t" } -ContentType 'application/json; charset=utf-8' -Body $body | Select-Object name, status
  }
  ```

  ```bash
  t="$(curl -s -X POST http://localhost:5080/api/dev/token -H 'Content-Type: application/json' -d '{"sub":"dev-staff","email":"staff@lovespot.local"}' | sed -n 's/.*"accessToken":"\([^"]*\)".*/\1/p')"
  while IFS='|' read -r id why; do
    printf '{"status":"hidden","hiddenReason":"%s"}' "$why" > /tmp/hide.json
    curl -s -X PATCH "http://localhost:5080/api/admin/places/$id" -H "Authorization: Bearer $t" \
      -H 'Content-Type: application/json; charset=utf-8' --data-binary @/tmp/hide.json; echo     # "status":"hidden"
  done <<'EOF'
  6a7915a4-27dd-5071-bcdb-2e8dffcda412|Dòng rác khi cào: văn phòng Foody, không phải quán (loại khỏi gói dữ liệu v4).
  fdd408f1-8a28-595c-aa16-36ea1d0ded8c|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).
  f19b0272-eff1-53e4-8187-8807ba2c30fe|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).
  1104b723-d04f-534d-a665-8fb32a9f271e|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).
  03ee4c65-920a-5789-8347-1830f47f91af|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).
  a843f0e1-fa55-5e52-8beb-879cc3689702|Tọa độ sai, trùng tọa độ dự phòng khi cào (loại khỏi gói dữ liệu v5).
  2ed1511c-7557-54d4-9e73-e3ec20fd9f5e|Tọa độ sai: địa chỉ Thảo Điền, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).
  38373dc9-74a1-5d24-865e-95cbc469aa2a|Tọa độ sai: địa chỉ Thảo Điền, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).
  9d91ceac-9ccf-5aa9-9fc8-78781a985e2e|Tọa độ sai: địa chỉ Thảo Điền, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).
  332dfa19-cbb8-5693-927c-b639da9bd79c|Tọa độ sai: địa chỉ An Phú, Quận 2 nhưng tọa độ nằm ở Quận 1, gần tọa độ dự phòng khi cào (chưa loại khỏi gói v5, chờ bản sau).
  EOF
  ```

  Staging: tài khoản Staff gọi cùng `PATCH /api/admin/places/{id}` bằng token đăng nhập của mình (hoặc màn hình quản trị địa điểm
  nếu có), cùng lý do. Kiểm: `GET /api/places/{id}` của từng quán trả 404.
- Quay về AI giả lập (không cần AI_service): `dotnet user-secrets remove "Ai:Client" --project src/Lovespot.Api`.
- Có khóa OpenRouter: điền `OPENROUTER_API_KEY` trong `.env` rồi `docker compose --profile ai up -d ai-service` (cách a), hoặc đặt
  biến `OPENROUTER_API_KEY` trước khi chạy `uvicorn` (cách b). `/health` khi đó báo `active_provider` là tên model.
- Người giữ dữ liệu đóng gói phiên bản mới bằng `scripts/pack-data.*` (zip để ngoài repo, chỉ commit `data/manifest.json`).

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
