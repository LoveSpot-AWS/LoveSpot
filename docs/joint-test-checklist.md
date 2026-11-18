# Checklist test chung hai máy: backend + AI_service + web + gói dữ liệu v5

File của agent (không phải tài liệu của chủ dự án). Dùng cho buổi test chung giữa **Máy A** (backend) và **Máy B** (nhóm AI).
Hai máy chạy cùng các bước, ghi kết quả vào bảng ở mục 5, rồi so với nhau. Phần API (K1–K6) ở mục 3, 4; phần web (F1–F6) ở mục 4b.

## 1. Phiên bản cần dùng

| Thành phần | Nguồn | Ghi chú |
| --- | --- | --- |
| Backend, scripts, `data/manifest.json` | nhánh `feature/ai-service-integration` (từ `9c7c581`) | Không merge nhánh AI vào đây |
| AI_service | nhánh `feature/frontend-data-ai-review` (từ `e31d5de`) | Chạy từ worktree riêng `../lovespot-ai-service`; **hai máy phải cùng commit** |
| Web người dùng `web/` | cùng nhánh backend | Vite chạy cổng 5174, chuyển `/api` sang API ở 5080; không cần biến môi trường |
| Gói dữ liệu | `lovespot-data-v5.zip`, sha256 `62187c2e00af01283830cc3b89c85a02613f85a95ab81ce4514b9f5d0732f018`, 3.957.396 byte | Chỉ chia sẻ v5. Không commit zip, CSV |
| Model ngôn ngữ | **không dùng** trong buổi test | Để trống `OPENROUTER_API_KEY` để AI_service chạy TOPSIS (`topsis_fallback`) và kết quả lặp lại được |

**Số mong đợi:**
- 3.024 quán, 20.517 review, 22 quận.
- Quán theo nguồn: `prod_r` 805, `pilot_p` 70, `osm` 2.149.
- Gọi AI_service không có khóa hoặc sai khóa trả 401.

## 2. Chuẩn bị (mỗi máy, trước buổi test)

Cần: Git, .NET SDK 10.0.x, Python 3.12 với venv đã cài (venv đặt **ngoài** repo), PostgreSQL 16 trở lên, `curl`, Node.js 20 trở
lên (phần web). Cách cài ở README,
mục "Chạy trên máy mới". Venv mặc định trong các lệnh dưới là `../lovespot-ai-venv`; venv ở chỗ khác thì sửa biến `$venv`/`venv`.

Các lệnh chạy ở **gốc repo**. Biến dùng chung:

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

### Bước 1. Lấy code

```powershell
git fetch origin
git switch feature/ai-service-integration; git pull --ff-only
git worktree add --detach ..\lovespot-ai-service origin/feature/frontend-data-ai-review
git log --oneline -1; git -C ..\lovespot-ai-service log --oneline -1      # ghi vào bảng mục 5
& $py -m pip install -r ..\lovespot-ai-service\AI_service\requirements.txt
```

```bash
git fetch origin
git switch feature/ai-service-integration && git pull --ff-only
git worktree add --detach ../lovespot-ai-service origin/feature/frontend-data-ai-review
git log --oneline -1; git -C ../lovespot-ai-service log --oneline -1
"$py" -m pip install -r ../lovespot-ai-service/AI_service/requirements.txt
```

Worktree đã có từ lần trước thì cập nhật nó: `git -C ../lovespot-ai-service checkout --detach origin/feature/frontend-data-ai-review`.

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
& $py -X utf8 -m uvicorn main:app --app-dir ..\lovespot-ai-service\AI_service --host 127.0.0.1 --port 8000
```

```bash
key="$(sed -n 's/^AI_SERVICE_API_KEY=//p' .env | tr -d '\r')"
env -u OPENROUTER_API_KEY AI_DATA_DIR="$PWD/data" AI_SERVICE_API_KEY="$key" APP_ENV=development \
  "$py" -X utf8 -m uvicorn main:app --app-dir ../lovespot-ai-service/AI_service --host 127.0.0.1 --port 8000
