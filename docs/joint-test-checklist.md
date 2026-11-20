# Checklist test chung hai máy: backend + AI_service + web + gói dữ liệu v5

File của agent (không phải tài liệu của chủ dự án). Dùng cho buổi test chung giữa **Máy A** (backend) và **Máy B** (nhóm AI).
Hai máy chạy cùng các bước, ghi kết quả vào bảng ở mục 5, rồi so với nhau. Phần API (K1–K6) ở mục 3, 4; phần web (F1–F6) ở mục 4b.

## 1. Phiên bản cần dùng

| Thành phần | Nguồn | Ghi chú |
| --- | --- | --- |
| Bản chạy test | nhánh **local** `test/joint` = `origin/main` + `feature/ai-service-integration` + `e31d5de`, trong worktree `../lovespot-joint` (bước 1) | **Không push** `test/joint`, không merge vào nhánh nào. Bản gộp có màn plan, ghi nguồn OSM của `main` |
| Backend, web, scripts, `data/manifest.json` | trong bản gộp; `feature/ai-service-integration` từ `1a7fb29` trở lên, `main` từ `ed74ea0` | Web: Vite cổng 5174, chuyển `/api` sang API ở 5080; không cần biến môi trường |
| AI_service | thư mục `AI_service/` của bản gộp = `e31d5de` của `feature/frontend-data-ai-review` | **Hai máy phải cùng commit** |
| Gói dữ liệu | `lovespot-data-v5.zip`, sha256 `62187c2e00af01283830cc3b89c85a02613f85a95ab81ce4514b9f5d0732f018`, 3.957.396 byte | Chỉ chia sẻ v5. Không commit zip, CSV |
| Model ngôn ngữ | **không dùng** trong buổi test | Để trống `OPENROUTER_API_KEY` để AI_service chạy TOPSIS (`topsis_fallback`) và kết quả lặp lại được |

**Số mong đợi:**
- 3.024 quán, 20.517 review, 22 quận.
- Quán theo nguồn trong gói: `prod_r` 805, `pilot_p` 70, `osm` 2.149. Trong DB sau khi ẩn 4 quán tọa độ sai còn trong v5 (bước 4):
  `prod_r` active 801.
- Gọi AI_service không có khóa hoặc sai khóa trả 401.

## 2. Chuẩn bị (mỗi máy, trước buổi test)

Cần: Git, .NET SDK 10.0.x, Python 3.12 với venv đã cài (venv đặt **ngoài** repo), PostgreSQL 16 trở lên, `curl`, Node.js 20 trở
lên (phần web). Cách cài ở README,
mục "Chạy trên máy mới". Venv mặc định trong các lệnh dưới là `../lovespot-ai-venv`; venv ở chỗ khác thì sửa biến `$venv`/`venv`.

Các lệnh chạy ở **gốc worktree `../lovespot-joint`** (tạo ở bước 1), trừ bước 1. Biến dùng chung:

```powershell
# PowerShell (Windows)
$venv = '..\lovespot-ai-venv'
$py   = "$venv\Scripts\python.exe"
$dir  = Join-Path $env:TEMP 'lovespot-joint'; New-Item -ItemType Directory -Force $dir | Out-Null
[Console]::OutputEncoding = [Text.Encoding]::UTF8     # để console hiện đúng tiếng Việt
$area   = '"area":{"min_lat":10.765,"max_lat":10.785,"min_lng":106.69,"max_lng":106.71}'   # gọi thẳng AI_service (snake_case)
$beArea = '"area":{"minLat":10.765,"maxLat":10.785,"minLng":106.69,"maxLng":106.71}'       # gọi backend (camelCase)
```

```bash
# bash (Linux, macOS, Git Bash). Git Bash trên Windows: py="$venv/Scripts/python.exe"
venv=../lovespot-ai-venv
py="$venv/bin/python"
dir="${TMPDIR:-/tmp}/lovespot-joint"; mkdir -p "$dir"
area='"area":{"min_lat":10.765,"max_lat":10.785,"min_lng":106.69,"max_lng":106.71}'     # gọi thẳng AI_service (snake_case)
beArea='"area":{"minLat":10.765,"maxLat":10.785,"minLng":106.69,"maxLng":106.71}'        # gọi backend (camelCase)
```

Cùng một khu vực nhưng hai cách viết: AI_service nhận `min_lat`, backend nhận `minLat`. Gửi `min_lat` cho backend thì backend không
đọc được khu vực, không tìm thấy ứng viên và trả `AI_NO_PLACES` (lỗi của bản checklist trước, đã sửa ở K3).

Mọi nội dung JSON gửi đi đều ghi vào file rồi gửi bằng `curl --data-binary @file` (PowerShell dùng `curl.exe`). Như vậy hai shell
gửi cùng một chuỗi byte, và tránh lỗi mất dấu nháy của PowerShell 5.1.

### 2.1. Tạo script so kết quả `canon.py`

Script đọc một kết quả JSON (gợi ý hoặc plan, qua backend hoặc gọi thẳng AI_service) và làm ba việc:
- in mỗi dòng `thứ tự|place_id|lý do`, đánh dấu `VI PHẠM?` khi lý do có từ nghi vi phạm BR-PLC-21;
- in danh sách id;
- in sha256 của các dòng đó. Hai máy so nhau bằng sha256 này: `request_id` và giờ tạo không tính vào.

```powershell
@'
import hashlib, json, sys
FORBID = ["lãng mạn", "view", "tầm nhìn", "yên tĩnh", "riêng tư", "ấm cúng", "sang trọng", "hẹn hò",
          "đánh giá", "thực khách", "yêu thích", "phục vụ", "điểm tổng hợp", "/10", "review"]
d = json.load(open(sys.argv[1], encoding="utf-8"))
rows = []
if "places" in d:      # gợi ý: qua backend (place.id) hoặc gọi thẳng AI_service (place_id)
    rows = [(str(p["rank"]), p["place"]["id"] if "place" in p else p["place_id"], p["reason"]) for p in d["places"]]
elif "items" in d:     # plan qua backend
    rows = [(str(i), it["place"]["id"], it.get("note") or "") for i, it in enumerate(d["items"], 1)]
elif "stops" in d:     # plan gọi thẳng AI_service
    rows = [(str(s["stop_order"]), s["place_id"], s["reason"]) for s in d["stops"]]
else:
    sys.exit("Không nhận ra dạng JSON: " + json.dumps(d, ensure_ascii=False)[:300])
lines = ["|".join(r) for r in rows]
for r, line in zip(rows, lines):
    bad = [w for w in FORBID if w in r[2].lower()]
    print(("VI PHẠM? " + ", ".join(bad) + "  " if bad else "ok  ") + line)
print("ids:", " ".join(r[1] for r in rows))
print("sha256:", hashlib.sha256("\n".join(lines).encode("utf-8")).hexdigest())
'@ | Set-Content -Encoding utf8 "$dir\canon.py"
```

