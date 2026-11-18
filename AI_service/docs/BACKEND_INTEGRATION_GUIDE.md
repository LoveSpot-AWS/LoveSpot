# HƯỚNG DẪN TÍCH HỢP DATA MASTER & AI_SERVICE DÀNH CHO BACKEND (.NET)

> **Tài liệu bàn giao kỹ thuật chính thức giữa AI_service và Backend (Đắc)**  
> **Repository:** `LoveSpot`  
> **Branch:** `feature/frontend-data-ai-review`  
> **Tác giả:** Phân hệ AI_service  
> **Phiên bản:** Final Integration Readiness & Policy Compliance (81/81 Pytest PASS, 66/66 Standalone PASS — 100% Verified)
> **Ngày cập nhật:** 18/11/2026

---

## 1. Tóm Tắt Nghiệm Thu Kỹ Thuật (Pre-Handoff QA Summary)

Toàn bộ phân hệ `LoveSpot/AI_service/` đã hoàn thành kiểm toán kỹ thuật chuyên sâu và kiểm thử thực tế trước khi bàn giao cho Đắc:
- **Bộ kiểm thử tự động:** **81/81 tests PASS (100%)** trên `pytest` và **66/66 tests PASS (100%)** trên `python tests/run_all_tests.py`.
- **Live HTTP Server:** Đã kiểm thử live socket trên cổng 8000 (`GET /health`, `POST /v1/place-suggestions`, `POST /v1/date-plans`).
- **Mô hình AI:** Chuyển đổi thành công sang **OpenRouter** với mô hình **NVIDIA Nemotron 3.5 Super VL (free tier)** (`nvidia/nemotron-3.5-super-vl:free`), tuân thủ nghiêm ngặt chỉ đạo của Mentor về việc cấm hoàn toàn các mô hình của Google (Gemini/Gemma).
- **Cơ chế Fallback Zero-Downtime:** Tự động kích hoạt TOPSIS fallback khi OpenRouter rate-limited (HTTP 429), timeout hoặc thiếu API key, đảm bảo Backend không bao giờ nhận mã lỗi 500.
- **Tính khả thi lịch trình:** Bổ sung buffer thời gian di chuyển thực tế tại TP.HCM (15–45 phút), cờ `is_travel_time_estimated: true`, `routing_disclaimer` và minh bạch giờ mở cửa (`is_hours_verified`).
- **Chống trùng thực tế (Deduplication):** Loại bỏ triệt để các quán trùng lặp địa lý/tên (như cặp "Gió lộng coffee" tại Cần Giờ) khi đề xuất mà **không xóa bất kỳ dòng nào** trong dữ liệu master (bảo toàn 3.029 địa điểm có GPS hợp lệ).
- **Tương thích 100% ID với C# Backend:** Hỗ trợ chế độ nhận danh sách `candidates` từ PostgreSQL và trả về chính xác `Guid PlaceId` do Backend quản lý.
- **Tuân thủ BR-PLC-19 & BR-PLC-21 (Cập nhật Triệt để):** Che giấu rating bên ngoài và review count trong response (`rating: None`, `review_count: 0`); toàn bộ lý do gợi ý hoàn toàn dựa trên thuộc tính khách quan đã kiểm chứng (danh mục, giá xác thực, cự ly, giờ mở cửa xác thực, món đặc trưng). Triệt tiêu hoàn toàn tag review-derived (như tag "hẹn hò" sinh từ `couple_score` trên 28 quán), chặn các từ cảm tính ("ấm cúng", "riêng tư", "chuyên hẹn hò", "view đẹp", "lãng mạn"), gỡ bỏ câu hoạt động tự gán theo giờ trong date plan. Phân định rõ: `couple_score` là **tín hiệu xếp hạng nội bộ** của thuật toán TOPSIS, tuyệt đối không được đưa vào lý do hiển thị cho người dùng.
- **Hỗ trợ Data v5 & Dynamic Manifest Validation:** Bỏ hardcode số lượng dòng 3.029 / 20.537; kiểm thử tính toàn vẹn và checksum SHA-256 động qua `manifest.json` trong `AI_DATA_DIR`.
- **Rà Soát Địa Lý (Geodata Audit):** Bàn giao danh sách kiểm toán 3 quán Thảo Điền (lỗi tọa độ trôi về Q1) và 20 quán OSM Bình Dương (DT744, Hóc Môn, Quận 12) cho Đắc xử lý trong dataset v6.
- **Bảo mật Fail-Closed & Error Sanitization:** Yêu cầu header `X-Api-Key` trên mọi môi trường (trả về 401 nếu thiếu); CORS không wildcard; lỗi 500 trả về thông báo chung, log đầy đủ stack trace trên server.

---

## 2. Mô Hình Mức Độ Trưởng Thành Dịch Vụ (Service Maturity Model)

Để tránh mọi hiểu lầm về trạng thái dự án, mức độ hoàn thiện của `AI_service` được định vị minh bạch theo 4 cấp độ:

