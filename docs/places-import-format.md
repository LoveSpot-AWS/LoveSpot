# Định dạng CSV nạp địa điểm

Tài liệu cho đội vận hành chuẩn bị file nạp địa điểm có sẵn (BR-PLC-01, BR-PLC-17, BR-PLC-18) và chạy script nạp.

## 1. Quy ước file

- Mã hóa UTF-8, có hoặc không có BOM. Phân cách bằng dấu phẩy, xuống dòng `LF` hoặc `CRLF`.
- Dòng đầu là tiêu đề, đúng tên cột ở mục 2. Thứ tự cột không quan trọng, thiếu cột bắt buộc thì cả file bị từ chối.
- Giá trị có dấu phẩy, dấu nháy kép hoặc xuống dòng phải đặt trong nháy kép; nháy kép bên trong viết thành `""` (RFC 4180).
- Ô trống là "không có giá trị". Không ghi `null`, `N/A` hay `0` thay cho ô trống.
- Danh sách trong một ô (tag, ảnh) phân cách bằng dấu `|`.

## 2. Các cột

| Cột | Bắt buộc | Kiểu | Giới hạn | Ghi chú |
| --- | --- | --- | --- | --- |
| `external_id` | Có | chuỗi | ≤ 100 ký tự, không trùng trong file | Mã gốc của nguồn dữ liệu, để nạp lại không bị trùng (BR-PLC-01) |
| `name` | Có | chuỗi | ≤ 200 ký tự | Tên quán |
| `address` | Có | chuỗi | ≤ 500 ký tự | Địa chỉ đầy đủ |
| `lat` | Có | số thập phân, dấu chấm | −90 … 90, tối đa 6 chữ số thập phân | Vĩ độ |
| `lng` | Có | số thập phân, dấu chấm | −180 … 180, tối đa 6 chữ số thập phân | Kinh độ |
| `category` | Có | chuỗi | ≤ 100 ký tự | Tên danh mục; chưa có thì tạo mới (so không phân biệt hoa thường) |
| `tags` | Không | danh sách chuỗi, `\|` | ≤ 20 tag, mỗi tag ≤ 100 ký tự | Tên nhãn địa điểm (loại `place`); chưa có thì tạo mới |
| `price_min` | Không | số nguyên | ≥ 0 | Giá thấp nhất (đồng) |
| `price_max` | Không | số nguyên | ≥ 0 và ≥ `price_min` | Giá cao nhất (đồng) |
| `open_hours` | Không | JSON object | | Giờ mở cửa, ví dụ `{"mon":"08:00-22:00"}`; cấu trúc chi tiết chưa chốt |
| `phone` | Không | chuỗi | ≤ 20 ký tự | Số điện thoại của quán |
| `images` | Không | danh sách URL, `\|` | ≤ 10 URL, mỗi URL http/https ≤ 500 ký tự | Theo thứ tự hiển thị |
| `data_provider` | Không | chuỗi | chữ thường `a-z`, số, `_`, bắt đầu bằng chữ, ≤ 50 ký tự | Nhà cung cấp dữ liệu (mục 2a) |

BR-PLC-18: dòng thiếu địa chỉ, tọa độ hoặc danh mục bị bỏ qua và báo lỗi; script **không** tự điền giá trị giả.

### 2a. Nguồn dữ liệu (`data_provider`)

Lưu vào cột `places.data_provider` (ERD bản 14), khác `places.source` (đường vào hệ thống: `imported`, `user`, `shop`). Dùng để ghi
nguồn: quán có `data_provider = osm` hiện "© OpenStreetMap contributors" ở trang chi tiết (BR-PLC-22).

- Ô `data_provider` có giá trị thì dùng giá trị đó (đổi sang chữ thường).
- Không có cột hoặc ô trống thì suy từ tiền tố **đầy đủ** của `external_id` (phân biệt hoa thường, sau tiền tố phải có ít nhất một
  ký tự):

  | Tiền tố `external_id` | `data_provider` | Bộ dữ liệu |
  | --- | --- | --- |
  | `osm_` | `osm` | OpenStreetMap (giấy phép ODbL, phải ghi nguồn) |
  | `prod_r_` | `prod_r` | Bộ dữ liệu quán của AI_service (tiền tố do bộ dữ liệu đặt) |
  | `pilot_p_` | `pilot_p` | Bộ dữ liệu quán của AI_service (tiền tố do bộ dữ liệu đặt) |

- Tiền tố khác (ví dụ `prod_`, `pilot_`, `OSM_`, `hcm_`) thì dòng bị bỏ qua và báo lỗi "Không xác định được nguồn dữ liệu";
  script **không** đoán. Thêm cột `data_provider` để nạp các dòng này.