```

Các cửa sổ khác cũng cần `$key`/`key`: đọc lại từ `.env` bằng dòng đầu của khối tương ứng.

### Bước 4. Database

- **Database mới:** làm bước 4, 5 của README (migration, `002_enable_audit.sql`, `dev_seed.sql`, `import-places`). Lần nạp đầu báo
  **tạo mới 3024**.
- **Database đã nạp gói cũ (v1–v4):** không xóa gì. Ẩn 6 quán bằng chức năng Staff, theo bảng và lệnh ở README, mục ghi chú
  "Máy đã nạp gói cũ".

Kiểm bằng psql (Máy A: PostgreSQL cài trên máy; compose: `docker compose exec -T postgres psql -U lovespot -d lovespot -c "..."`):

```sql
select status, coalesce(data_provider, '(người dùng/Shop)') as nguon, count(*) from places group by 1, 2 order by 1, 2;
```

Mong đợi:
- `active`: `osm` 2149, `pilot_p` 70, `prod_r` 805.
- Database cũ có thêm `hidden`, `prod_r` 6.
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

Guest chỉ có 3 lượt AI mỗi ngày mỗi IP, nên dùng Member (gói Free, 3 lượt mỗi ngày). Buổi test dùng 2 lượt: 1 gợi ý, 1 plan. Máy A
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
Invoke-RestMethod "$base/api/ai/quota" -Headers $auth                                                                         # remaining 3
```

```bash
base=http://localhost:5080
tok="$(curl -s -X POST $base/api/dev/token -H 'Content-Type: application/json' -d '{"sub":"joint-member-b","email":"joint-b@lovespot.local"}' | sed -n 's/.*"accessToken":"\([^"]*\)".*/\1/p')"
curl -s -X POST $base/api/me/sign-in -H "Authorization: Bearer $tok"; echo
pv="$(curl -s $base/api/policy | "$py" -c 'import json,sys; print(json.load(sys.stdin)["version"])')"
read -r g1 g2 < <(curl -s $base/api/genders | "$py" -c 'import json,sys; g=json.load(sys.stdin); print(g[0]["id"], g[-1]["id"])')
printf '{"fullName":"Joint Test B","birthDate":"2000-01-01","genderId":%s,"seekingGenderIds":[%s],"interestTagIds":[],"policyVersion":"%s"}' "$g1" "$g2" "$pv" > "$dir/profile.json"
curl -s -o /dev/null -w '%{http_code}\n' -X POST $base/api/me/profile -H "Authorization: Bearer $tok" -H 'Content-Type: application/json' --data-binary @"$dir/profile.json"   # 200, chỉ lần đầu
curl -s $base/api/ai/quota -H "Authorization: Bearer $tok"; echo                                                     # "remaining":3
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
- `AI_QUOTA_EXCEEDED`: hết lượt;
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
nào nằm trong 6 id ở README (mục "Máy đã nạp gói cũ").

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

Để đối chiếu: Máy A (18/11/2026, `planDate` 2026-11-21, DB có thêm 117 quán người dùng/Shop) ra gợi ý `e4389b6b…`, plan `32595ab8…`.

### K7 (tùy chọn). Test của nhóm AI với gói v5

```powershell
$env:AI_DATA_DIR = (Resolve-Path data).Path; Remove-Item Env:OPENROUTER_API_KEY -ErrorAction SilentlyContinue
& $py -X utf8 -m pytest -q -p no:cacheprovider ..\lovespot-ai-service\AI_service\tests
```

```bash
env -u OPENROUTER_API_KEY AI_DATA_DIR="$PWD/data" "$py" -X utf8 -m pytest -q -p no:cacheprovider ../lovespot-ai-service/AI_service/tests
```

Ở `e31d5de`: 84 qua, 4 lỗi `'list' object has no attribute 'get'` (`test_master_venues_count_and_uniqueness`,
`test_reviews_integrity_and_zero_orphans`, `test_foody_hcm_removed_integrity`, `test_dataset_integrity_manifest_or_active_master`).
Nguyên nhân: `data_manifest.py` đọc `files` của `manifest.json` như object theo tên file, còn `data/manifest.json` là mảng. Đây là lỗi đã
biết, chờ nhóm AI sửa; không tính vào kết quả API. Đổi `files` sang dạng object (chỉ để thử, không commit) thì 88/88 qua.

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
lẫn lượt AI với K3, tạo sẵn Member riêng cho web bằng khối lệnh bước 6, đổi `sub`/`email` thành `joint-fe-a@lovespot.local` (Máy A),
`joint-fe-b@lovespot.local` (Máy B), rồi đăng nhập web bằng email đó. Trên Staging (chế độ `demo`) form có thêm ô "Mã truy cập" do
nhóm cung cấp; buổi test này không dùng Staging.

Gói Free có 3 lượt AI mỗi ngày: F3 dùng 1, F4 dùng 1, F6 không tính lượt.

### F1. Bản đồ địa điểm

Mở `#places` (menu "Bản đồ"). Mong đợi:
- bản đồ có ghim quán lấy từ `GET /api/places` (trang đầu 20 quán), không có quán nào trong 6 quán đã ẩn;
- góc dưới bản đồ ghi nguồn nền bản đồ có "OpenStreetMap";
- chân trang có dòng "© OpenStreetMap contributors (ODbL)".