```bash
cat > "$dir/canon.py" <<'PY'
import hashlib, json, sys
FORBID = ["lãng mạn", "view", "tầm nhìn", "yên tĩnh", "riêng tư", "ấm cúng", "sang trọng", "hẹn hò",
          "đánh giá", "thực khách", "yêu thích", "phục vụ", "điểm tổng hợp", "/10", "review"]
d = json.load(open(sys.argv[1], encoding="utf-8"))
rows = []
if "places" in d:      # gợi ý: qua backend (place.id) hoặc gọi thẳng AI_service (place_id)
    rows = [(str(p["rank"]), p["place"]["id"] if "place" in p else p["place_id"], p["reason"]) for p in d["places"]]
elif "items" in d:     # plan qua backend
    rows = [(str(i), it["place"]["id"], it.get("note") or "") for i, it in enumerate(d["items"], 1)]
elif "stops" in d:     # plan gọi thẳng AI_service
    rows = [(str(s["stop_order"]), s["place_id"], s["reason"]) for s in d["stops"]]
else:
    sys.exit("Không nhận ra dạng JSON: " + json.dumps(d, ensure_ascii=False)[:300])
lines = ["|".join(r) for r in rows]
for r, line in zip(rows, lines):
    bad = [w for w in FORBID if w in r[2].lower()]
    print(("VI PHẠM? " + ", ".join(bad) + "  " if bad else "ok  ") + line)
print("ids:", " ".join(r[1] for r in rows))
print("sha256:", hashlib.sha256("\n".join(lines).encode("utf-8")).hexdigest())
PY
```

`VI PHẠM?` chỉ là cờ để người kiểm đọc lại: tên quán có chữ "view" hay "hẹn hò" cũng bị đánh dấu.

## 3. Các bước

### Bước 1. Tạo bản gộp `test/joint` (chỉ ở máy mình, không push)

Chạy ở repo đang có (ví dụ `lovespot`); worktree mới nằm cạnh repo, tên `lovespot-joint`.

```powershell
git fetch origin
git worktree add -b test/joint ..\lovespot-joint origin/main
cd ..\lovespot-joint
git merge --no-ff --no-edit origin/feature/ai-service-integration     # 3 xung đột, giải theo bảng dưới
git add backend/src/Lovespot.Api/Lovespot.Api.csproj backend/src/Lovespot.Business/Places/PlaceImport.cs backend/src/Lovespot.Tools/Program.cs
git commit --no-edit
git merge --no-ff --no-edit e31d5de                                    # không xung đột
# sửa ScrapedPlaceImportTests.cs theo bảng dưới, rồi:
git add backend/tests/Lovespot.UnitTests/ScrapedPlaceImportTests.cs; git commit -m "test/joint: sửa test sau khi gộp"
git diff --stat e31d5de HEAD -- AI_service       # phải trống: AI_service đúng bằng e31d5de
git log --oneline -1                             # ghi vào bảng mục 5
& $py -m pip install -r AI_service\requirements.txt
```

```bash
git fetch origin
git worktree add -b test/joint ../lovespot-joint origin/main
cd ../lovespot-joint
git merge --no-ff --no-edit origin/feature/ai-service-integration     # 3 xung đột
git add backend/src/Lovespot.Api/Lovespot.Api.csproj backend/src/Lovespot.Business/Places/PlaceImport.cs backend/src/Lovespot.Tools/Program.cs
git commit --no-edit
git merge --no-ff --no-edit e31d5de
git add backend/tests/Lovespot.UnitTests/ScrapedPlaceImportTests.cs && git commit -m "test/joint: sửa test sau khi gộp"
git diff --stat e31d5de HEAD -- AI_service; git log --oneline -1
"$py" -m pip install -r AI_service/requirements.txt
```

Giải xung đột (giữ phần của **cả hai** bên):

| File | Xung đột | Cách giải |
| --- | --- | --- |
| `backend/src/Lovespot.Api/Lovespot.Api.csproj` | chỉ khác dòng comment trên `UserSecretsId`; `UserSecretsId` hai bên cùng là `lovespot-api` | giữ một dòng comment, giữ `UserSecretsId` |
| `backend/src/Lovespot.Tools/Program.cs` | comment đầu file liệt kê lệnh | giữ cả `[--map scraped]`, `sanitize-reviews`, `exclude-venues` (nhánh tích hợp) và đoạn BR-PLC-23 (`main`) |
| `backend/src/Lovespot.Business/Places/PlaceImport.cs` | `main` thêm `ApplyProviderPolicy` (BR-PLC-23); nhánh tích hợp thêm tham số `scrapedMapping` | giữ hàm `ApplyProviderPolicy`; `ImportAsync(..., bool scrapedMapping = false)` chạy `ApplyMapping` khi `scrapedMapping`, **sau đó** `(rows, errors) = ApplyProviderPolicy(rows, errors, providers);` (kiểm nguồn sau ánh xạ, đúng comment của lớp) |
| `backend/tests/Lovespot.UnitTests/ScrapedPlaceImportTests.cs` | không báo xung đột nhưng build lỗi CS7036: `PlaceImportRow` của `main` có thêm tham số cuối `DataProvider` | dòng 33: thêm `, "prod_r"` sau `[]` cuối danh sách tham số |

Kiểm bản gộp (Máy A 18/11/2026: build 0 lỗi 0 cảnh báo, unit 439/439, integration 122/122):

```powershell
cd backend; dotnet build --no-incremental; dotnet test --no-build; cd ..
```

Bản gộp có `AI_service/data/*.csv` cũ (bản 3.030 quán) vì nhánh của nhóm AI còn theo dõi các file này; **không dùng**: AI_service
đọc `data/` ở gốc (gói v5) qua `AI_DATA_DIR`.

Buổi test sau có commit mới: xóa worktree và nhánh local (`git worktree remove ../lovespot-joint; git branch -D test/joint`) rồi
tạo lại.

### Bước 2. Dữ liệu v5

Đặt `LOVESPOT_DATA_URL` (link tải gói v5) trong `.env`, rồi chạy:

```powershell
powershell -ExecutionPolicy Bypass -File scripts/fetch-data.ps1
```

```bash
bash scripts/fetch-data.sh
```

Mong đợi: báo "dữ liệu v5 đã kiểm sha256"; `venues_master.csv` 3024 dòng, `reviews.csv` 20517 dòng, file nhập 3024 dòng.

### Bước 3. Chạy AI_service (cửa sổ riêng, để chạy)

Khóa nội bộ lấy từ `.env` (README, bước 0). Mỗi máy tự sinh khóa riêng; không gửi khóa qua chat.

```powershell
$key = (Select-String -Path .env -Pattern '^AI_SERVICE_API_KEY=(.+)$').Matches[0].Groups[1].Value
$env:AI_DATA_DIR = (Resolve-Path data).Path
$env:AI_SERVICE_API_KEY = $key
$env:APP_ENV = 'development'
Remove-Item Env:OPENROUTER_API_KEY -ErrorAction SilentlyContinue
& $py -X utf8 -m uvicorn main:app --app-dir AI_service --host 127.0.0.1 --port 8000
```