- Quán do người dùng hoặc Shop tạo không có `data_provider`.
- Quán đã nạp trước khi có cột được điền một lần trong migration `PlaceDataProvider` theo bảng tiền tố trên (DB dev 17/11/2026:
  osm 2.149, prod_r 811, pilot_p 70; 11 quán mẫu `staging-*` để trống).

### 2b. Nguồn được phép theo môi trường (BR-PLC-23)

Nguồn có giấy phép độc quyền chỉ dùng cho phát triển, staging, demo. Bộ nhập chỉ ghi dòng có `data_provider` nằm trong cấu hình
`Places:AllowedDataProviders` của môi trường; dòng khác bị bỏ và báo lỗi riêng từng dòng
(`Nguồn dữ liệu "prod_r" không được phép nhập ở môi trường này (BR-PLC-23). Places:AllowedDataProviders: osm.`). Kiểm sau mọi bước
ánh xạ nguồn, ngay trước khi ghi.

| Môi trường (`DOTNET_ENVIRONMENT`) | File cấu hình của `Lovespot.Tools` | Nguồn được phép |
| --- | --- | --- |
| Development | `appsettings.Development.json` | osm, prod_r, pilot_p |
| Staging | `appsettings.Staging.json` | osm, prod_r, pilot_p |
| Production | `appsettings.Production.json` | osm |
| Không có cấu hình (môi trường khác, hoặc thiếu file) | – | **không nguồn nào**: từ chối mọi dòng |

Ghi đè bằng biến môi trường: `Places__AllowedDataProviders=osm,prod_r` (chuỗi phân cách bằng dấu phẩy). Thử với file 3.030 quán
(17/11/2026) ở cấu hình Production: 2.149 dòng OSM hợp lệ, 881 dòng prod_r, pilot_p bị từ chối.
Đánh giá từ nguồn ngoài không thuộc file này và không được nhập thành bài đăng.

Ví dụ:

```csv
external_id,name,address,lat,lng,category,tags,price_min,price_max,open_hours,phone,images,data_provider
hcm_0001,Cà phê Mây,"12 Lê Lợi, Quận 1, TP.HCM",10.775000,106.700100,Cà phê,Yên tĩnh|Lãng mạn,30000,80000,"{""mon"":""07:00-22:00""}",0281234567,https://img.example.com/may-1.jpg,lovespot_team
osm_10771425770,Bánh Mì Hòa Mã,"53 Cao Thắng, Quận 3, TP.HCM",10.772300,106.682900,Nhà hàng,,,,,,,
```

Dòng thứ hai không ghi `data_provider` nên được suy từ tiền tố `osm_` thành `osm`.

## 3. Cách nạp

- Mỗi dòng hợp lệ có `external_id` **chưa có** trong hệ thống thì tạo địa điểm mới: trạng thái `active`, nguồn `imported`,
  `data_provider` theo mục 2a, `source_updated_at` là thời điểm nạp, kèm tag và ảnh.
- `external_id` **đã có** (kể cả địa điểm đã xóa mềm) thì bỏ qua, không sửa: thông tin Staff hay Shop đã sửa (BR-PLC-15) và
  trạng thái ẩn (BR-PLC-16) được giữ nguyên. Vì vậy chạy lại cùng file nhiều lần không tạo trùng.
  Muốn cập nhật địa điểm đã có từ nguồn thì sau này thêm cờ `--update` (chưa làm).
- Dòng không hợp lệ bị bỏ qua, các dòng hợp lệ khác vẫn được nạp; báo cáo liệt kê số dòng và lỗi của từng dòng.
- Cả lần nạp chạy trong một transaction: lỗi cơ sở dữ liệu ở bất kỳ dòng nào thì không có gì được ghi.
- Người thực hiện trong nhật ký là `import` (BR-ADM-03, BR-PLC-17).

## 4. Chạy script

```powershell
# Từ thư mục backend. Chuỗi kết nối lấy từ ConnectionStrings__Default (hoặc appsettings.Development.json của Lovespot.Tools).
$env:DOTNET_ENVIRONMENT = "Development"

# Chạy thử: kiểm tra, tính thống kê, không ghi gì
dotnet run --project src/Lovespot.Tools -- import-places duong/dan/places.csv --dry-run

# Nạp thật
dotnet run --project src/Lovespot.Tools -- import-places duong/dan/places.csv
```

Mã thoát: `0` khi chạy xong (kể cả có dòng bị bỏ qua), `1` khi file không đọc được hoặc thiếu cột bắt buộc, `2` khi lỗi cơ sở dữ liệu.