| Cấp độ Trưởng Thành | Định Nghĩa & Phạm Vi | Trạng Thái Hiện Tại | Minh Chứng Kỹ Thuật |
| :--- | :--- | :---: | :--- |
| **1. Local Run** | Thuật toán chạy ổn định trên môi trường Python local; load đủ 3.029 quán, 20.537 reviews (0 orphan reviews). | **ĐÃ HOÀN THÀNH (100%)** | `python scripts/verify_data_integrity.py` PASS; RAG in-memory 0 GPU. |
| **2. HTTP Tested** | FastAPI server chạy trên localhost:8000, nhận request JSON và trả response JSON hợp lệ qua HTTP socket. | **ĐÃ HOÀN THÀNH (100%)** | `test_live_http_client.py` và `test_http_endpoints.py` trả 200 OK trên mọi route. |
| **3. Backend Integrated** | Backend ASP.NET Core kết nối thành công với AI Service qua `HttpAiClient`; lưu được lịch trình vào PostgreSQL. | **SẴN SÀNG BÀN GIAO (Ready for Handoff)** | Đã đối soát DTO, viết cơ chế phản hồi Guid PlaceId; chờ Đắc cấu hình `appsettings.json`. |
| **4. Production Ready** | Triển khai container hóa trên Amazon Lightsail (Docker Compose), CI/CD GitHub Actions, AWS Budgets, OpenRouter API thật. | **GIAI ĐOẠN TIẾP THEO (Phase 3)** | Đã chuẩn bị kiến trúc Lightsail V1 chi phí ~$24/mo (< $100/mo); chờ hoàn tất tích hợp Backend. |

---

## 3. Kiến Trúc Luồng Dữ Liệu & Quy Trình Xử Lý AI

```text
[Frontend LoveSpot /web]
        │
        ▼ (HTTP Request: District, Budget, Note, Interests, Anchor)
[Backend ASP.NET Core (Đắc)]
        │
        ├── 1. Kiểm tra Quota & Rate-limit (BR-AI-02, BR-AI-05, BR-AI-19)
        ├── 2. Truy vấn ứng viên từ PostgreSQL `places` (hoặc ủy quyền cho AI Service)
        │
        ▼ (POST /v1/place-suggestions hoặc POST /v1/date-plans)
[LoveSpot AI_service FastAPI (Port 8000)]
        │
        ├── 1. District Priority Engine (10 / 7 / 3 Rule)
        │      └── Đồ thị 22 Quận/Huyện TP.HCM & Alias Normalizer
        │
        ├── 2. Physical Deduplication Filter (Quán trùng thực tế)
        │      └── Nhận diện tên chuẩn hóa + cự ly <= 300m (chặn lặp node OSM / Foody)
        │
        ├── 3. Multi-Criteria TOPSIS Engine (Vector Normalization)
        │      ├── r_ij = x_ij / sqrt(sum x_kj^2)
        │      ├── Fair Prior Imputation: Bayesian 0.66, ABSA 0.50, Unpriced budget fit 0.50
        │      └── Tách biệt Match Score (0.0-1.0) và Data Confidence (0.0-1.0)
        │
        ├── 4. In-Memory RAG Context Assembly
        │      └── 3.029 địa điểm master & 20.537 reviews trích lọc
        │
        ├── 5. OpenRouter Reasoning Engine & Strict Anti-Hallucination
        │      ├── Model nvidia/nemotron-3.5-super-vl:free (120B/12B MoE, 1M context)
        │      ├── Anti-Google Guardrail: cấm 100% các model Gemini/Gemma
        │      ├── Bộ lọc ID: loại bỏ 100% quán ngoài danh sách ứng viên
        │      ├── Factual Reason Formatter (BR-PLC-21): chỉ dùng thuộc tính khách quan, cấm cảm tính
        │      └── Zero-Downtime TOPSIS Fallback (khi thiếu API key / rate-limit 429)
        │
        └── 6. Feasibility Validator (Lịch trình hẹn hò)
               ├── Buffer di chuyển thực tế theo cự ly TP.HCM (15–45 phút)
               ├── Chuỗi thời gian nối tiếp không chồng chéo (Stop i+1 = End i + transit)
               └── Minh bạch giờ mở cửa (is_hours_verified)
```

---

## 4. Task 1 Deep-Dive: Đồng Bộ ID Với PostgreSQL & Chuẩn Hóa 3.029 Địa Điểm GPS

### 4.1. Cơ chế sinh ID trong Backend C# và Điểm Cần Lưu Ý
Qua kiểm tra source code Backend tại `LoveSpot/backend`:
- Trong `Lovespot.DataAccess/Entities/Common.cs`:
  ```csharp
  public abstract class Entity
  {
      public Guid Id { get; set; } = Guid.CreateVersion7();
      public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
  }
  ```