```bash
key="$(sed -n 's/^AI_SERVICE_API_KEY=//p' .env | tr -d '\r')"
env -u OPENROUTER_API_KEY AI_DATA_DIR="$PWD/data" AI_SERVICE_API_KEY="$key" APP_ENV=development \
  "$py" -X utf8 -m uvicorn main:app --app-dir AI_service --host 127.0.0.1 --port 8000
```

Các cửa sổ khác cũng cần `$key`/`key`: đọc lại từ `.env` bằng dòng đầu của khối tương ứng.

### Bước 4. Database

- **Database mới:** làm bước 4, 5 của README từ bản gộp (migration có `PlaceDataProvider` của `main`, `002_enable_audit.sql`,
  `dev_seed.sql`, `import-places` với `DOTNET_ENVIRONMENT=Development`). Lần nạp đầu báo **tạo mới 3024**.
- **Database đã nạp trước (v1–v5):** không xóa gì; chạy migration của bản gộp nếu chưa có `PlaceDataProvider`.
- **Mọi máy:** sau khi API chạy (bước 5), ẩn quán bằng chức năng Staff theo bảng và lệnh ở README, mục ghi chú "Ẩn quán sau khi nạp":
  máy mới nạp v5 ẩn 4 quán (3 Thảo Điền, 1 An Phú); máy đã nạp gói cũ ẩn đủ các quán còn thiếu (tối đa 10).

Kiểm bằng psql (Máy A: PostgreSQL cài trên máy; compose: `docker compose exec -T postgres psql -U lovespot -d lovespot -c "..."`):

```sql
select status, coalesce(data_provider, '(người dùng/Shop)') as nguon, count(*) from places group by 1, 2 order by 1, 2;
```

Mong đợi:
- `active`: `osm` 2149, `pilot_p` 70, `prod_r` 801.
- `hidden`, `prod_r`: 4 (database mới nạp v5) hoặc 10 (database đã nạp gói cũ).
- Dòng `(người dùng/Shop)` có thể khác nhau giữa hai máy (quán tạo tay khi dev). Nếu khác thì mục 4, K6c không so được, xem ở đó.

### Bước 5. Chạy API dùng AI_service (cửa sổ riêng)

```powershell
cd backend
$env:Ai__Client = 'Http'; $env:Ai__BaseUrl = 'http://localhost:8000/'; $env:Ai__ApiKey = $key
dotnet run --project src/Lovespot.Api          # http://localhost:5080
```

```bash
cd backend
Ai__Client=Http Ai__BaseUrl=http://localhost:8000/ Ai__ApiKey="$key" dotnet run --project src/Lovespot.Api
```

### Bước 6. Tài khoản Member cho buổi test

Từ 20/11/2026 không giới hạn lượt AI, chỉ giới hạn tốc độ 5 lần mỗi phút (Member theo tài khoản, Guest theo IP; BR-AI-02). Dùng
Member để kết quả không lẫn với Guest cùng IP; gọi quá 5 lần trong 1 phút thì chờ 1 phút. Máy A
dùng `joint-member-a`, máy B dùng `joint-member-b`. Để trống sở thích (`interestTagIds: []`): sở thích làm đổi kết quả TOPSIS.

```powershell
$base = 'http://localhost:5080'
$tok = (Invoke-RestMethod -Method Post "$base/api/dev/token" -ContentType 'application/json' -Body '{"sub":"joint-member-a","email":"joint-a@lovespot.local"}').accessToken
$auth = @{ Authorization = "Bearer $tok" }
Invoke-RestMethod -Method Post "$base/api/me/sign-in" -Headers $auth | Select-Object profileCompleted
$pv = (Invoke-RestMethod "$base/api/policy").version
$g = @(Invoke-RestMethod "$base/api/genders")
$profileBody = @{ fullName = 'Joint Test A'; birthDate = '2000-01-01'; genderId = $g[0].id; seekingGenderIds = @($g[-1].id); interestTagIds = @(); policyVersion = $pv } | ConvertTo-Json
Invoke-RestMethod -Method Post "$base/api/me/profile" -Headers $auth -ContentType 'application/json' -Body $profileBody | Out-Null   # chỉ lần đầu
```

```bash
base=http://localhost:5080
tok="$(curl -s -X POST $base/api/dev/token -H 'Content-Type: application/json' -d '{"sub":"joint-member-b","email":"joint-b@lovespot.local"}' | sed -n 's/.*"accessToken":"\([^"]*\)".*/\1/p')"
curl -s -X POST $base/api/me/sign-in -H "Authorization: Bearer $tok"; echo
pv="$(curl -s $base/api/policy | "$py" -c 'import json,sys; print(json.load(sys.stdin)["version"])')"
read -r g1 g2 < <(curl -s $base/api/genders | "$py" -c 'import json,sys; g=json.load(sys.stdin); print(g[0]["id"], g[-1]["id"])')
printf '{"fullName":"Joint Test B","birthDate":"2000-01-01","genderId":%s,"seekingGenderIds":[%s],"interestTagIds":[],"policyVersion":"%s"}' "$g1" "$g2" "$pv" > "$dir/profile.json"
curl -s -o /dev/null -w '%{http_code}\n' -X POST $base/api/me/profile -H "Authorization: Bearer $tok" -H 'Content-Type: application/json' --data-binary @"$dir/profile.json"   # 200, chỉ lần đầu
```

Token hết hạn sau khoảng 1 giờ: lấy lại bằng lệnh `dev/token` đầu khối (cùng `sub`). Hồ sơ đã tạo thì không cần tạo lại.

## 4. Kịch bản kiểm

### K1. `/health`

```powershell
curl.exe -s http://127.0.0.1:8000/health
```

```bash
curl -s http://127.0.0.1:8000/health; echo
```

Mong đợi: `"status":"healthy"`, `"total_venues":3024`, `"total_reviews":20517`, `"districts_covered":22`,
`"active_provider":"topsis_fallback"`.

### K2. Khóa nội bộ