Chạy thử Máy A (18/11/2026): 20 ghim; góc bản đồ ghi "Tiles © Esri — © OpenStreetMap" (nền Esri, **không** có chữ "contributors";
nền dự phòng HOT mới ghi "© OpenStreetMap contributors"); chân trang ghi "Dữ liệu địa điểm & bản đồ bao gồm nguồn từ © OpenStreetMap
contributors (ODbL) và cộng đồng ẩm thực TP.HCM". Đạt một phần: dòng đủ chữ chỉ ở chân trang.

### F2. Trang chi tiết quán: ghi nguồn

Mở một quán OSM và một quán Foody (`prod_r`) hoặc pilot. Lấy id bằng psql:

```sql
select data_provider, id, name from places where status = 'active' and data_provider in ('osm', 'prod_r', 'pilot_p')
  and lat between 10.77 and 10.78 order by data_provider, name limit 6;
```

Mở `http://localhost:5174/#place/<id>`. Mong đợi: quán OSM có dòng ghi nguồn OpenStreetMap; quán Foody, pilot không có.

Chạy thử Máy A: **chưa có màn**. Trang chi tiết không hiện nguồn cho quán nào (chỉ có chú thích nền bản đồ nhỏ và chân trang chung);
`GET /api/places/{id}` cũng không trả trường nguồn. Ghi "chưa có", không tính lỗi của buổi test.

### F3. Màn AI gợi ý

Đăng nhập Member web, mở `#itinerary` ("Lên lịch trình"). Giữ khu vực mặc định "Quận 1", ngân sách mặc định 800.000 đ, bấm "Tìm Quán
Phù Hợp". Mở DevTools (F12) → Network → `place-suggestions` để xem JSON. Mong đợi:
- trả 200, hiện danh sách quán (web xin `limit` 10, nên ra tối đa **10** quán, không phải 5 như K3);
- lý do trên từng thẻ quán **trùng nguyên văn** `reason` trong JSON;
- không câu nào vi phạm BR-PLC-21 (đọc như K5); dòng lượt AI giảm 1.

Chạy thử Máy A: 10 quán, 10/10 lý do hiện đúng nguyên văn, 0 vi phạm, lượt còn 2/3. Có 2 quán Thảo Điền nghi sai tọa độ
(`Village Romaine`, `Ngon Restaurant`, xem TODO.md mục dữ liệu) lọt vào kết quả Quận 1.

### F4. Tạo plan bằng AI, lưu, quản lý

Ở kết quả F3, bấm "Lập lịch trình từ quán này →" trên quán đầu, rồi bấm nút lưu lịch trình. Sau đó mở "Hồ sơ cá nhân" → tab "Lịch trình
đã lưu". Mong đợi:
- plan 3 chặng, chặng 1 là quán đã chọn; lưu được (`POST /api/plans` 200); plan hiện trong tab "Lịch trình đã lưu";
- màn quản lý plan: sửa chặng (đổi quán, giờ, ghi chú), bật chia sẻ.

Chạy thử Máy A: tạo plan (`POST /api/ai/plans` 200, 3 chặng), lưu 200, tab "Lịch trình đã lưu (1)". Màn plan không hiện ghi chú, lý do
của từng chặng (chỉ tên, địa chỉ, giờ, dự toán). **Chưa có màn** quản lý plan: route `#plan/<id>` chưa có trang, không có nút sửa chặng
hay chia sẻ (API đã có, web chưa nối). Ghi "chưa có màn" cho phần sửa chặng, chia sẻ.

### F5. Guest hết lượt AI

Mở cửa sổ ẩn danh (chưa đăng nhập), vào `#itinerary`, bấm "Tìm Quán Phù Hợp" nhiều lần. Guest có 3 lượt mỗi ngày **theo IP**. Máy đã
dùng lượt Guest trong ngày thì hết lượt sớm hơn. Mong đợi: lần thứ tư (hoặc sớm hơn) trả 429 `AI_GUEST_QUOTA_EXCEEDED`, web hiện câu
tiếng Việt dễ hiểu kèm giờ có lượt mới, không hiện mã lỗi thô.