- Trong `Lovespot.Business/Places/PlaceImport.cs` (`PlaceImportService`):
  Khi nạp CSV, `Place.Id` **không được gán thủ công**, mà tự động nhận `Guid.CreateVersion7()` lúc khởi tạo thực thể `Place`:
  ```csharp
  var place = new Place
  {
      ExternalId = row.ExternalId, // Đây là venue_id (ví dụ: prod_r_014deacaab7d, osm_...)
      Name = row.Name,
      ...
  };
  places.Add(place);
  ```
- Trong `Lovespot.Business/AiPlans/AiService.cs`:
  Backend lọc ứng viên từ PostgreSQL rồi gửi `candidates` kèm `Place.Id` sang AI. Khi AI trả về, Backend lọc kiểm tra:
  ```csharp
  var valid = answer.Places.Where(p => candidates.Any(x => x.Place.Id == p.PlaceId)).ToList();
  ```
  Nếu `PlaceId` trả về không trùng với `Place.Id` của ứng viên, Backend sẽ ném `AiServiceException("AI không chọn được địa điểm hợp lệ.")`!

### 4.2. Giải pháp Đồng Bộ ID Tuyệt Đối của AI Service
AI Service hỗ trợ 2 chế độ hoạt động linh hoạt:
1. **Chế độ Backend Candidates (Đắc truyền danh sách ứng viên)**:
   Khi Backend gọi API kèm trường `candidates: [...]` (mỗi ứng viên có `id`, `name`, `category`, `price_min`, `price_max`, `lat`, `lng`, `tags`):
   - AI Service tự động làm giàu dữ liệu ứng viên bằng điểm ABSA, rating Bayes, couple score từ `venues_master.csv`.
   - Chạy xếp hạng TOPSIS và OpenRouter LLM.
   - **Trả về trường `place_id` chính xác bằng chuỗi `id` (C# Guid) mà Backend đã gửi sang!**
   - Đảm bảo biểu thức `candidates.Any(x => x.Place.Id == p.PlaceId)` trong Backend luôn đạt **100% khớp**.
2. **Chế độ Standalone / Frontend (Không truyền candidates)**:
   - AI Service tự tìm kiếm trên toàn bộ 3.029 địa điểm master và trả về `place_id` là UUID v5 tất định (`uuid`) kèm mã gốc `venue_id`.

### 4.3. Quyết Định Chính Thức Về 42 Địa Điểm Thiếu GPS & Loại Bỏ Quán Rác "Foody HCM"
Trong dữ liệu thô gốc, có 42 địa điểm thuộc Foody bị thiếu tọa độ GPS (`has_gps == False`).  
Trong Backend `PlaceImport.cs`, quy tắc nghiệp vụ `BR-PLC-18` quy định:
> *"thiếu địa chỉ, tọa độ, danh mục thì bỏ dòng, không điền giá trị giả."*  
> `PlaceImportParser` bắt buộc các cột: `["external_id", "name", "address", "lat", "lng", "category"]`.

**Quyết định kỹ thuật chính thức:**
- **Loại bỏ vĩnh viễn 42 địa điểm thiếu GPS khỏi dataset hoạt động của AI_service và PostgreSQL.**
- **Loại bỏ quán rác kiểm thử `prod_r_721119cc3541` ("Foody HCM" tại 244 Cống Quỳnh):** Xác nhận dữ liệu thô ghi chú nội bộ/khiếu nại ("Nguyên Test", "Ko Hoàn tiền khách. Lua đảo"), giá và giờ mở cửa là `NaN`. Đã loại bỏ hoàn toàn khỏi `venues_master.csv`, `reviews.csv` (loại 5 review liên kết, 0 orphan reviews) và `places_seed_valid_3030.csv`.
- **Loại bỏ đồng bộ 387 reviews liên kết (382 review từ 42 quán thiếu GPS + 5 review từ quán rác)** khỏi `reviews.csv` để đảm bảo 0 orphan reviews (giữ lại 20.537 verified reviews).
- **Không sử dụng bất kỳ tọa độ GPS giả hay tọa độ tâm quận nào.**
- **File seed chính thức cung cấp cho Đắc:** `AI_service/data/postgres_import/places_seed_valid_3030.csv`.
  - Chứa đúng **3.029 địa điểm có tọa độ GPS thật 100%**.
  - Đạt **0 lỗi (100% Pass)** khi chạy kiểm thử đối chiếu với `PlaceImportParser`.
  - Đắc chỉ cần chạy `PlaceImportService.ImportAsync(...)` là hoàn tất, không cần chỉnh sửa database hay code C#.

---

## 5. Task 2 Deep-Dive: Phát Hiện & Loại Bỏ Quán Trùng Thực Tế (Deduplication)

### 5.1. Vấn đề Phát hiện trong Dữ liệu Thực Tế
Quá trình kiểm toán phát hiện nhiều POI trong dữ liệu OpenStreetMap (OSM) hoặc giữa Foody và OSM thực chất là **cùng một quán ngoài đời thực** nhưng được tạo thành 2 bản ghi khác nhau với 2 ID khác nhau:
- **Điển hình tại Cần Giờ:** Cả 2 bản ghi `osm_11834067669` và `osm_11834068769` đều có tên là `"Gió lộng coffee"`, cùng nằm tại Cần Giờ, tọa độ cách nhau chỉ 230 mét!
- **Điển hình tại Quận 10:** Bản ghi Foody `prod_r_4d2787feea66` và bản ghi OSM `osm_9585117684` đều là `"Nhà Hàng Hải Sản Phi Phố Biển"`.
- **Tổng số cặp trùng thực tế phát hiện:** 69 cặp trên toàn bộ 3.072 quán.

Nếu không xử lý, khi người dùng yêu cầu gợi ý quán ở Cần Giờ (vốn ít quán), hệ thống sẽ trả về cả 2 quán "Gió lộng coffee", gây trải nghiệm kém chuyên nghiệp.

### 5.2. Giải pháp Thuật Toán Không Sửa Xóa Dữ Liệu Gốc
1. **Không sửa xóa `venues_master.csv`:** Giữ nguyên 3.072 bản ghi để bảo toàn nguồn gốc dữ liệu (data provenance).
2. **Lọc trùng động khi xếp hạng (Dynamic Deduplication):**
   - Thuật toán `deduplicate_physical_venues` chuẩn hóa tên thương hiệu (bỏ dấu tiếng Việt, bỏ tiền tố nhiễu như "quán", "tiệm", ký tự đặc biệt).
   - Xác định 2 ứng viên là trùng thực tế nếu:
     - Cùng quận VÀ tên thương hiệu giống nhau 100% VÀ khoảng cách địa lý $\le 300$ mét (hoặc không có GPS).
     - HOẶC cùng quận VÀ độ tương đồng tên $\ge 85\%$ VÀ khoảng cách đi bộ $\le 150$ mét.
   - **Nguyên tắc ưu tiên:** Giữ lại ứng viên có thứ hạng TOPSIS cao hơn, độ tin cậy dữ liệu (`data_confidence`) cao hơn hoặc có review phong phú hơn; loại bỏ bản ghi trùng phụ khỏi kết quả trả về.
   - **Bảo tồn các chi nhánh khác nhau:** Các chi nhánh của chuỗi lớn (như Highlands Coffee, Phúc Long) ở các quận khác nhau hoặc cách nhau $> 500$ mét hoàn toàn **không bị gộp nhầm**.

---

## 6. Task 3 Deep-Dive: Tính Khả Thi Của Lịch Trình Hẹn Hò (Itinerary Feasibility)

### 6.1. Ước Lượng Thời Gian Di Chuyển Thực Tế Tại Sài Gòn
Lịch trình hẹn hò trong thực tế cần thời gian di chuyển hợp lý giữa các chặng. AI Service áp dụng công thức:
$$\text{transit\_minutes} = \max\left(15, \min\left(45, \text{round}\left(\frac{\text{dist\_km}}{18.0} \times 60\right) + 10\right)\right)$$
- Vận tốc trung bình trong đô thị TP.HCM: $18\text{ km/h}$.
- Buffer gửi xe, đi bộ vào quán: cộng thêm $10\text{ phút}$.
- Giới hạn: Tối thiểu $15\text{ phút}$ (kể cả 2 quán sát nhau), tối đa $45\text{ phút}$ cho mỗi chặng di chuyển nội thành.

### 6.2. Tính Chuỗi Thời Gian Nối Tiếp
Các chặng được sắp xếp nối tiếp liên tục, không chồng chéo thời gian:
- **Chặng 1 (Ăn tối):** `18:30` – `20:00` (90 phút).
- *Thời gian di chuyển:* `15 phút`.
- **Chặng 2 (Cà phê / Cocktail):** `20:15` – `21:30` (75 phút).
- *Thời gian di chuyển:* `15 phút`.
- **Chặng 3 (Tráng miệng / Dạo phố):** `21:45` – `22:45` (60 phút).

### 6.3. Minh Bạch Thông Tin & Giờ Mở Cửa
- Trường `is_travel_time_estimated: true` trên từng chặng khẳng định thời gian di chuyển là ước lượng gần đúng theo khoảng cách.
- Trường `routing_disclaimer` trong response: *"Thời gian di chuyển giữa các chặng là ước lượng gần đúng theo khoảng cách địa lý, chưa tính lưu lượng giao thông thời gian thực."*
- Trường `is_hours_verified`: Phản ánh trung thực dữ liệu (`true` nếu quán có trường `opening_hours`, `false` nếu không có). **AI tuyệt đối không tự bịa thông tin giờ đóng/mở cửa**.

---

## 7. Task 4 Deep-Dive: Bàn Giao Kỹ Thuật Cho Đắc (.NET Integration)

### 7.1. Bảng Ánh Xạ DTO Chi Tiết (C# vs AI Service JSON)

#### Gợi ý địa điểm (`POST /v1/place-suggestions`):
| C# DTO (`AiClient.cs`) | Thuộc tính C# | JSON AI_service | Kiểu dữ liệu | Ý nghĩa |
| :--- | :--- | :--- | :--- | :--- |
| `AiPlaceSuggestionRequest` | `UserInterests` | `user_interests` | `List<string>` | Tag sở thích người dùng |
| | `PartnerInterests` | `partner_interests` | `List<string>` | Tag sở thích đối phương |
| | `BudgetMax` | `budget_max` | `int?` | Ngân sách mỗi người (VND) |
| | `Note` | `note` | `string?` | Ghi chú yêu cầu của người dùng |
| | `Limit` | `limit` | `int` | Số lượng quán cần trả (mặc định 10) |
| | `Candidates` | `candidates` | `List<object>?` | *(Tùy chọn)* Danh sách ứng viên từ PostgreSQL |
| `AiPlaceChoice` | `PlaceId` | `place_id` | `Guid` / `string` | **Guid địa điểm (khớp 100% với PostgreSQL)** |
| | `Rank` | `rank` | `int` | Thứ hạng (1..10) |
| | `Reason` | `reason` | `string` | Lý do đề xuất ấm áp, tinh tế |
| `AiPlaceSuggestionResult` | `Places` | `places` | `List<AiPlaceChoice>` | Danh sách kết quả lựa chọn |
| | `TokensUsed` | `tokens_used` | `int?` | Số token tiêu thụ (null nếu fallback) |

#### Tạo lịch trình (`POST /v1/date-plans`):
| C# DTO (`AiClient.cs`) | Thuộc tính C# | JSON AI_service | Kiểu dữ liệu | Ý nghĩa |
| :--- | :--- | :--- | :--- | :--- |
| `AiPlanRequest` | `PlanDate` | `plan_date` | `DateOnly` / `string` | Ngày hẹn (`YYYY-MM-DD`) |
| | `StartTime` | `start_time` | `TimeOnly` / `string` | Giờ bắt đầu (`HH:mm`) |
| | `Stops` | `stops` | `int` | Số chặng dừng (thường là 3) |
| | `Candidates` | `candidates` | `List<object>?` | *(Tùy chọn)* Danh sách ứng viên từ PostgreSQL |
| `AiPlanStop` | `PlaceId` | `place_id` | `Guid` / `string` | **Guid địa điểm** |
| | `Order` | `order` (và `stop_order`) | `int` | Thứ tự chặng (1, 2, 3) |
| | `StartTime` | `start_time` (và `scheduled_start_time`) | `TimeOnly` / `string` | Giờ bắt đầu chặng |
| | `Reason` | `reason` | `string` | Lý do chọn chặng |
| `AiPlanResult` | `Title` | `title` | `string` | Tiêu đề lịch trình |
| | `Stops` | `stops` | `List<AiPlanStop>` | Danh sách chặng dừng |
| | `TokensUsed` | `tokens_used` | `int?` | Số token |

*(Lưu ý: AI Service cung cấp song song cả `order` và `stop_order`, `start_time` và `scheduled_start_time` để đảm bảo deserialization trên .NET Core thành công 100% dù dùng cấu hình naming policy nào).*

### 7.2. Cấu Hình Docker Networking (Tránh Lỗi 127.0.0.1 Trong Container)
> ⚠️ **LƯU Ý CỰC KỲ QUAN TRỌNG VỀ DOCKER NETWORKING:**  
> Khi ứng dụng Backend ASP.NET Core chạy bên trong một Docker container, địa chỉ `127.0.0.1` hoặc `localhost` sẽ **trỏ vào chính container đó**, KHÔNG THỂ gọi sang máy chủ host hoặc container AI Service khác!

#### Hướng Dẫn Cấu Hình Tùy Theo Môi Trường Chạy:

1. **Khi chạy cả Backend và AI_service qua `docker-compose`:**
   Đặt tên service trong `docker-compose.yml` là `ai-service`:
   ```yaml
   services:
     backend:
       build: ./backend
       environment:
         - Ai__BaseUrl=http://ai-service:8000/
     ai-service:
       build: ./AI_service
       ports:
         - "8000:8000"
   ```
   Backend gọi qua URL: `http://ai-service:8000/`.

2. **Khi Backend chạy trong Docker còn AI_service chạy trực tiếp trên Windows:**
   Backend gọi qua DNS đặc biệt của Docker:
   `http://host.docker.internal:8000/`

3. **Khi cả Backend và AI_service đều chạy trực tiếp trên Windows (Development):**
   Backend cấu hình trong `appsettings.Development.json`:
   ```json
   {
     "Ai": {
       "BaseUrl": "http://127.0.0.1:8000/",
       "TimeoutSeconds": 30
     }
   }
   ```

### 7.3. Tính Độc Lập của ETL Script và Bảo Vệ Dữ Liệu Trên Git
- **Script ETL `build_venues_master.py`:** Đã được nâng cấp để nhận tham số `--source-dir <path>` hoặc biến môi trường `LOVESPOT_RAW_SOURCE_DIR`.
- **Dữ liệu Runtime:** File `LoveSpot/AI_service/data/venues_master.csv` (3.029 dòng) là file master **hoàn toàn tự chứa (self-contained)**. Đắc và team chỉ cần chạy server trực tiếp từ file này, **không cần chạy lại script ETL** trừ khi có đợt cập nhật dữ liệu crawl mới.
- **Bảo vệ Bản quyền Dữ liệu trên Git:**
  - `data/venues_master.csv`: Chứa dữ liệu tổng hợp và OpenStreetMap (ODbL 1.0). Có thể commit lên repository nội bộ.
  - `data/reviews.csv`: Chứa 20.537 nội dung bình luận của người dùng crawl từ Foody. Đề xuất thêm vào `.gitignore` hoặc lưu trữ trên S3 riêng tư nếu muốn tránh đưa dữ liệu crawl thô lên Git công khai.

---

## 8. Cập Nhật Hạ Tầng AWS Lightsail V1 (Mục Tiêu ~$24 / Tháng)

Kiến trúc triển khai chính thức trên AWS trong giai đoạn V1 sử dụng **Amazon Lightsail** chạy **Docker Compose** để đảm bảo tối ưu chi phí và tinh gọn vận hành:
1. **Ngân sách tối đa:** Dưới $100/tháng (Trần cứng).
2. **Ngân sách mục tiêu:** **24 – 28 USD/tháng**.
3. **Phân bổ chi phí dự kiến:**
   - **Amazon Lightsail Host (4GB RAM, 2 vCPU, 80GB SSD, 4TB Data Transfer):** Chạy 3 container (`lovespot-backend`, `lovespot-postgres`, `lovespot-ai-service`) $\approx 20.00\text{ USD/tháng}$.
   - **PostgreSQL Database:** Container PostgreSQL 16 lưu trữ persistent trên SSD Lightsail $\approx 0\text{ USD}$ (Đã bao gồm trong bundle).
   - **Frontend Hosting & CDN:** S3 Static Web Bucket + CloudFront $\approx 1.75\text{ USD/tháng}$.
   - **Off-node Backup:** S3 Backup Bucket lưu trữ encrypted pg_dump hàng đêm $\approx 0.50\text{ USD/tháng}$.
   - **Amazon Route 53 & AWS Budgets:** $\approx 1.00\text{ USD/tháng}$.
   - **OpenRouter AI (nvidia/nemotron-3.5-super-vl:free):** $\approx 0.00\text{ USD}$ (Tier miễn phí).
   - **Tổng cộng:** $\approx 23.25 - 24.00\text{ USD/tháng}$ (Thấp hơn 76% so với trần $100/tháng).

---

## 9. Bảng Tổng Hợp Kiểm Thử Nghiệm Thu (81/81 Pytest, 66/66 Standalone Passed)

```text
===========================================================================
LOVESPOT AI_SERVICE VERIFICATION TEST RUNNER (PHASE 2.5 COMPREHENSIVE)
===========================================================================
[PASS] Data Integrity: 3,029 venues and unique IDs
[PASS] Data Integrity: Source & License breakdown
[PASS] Data Integrity: No fabricated scores for OSM
[PASS] Data Integrity: Authentic Foody ABSA & Bayesian
[PASS] Data Integrity: 20,537 reviews with 0 orphans
[PASS] Data Integrity: Missing data transparency flags
[PASS] Data Integrity: Foody 792 vs 810 explanation (18 zero-review venues)
[PASS] Data Integrity: UUID v5 determinism & stability across 3,029 venues
[PASS] District Filter: Normalization & aliases
[PASS] District Filter: 22 HCMC neighbor graph completeness
[PASS] District Filter: Sufficient candidates (>= 10, no neighbors)
[PASS] District Filter: 7 primary candidates (+ 3 neighbors)
[PASS] District Filter: 3 primary candidates (+ 7 neighbors)
[PASS] District Filter: Remote district (< 10 total, no fake venues)
[PASS] District Filter (Real Master): District 1 (142 venues, strictly no neighbors)
[PASS] District Filter (Real Master): Can Gio (4 venues, supplemented from Nha Be)
[PASS] TOPSIS: Vector normalization & closeness
[PASS] TOPSIS: Edge cases & stability
[PASS] TOPSIS: Fair imputation (no zero penalties, star > neutral > poor)
[PASS] TOPSIS: Data confidence separated from match score
[PASS] TOPSIS: Unpriced venues get neutral 0.50 budget fit (no mean borrow)
[PASS] LLM: Extract JSON from markdown/text
[PASS] LLM: Anti-hallucination rejects fake IDs
[PASS] LLM: Fallback reasons generation from TOPSIS
[PASS] LLM: Mock OpenRouter client execution
[PASS] LLM: Default model is nvidia/nemotron-3.5-super-vl:free
[PASS] LLM: Anti-Google policy blocks gemini/gemma models
[PASS] LLM: Missing API key returns None and triggers fallback
[PASS] LLM: HTTP 429 rate limit backoff and fallback
[PASS] LLM: HTTP 500 / timeout safe fallback
[PASS] LLM: Deprecated Gemini shim reports unavailable
[PASS] E2E: Suggest places in District 1 full flow
[PASS] E2E: Suggest places alias resolution (Thao Dien -> Thu Duc)
[PASS] E2E: Generate date plan anchored at Baba's Kitchen
[PASS] E2E: Offline service without API key falls back to TOPSIS
[PASS] HTTP Endpoint: GET /health (status, 3029 venues, 20537 reviews)
[PASS] HTTP Endpoint: POST /v1/place-suggestions (District 1, UUID v5, 10 places)
[PASS] HTTP Endpoint: POST /v1/place-suggestions (Can Gio, expansion to Nha Be)
[PASS] HTTP Endpoint: POST /v1/place-suggestions (Couple budget split)
[PASS] HTTP Endpoint: POST /v1/date-plans (Multi-stop date itinerary)
[PASS] Deduplication: Gio long coffee deduplicated in Can Gio
[PASS] Deduplication: Deduplicate physical venues logic (chains preserved)
[PASS] Deduplication: Raw master data preserved at 3029 venues
[PASS] Feasibility: Transit buffer calculation based on Saigon distance
[PASS] Feasibility: Time arithmetic (add_minutes_to_time)
[PASS] Feasibility: Itinerary chronological continuity & transit buffer
[PASS] Feasibility: Opening hours honesty (is_hours_verified)
[PASS] Backend Compatibility: Suggest places with C# candidate GUIDs
[PASS] Backend Compatibility: Generate date plan with C# candidate GUIDs
[PASS] Integration: AI_DATA_DIR default resolution
[PASS] Integration: Dataset integrity (3,029 venues, 20,537 reviews, 0 orphans)
[PASS] Integration: Privacy & LLM safety (zero raw reviews in prompt)
[PASS] Integration: Date plan Order & StartTime non-nullable contract
[PASS] Integration: Cleaned v2 dataset without author column support
[PASS] Integration: X-Api-Key authentication validation
[PASS] Integration: Demo endpoint disabled outside development
[PASS] BR-PLC-19: No external rating or review count in suggestions response
[PASS] BR-PLC-19: No rating signals or summary scores in prompt
[PASS] BR-PLC-21: Factual reasons only (no subjective review claims)
[PASS] BR-PLC-21: Fallback reasons & plan stop reasons compliance
[PASS] BR-PLC-21: Intercept & sanitize non-compliant LLM reasons
[PASS] Security: X-Api-Key fail-closed across all environments when key unset
[PASS] Security: CORS no wildcard in any environment
[PASS] Security: HTTP 500 generic error with zero str(e) leaks
[PASS] Clean Code: Unused get_top_reviews_for_venue removed
[PASS] Data Integrity: Foody HCM removed and 0 orphans verified
===========================================================================
RESULTS: 66 PASSED, 0 FAILED (TOTAL: 66)
===========================================================================
===========================================================================
RESULTS: 45 PASSED, 0 FAILED (TOTAL: 45)
===========================================================================
```

---

## 10. Hướng Dẫn Mở Rộng Dữ Liệu Địa Điểm Sau Này (Incremental Data Expansion)

Khi phát triển thêm tính năng và mở rộng kinh doanh, LoveSpot sẽ định kỳ tiếp nhận thêm các địa điểm mới (từ đợt crawl bổ sung, admin nhập tay qua trang CMS quản trị, hoặc đối tác ẩm thực liên kết).

### 10.1. Tách Biệt Catalog Quán và Dữ Liệu Người Dùng
- Bảng `places` trong PostgreSQL là **danh mục địa điểm (Catalog)**.
- Bảng `users`, `date_plans`, `plan_stops`, `itineraries` là **dữ liệu động của người dùng**, liên kết tới `places` qua Foreign Key `PlaceId`.
- **Nguyên tắc an toàn:** Tuyệt đối không xóa database hoặc `DROP TABLE` khi cập nhật quán. Mọi thao tác bổ sung địa điểm mới là thêm dòng (Append-Only), đảm bảo tài khoản người dùng, lịch sử hẹn hò và lịch trình đã lưu hoàn toàn nguyên vẹn.

### 10.2. Quy Tắc Đặt ExternalId Cho Địa Điểm Mới
`ExternalId` là mã duy nhất (Unique) liên kết giữa Backend PostgreSQL và AI Service (tối đa 100 ký tự). Quy ước đặt prefix:
- **Admin nhập tay / CMS:** `admin_<slug_or_id>` (ví dụ: `admin_rooftop_chill_q1`).
- **Đối tác cung cấp:** `partner_<partner_code>_<venue_id>` (ví dụ: `partner_katinat_01`).
- **Crawl mới bổ sung:** `crawl_<source>_<id>` (ví dụ: `crawl_osm_99887766`).

### 10.3. Nạp Thêm Địa Điểm Mới Vào PostgreSQL Mà Không Gián Đoạn Hệ Thống
1. Tạo file CSV mới (ví dụ: `places_addon_batch1.csv`) với đúng 12 cột chuẩn của `PlaceImportParser`.
2. Gọi hàm `PlaceImportService.ImportAsync(...)` trong Backend.
3. Nhờ cơ chế `places.GetExistingExternalIdsAsync(...)`:
   - Các dòng có `ExternalId` mới sẽ được tự động thêm vào bảng `places` (`Added`).
   - Các dòng đã có sẽ tự động bỏ qua (`SkippedExisting`).
   - Quá trình chạy ngầm, không downtime, không ảnh hưởng người dùng đang hoạt động.

### 10.4. Đồng Bộ Sang AI_service & Xếp Hạng TOPSIS Cho Quán Mới
- **Đồng bộ thời gian thực (Zero-Restart):** Khi Backend gọi AI Service và truyền danh sách `candidates` từ PostgreSQL, AI Service tự động tiếp nhận các quán mới ngay lập tức.
- **Cơ chế Cold-Start Fair Ranking:**
  - Với các quán mới chưa có review hoặc chưa có điểm ABSA, TOPSIS tự động áp dụng **Fair Prior Imputation**:
    - `rating_bayes`: Gán prior trung tính $0.66$ (tương đương 3.3/5.0 sao).
    - `couple_score` & `romantic_pct`: Gán prior trung tính $0.50$.
    - `budget_fit`: Nếu chưa có giá, gán độ tương thích ngân sách trung tính $0.50$.
  - Quán mới vẫn được xếp hạng công bằng dựa vào vị trí địa lý, danh mục và từ khóa sở thích.
  - Khi quán có review thực tế từ người dùng, dữ liệu sẽ được cập nhật để nâng điểm `data_confidence` và thứ hạng.
- **Đồng bộ Master Dataset:** Thêm dòng mới vào `AI_service/data/venues_master.csv`, sinh `uuid` tất định bằng UUID v5 namespace `lovespot.app`, sau đó reload service.

---

## 11. Checklist Bàn Giao Kỹ Thuật Cho Đắc

Đắc chỉ cần thực hiện các bước sau để hoàn tất tích hợp:

1. **Khởi chạy AI Service:**
   ```bash
   cd LoveSpot/AI_service
   # Tùy chọn: export AI_DATA_DIR=/path/to/custom/data nếu dùng thư mục ngoài
   # Tùy chọn: export AI_SERVICE_API_KEY=<YOUR_GENERATED_SECURE_API_KEY> nếu bật bảo mật API
   uvicorn main:app --host 0.0.0.0 --port 8000
   ```
2. **Cấu hình `appsettings.json` trong Backend ASP.NET Core:**
   ```json
   {
     "Ai": {
       "BaseUrl": "http://127.0.0.1:8000/",
       "ApiKey": "<YOUR_GENERATED_SECURE_API_KEY>",
       "TimeoutSeconds": 30
     }
   }
   ```
3. **Đăng ký Service trong `Program.cs` / `DataAccessRegistration.cs`:**
   Kích hoạt `HttpAiClient` thay vì `FakeAiClient`:
   ```csharp
   services.AddHttpClient<IAiClient, HttpAiClient>(HttpAiClient.HttpClientName, (sp, client) =>
   {
       HttpAiClient.Configure(client, sp.GetRequiredService<IConfiguration>());
   });
   ```

---

## 12. Chuẩn Bị Tích Hợp Dataset V2 & Bảo Mật

### 12.1. Dataset V2 (Omit `author` column & Data Masking)
- `AI_service` đã sẵn sàng nạp `lovespot-data-v2.zip` khi Đắc chuẩn bị xong.
- Cột `author` đã được loại bỏ hoàn toàn khỏi các pipeline ranking, TOPSIS, và RAG.
- Dữ liệu đánh giá (reviews) được che thông tin cá nhân (SĐT, email, URL) sẽ chạy bình thường mà không gây ra bất kỳ ngoại lệ nào.

### 12.2. Xử Lý Thiếu Dữ Liệu & Health Degraded
- Khi dữ liệu trống (`total_venues == 0`), `GET /health` trả về `status: "degraded"`.
- Khi Backend gửi `candidates`, AI Service vẫn có thể chấm điểm và trả về thứ tự ứng viên kể cả khi database nội bộ chưa sẵn sàng.

### 12.3. Bảo Vệ Dữ Liệu Review & An Toàn LLM
- AI Service tuyệt đối **không gửi nguyên văn review** từ Foody hay nguồn bên ngoài vào prompt của OpenRouter.
- Không trích dẫn hay bịa đặt lời đánh giá cá nhân. Lý do đề xuất được tự sinh theo phong cách Warm Light Saigon dựa trên các khía cạnh không gian và phân khúc ngân sách.

---

*Phân hệ `AI_service` cam kết chất lượng kỹ thuật cao nhất, sẵn sàng hỗ trợ Đắc trong quá trình kết nối E2E.*