```powershell
'{}' | Set-Content -Encoding ascii "$dir\empty.json"
curl.exe -s -o NUL -w "khong khoa: %{http_code}`n" -X POST http://127.0.0.1:8000/v1/place-suggestions -H "Content-Type: application/json" --data-binary "@$dir\empty.json"
curl.exe -s -o NUL -w "sai khoa:   %{http_code}`n" -X POST http://127.0.0.1:8000/v1/place-suggestions -H "Content-Type: application/json" -H "X-Api-Key: sai" --data-binary "@$dir\empty.json"
```

```bash
printf '{}' > "$dir/empty.json"
curl -s -o /dev/null -w 'khong khoa: %{http_code}\n' -X POST http://127.0.0.1:8000/v1/place-suggestions -H 'Content-Type: application/json' --data-binary @"$dir/empty.json"
curl -s -o /dev/null -w 'sai khoa:   %{http_code}\n' -X POST http://127.0.0.1:8000/v1/place-suggestions -H 'Content-Type: application/json' -H 'X-Api-Key: sai' --data-binary @"$dir/empty.json"
```

Mong đợi: cả hai **401**.

**K2b. Server không đặt khóa:**
1. Dừng uvicorn (Ctrl+C).
2. Chạy lại bước 3 nhưng **bỏ** `AI_SERVICE_API_KEY`: PowerShell `Remove-Item Env:AI_SERVICE_API_KEY`; bash bỏ `AI_SERVICE_API_KEY="$key"`. Giữ `APP_ENV=development`.
3. Gọi lại hai lệnh trên, cộng thêm một lệnh có `-H "X-Api-Key: $key"`. Mong đợi: cả ba **401**, nội dung
   `"Unauthorized: Server requires AI_SERVICE_API_KEY configuration."`.
4. Dừng uvicorn, chạy lại bước 3 **có** khóa.

### K3. Gợi ý và plan qua backend (Member)

```powershell
$planDate = (Get-Date).AddDays(3).ToString('yyyy-MM-dd')        # hai máy test cùng ngày thì cùng giá trị
"{$beArea,""limit"":5}" | Set-Content -Encoding ascii "$dir\be-sug-req.json"
"{$beArea,""planDate"":""$planDate"",""stops"":3,""startTime"":""18:00""}" | Set-Content -Encoding ascii "$dir\be-plan-req.json"
curl.exe -s -X POST "$base/api/ai/place-suggestions" -H "Authorization: Bearer $tok" -H "Content-Type: application/json" --data-binary "@$dir\be-sug-req.json" -o "$dir\be-sug.json"
curl.exe -s -X POST "$base/api/ai/plans" -H "Authorization: Bearer $tok" -H "Content-Type: application/json" --data-binary "@$dir\be-plan-req.json" -o "$dir\be-plan.json"
& $py -X utf8 "$dir\canon.py" "$dir\be-sug.json"
& $py -X utf8 "$dir\canon.py" "$dir\be-plan.json"
```

```bash
planDate="$(date -d '+3 days' +%F 2>/dev/null || date -v+3d +%F)"
printf '{%s,"limit":5}' "$beArea" > "$dir/be-sug-req.json"
printf '{%s,"planDate":"%s","stops":3,"startTime":"18:00"}' "$beArea" "$planDate" > "$dir/be-plan-req.json"
curl -s -X POST $base/api/ai/place-suggestions -H "Authorization: Bearer $tok" -H 'Content-Type: application/json' --data-binary @"$dir/be-sug-req.json" -o "$dir/be-sug.json"
curl -s -X POST $base/api/ai/plans -H "Authorization: Bearer $tok" -H 'Content-Type: application/json' --data-binary @"$dir/be-plan-req.json" -o "$dir/be-plan.json"
"$py" -X utf8 "$dir/canon.py" "$dir/be-sug.json"
"$py" -X utf8 "$dir/canon.py" "$dir/be-plan.json"
```

Mong đợi: gợi ý trả 5 quán, plan trả 3 chặng. Lỗi (`canon.py` báo "Không nhận ra dạng JSON") thì xem nội dung lỗi:
- `AI_RATE_LIMITED`: gọi quá 5 lần trong 1 phút, chờ 1 phút rồi gọi lại;
- `ACC_PROFILE_REQUIRED`: chưa làm bước 6;
- lỗi gọi AI_service: xem cửa sổ uvicorn.

### K4. Mọi `place_id` có trong DB và không phải quán đã ẩn

```powershell
foreach ($f in 'be-sug', 'be-plan') {
  $ids = ((& $py -X utf8 "$dir\canon.py" "$dir\$f.json" | Select-String '^ids:').Line -replace '^ids: ', '') -split ' '
  foreach ($id in $ids) { curl.exe -s -o NUL -w "$f $id %{http_code}`n" "$base/api/places/$id" }
}
```

```bash
for f in be-sug be-plan; do
  for id in $("$py" -X utf8 "$dir/canon.py" "$dir/$f.json" | sed -n 's/^ids: //p'); do
    curl -s -o /dev/null -w "$f $id %{http_code}\n" "$base/api/places/$id"
  done
done
```

Mong đợi: mọi dòng **200**. Quán ẩn và quán không có đều trả 404, nên 200 nghĩa là quán có trong DB và đang hoạt động. Không id
nào nằm trong 10 id ở README (mục "Ẩn quán sau khi nạp").

### K5. Lý do không vi phạm BR-PLC-21

BR-PLC-21: lý do chỉ dựa trên thông tin quán (danh mục, giá, khoảng cách, giờ mở cửa, tag món ăn). Không nêu ý rút từ review ngoài
("lãng mạn", "view đẹp", "yên tĩnh", "hẹn hò"…), không nêu điểm hay số đánh giá của nguồn ngoài.

Đọc các dòng `canon.py` in ở K3 (và K6). **Chép nguyên văn từng lý do vào mục 5.2**, đánh dấu câu vi phạm. Dòng `VI PHẠM?` phải đọc
lại bằng mắt.

Từ `e31d5de` lỗi "Nhà hàng chuyên hẹn hò tại …" của `ecfca0a` đã sửa. Câu dự phòng của cả 3.024 quán v5 đã quét: 0 câu vi phạm.
Dạng câu hợp lệ, ví dụ:
- gợi ý: "Nhà hàng chuyên Món Hàn tại Quận 1 với khoảng giá 65,000 - 315,000 đ, mở cửa 10:00-22:00.", "Nhà hàng tại Quận 1 phù hợp với
  vị trí và tiêu chí lựa chọn." (quán thiếu giá, giờ);
- plan: "Khởi đầu lịch trình tại <tên quán> (<danh mục>) tại <quận>.", "Chặng tiếp nối tại … theo lịch trình di chuyển thuận tiện.".

Tiêu đề plan "Hành Trình Hẹn Hò Tại Quận 1" là tên sản phẩm, không phải lý do: không tính vi phạm. `VI PHẠM?` do tên quán có chữ
"view" hay "hẹn hò" cũng không tính.

### K6. Cùng input thì cùng kết quả TOPSIS trên hai máy

**K6a, K6b: gọi thẳng AI_service** (không qua DB, nên chỉ phụ thuộc gói dữ liệu và commit AI_service). Bắt buộc phải khớp.

```powershell
"{$area,""limit"":5}" | Set-Content -Encoding ascii "$dir\ai-sug-req.json"
"{""plan_date"":""2026-11-21"",""start_time"":""18:00"",""stops"":3,$area}" | Set-Content -Encoding ascii "$dir\ai-plan-req.json"
foreach ($n in 1, 2) {
  curl.exe -s -X POST http://127.0.0.1:8000/v1/place-suggestions -H "X-Api-Key: $key" -H "Content-Type: application/json" --data-binary "@$dir\ai-sug-req.json" -o "$dir\ai-sug-$n.json"
  curl.exe -s -X POST http://127.0.0.1:8000/v1/date-plans -H "X-Api-Key: $key" -H "Content-Type: application/json" --data-binary "@$dir\ai-plan-req.json" -o "$dir\ai-plan-$n.json"
}
foreach ($f in 'ai-sug-1', 'ai-sug-2', 'ai-plan-1', 'ai-plan-2') { "== $f"; & $py -X utf8 "$dir\canon.py" "$dir\$f.json" }
```

```bash
printf '{%s,"limit":5}' "$area" > "$dir/ai-sug-req.json"
printf '{"plan_date":"2026-11-21","start_time":"18:00","stops":3,%s}' "$area" > "$dir/ai-plan-req.json"
for n in 1 2; do
  curl -s -X POST http://127.0.0.1:8000/v1/place-suggestions -H "X-Api-Key: $key" -H 'Content-Type: application/json' --data-binary @"$dir/ai-sug-req.json" -o "$dir/ai-sug-$n.json"
  curl -s -X POST http://127.0.0.1:8000/v1/date-plans -H "X-Api-Key: $key" -H 'Content-Type: application/json' --data-binary @"$dir/ai-plan-req.json" -o "$dir/ai-plan-$n.json"
