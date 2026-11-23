# data/: dữ liệu quán và review (không commit)

Thư mục này chứa bộ dữ liệu cào dùng ở máy local. **Chỉ `manifest.json`, `README.md` và `exclude-venues.json` nằm trong git**;
các file dữ liệu bị `.gitignore` loại ra (quyết định 17/11/2026).

| File | Ai dùng | Ghi chú |
| --- | --- | --- |
| `venues_master.csv` | AI_service (TOPSIS, gợi ý) | Bắt buộc để AI_service có dữ liệu xếp hạng. v5: 3.024 quán |
| `reviews.csv` | AI_service (chỉ đưa vào prompt khi có model ngôn ngữ; `/health` đếm số review) | TOPSIS không cần. Đã làm sạch: không có cột author; số điện thoại, email, URL, tên Instagram, số tài khoản ngân hàng thay bằng `[đã ẩn]`. v5: 20.517 review |
| `postgres_import/places_seed_valid_3030.csv` | `Lovespot.Tools import-places --map scraped` | Nạp quán vào PostgreSQL. v5: 3.024 dòng; tên file giữ như bản xuất của nhóm AI, số dòng thật ghi ở `rows` trong manifest |
| `exclude-venues.json` (trong git) | `scripts/pack-data.*` | Danh sách quán loại khi đóng gói (dòng rác, tọa độ sai khi cào), mỗi quán kèm lý do. Chỉ thêm, không xóa mục cũ |

**Phiên bản đang dùng: v5.** Chỉ chia sẻ v5 (đã làm sạch; đã loại quán rác "Foody HCM" `prod_r_721119cc3541` và 5 quán Quận 2,
Quận 9 có tọa độ sai, trùng tọa độ dự phòng khi cào, cùng 25 review của 6 quán); **không chia sẻ v1, v2, v3, v4**. Quán và review của nguồn giấy phép độc quyền
(`prod_r`, `pilot_p`) chỉ dùng cho dev, staging, demo; production công khai chỉ có quán OSM và quán do người dùng, Shop tạo
(BR-PLC-23).

Bố cục giống thư mục `AI_service/data` của nhóm AI. Docker Compose mount `./data` vào `/data` (chỉ đọc) và đặt
`AI_DATA_DIR=/data` cho AI_service.

## Tải về

```powershell
powershell -ExecutionPolicy Bypass -File scripts/fetch-data.ps1     # Windows
```

```bash
bash scripts/fetch-data.sh                                          # Linux, macOS, Git Bash
```

Nguồn tải, đặt trong biến môi trường hoặc file `.env` ở gốc repo (xem `.env.example`):

- `LOVESPOT_DATA_URL`: link tải thẳng file zip (link chia sẻ, presigned URL của S3, hoặc `file:///...` tới thư mục dùng chung). Không cần
  AWS. Có cả hai biến thì dùng biến này.
- `LOVESPOT_DATA_BUCKET`: tên bucket S3 riêng tư; script lấy `s3://<bucket>/<tên zip trong manifest>` bằng AWS CLI với tài khoản
  của người chạy (`AWS_PROFILE` nếu cần).

Script tải zip, kiểm sha256 của zip theo `manifest.json`, chỉ giải nén các file có trong manifest, kiểm sha256 từng file rồi mới chép
vào `data/`. Sai ở bước nào thì dừng, báo lỗi, không ghi gì vào `data/`. Các file trong `data/` đã đúng sha256 thì bỏ qua, không tải.

## Đóng gói phiên bản mới (người giữ dữ liệu)

```powershell
powershell -ExecutionPolicy Bypass -File scripts/pack-data.ps1 -From D:\data-release\source-v1 -OutDir D:\data-release -Version v5
```

`bash scripts/pack-data.sh --from ../data-release/source-v1 --out-dir ../data-release --version v5` làm tương tự (cần `zip` hoặc
`bsdtar`). Cả hai cần .NET SDK.

**Loại quán (từ v4):** trước khi làm sạch, mỗi file qua `Lovespot.Tools exclude-venues` theo `data/exclude-venues.json` (đổi được bằng
`-Exclude`/`--exclude`): bỏ dòng có `venue_id`, `external_id`, `uuid` hoặc `venue_uuid` trùng quán trong danh sách, nên mọi review
của quán cũng bị bỏ. Các dòng còn lại giữ nguyên từng byte. Script in id và số dòng đã loại của từng file; manifest ghi
`excluded_venues` và `excluded` (số dòng đã loại) của từng file. Danh sách sai (thiếu `venue_id` hoặc `reason`) thì dừng, không tạo zip.

**Làm sạch:** `reviews.csv` được làm sạch bằng `Lovespot.Tools sanitize-reviews` (bỏ cột author; che số điện thoại
Việt Nam dạng 0…, +84, 0084, (028), 1800/1900, có dấu chấm, cách, gạch; email; URL; từ v3 thêm tên Instagram (@tên, instagram.com/…,
`ig: tên`) và số tài khoản ngân hàng (8–19 chữ số đi kèm từ khóa stk, tk, ngân hàng, tên ngân hàng). Không che giá, ngày, giờ, UUID). Script in số giá trị đã che theo loại, quét lại
toàn file sau khi che; còn mẫu nào khớp thì dừng, không tạo zip. Các cột khác giữ nguyên từng byte, số dòng không đổi.
Trên Windows, git có thể đã đổi xuống dòng của file CSV đang theo dõi sang CRLF khi checkout (`core.autocrlf`), làm sha256 khác máy
khác: đóng gói từ bản gốc LF, ví dụ lấy bằng `git cat-file blob <nhánh>:AI_service/data/reviews.csv > <thư mục nguồn>/reviews.csv`;
script cảnh báo khi gặp CRLF. Bản v1, v2, v3 (17/11/2026), v4 và v5 (18/11/2026) đóng gói từ đúng byte trong git của nhánh
`feature/frontend-data-ai-review`.

Script tạo `lovespot-data-<phiên bản>.zip` ở thư mục ngoài repo và ghi lại `data/manifest.json` (sha256, số dòng của từng file và của zip).
Commit `manifest.json`, **không** commit zip; tải zip lên nơi chia sẻ (bucket S3, link) rồi báo nhóm.

Kiểm script tải: `powershell -ExecutionPolicy Bypass -File scripts/tests/fetch-data.test.ps1` và `bash scripts/tests/fetch-data.test.sh`.
Kiểm bước loại quán: `powershell -ExecutionPolicy Bypass -File scripts/tests/pack-data.test.ps1` và `bash scripts/tests/pack-data.test.sh`.