Chạy thử Máy A: 429 ngay lần đầu (IP đã dùng hết lượt Guest trong ngày). Web hiện "Dùng thử AI không cần đăng nhập: còn 0/3 lượt…" và
"Bạn đã dùng hết lượt AI miễn phí hôm nay. Đăng nhập để có thêm lượt, hoặc quay lại sau 0 giờ. (Lượt mới từ 00:00 19-11.)". Đạt; câu
"quay lại sau 0 giờ" dễ đọc nhầm thành "sau 0 tiếng" (ghi chú cho FE/backend, không sửa trong buổi test).

### F6. AI_service tắt giữa chừng

Đang đăng nhập Member web, dừng uvicorn (Ctrl+C ở cửa sổ bước 3), bấm "Tìm Quán Phù Hợp". Mong đợi: API trả 503 `AI_UNAVAILABLE`, web
hiện câu dễ hiểu, lượt AI **không** giảm (xem dòng lượt trên web hoặc `GET /api/ai/quota`). Xong thì chạy lại bước 3 có khóa.

Chạy thử Máy A: 503 `AI_UNAVAILABLE`; web hiện "Dịch vụ AI đang gặp sự cố, bạn không bị trừ lượt. Thử lại sau."; lượt trước và sau
đều 2/3 đã dùng. Đạt.

## 5. Kết quả

### 5.1. Bảng tổng hợp

| Mục | Mong đợi | Máy A | Máy B |
| --- | --- | --- | --- |
| Người chạy, hệ điều hành | | | |
| Python, `dotnet --version` | 3.12.x, 10.0.x | | |
| Commit backend (bước 1) | `9c7c581` hoặc mới hơn | | |
| Commit AI_service (bước 1) | hai máy giống nhau, từ `e31d5de` | | |
| Bước 2: phiên bản gói, số dòng | v5; 3024 / 20517 / 3024 | | |
| Bước 4: DB mới hay cũ; số quán `active` theo nguồn | osm 2149, pilot_p 70, prod_r 805 (+ hidden 6 nếu DB cũ) | | |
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

Cột "Chạy thử Máy A" là kết quả chạy thử ngày 18/11/2026 (Chromium, Node 24); buổi test chung ghi vào hai cột sau.

| Mục | Mong đợi | Chạy thử Máy A | Máy A | Máy B |
| --- | --- | --- | --- | --- |
| Bước 7: web chạy, đăng nhập Member | `#auth` vào được, tên hiện trên thanh menu | đạt | | |
| F1 bản đồ: ghim quán | có ghim, không có quán ẩn | 20 ghim | | |
| F1 dòng "© OpenStreetMap contributors" | ở bản đồ và chân trang | chỉ ở chân trang; góc bản đồ "© OpenStreetMap" | | |
| F2 nguồn ở chi tiết quán OSM / Foody | OSM có, Foody, pilot không | chưa có màn | | |
| F3 gợi ý: số quán, lý do đúng nguyên văn | ≤ 10 quán, trùng 100% | 10 quán, 10/10 trùng | | |
| F3 số lý do vi phạm BR-PLC-21 | 0 | 0 | | |
| F4 tạo plan AI, lưu, thấy trong hồ sơ | 200, 200, có | 200, 200, có | | |
| F4 sửa chặng, chia sẻ trên web | làm được | chưa có màn | | |
| F5 Guest hết lượt | 429, câu dễ hiểu | đạt | | |
| F6 AI_service tắt | 503, câu dễ hiểu, lượt không đổi | đạt | | |
| Ghi chú | | 2 quán Thảo Điền nghi sai tọa độ lọt vào gợi ý Quận 1 | | |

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
- Xóa worktree AI_service: `git worktree remove ../lovespot-ai-service`.
- Xóa thư mục tạm: PowerShell `Remove-Item -Recurse -Force $dir`; bash `rm -rf "$dir"`.
- Giữ `.env` (chứa khóa nội bộ, nằm trong `.gitignore`), không commit. Không chép khóa vào bảng kết quả.
- Giữ tài khoản `joint-member-*`, `joint-fe-*` và 6 quán đã ẩn. Không xóa bằng SQL.