done
for f in ai-sug-1 ai-sug-2 ai-plan-1 ai-plan-2; do echo "== $f"; "$py" -X utf8 "$dir/canon.py" "$dir/$f.json"; done
```

Gọi thẳng AI_service không tốn lượt AI của backend. Mong đợi:
- lần 1 và lần 2 trên cùng máy cùng sha256;
- hai máy cùng sha256.

Tham chiếu từ Máy A (18/11/2026, AI_service `e31d5de`, gói v5):

| Kết quả | sha256 | Danh sách id theo thứ tự |
| --- | --- | --- |
| K6a gợi ý | `2487f3f89f1ba80c8de1ccff0dbe1d2af9616eef8a1d3d49e27a6bb24c106146` | `747109b5…`, `497c2aa4…`, `c01384e6…`, `4301295b…`, `92ee4f24…` |
| K6b plan | `6d1802360ff22077e32886550f328e1643fd5fc8a8560ff16b2320e862b737c3` | `92ee4f24…`, `497c2aa4…`, `747109b5…` |

Danh sách id giống bản `ecfca0a`; chỉ câu lý do đổi nên sha256 đổi (bản `ecfca0a`: `6fd2d5f4…`, `62ba6cde…`, không dùng nữa).

Khác tham chiếu thì kiểm lần lượt:
1. commit AI_service (bước 1);
2. sha256 dữ liệu (bước 2, `data/manifest.json`);
3. `active_provider` phải là `topsis_fallback` (K1);
4. phiên bản Python, pandas, numpy (`& $py -m pip freeze` hoặc `"$py" -m pip freeze`, ghi vào mục 5).

**K6c: qua backend.** So sha256 của `be-sug.json` và `be-plan.json` (K3) giữa hai máy. Chỉ so được khi:
- số quán ở bước 4 giống nhau, kể cả dòng `(người dùng/Shop)`;
- hai máy test cùng ngày (`planDate` giống nhau);
- hai Member đều không có sở thích.

Backend lấy ứng viên từ DB của từng máy, nên DB khác thì kết quả khác. Trường hợp đó ghi "không so được" kèm số quán từng máy, không
tính là lỗi.

Để đối chiếu: Máy A (18/11/2026, `planDate` 2026-11-21, DB có thêm 117 quán người dùng/Shop) ra gợi ý `e4389b6b…`, plan `32595ab8…`,
đo **trước** khi ẩn 3 quán Thảo Điền (3 quán đó không có trong kết quả này); sau khi ẩn chưa đo lại qua backend.

### K7 (tùy chọn). Test của nhóm AI với gói v5

```powershell
$env:AI_DATA_DIR = (Resolve-Path data).Path; Remove-Item Env:OPENROUTER_API_KEY -ErrorAction SilentlyContinue
& $py -X utf8 -m pytest -q -p no:cacheprovider AI_service\tests
```

```bash
env -u OPENROUTER_API_KEY AI_DATA_DIR="$PWD/data" "$py" -X utf8 -m pytest -q -p no:cacheprovider AI_service/tests
```

Ở `e31d5de`: 84 qua, 4 lỗi `'list' object has no attribute 'get'` (`data_manifest.py` đọc `files` như object, còn
`data/manifest.json` là mảng). Từ `6a8a529` lỗi này đã sửa (đọc được cả hai dạng): pytest 92/92, `tests/run_all_tests.py` 73/73
(Máy A, 20/11/2026).

### K8 (tùy chọn). Chế độ mô hình ngôn ngữ (OpenRouter)

K1–K6 chạy TOPSIS để kết quả lặp lại được. K8 đo chế độ có mô hình ngôn ngữ, không so sha256 giữa hai máy (kết quả mỗi lần khác nhau).
Khóa OpenRouter, khóa nội bộ do người giữ khóa tự đặt (`.env` cho AI_service, `dotnet user-secrets` cho `Ai:ApiKey`); không đọc, không
in, không chép khóa vào bảng. AI_service tự nạp `.env` bằng `--env-file` (cần `python-dotenv` trong venv):

```bash
env -u OPENROUTER_API_KEY -u AI_SERVICE_API_KEY AI_DATA_DIR="$PWD/data" APP_ENV=development \
  "$py" -X utf8 -m uvicorn main:app --app-dir AI_service --env-file .env --host 127.0.0.1 --port 8000
```

`--env-file` không ghi đè biến đã có trong môi trường, nên phải bỏ hai biến khóa khỏi cửa sổ trước (`env -u`). API chạy như bước 5
nhưng **không** đặt `Ai__ApiKey` (dùng user-secrets). Kiểm khóa khớp bằng cách gọi thử: AI_service trả 401 cho backend thì backend
trả 503 `AI_UNAVAILABLE`.

Kiểm:
- `/health`: `openrouter_api_available` true, `active_provider` là tên model.
- Gọi 5 lần gợi ý và 5 lần plan qua backend (K3; giới hạn 5 lần mỗi phút nên nghỉ 1 phút giữa hai loại), ghi thời gian
  (`curl -w '%{time_total}'`).
- K5 trên các lý do trả về (đọc bằng mắt): không từ cấm, không nội dung lấy từ review.
- Mô phỏng OpenRouter 429: chạy một AI_service thứ hai với `OPENROUTER_BASE_URL` trỏ tới server giả trả 429 và
  `OPENROUTER_API_KEY` là chuỗi giả dài từ 10 ký tự (không phải khóa thật).

Chạy thử Máy A (20/11/2026, AI_service `6a8a529`, model `nvidia/nemotron-3.5-lightning:free`, backend chưa có BR-AI-15 mới):

| Mục | Kết quả |
| --- | --- |
| Độ trễ gợi ý qua backend (5 lần) | 7,8 / 4,3 / 3,8 / 4,4 / 4,0 giây; trung bình 4,9 giây |
| Độ trễ plan qua backend (5 lần) | 4,3 / 6,4 / 4,7 / 4,6 / 4,1 giây; trung bình 4,8 giây. Cùng request ở chế độ TOPSIS: 0,24 giây |
| So với `Ai:TimeoutSeconds` = 30 | Đều dưới. Nhưng OpenRouter client của AI_service chờ tới 60 giây, thử lại tối đa 3 lần: có thể vượt 30 giây, backend trả 503 trong khi AI_service vẫn tiêu hạn mức |
| Số lần gọi model mỗi request | 1 (gợi ý hay plan); OpenRouter trả 429 thì thử lại, tối đa 3 lần |
| Hạn mức 50 request/ngày của gói free OpenRouter | khoảng 50 lần gọi AI/ngày cho cả hệ thống nếu không có 429 (lúc chạy còn giới hạn 3 lượt/ngày: khoảng 16 Member). Từ 20/11 không giới hạn lượt nên hạn mức OpenRouter hết nhanh hơn, sau đó mọi lần là dự phòng TOPSIS |
| K5 chế độ LLM, gợi ý | 25 câu do model viết, 0 từ cấm, không có ý lấy từ review (cụm trùng review chỉ là tên quán, địa chỉ, loại món) |
| K5 chế độ LLM, plan | 5/5 lần câu theo mẫu TOPSIS: model có được gọi nhưng kết quả bị loại ở `parse_and_validate_plan` (AI_service không ghi lý do). Chờ nhóm AI kiểm |
| AI_service trả 429 hoặc quá `Ai:TimeoutSeconds` | backend 503 `AI_UNAVAILABLE` (đúng BR-AI-15) |
| OpenRouter trả 429 | AI_service thử 3 lần rồi trả TOPSIS với 200, chưa có trường `fallback` (bản `6a8a529`). Backend đã đọc `fallback` (contract mục 2a) |

Khi AI_service gửi `fallback: true`: mong đợi backend trả 200 kèm `fallback: true`, web hiện "Gợi ý cơ bản do AI đang quá tải.",
`ai_requests.response` có `"fallback": true`. Ở máy dev không có AI_service bản mới, thử bằng bản giả lập: `Ai:Client = Fake`, ghi chú
có `[ai-fallback]`.

## 4b. Frontend (web người dùng)

Chạy sau khi bước 3 (AI_service) và bước 5 (API) đang chạy.

### Bước 7. Chạy web (cửa sổ riêng)

```powershell
cd web
npm ci
npm run dev          # http://localhost:5174
```

```bash
cd web && npm ci && npm run dev
```

Không cần biến môi trường: `web/vite.config.ts` chuyển `/api` và `/hubs` sang API ở `http://localhost:5080`. API chạy cổng khác thì
sửa `target` trong file đó (không commit).

**Đăng nhập trên máy local** (API ở Development, chế độ `dev`): mở `http://localhost:5174/#auth`, nhập email, bấm "Đăng Nhập". Không
có ô mật khẩu; web gọi `POST /api/dev/token` với `sub` = email. Lần đầu web chuyển sang màn hoàn tất hồ sơ. Để đỡ bước này và không
lẫn lần gọi AI với K3 (giới hạn tốc độ tính theo tài khoản), tạo sẵn Member riêng cho web bằng khối lệnh bước 6, đổi `sub`/`email` thành `joint-fe-a@lovespot.local` (Máy A),
`joint-fe-b@lovespot.local` (Máy B), rồi đăng nhập web bằng email đó. Trên Staging (chế độ `demo`) form có thêm ô "Mã truy cập" do
nhóm cung cấp; buổi test này không dùng Staging.

Không giới hạn lượt AI (BR-AI-02, 20/11/2026); web không còn dòng lượt AI. Bấm quá 5 lần trong 1 phút thì web hiện "Bạn thao tác
quá nhanh, thử lại sau ít phút."; chờ 1 phút.

Kết quả "Chạy thử Máy A" dưới đây chạy trên bản gộp `test/joint` (18/11/2026), sau khi ẩn 9 quán.

### F1. Bản đồ địa điểm

Mở `#places` (menu "Bản đồ"). Mong đợi:
- bản đồ có ghim quán lấy từ `GET /api/places` (trang đầu 20 quán), không có quán nào trong các quán đã ẩn;
- góc dưới bản đồ ghi "© OpenStreetMap contributors" (BR-PLC-22), kể cả khi nền bản đồ là Esri.

Chạy thử Máy A: 20 ghim, không quán ẩn nào; góc bản đồ ghi "© OpenStreetMap contributors, Tiles © Esri". Đạt.

### F2. Trang chi tiết quán: ghi nguồn

Mở một quán OSM và một quán Foody (`prod_r`) hoặc pilot. Lấy id bằng psql:

```sql
select data_provider, id, name from places where status = 'active' and data_provider in ('osm', 'prod_r', 'pilot_p')
  and lat between 10.77 and 10.78 order by data_provider, name limit 6;
```

Mở `http://localhost:5174/#place/<id>`. Mong đợi: quán OSM có dòng ghi nguồn OpenStreetMap; quán Foody, pilot không có.

Dòng nguồn nằm dưới bản đồ nhỏ của trang chi tiết, nhãn trợ năng "Nguồn dữ liệu".

Chạy thử Máy A: quán OSM (KFC, `5acd897d…`) hiện "Dữ liệu quán: © OpenStreetMap contributors"; quán Foody (Ân Ký Mì Gia, `9f23a854…`)
và pilot (A Bảy - Bún Bò, `56918ae7…`) không có dòng này. Đạt.

### F3. Màn AI gợi ý

Đăng nhập Member web, mở `#itinerary` ("Lên lịch trình"). Giữ khu vực mặc định "Quận 1", ngân sách mặc định 800.000 đ, bấm "Tìm Quán
Phù Hợp". Mở DevTools (F12) → Network → `place-suggestions` để xem JSON. Mong đợi:
- trả 200, hiện danh sách quán (web xin `limit` 10, nên ra tối đa **10** quán, không phải 5 như K3);
- lý do trên từng thẻ quán **trùng nguyên văn** `reason` trong JSON;
- không câu nào vi phạm BR-PLC-21 (đọc như K5); không có dòng lượt AI;
- không có quán đã ẩn; không có quán địa chỉ Quận 2 mà tọa độ ở Quận 1 (lỗi tọa độ dự phòng khi cào).

Web gửi khu vực quanh tâm Quận 1, bán kính khoảng 5 km (Máy A: `minLat` 10.731855, `maxLat` 10.821945, `minLng` 106.655046,
`maxLng` 106.746754).

Chạy thử Máy A (18/11, khi còn giới hạn lượt): 10 quán, 10/10 lý do hiện đúng nguyên văn, 0 vi phạm, lượt còn 2/3; 3 quán Thảo Điền đã ẩn không còn trong kết quả.
Còn 1 quán Quận 2 cùng lỗi tọa độ: "Bánh Mì Ngon - Lẩu Đuôi Bò" (`prod_r_61c9171f634e`, địa chỉ An Phú, Quận 2, tọa độ 10.7771,
106.7023 ở Quận 1). Quán này mới phát hiện, **chưa ẩn** (chờ duyệt, xem TODO.md mục dữ liệu); gặp quán này thì ghi chú, không tính lỗi.

### F4. Tạo plan bằng AI, lưu, quản lý

Các bước:
1. Ở kết quả F3, bấm "Lập lịch trình từ quán này →" trên quán đầu, rồi bấm nút lưu lịch trình.
2. Mở "Hồ sơ cá nhân" → "Lịch Trình Đã Lưu" → "Xem Chi Tiết": web mở màn plan `#plan/<id>`.
3. Ở chặng 2: sửa giờ (ví dụ 20:30) và ô "Ghi chú", bấm "Lưu chặng".
4. Bật công tắc "Chia sẻ plan": hiện "Đang chia sẻ".

Mong đợi:
- plan 3 chặng, chặng 1 là quán đã chọn; lưu được (`POST /api/plans` 200);
- màn plan hiện 3 chặng, ô "Ghi chú" của chặng 2, 3 là lý do AI trả về (nguyên văn);
- sửa chặng và chia sẻ thành công, không hiện mã lỗi thô; tải lại trang vẫn giữ thay đổi.

Chạy thử Máy A: AI 200, lưu 200; màn plan 3 chặng; ghi chú chặng 2, 3 trùng nguyên văn lý do AI ("Chặng tiếp nối tại … theo lịch trình
di chuyển thuận tiện."), chặng 1 ghi "Quán bạn đã chọn" (web thay lý do AI của quán neo bằng câu này); sửa chặng 2 thành 20:30 kèm ghi
chú mới: API lưu đúng; chia sẻ: `isShared` true, hiện "Đang chia sẻ"; không mã lỗi thô. Đạt. Màn lịch trình AI **trước khi lưu**
không hiện lý do từng chặng (đã ghi TODO.md, mục web).

### F5. Guest gọi AI quá nhanh (BR-AI-02, BR-AI-19)

Mở cửa sổ ẩn danh (chưa đăng nhập), vào `#itinerary`, bấm "Tìm Quán Phù Hợp" 6 lần trong vòng 1 phút. Không giới hạn lượt trong ngày;
giới hạn tốc độ 5 lần mỗi phút **theo IP**. Mong đợi: 5 lần đầu có kết quả, lần thứ sáu trả 429 `AI_RATE_LIMITED`, web hiện "Bạn thao
tác quá nhanh, thử lại sau ít phút.", không mã lỗi thô, không có dòng lượt AI. Chờ 1 phút rồi bấm lại: có kết quả.

Chạy thử Máy A (18/11, bản cũ còn giới hạn 3 lượt/ngày): 429 `AI_GUEST_QUOTA_EXCEEDED`, câu "quay lại sau 0 giờ" dễ đọc nhầm. Bản
mới bỏ câu này (không còn hết lượt); chạy lại F5 theo mong đợi mới.

### F6. AI_service tắt giữa chừng

Đang đăng nhập Member web, dừng uvicorn (Ctrl+C ở cửa sổ bước 3), bấm "Tìm Quán Phù Hợp". Mong đợi: API trả 503 `AI_UNAVAILABLE`, web
hiện "Dịch vụ AI đang gặp sự cố. Thử lại sau.", không mã lỗi thô. Xong thì chạy lại bước 3 có khóa.

Chạy thử Máy A (18/11, bản cũ): 503 `AI_UNAVAILABLE`; web hiện câu dễ hiểu (bản cũ còn cụm "bạn không bị trừ lượt", bản mới bỏ); không
mã lỗi thô. Đạt.

### F7. Góc Tình Yêu (UC-LOV-01)

Có trên nhánh `feature/love-corner-web-v2` (giao diện `1ecefd4`, menu tên "Tarot / Thần Số Học"); bản gộp phải gồm nhánh này. Quy tắc: BR-LOV-01 (Guest, Member dùng được; Shop
không thấy menu, vào `#love-corner` trực tiếp thì về trang chủ; không gọi AI), BR-LOV-02 (dòng "Chỉ mang tính giải trí"
trên mọi kết quả), BR-LOV-03 (tính trên trình duyệt, không gửi, không lưu ngày sinh), BR-LOV-04 (cặp đôi không tự điền thông tin
người khác).

Các bước, mỗi vai một cửa sổ ẩn danh, mở DevTools (F12) → Network trước khi bấm:
1. **Guest:** menu "Tarot / Thần Số Học" → "Khám phá" → "Rút 1 Lá Bài", rồi chọn "3 Lá Bài" → "Rút 3 Lá Bài"; "Quay lại Góc Tình Yêu" →
   "Tìm hiểu" → nhập ngày sinh `14/02/1999` → "Khám phá con số chủ đạo"; chọn "Cặp Đôi Hòa Hợp", nhập `14/02/1999` và `21/09/2000`.
   Mỗi màn kết quả phải có khung "Chỉ mang tính giải trí". Network: không có request nào ngoài ảnh lá bài; không request nào chứa
   ngày sinh. DevTools → Application: localStorage, sessionStorage không có ngày sinh (chỉ có `lovespot-theme` khi đã đổi giao diện, và token
   đăng nhập với Member).
2. **Member** (tạo như bước 6): làm lại bước 1. Ô ngày sinh cặp đôi để trống lúc mở (không tự điền Couple). Network không có
   request `/api/ai/`.
3. **Shop:** tạo tài khoản Shop thử: `POST /api/dev/token` với email mới, rồi `POST /api/shop/account`
   `{"fullName":"Shop thử","policyVersion":"<từ /api/policy>"}`. Đăng nhập web bằng email đó: menu (cả menu điện thoại) không có "Tarot / Thần Số Học"; mở
   `http://localhost:5174/#love-corner` thì về trang chủ.
4. **Mobile và giao diện tối:** DevTools → chế độ thiết bị (390 px); bấm nút mặt trăng trên thanh menu. Không có thanh cuộn ngang,
   chữ đọc được, chân trang nền tối.

Tự động: `cd web; npx playwright test e2e/love-corner.spec.ts` (3 bài, bài Guest chạy cả desktop và mobile); màn Lên Lịch Trình: `e2e/ai-planner.spec.ts`.

Chạy thử Máy A (20/11/2026, nhánh `feature/love-corner-web-v2` `1007388` với backend nhánh PR #8): e2e 29/29. Lần trước (nhánh `feature/love-corner-web`): e2e 26/26 (16 bài cũ, 3 bài mới, các bài @mobile). Guest: đủ 4 màn kết
quả có dòng giải trí, 0 request khi tính, storage không có ngày sinh. Member: dùng được, không gọi `/api/ai/`. Shop: không thấy menu,
`#love-corner` chuyển về trang chủ. Mobile 390 px không cuộn ngang; giao diện tối: nội dung và chân trang tối, thanh menu vẫn nền sáng.

## 5. Kết quả

### 5.1. Bảng tổng hợp

| Mục | Mong đợi | Máy A | Máy B |
| --- | --- | --- | --- |
| Người chạy, hệ điều hành | | | |
| Python, `dotnet --version` | 3.12.x, 10.0.x | | |
| Bản gộp `test/joint` (bước 1): commit; build; unit; integration | 0 lỗi; 439 / 122 qua | | |
| `AI_service/` của bản gộp | trùng `e31d5de` (`git diff --stat` trống) | | |
| Bước 2: phiên bản gói, số dòng | v5; 3024 / 20517 / 3024 | | |
| Bước 4: DB mới hay cũ; số quán `active` theo nguồn | osm 2149, pilot_p 70, prod_r 801; hidden 4 (DB mới) hoặc 10 (DB cũ) | | |
| K1 `/health` | healthy, 3024, 20517, 22, topsis_fallback | | |
| K2 không khóa / sai khóa | 401 / 401 | | |
| K2b server không đặt khóa | 401 / 401 / 401 | | |
| K3 gợi ý qua backend | 5 quán | | |
| K3 plan qua backend | 3 chặng | | |
| K4 `place_id` trả 200 | toàn 200 | | |
| K5 số lý do vi phạm BR-PLC-21 | 0 | | |
| K6a sha256 gợi ý (lần 1 = lần 2?) | `2487f3f8…` | | |
| K6b sha256 plan (lần 1 = lần 2?) | `6d180236…` | | |
| K6c sha256 qua backend: gợi ý / plan | hai máy bằng nhau, hoặc "không so được" | | |
| K7 test nhóm AI (tùy chọn) | ở `e31d5de`: 84 qua, 4 lỗi định dạng manifest | | |
| Ghi chú, lỗi gặp | | | |

### 5.1b. Bảng kết quả web

Cột "Chạy thử Máy A" là kết quả chạy thử ngày 18/11/2026 trên bản gộp `test/joint` (Chromium, Node 24); buổi test chung ghi vào hai
cột sau.

| Mục | Mong đợi | Chạy thử Máy A | Máy A | Máy B |
| --- | --- | --- | --- | --- |
| Bước 7: web chạy, đăng nhập Member | `#auth` vào được, tên hiện trên thanh menu | đạt | | |
| F1 bản đồ: ghim quán | có ghim, không có quán ẩn | 20 ghim, 0 quán ẩn | | |
| F1 "© OpenStreetMap contributors" ở góc bản đồ | có | có ("© OpenStreetMap contributors, Tiles © Esri") | | |
| F2 nguồn ở chi tiết quán OSM / Foody / pilot | có / không / không | có / không / không | | |
| F3 gợi ý: số quán, lý do đúng nguyên văn | ≤ 10 quán, trùng 100% | 10 quán, 10/10 trùng | | |
| F3 số lý do vi phạm BR-PLC-21 | 0 | 0 | | |
| F3 quán đã ẩn / quán Quận 2 tọa độ sai | 0 / 0 | 0 / 1 (`prod_r_61c9171f634e`, chưa ẩn) | | |
| F4 tạo plan AI, lưu, mở màn plan | 200, 200, 3 chặng | 200, 200, 3 chặng | | |
| F4 ghi chú chặng = lý do AI | trùng nguyên văn | chặng 2, 3 trùng; chặng 1 "Quán bạn đã chọn" | | |
| F4 sửa chặng, chia sẻ | lưu được, "Đang chia sẻ" | đạt | | |
| F5 Guest gọi quá 5 lần/phút | lần 6: 429 `AI_RATE_LIMITED`, "Bạn thao tác quá nhanh…" | chạy lại (bản cũ: hết lượt) | | |
| F6 AI_service tắt | 503, câu dễ hiểu | đạt | | |
| F7 Guest: Tarot 1 lá, 3 lá, Thần số học cá nhân, cặp đôi | 4 màn có "Chỉ mang tính giải trí" | đạt | | |
| F7 request, storage khi tính | 0 request (trừ ảnh), không ngày sinh | đạt | | |
| F7 Member dùng được, không gọi `/api/ai/` | đạt | đạt | | |
| F7 Shop: menu, `#love-corner` | không có menu, về trang chủ | đạt | | |
| F7 mobile 390 px, giao diện tối | không cuộn ngang, đọc được | đạt; thanh menu nền sáng | | |
| Ghi chú | | | | |

### 5.2. Lý do trả về (nguyên văn)

Chép đầu ra của `canon.py`. Cột "Vi phạm" ghi `có` kèm từ vi phạm, hoặc `không`.

**Máy A**

| Nguồn | Thứ tự | place_id | Lý do (nguyên văn) | Vi phạm |
| --- | --- | --- | --- | --- |
| K3 gợi ý | 1 | | | |
| K3 gợi ý | 2 | | | |
| K3 gợi ý | 3 | | | |
| K3 gợi ý | 4 | | | |
| K3 gợi ý | 5 | | | |
| K3 plan | 1 | | | |
| K3 plan | 2 | | | |
| K3 plan | 3 | | | |
| K6a gợi ý | 1–5 | | | |
| K6b plan | 1–3 | | | |

**Máy B**

| Nguồn | Thứ tự | place_id | Lý do (nguyên văn) | Vi phạm |
| --- | --- | --- | --- | --- |
| K3 gợi ý | 1 | | | |
| K3 gợi ý | 2 | | | |
| K3 gợi ý | 3 | | | |
| K3 gợi ý | 4 | | | |
| K3 gợi ý | 5 | | | |
| K3 plan | 1 | | | |
| K3 plan | 2 | | | |
| K3 plan | 3 | | | |
| K6a gợi ý | 1–5 | | | |
| K6b plan | 1–3 | | | |

## 6. Dọn dẹp sau buổi test

- Dừng uvicorn, API và web (Ctrl+C ở ba cửa sổ).
- Xóa worktree bản gộp (chạy ở repo gốc): `git worktree remove ../lovespot-joint`; nhánh local `test/joint` giữ hoặc xóa
  (`git branch -D test/joint`). Không push nhánh này.
- Xóa thư mục tạm: PowerShell `Remove-Item -Recurse -Force $dir`; bash `rm -rf "$dir"`.
- Giữ `.env` (chứa khóa nội bộ, nằm trong `.gitignore`), không commit. Không chép khóa vào bảng kết quả.
- Giữ tài khoản `joint-member-*`, `joint-fe-*` và 6 quán đã ẩn. Không xóa bằng SQL.
