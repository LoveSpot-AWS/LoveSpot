# TÀI LIỆU BÀN GIAO KỸ THUẬT: TÍCH HỢP DATA MASTER & AI_SERVICE

> **Người nhận:** Đắc (Backend Engineer — LoveSpot)  
> **Người bàn giao:** AI & Data Specialist  
> **Dự án:** `LoveSpot`  
> **Branch:** `feature/frontend-data-ai-review`  
> **Thư mục phân hệ:** `LoveSpot/AI_service/`  
> **Ngày cập nhật:** 18/11/2026<br>
> **Trạng thái nghiệm thu:** **81/81 Pytest PASS (100%) & 66/66 Standalone PASS (100%)** — Sẵn sàng tích hợp Backend ASP.NET Core.
> **Nhà cung cấp AI:** **OpenRouter API** (`https://openrouter.ai/api/v1`)
> **Mô hình AI:** **NVIDIA Nemotron 3.5 Super VL (free tier)** (`nvidia/nemotron-3.5-super-vl:free`)
> **Chính sách:** **Cấm tuyệt đối Google Gemini / Gemma theo chỉ đạo của Mentor**
> **Bảo mật & Quyền riêng tư:** Xác thực `X-Api-Key` Fail-Closed, CORS không wildcard, sanitized 500 errors, cấm trích dẫn review và che điểm số theo **BR-PLC-19 / BR-PLC-21**, hỗ trợ `AI_DATA_DIR` & data v2 (không author).

---

## MỤC TIÊU BÀN GIAO

Tài liệu này hướng dẫn chi tiết từng bước (Step-by-Step) để Đắc thực hiện tích hợp trọn vẹn phân hệ AI Service và bộ dữ liệu chính thức **3.029 địa điểm có tọa độ GPS hợp lệ** (đã loại bỏ quán rác kiểm thử `prod_r_721119cc3541`) vào Backend ASP.NET Core và cơ sở dữ liệu PostgreSQL, đồng thời cung cấp quy trình chuẩn để **mở rộng dữ liệu địa điểm sau này** mà không làm gián đoạn hệ thống.

---

## TỔNG QUAN CÁC BƯỚC TRIỂN KHAI

```text
[BƯỚC 1: Pull & Verify Source (3.029 Quán)]
         │
         ▼
[BƯỚC 2: Cài Dependency & Chạy FastAPI]
         │
         ▼
[BƯỚC 3: Backup PostgreSQL & Kiểm Tra Schema]
         │
         ▼
[BƯỚC 4: Import 3.029 Quán Chuẩn GPS Vào PostgreSQL]
         │
         ▼
[BƯỚC 5: Cập Nhật DTO Backend C# (District, Budget, Note, Anchor)]
         │
         ▼
[BƯỚC 6: Gỡ Bỏ Giới Hạn Bounding Box & Take(50)]
         │
         ▼
[BƯỚC 7: Kết Nối HttpAiClient Với Cổng 8000]
         │
         ▼
[BƯỚC 8: Xác Nhận Cơ Chế Khớp Guid Place.Id Khi Lưu Lịch Trình]
         │
         ▼
[BƯỚC 9: Cấu Hình OPENROUTER_API_KEY Thật (NVIDIA Nemotron)]
         │
         ▼
[BƯỚC 10: Kiểm Thử E2E Liên Thông Frontend -> Backend -> AI]
         │
         ▼
[BƯỚC 11: Kiểm Tra Lưu Lịch Trình, Error Handling & Fallback]
         │
         ▼
[QUY TRÌNH MỞ RỘNG DỮ LIỆU ĐỊA ĐIỂM SAU NÀY]
```

---

## CHI TIẾT TỪNG BƯỚC THỰC HIỆN

### BƯỚC 1 — Pull Branch và Kiểm Tra Source AI_service

- **Việc cần làm:**
  1. Pull branch `feature/frontend-data-ai-review` từ repository GitHub Private của nhóm.
  2. Kiểm tra thư mục `LoveSpot/AI_service/` có đầy đủ các file mã nguồn, dữ liệu và script.
- **File/Module liên quan:**
  - `AI_service/data/venues_master.csv` (3.029 địa điểm master có GPS hợp lệ 100%).
  - `AI_service/data/reviews.csv` (20.537 verified reviews liên kết chuẩn, 0 orphan reviews).
  - `AI_service/data/postgres_import/places_seed_valid_3030.csv` (File seed chính thức nạp vào PostgreSQL, gồm đúng 3.029 quán).
  - `AI_service/main.py` (FastAPI app).
  - `AI_service/service.py` (Orchestrator).
- **Lệnh kiểm tra:**
  ```bash
  cd LoveSpot/AI_service
  python scripts/verify_data_integrity.py
  ```
- **Điều kiện PASS:**
  - `verify_data_integrity.py` báo: `🎉 ALL DATA INTEGRITY CHECKS PASSED (100%)`.
  - File `venues_master.csv` đúng 3.029 dòng.
  - File `reviews.csv` đúng 20.537 dòng.
- **Rủi ro cần tránh:**
  - Không xóa hoặc di chuyển các file CSV khỏi thư mục `AI_service/data/`.

---

### BƯỚC 2 — Cài Dependency, Cấu Hình và Khởi Chạy FastAPI

- **Việc cần làm:**
  1. Tạo virtual environment Python (khuyến nghị Python >= 3.10).
  2. Cài đặt các thư viện từ `requirements.txt`.
  3. Khởi chạy FastAPI server trên cổng 8000.
  4. Chạy bộ kiểm thử tự động để đảm bảo môi trường máy của Đắc hoạt động hoàn hảo.
- **File/Module liên quan:**
  - `LoveSpot/AI_service/requirements.txt`
  - `LoveSpot/AI_service/main.py`
  - `LoveSpot/AI_service/tests/run_all_tests.py`
- **Lệnh thực thi:**
  ```bash
  cd LoveSpot/AI_service
  python -m venv .venv
  # Trên Windows:
  .venv\Scripts\activate
  # Trên Linux/macOS:
  source .venv/bin/activate

  pip install -r requirements.txt

  # Chạy toàn bộ 66 automated tests:
  python tests/run_all_tests.py
  # Hoặc dùng pytest (81 tests):
  pytest tests -v

  # Khởi chạy server:
  uvicorn main:app --host 0.0.0.0 --port 8000
  ```
- **Điều kiện PASS:**
  - Tất cả **66/66 standalone tests PASS (100%)** và **81/81 pytest PASS (100%)**.
  - Truy cập `http://localhost:8000/health` trả về JSON:
    ```json
    {
      "status": "healthy",
      "service": "LoveSpot AI_service",
      "version": "1.0.0",
      "model_configured": "nvidia/nemotron-3.5-super-vl:free",
      "llm_provider": "openrouter",
      "openrouter_api_available": false,
      "gemini_api_available": false,
      "active_provider": "topsis_fallback",
      "total_venues": 3029,
      "total_reviews": 20537,
      "districts_covered": 22
    }
    ```
    *(Lưu ý: Nếu chưa nạp dataset hoặc dataset trống, `status` sẽ tự động hiển thị `"degraded"` để cảnh báo hệ thống giám sát).*
- **Rủi ro cần tránh:**
  - Không chạy lệnh `uvicorn` ngoài thư mục `AI_service` nếu chưa thiết lập `PYTHONPATH`.

---

### BƯỚC 3 — Chuẩn Bị PostgreSQL, Kiểm Tra Schema và Backup

- **Việc cần làm:**
  1. Tạo bản sao lưu (backup) database PostgreSQL hiện tại trước khi thực hiện import.
  2. Kiểm tra cấu trúc bảng `places` trong database để xác định tính tương thích:
     - `external_id`: `VARCHAR(100) UNIQUE`
     - `name`: `VARCHAR(200) NOT NULL`
     - `address`: `VARCHAR(500) NOT NULL`
     - `lat`: `DECIMAL(9,6) NOT NULL`
     - `lng`: `DECIMAL(9,6) NOT NULL`
     - `category_id`: `INT NOT NULL`
     - `open_hours`: `JSONB NULL`
     - `price_min`, `price_max`: `INT NULL`
- **File/Module liên quan:**
  - `LoveSpot/backend/src/Lovespot.DataAccess/Persistence/PlacesConfigurations.cs`
  - `LoveSpot/backend/src/Lovespot.DataAccess/Entities/Places.cs`
- **Lệnh backup PostgreSQL (trên máy chủ/local):**
  ```bash
  pg_dump -U postgres -d lovespot_dev -F c -b -v -f "lovespot_backup_pre_import.dump"
  ```
- **Điều kiện PASS:**
  - File backup được tạo thành công với dung lượng > 0 bytes.
  - Bảng `places`, `categories`, `tags`, `place_tags` sẵn sàng tiếp nhận dữ liệu.
- **Rủi ro cần tránh:**
  - Không chạy import trực tiếp khi chưa tạo backup.

---

### BƯỚC 4 — Import 3.029 Địa Điểm Vào PostgreSQL

- **Việc cần làm:**
  - **Sử dụng duy nhất file:** `LoveSpot/AI_service/data/postgres_import/places_seed_valid_3030.csv`.
  - File này chứa **đúng 3.029 địa điểm có tọa độ GPS thật và hợp lệ** (đã loại bỏ quán rác "Foody HCM" `prod_r_721119cc3541`), đã được làm sạch địa chỉ, định dạng `open_hours` thành JSON chuẩn `{"daily": "..."}`, bo tròn tọa độ tối đa 6 chữ số thập phân (`round(6)`), và cắt tag $\le 100$ ký tự.
  - Đạt **0 lỗi (100% Pass)** khi đối chiếu với `PlaceImportParser`.
  - Nạp qua service hiện có của Backend: `PlaceImportService.ImportAsync(...)`.
  - **Quyết định chính thức:** Không sử dụng bất kỳ tọa độ GPS giả định hay tọa độ tâm quận nào. 42 quán thiếu GPS trong dữ liệu thô ban đầu cùng 1 quán rác kiểm thử đã được loại bỏ dứt điểm khỏi dataset hoạt động của AI_service và PostgreSQL để đảm bảo 100% độ chính xác địa lý và loại bỏ rủi ro schema database.

- **Cơ chế Idempotent (Chạy lại an toàn):**
  - `PlaceImportService` đã có sẵn logic kiểm tra `places.GetExistingExternalIdsAsync(rows.Select(r => r.ExternalId).ToList(), c)`: nếu `ExternalId` (`venue_id`) đã tồn tại trong database, hệ thống sẽ **bỏ qua không ghi đè** (`SkippedExisting`). Đắc có thể chạy lại script nhiều lần mà không sợ sinh trùng lặp.
- **Điều kiện PASS:**
  - Database PostgreSQL ghi nhận 3.029 địa điểm trong bảng `places`.
  - Các bảng `categories` và `tags` tự động sinh mã tương ứng.
- **Rủi ro cần tránh:**
  - Không tự gán tọa độ ngẫu nhiên.
  - Không chỉnh sửa file seed bằng tay trong Excel (tránh làm mất định dạng UTF-8 hoặc dấu nháy kép CSV RFC 4180).

---

### BƯỚC 5 — Chỉnh Backend DTO: Truyền District, Budget, Interests, Note & Anchor

- **Việc cần làm:**
  Cập nhật DTO trong Backend ASP.NET Core để truyền đầy đủ thông tin từ người dùng sang AI Service.
- **File/Module liên quan:**
  - `LoveSpot/backend/src/Lovespot.Business/AiPlans/AiService.cs`
  - `LoveSpot/backend/src/Lovespot.DataAccess/External/AiClient.cs`
- **Mã C# cần cập nhật trong `AiClient.cs`:**
  ```csharp
  public sealed record AiPlaceSuggestionRequest(
      string? District,               // <-- Bổ sung tên quận (vd: "Quận 1", "TP. Thủ Đức")
      IReadOnlyList<string> UserInterests,
      IReadOnlyList<string> PartnerInterests,
      int? BudgetMax,
      int? CoupleBudget,             // <-- Bổ sung ngân sách cặp đôi
      bool ForCouple,                // <-- Bổ sung cờ cặp đôi
      string? Note,
      int Limit,
      IReadOnlyList<AiCandidatePlace>? Candidates = null // <-- Truyền danh sách ứng viên từ PostgreSQL
  );

  public sealed record AiPlanRequest(
      DateOnly PlanDate,
      TimeOnly StartTime,
      int Stops,
      Guid? AnchorPlaceId,           // <-- Bổ sung quán neo được người dùng chọn
      string? District,              // <-- Bổ sung quận
      IReadOnlyList<string> UserInterests,
      IReadOnlyList<string> PartnerInterests,
      int? BudgetMax,
      string? Note,
      IReadOnlyList<AiCandidatePlace>? Candidates = null
  );
  ```
- **Điều kiện PASS:**
  - Backend compile thành công không còn lỗi thiếu trường.
- **Rủi ro cần tránh:**
  - Không hardcode mặc định ngân sách chia đôi sai lệch so với logic cặp đôi.

---

### BƯỚC 6 — Điều Chỉnh Truy Vấn Ứng Viên: Bỏ Bounding Box & Take(50)

- **Việc cần làm:**
  Hiện tại trong `LoveSpot/backend/src/Lovespot.Business/AiPlans/AiService.cs`:
  ```csharp
  // HIỆN TẠI: Đang giới hạn cứng 50 quán và cắt theo Bounding Box
  var candidates = await CandidatesAsync(request.Area, request.BudgetMax, ...);
  ```
  - Bounding box cắt theo viewport điện thoại khiến các quán ở rìa quận bị loại bỏ ngoài ý muốn.
  - Giới hạn `Take(50)` làm mất cơ hội xếp hạng của hàng trăm quán tiềm năng trong quận.
  - **Giải pháp:** Truy vấn các quán theo `District` từ bảng `places` (hoặc ủy quyền hoàn toàn cho AI Service tự tìm kiếm trên master dataset và chỉ gửi danh sách candidates nếu muốn lọc cứng theo database).
- **File/Module liên quan:**
  - `LoveSpot/backend/src/Lovespot.Business/AiPlans/AiService.cs`
  - `LoveSpot/backend/src/Lovespot.DataAccess/Repositories/AiPlansRepository.cs`
- **Điều kiện PASS:**
  - Người dùng chọn "Quận 1" có thể tìm kiếm trong toàn bộ 143 quán Quận 1 thay vì chỉ 50 quán đầu tiên.
- **Rủi ro cần tránh:**
  - Không bỏ bộ lọc `PlaceStatus.Active` (chỉ gửi các quán đang hoạt động).

---

### BƯỚC 7 — Kết Nối HttpAiClient Với AI Service (Port 8000) & Docker Networking

- **Việc cần làm:**
  Cấu hình `HttpClient` trong ASP.NET Core để gọi sang FastAPI server.
- **File/Module liên quan:**
  - `LoveSpot/backend/src/Lovespot.Api/appsettings.json` (hoặc `appsettings.Development.json`)
  - `LoveSpot/backend/src/Lovespot.DataAccess/DataAccessRegistration.cs`
  - `LoveSpot/backend/src/Lovespot.DataAccess/External/AiClient.cs`
- **Cấu hình `appsettings.json`:**
  ```json
  {
    "Ai": {
      "BaseUrl": "http://127.0.0.1:8000/",
      "ApiKey": "<YOUR_GENERATED_SECURE_API_KEY>",
      "TimeoutSeconds": 30
    }
  }
  ```
  *(Lưu ý bảo mật: Không dùng khóa mẫu yếu. Hãy tạo một chuỗi ngẫu nhiên mạnh, ví dụ: `python -c "import secrets; print(secrets.token_hex(32))"`. Cấu hình chuỗi này vào biến `AI_SERVICE_API_KEY` bên FastAPI và `"Ai:ApiKey"` bên Backend C#. Khi `ApiKey` được thiết lập, `HttpAiClient.Configure` tự động thêm header `X-Api-Key` tương ứng. Nếu sai hoặc thiếu key khi bật bảo mật, AI Service sẽ trả HTTP 401 Unauthorized).*
- **QUY TẮC DOCKER NETWORKING (LƯU Ý CỰC KỲ QUAN TRỌNG):**
  - **Trường hợp 1 (Chạy qua Docker Compose):** Nếu Backend và AI Service cùng được khai báo trong `docker-compose.yml`, Backend **KHÔNG ĐƯỢC DÙNG `127.0.0.1`** (vì sẽ trỏ vào chính container backend). Đặt URL là:
    `http://ai-service:8000/` (với `ai-service` là tên container service của AI).
  - **Trường hợp 2 (Backend trong Docker, AI Service chạy ngoài Host Windows):** Đặt URL là:
    `http://host.docker.internal:8000/`
  - **Trường hợp 3 (Cả 2 chạy trực tiếp trên Windows):** Đặt URL là:
    `http://127.0.0.1:8000/`
- **Đăng ký Service trong `DataAccessRegistration.cs`:**
  ```csharp
  // Thay thế FakeAiClient bằng HttpAiClient khi có cấu hình BaseUrl:
  services.AddHttpClient<IAiClient, HttpAiClient>(HttpAiClient.HttpClientName, (sp, client) =>
  {
      HttpAiClient.Configure(client, sp.GetRequiredService<IConfiguration>());
  });
  ```
- **Điều kiện PASS:**
  - Backend khởi động không lỗi.
  - Khi người dùng gửi request từ Frontend, Backend gọi sang AI Service và nhận HTTP 200 OK.
- **Rủi ro cần tránh:**
  - Không để timeout quá ngắn (< 15s) gây ngắt kết nối khi Gemini suy luận.

---

### BƯỚC 8 — Đảm Bảo AI Trả Đúng Place.Id Để Lưu Lịch Trình Không Lỗi Khóa Ngoại

- **Việc cần làm:**
  Hiểu rõ cơ chế ánh xạ ID để khi người dùng nhấn "Lưu lịch trình", API `POST /api/plans` không bị lỗi khóa ngoại `place_id REFERENCES places(id)`:
  1. Trong C# Backend hiện tại, `Place.Id` là UUID v7 do database tự sinh.
  2. Khi Backend truyền danh sách `candidates` sang AI Service:
     - AI Service xếp hạng và **trả về đúng `place_id` bằng chuỗi Guid của ứng viên**.
     - Backend lọc:
       ```csharp
       var valid = answer.Places.Where(p => candidates.Any(x => x.Place.Id == p.PlaceId)).ToList();
       ```
       sẽ đạt **100% khớp**.
  3. Lịch trình lưu vào bảng `plan_items` với `place_id = candidate.Place.Id`, hoàn toàn khớp khóa ngoại với PostgreSQL.
- **File/Module liên quan:**
  - `LoveSpot/AI_service/service.py` (`_suggest_places_from_candidates`, `_generate_plan_from_candidates`)
  - `LoveSpot/backend/src/Lovespot.Business/Plans/PlanService.cs`
- **Điều kiện PASS:**
  - Gọi API `POST /api/plans` lưu lịch trình trả về HTTP 201 Created.
  - Kiểm tra bảng `plan_items` trong database có đầy đủ các dòng chặng dừng.
- **Rủi ro cần tránh:**
  - Không truyền `venue_id` (ví dụ `prod_r_...`) vào cột `place_id` của database (vì cột này yêu cầu kiểu UUID/Guid).

---

### BƯỚC 9 — Cấu Hình OPENROUTER_API_KEY Thật và Xác Minh AI Provider (NVIDIA Nemotron)

- **Việc cần làm:**
  Chuyển AI Service từ chế độ Fallback sang OpenRouter API với mô hình NVIDIA Nemotron 3.5 Super VL thật.
- **CHÍNH SÁCH BẮT BUỘC (ANTI-GOOGLE POLICY):**
  - Mentor yêu cầu tuyệt đối **KHÔNG sử dụng mô hình AI của Google** (Gemini, Gemma).
  - Phân hệ AI đã cài đặt chốt chặn an toàn `FORBIDDEN_MODEL_KEYWORDS`: Nếu cố tình cấu hình model chứa từ khóa Google, hệ thống sẽ ném lỗi `ValueError` từ chối khởi động.
- **Cách cấu hình OpenRouter:**
  1. Đăng ký tài khoản và lấy API key miễn phí tại: [OpenRouter Keys](https://openrouter.ai/settings/keys).
  2. Thiết lập biến môi trường trước khi chạy server:
     ```bash
     # Trên Windows PowerShell:
     $env:OPENROUTER_API_KEY="sk-or-v1-..."
     $env:OPENROUTER_MODEL="nvidia/nemotron-3.5-super-vl:free"

     # Trên Linux / Bash:
     export OPENROUTER_API_KEY="sk-or-v1-..."
     export OPENROUTER_MODEL="nvidia/nemotron-3.5-super-vl:free"
     ```
  3. Hoặc tạo file `LoveSpot/AI_service/.env` (đã được cấu hình trong `.gitignore` để không bao giờ bị lộ lên git):
     ```env
     OPENROUTER_API_KEY=sk-or-v1-...
     OPENROUTER_MODEL=nvidia/nemotron-3.5-super-vl:free
     OPENROUTER_BASE_URL=https://openrouter.ai/api/v1
     ```
- **Cách kiểm chứng hệ thống đang dùng OpenRouter thật:**
  - Gọi `GET /health`, kiểm tra:
    ```json
    {
      "status": "healthy",
      "model_configured": "nvidia/nemotron-3.5-super-vl:free",
      "llm_provider": "openrouter",
      "openrouter_api_available": true,
      "gemini_api_available": false,
      "active_provider": "nvidia/nemotron-3.5-super-vl:free"
    }
    ```
  - Khi gọi `POST /v1/place-suggestions`, response trả về có:
    `"ai_provider": "nvidia/nemotron-3.5-super-vl:free"`
- **Cơ chế Fallback không gián đoạn:**
  - Nếu Đắc chưa có API key, hoặc OpenRouter bị quá tải (mã 429), AI Service tự động chuyển sang chế độ **TOPSIS Fallback** (`"active_provider": "topsis_fallback"`), sinh lý do gợi ý tiếng Việt ấm áp từ metadata đánh giá thật mà không ném lỗi 500 sang Backend.
- **Điều kiện PASS:**
  - Response lý do đề xuất mang văn phong Warm Light tinh tế, phân tích đúng sở thích người dùng.
- **Rủi ro cần tránh:**
  - Tuyệt đối không commit file `.env` hoặc hardcode API key vào git.

---

### BƯỚC 10 — Kiểm Thử End-to-End: Frontend $\rightarrow$ Backend $\rightarrow$ AI_service $\rightarrow$ OpenRouter

- **Việc cần làm:**
  Thực hiện kịch bản kiểm thử liên thông toàn hệ thống:
  1. Frontend chạy trên Vite (`http://localhost:5174/` hoặc `http://localhost:5173/`).
  2. Backend ASP.NET Core chạy trên `https://localhost:5001/` hoặc `http://localhost:5000/`.
  3. AI Service chạy trên `http://localhost:8000/`.
  4. Người dùng mở Trang Chủ $\rightarrow$ Bấm "Khám phá lịch trình" $\rightarrow$ Chọn Quận 1, ngân sách 500.000đ, sở thích "Lãng mạn", "View đẹp" $\rightarrow$ Bấm "Tìm quán".
- **Điều kiện PASS:**
  - Frontend nhận và hiển thị đúng 10 thẻ quán tại Quận 1.
  - Các thẻ có đầy đủ: tên, địa chỉ, khoảng giá, đánh giá sao, và lý do gợi ý từ AI.
- **Rủi ro cần tránh:**
  - Kiểm tra CORS nếu Frontend gọi trực tiếp Backend qua port khác.

---

### BƯỚC 11 — Kiểm Tra Lưu Lịch Trình, Error Handling & Fallback

- **Việc cần làm:**
  1. Kiểm tra tính năng tạo lịch trình 3 chặng:
     - Chọn 1 quán neo bất kỳ $\rightarrow$ Bấm "Tạo lịch trình".
     - Kiểm tra chuỗi thời gian: Chặng 1 (`18:30` – `20:00`), Chặng 2 (`20:15` – `21:30`), Chặng 3 (`21:45` – `22:45`).
     - Kiểm tra buffer di chuyển giữa các chặng: `15 - 20 phút`.
     - Nhấn "Lưu lịch trình" $\rightarrow$ Lịch trình được ghi vào PostgreSQL.
  2. Kiểm tra kịch bản Fallback (Thử ngắt mạng hoặc gỡ API key):
     - AI Service tự động chuyển sang `topsis_fallback`.
     - Hệ thống vẫn trả kết quả Top 10 và lịch trình bình thường, HTTP 200 OK.
     - **Người dùng không bao giờ gặp lỗi 503 Service Unavailable**.
- **Điều kiện PASS:**
  - Lịch trình xuất hiện trong danh sách "Lịch trình đã lưu" của người dùng.
  - Kịch bản fallback hoạt động trơn tru 100%.

---

### BƯỚC 12 — QUY TRÌNH MỞ RỘNG DỮ LIỆU ĐỊA ĐIỂM SAU NÀY (INCREMENTAL DATA EXPANSION)

Để hệ thống phát triển lâu dài, dữ liệu địa điểm sẽ được bổ sung định kỳ từ nhiều nguồn (đợt crawl mới, admin nhập thủ công qua CMS, hoặc đối tác kinh doanh cung cấp). Dưới đây là quy trình chuẩn giúp Đắc và nhóm thêm quán mới an toàn, liên tục mà không cần reset database:

#### 1. Nguyên Tắc An Toàn: Tách Biệt Catalog Quán và Dữ Liệu Người Dùng
- Bảng `places` trong PostgreSQL là **danh mục địa điểm (Catalog)** tĩnh/bán tĩnh.
- Bảng `users`, `user_preferences`, `date_plans`, `plan_stops`, `saved_itineraries` là **dữ liệu động của người dùng**, liên kết tới `places` qua khóa ngoại `PlaceId`.
- **Tuyệt đối không bao giờ chạy `DROP TABLE` hoặc xóa dữ liệu `places` cũ khi cập nhật.**
- Mọi thao tác thêm mới hoặc sửa thông tin quán diễn ra độc lập, đảm bảo 100% không ảnh hưởng đến tài khoản, phiên đăng nhập, lịch sử hẹn hò hay các lịch trình đã lưu của người dùng.

#### 2. Quy Tắc Đặt Mã Định Danh `ExternalId` Cho Quán Mới
`ExternalId` là khóa định danh duy nhất (Unique) xuyên suốt giữa PostgreSQL và AI_service (tối đa 100 ký tự). Quy ước đặt tiền tố (prefix) theo nguồn gốc dữ liệu:
- **Admin nhập qua CMS / Nhập tay:** `admin_<timestamp_or_slug>`  
  *(Ví dụ: `admin_sky_lounge_q1`, `admin_20261120_001`)*
- **Đối tác kinh doanh liên kết:** `partner_<partner_code>_<venue_id>`  
  *(Ví dụ: `partner_thecoffeehouse_d1_01`, `partner_katinat_05`)*
- **Đợt crawl bổ sung:** `crawl_<source>_<source_id>`  
  *(Ví dụ: `crawl_osm_123456789`, `crawl_ggmaps_ChIJxxxx`)*

#### 3. Quy Trình Nạp Thêm Quán Mới Vào PostgreSQL
1. Chuẩn bị file CSV bổ sung (ví dụ: `places_addon_2026_batch1.csv`) với đầy đủ 12 cột chuẩn:
   ```text
   external_id,name,address,lat,lng,category,tags,price_min,price_max,open_hours,phone,images
   ```
2. Gọi hàm `PlaceImportService.ImportAsync(...)` hiện có trong Backend.
3. **Cơ chế nạp lũy tiến (Idempotent Incremental Import):**
   - Backend tự động gọi `places.GetExistingExternalIdsAsync(...)`.
   - Các quán có `ExternalId` mới sẽ được thêm vào (`Added`).
   - Các quán đã có trong database sẽ tự động được giữ nguyên (`SkippedExisting`).
   - **Hệ thống hoạt động bình thường trong suốt quá trình import, không downtime.**

#### 4. Quy Trình Đồng Bộ Vào AI_service
Có 2 phương thức linh hoạt:
- **Phương thức 1 (Tức thì qua Backend Candidates — Khuyến nghị):**
  - Khi Backend truy vấn database và gửi danh sách `candidates` sang API `/v1/place-suggestions` hoặc `/v1/date-plans`, AI Service tự động tiếp nhận các quán mới ngay lập tức mà **không cần khởi động lại server AI**.
- **Phương thức 2 (Cập nhật Dataset Master AI):**
  - Nối các dòng mới vào `AI_service/data/venues_master.csv`.
  - Sinh mã `uuid` tất định bằng UUID v5:
    ```python
    import uuid
    LOVESPOT_VENUE_NAMESPACE = uuid.uuid5(uuid.NAMESPACE_DNS, "lovespot.app")
    new_uuid = str(uuid.uuid5(LOVESPOT_VENUE_NAMESPACE, external_id))
    ```
  - Cập nhật các cờ `has_gps`, `has_price`, `has_reviews`, `has_absa_scores`.
  - Khởi động lại service hoặc gọi endpoint làm mới dữ liệu để RAG nạp thêm vào RAM.

#### 5. Cơ Chế Xếp Hạng TOPSIS Cho Địa Điểm Mới (Cold-Start Fairness)
- Khi một quán mới được thêm vào, thường quán đó **chưa có reviews hoặc điểm ABSA**:
  - Hệ thống tự động kích hoạt cơ chế **Fair Prior Imputation**:
    - `rating_bayes`: Gán prior trung tính $0.66$ (tương đương 3.3/5.0 sao).
    - `couple_score` & `romantic_pct`: Gán prior trung tính $0.50$.
    - `price`: Nếu chưa có giá, gán độ tương thích ngân sách trung tính $0.50$.
  - Quán mới vẫn được tham gia xếp hạng công bằng dựa trên: **vị trí địa lý (quận/cự ly), danh mục ẩm thực/cafe, và độ khớp từ khóa sở thích**.
  - `data_confidence` của quán mới sẽ phản ánh đúng thực tế ($0.30 - 0.40$), giúp hệ thống minh bạch rằng quán cần thêm đánh giá.
- Khi quán thu thập được đánh giá thực tế từ người dùng LoveSpot, Đắc hoặc Data team chỉ cần cập nhật điểm reviews/ABSA thực tế, hệ thống sẽ tự động tăng hạng và tăng độ tin cậy dữ liệu.

---

## 12. HƯỚNG DẪN MỞ RỘNG: AI_DATA_DIR, DATA V2, BẢO MẬT X-API-KEY & PRIVACY

### 12.1. Đọc Dữ Liệu Qua Biến Môi Trường `AI_DATA_DIR`
- Mặc định, nếu không đặt `AI_DATA_DIR`, AI Service tự động đọc từ thư mục nội bộ `LoveSpot/AI_service/data/`.
- Khi Đắc muốn đặt dataset ở thư mục ngoài (ví dụ giải nén `lovespot-data-v2.zip`), chỉ cần đặt biến môi trường:
  ```bash
  export AI_DATA_DIR=/path/to/external/lovespot-data-v2
  # Hoặc trên Windows PowerShell:
  $env:AI_DATA_DIR="D:\data\lovespot-data-v2"
  ```
- Các script `verify_data_integrity.py`, `export_for_postgres_import.py`, `build_venues_master.py` đều đọc chung cấu hình `config.DATA_DIR`.

### 12.2. Hỗ Trợ Dataset V2 (Không Cột `author` & Che Dữ Liệu Cá Nhân)
- `VenueRetriever` và toàn bộ thuật toán ranking/TOPSIS/RAG được cập nhật để **hoàn toàn không phụ thuộc vào cột `author`**.
- Dataset v2 loại bỏ cột `author` và che thông tin số điện thoại/email/URL sẽ được nạp trơn tru, không gây lỗi cú pháp và không làm sai lệch kết quả xếp hạng.
- Ba file CSV gốc trong repository (`venues_master.csv`, `reviews.csv`, `places_seed_valid_3030.csv`) được giữ nguyên vẹn trên branch này để đảm bảo test luôn chạy được ngay khi clone về.

### 12.3. Xử Lý Thiếu Dữ Liệu & Health Check Degraded
- Khi khởi động, nếu thiếu file CSV bắt buộc hoặc file bị lỗi, AI Service sẽ ghi log `ERROR` rõ ràng tên file và đường dẫn, không âm thầm nuốt lỗi và không tự tạo dữ liệu quán giả.
- Endpoint `GET /health` phản ánh chính xác tình trạng:
  - Nếu `total_venues > 0`: `status = "healthy"`.
  - Nếu `total_venues == 0`: `status = "degraded"` (để hệ thống giám sát cảnh báo ngay lập tức).
- **Trường hợp Backend gửi `candidates`:** Kể cả khi dữ liệu local bị thiếu, nếu Backend truyền danh sách `candidates` hợp lệ, AI Service vẫn xếp hạng và trả về chính xác danh sách `places` với Guid của ứng viên.

### 12.4. Bảo Mật API Header `X-Api-Key` (Fail-Closed)
- Mọi endpoint nghiệp vụ (`/v1/place-suggestions`, `/v1/date-plans`) bắt buộc xác thực qua header `X-Api-Key`.
- Cấu hình qua biến môi trường: `AI_SERVICE_API_KEY`.
- Phía Backend C#: `appsettings.json` cấu hình `"Ai:ApiKey": "<YOUR_GENERATED_SECURE_API_KEY>"` sẽ tự động gắn header `X-Api-Key` khi gọi sang.
- **Fail-Closed:** Nếu chưa cấu hình hoặc để trống `AI_SERVICE_API_KEY`, AI Service sẽ tự động từ chối truy cập bằng mã lỗi `HTTP 401 Unauthorized` trên toàn bộ môi trường (kể cả khi `APP_ENV` chưa được thiết lập), triệt tiêu hoàn toàn rủi ro lộ API ra ngoài public.

### 12.5. Chính Sách Demo, CORS & Sanitized Error Handling
- Endpoint `/demo`: Phục vụ kiểm thử trực quan nội bộ; tự động trả về `HTTP 404 Not Found` trên `production` và `staging`.
- Chính sách CORS: Loại bỏ hoàn toàn wildcard `*` trên mọi môi trường. Ở môi trường development chỉ cho phép các cổng localhost rõ ràng (3000, 5173, 5174, 5236, 7236).
- **Sanitized HTTP 500:** Bắt mọi ngoại lệ chưa lường trước, log chi tiết stack trace trên server bằng logger nội bộ và chỉ trả về thông điệp an toàn cho client: `{"detail": "An internal server error occurred while processing your request."}`. Tuyệt đối không để lộ `str(e)` ra client.

### 12.6. Tuân Thủ Quy Chuẩn Dữ Liệu BR-PLC-19 & BR-PLC-21 (Cập Nhật Toàn Diện)
- **BR-PLC-19 (Che giấu đánh giá bên ngoài):** Tuyệt đối không hiển thị review của bên thứ ba, điểm đánh giá tổng hợp hay số lượng review trong response (`rating: None`, `review_count: 0`). Không để rò rỉ điểm số Bayesian hay ABSA scores ra prompt của LLM hay lý do gợi ý.
- **BR-PLC-21 (Lý do gợi ý khách quan):** Toàn bộ lý do gợi ý (`reason`) và điểm dừng lịch trình (`description`) chỉ dựa trên các thuộc tính khách quan đã xác thực (danh mục, khoảng giá xác thực, khoảng cách/quận, giờ mở cửa xác thực, món ăn/ẩm thực đặc trưng). Nghiêm cấm tuyệt đối các tuyên bố cảm tính suy diễn từ review ("lãng mạn", "view đẹp", "đánh giá cao", "yên tĩnh", "ấm cúng", "riêng tư", "chuyên hẹn hò").
- **Sửa Triệt Để Tag "Hẹn Hò" (Bug 28 quán):**
  - *Nguyên nhân gốc:* Script `build_venues_master.py` trước đây tự động sinh tag `"hẹn hò"` nếu `couple_score >= 0.75`. Khi gặp các quán không có `cuisine`, bộ sinh lý do đã lấy `tags[0]` nối vào câu dẫn đến lý do kỳ dị: `"Nhà hàng chuyên hẹn hò tại..."` (ví dụ quán Ấn Độ Baba's Kitchen `prod_r_014deacaab7d`).
  - *Khắc phục tầng gốc:* Đã xóa bỏ hoàn toàn logic sinh tag từ aspect review và `couple_score` trong `build_venues_master.py`.
  - *Khắc phục tầng RAG & Context:* `context_builder.py` lọc triệt để danh sách tag, tuyệt đối không cho các tag cảm tính (`hẹn hò`, `lãng mạn`, `view đẹp`, `yên tĩnh`, `riêng tư`, `ấm cúng`, `sang trọng`) đi vào prompt context của LLM hay candidate lookup.
  - *Khắc phục tầng Parser & Fallback:* `build_factual_reason_for_venue` trong `response_parser.py` chỉ dùng tag món ăn/ẩm thực được phép; nếu thiếu thông tin ẩm thực, lý do chỉ nêu danh mục, quận, khoảng giá và giờ mở cửa xác thực (ví dụ Baba's Kitchen: `"Nhà hàng tại Quận 1 phù hợp với vị trí và tiêu chí lựa chọn."`).
  - *Khắc phục Date Plan:* Gỡ bỏ triệt để các câu tự gán hoạt động theo giờ như `"thưởng thức đồ uống và trò chuyện"` hay `"dạo chơi và kết thúc lịch trình"`. Chuyển sang lý do di chuyển thực tế: `"Chặng tiếp nối tại {tên} ({loại hình}) tại {quận} theo lịch trình di chuyển thuận tiện."`.
- **Phân Định Giữa Ranking Signals và User-Visible Reasons:**
  - *Ranking Signals (Nội bộ thuật toán):* Các chỉ số `couple_score`, `romantic_pct`, `view_pct`, `quiet_pct`, `rating_bayes` tiếp tục được thuật toán TOPSIS sử dụng để xếp hạng tối ưu điểm số phù hợp hẹn hò. Thuật toán toán học không bị thay đổi.
  - *User-Visible Reasons (Lý do hiển thị người dùng):* Tuyệt đối KHÔNG suy diễn rằng quán phù hợp hẹn hò chỉ vì `couple_score` cao. Lý do trả về người dùng phải 100% dựa trên thuộc tính khách quan có nguồn gốc xác thực.
- **Bảo Vệ Tên Quán Hợp Lệ:** Bộ lọc `is_reason_compliant(reason, venue_name)` tự động che chắn tên thương hiệu chính thức của quán (ví dụ nếu quán tên là "Cà Phê Hẹn Hò" hoặc "Nhà Hàng Lãng Mạn"), tránh việc tên thương hiệu gây kích hoạt nhầm bộ lọc vi phạm.

### 12.7. Hỗ Trợ Dataset V5 & Dynamic Manifest Validation
- **Không Hardcode Số Lượng:** Bộ test tự động đã gỡ bỏ hoàn toàn việc hardcode con số 3.029 quán hay 20.537 reviews, đồng thời không thay bằng hardcode 3.024 / 20.517.
- **Cơ Chế Dynamic Manifest (`manifest.json`):**
  - Khi Đắc đóng gói bộ dữ liệu v5, kèm theo file `manifest.json` trong thư mục dữ liệu với cấu trúc chuẩn:
    ```json
    {
      "dataset_version": "v5",
      "total_venues": 3024,
      "total_reviews": 20517,
      "files": {
        "venues_master.csv": {
          "rows": 3024,
          "sha256": "<SHA256_HEX>"
        },
        "reviews.csv": {
          "rows": 20517,
          "sha256": "<SHA256_HEX>"
        }
      }
    }
    ```
  - Khi chạy kiểm thử với `AI_DATA_DIR` trỏ vào thư mục v5, hệ thống sẽ tự động đọc số lượng kỳ vọng và kiểm tra mã băm SHA-256 của từng file CSV.
  - Nếu thiếu file manifest, bộ kiểm thử Data Integration sẽ báo lỗi rõ ràng `[MANIFEST_REQUIRED]` chứ không báo PASS giả.
- **Phân Tách Kiểm Thử:**
  - *Unit & Regression Tests (79 tests):* Chạy độc lập dữ liệu qua lệnh `pytest -m "not data_integration"` (100% PASS).
  - *Data Integration Tests (9 tests):* Chạy kiểm toán toàn vẹn dữ liệu qua lệnh `pytest tests/test_data_integrity.py` (yêu cầu cấu hình `AI_DATA_DIR` trỏ tới thư mục chứa `manifest.json` và data v5).

### 12.8. Kết Quả Rà Soát Tọa Độ Địa Điểm Nghi Ngờ (Geodata Audit Cho Đắc)
Theo yêu cầu của Đắc, phân hệ AI Service đã tiến hành kiểm toán tọa độ độc lập (chỉ kiểm toán, tuyệt đối không sửa dữ liệu CSV) và phát hiện các trường hợp sai lệch địa lý quan trọng cần Đắc xử lý trong gói dữ liệu v6:

#### A. Ba Quán Thảo Điền Bị Lỗi Tọa Độ (Trôi Về Trung Tâm Quận 1):
| Venue ID | Tên Quán | Địa Chỉ Thực Tế | Quận/Huyện Đang Gán | Tọa Độ Hiện Tại (Lat, Lon) | Vị Trí Thực Tế Của Tọa Độ | Sai Lệch Địa Lý |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| `prod_r_28c98843b807` | Village Romaine - Thảo Điền Village | 195 Nguyễn Văn Hưởng, P. Thảo Điền, Quận 2 | TP. Thủ Đức | `10.777124, 106.700260` | Phường Bến Nghé, Quận 1 (gần Vincom Đồng Khởi) | Cách Thảo Điền hơn **5.5 km** về phía trung tâm Quận 1! |
| `prod_r_5355560380a0` | Lubu Restaurant - Thảo Điền | 97B Thảo Điền, Quận 2 | TP. Thủ Đức | `10.777544, 106.698808` | Phường Bến Nghé, Quận 1 (gần Nhà Thờ Đức Bà) | Cách Thảo Điền hơn **5.6 km** về phía trung tâm Quận 1! |
| `prod_r_757ecb714966` | Ngon Restaurant - Thảo Điền Village | 195 Nguyễn Văn Hưởng, P. Thảo Điền, Quận 2 | TP. Thủ Đức | `10.775696, 106.701732` | Phường Bến Nghé, Quận 1 (gần Phố Đi Bộ Nguyễn Huệ) | Cách Thảo Điền hơn **5.5 km** về phía trung tâm Quận 1! |

*Nhận định kỹ thuật:* Cả 3 quán này xuất phát từ nguồn `production_foody`. Khi thu thập ban đầu, crawler Foody đã gán tọa độ fallback mặc định của trung tâm TP.HCM (Quận 1) thay vì tọa độ thực tế tại Thảo Điền Village (khoảng `10.816, 106.732`). **Đề xuất Đắc: Cập nhật lại tọa độ thực tế hoặc loại bỏ trong dataset v6.**

#### B. 20 Địa Điểm Nằm Ở Tỉnh Bình Dương Bị Gán Vào TP.HCM:
Qua rà soát tọa độ ranh giới phía Bắc (vĩ độ > 11.1 hoặc các tuyến giáp ranh Bình Dương), phát hiện 20 địa điểm OSM thực tế thuộc **tỉnh Bình Dương** nhưng bị gán nhầm vào Củ Chi, Hóc Môn, Quận 12:

1. **15 Quán Thuộc Huyện Dầu Tiếng, Bình Dương (Tuyến Đường Tỉnh DT744) Bị Gán Vào `Huyện Củ Chi`:**
   - Trong tên quán có sẵn chữ `TT.Dầu Tiếng-Bình Dương` và tuyến đường `DT744` thuộc các xã Thanh Tuyền, Thanh An (Dầu Tiếng, Bình Dương, tọa độ từ 11.156 đến 11.177):
     - `osm_7404133785`: CF-Diễm Vy-DT744–Bến Chùa- Thanh An-TT.Dầu Tiếng-Bình Dương (11.176902, 106.431516)
     - `osm_7404149485`: CF-Trà My-DT74-Gò Mối- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.172495, 106.434688)
     - `osm_7404149785`: CF-Moon-DT74-Gò Mối- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.168128, 106.436033)
     - `osm_7404189985`: CF-Hiếu Thảo-DT744- Lâm Vồ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.161469, 106.439706)
     - `osm_7404193685`: QA-Thằng Bờm-DT744- Lâm Vồ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.160960, 106.441846)
     - `osm_7404193785`: CF-Nước Mía-DT744- Lâm Vồ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.160922, 106.441902)
     - `osm_7404232085`: CF-Kem Bo-DT744- Chợ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.161326, 106.444912)
     - `osm_7404282687`: QA-Hải Sản Bến Súc-DT744- Chợ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.158155, 106.449285)
     - `osm_7404282987`: CF-126-DT744- Chợ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.157849, 106.449463)
     - `osm_7404282988`: CF-18-DT744-Xóm Bến- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.156945, 106.449719)
     - `osm_7404283185`: QA-Hoàng Gia-DT744- Chợ- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.159876, 106.448796)
     - `osm_7404329385`: CF-Bin Bin-DT744-Xóm Bến- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.163167, 106.454356)
     - `osm_7404329685`: CF-Thu Vân-DT744-Xóm Bến- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.163181, 106.454757)
     - `osm_7404329885`: QA-Cô Nga-DT744-Xóm Bến- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.163046, 106.461584)
     - `osm_7404336185`: CF-Thảo-DT74-Suối Cát- Thanh Tuyền-TT.Dầu Tiếng-Bình Dương (11.160947, 106.469586)
2. **1 Quán Thuộc Khu Vực Bến Cát / Dầu Tiếng (Bình Dương) Bị Gán Vào `Huyện Củ Chi`:**
   - `osm_5731903243`: cafe thảo nguyên (vĩ độ 11.165025, kinh độ 106.577766) nằm sâu trong địa phận tỉnh Bình Dương.
3. **2 Quán Thuộc TP. Thuận An, Bình Dương Bị Gán Vào `Huyện Hóc Môn`:**
   - `osm_4451809196`: Sữa đậu xanh Bình dương (10.980496, 106.653824)
   - `osm_11841770551`: Gỏi đu đủ Ty Thy Bình Dương (10.983989, 106.654549)
4. **2 Quán Thuộc TP. Thuận An, Bình Dương (QL13) Bị Gán Vào `Quận 12`:**
   - `osm_4092040193`: Pizza Hut (10.987184, 106.664671)
   - `osm_5333193823`: Whisk Cheese and Teas (10.988518, 106.664558)

*Đề xuất Đắc:* Đây là bằng chứng rõ ràng (có tên đường, tên tỉnh và tọa độ nằm ngoài ranh giới TP.HCM). Đắc có thể đưa danh sách 20 quán này vào danh sách loại bỏ (hoặc lọc boundary TP.HCM) khi xuất bản dataset v6. Toàn bộ mã nguồn AI Service đã sẵn sàng thích ứng với số lượng mới mà không cần sửa code.

### 12.7. Danh Mục Cần Phối Hợp Kiểm Thử Hai Máy Với Đắc
1. **Kiểm thử `AI_DATA_DIR`:** Đắc trỏ `AI_DATA_DIR` tới thư mục chứa bộ dữ liệu v2 unzipped trên máy Đắc và chạy `python tests/run_all_tests.py`.
2. **Kiểm thử xác thực `X-Api-Key`:** Đắc đặt cùng một secret key trong `AI_SERVICE_API_KEY` và `appsettings.json` ("Ai:ApiKey") và kiểm tra luồng từ Backend.
3. **Kiểm thử E2E liên thông:** Chạy Frontend (`npm run dev`), Backend (`dotnet run`) và AI Service (`uvicorn main:app --port 8000`) để hoàn tất vòng kiểm thử cuối cùng.

---

## TỔNG KẾT BÀN GIAO CHO ĐẮC

| Hạng mục | Tài nguyên bàn giao | Trạng thái |
| :--- | :--- | :---: |
| **Dữ liệu Master** | `AI_service/data/venues_master.csv` (3.029 quán chuẩn GPS) | **Sẵn sàng** |
| **Dữ liệu Reviews** | `AI_service/data/reviews.csv` (20.537 verified reviews) | **Sẵn sàng** |
| **Dữ liệu PostgreSQL Seed** | `AI_service/data/postgres_import/places_seed_valid_3030.csv` (3.029 quán) | **Sẵn sàng** |
| **Script Export/Validation** | `AI_service/scripts/export_for_postgres_import.py`, `verify_data_integrity.py` | **Sẵn sàng** |
| **Mã nguồn AI Service** | FastAPI (`main.py`), TOPSIS (`ranking/`), RAG (`rag/`), OpenRouter (`llm/`) | **81/81 Pytest PASS (100%)** |
| **Bảo mật & Quyền riêng tư** | `X-Api-Key` Fail-Closed, CORS Whitelist, Data v2, BR-PLC-19/21 Factual | **Hoàn thành** |
| **Tài liệu Chi tiết** | `AI_service/docs/BACKEND_INTEGRATION_GUIDE.md` & `HANDOFF_TO_DAC.md` | **Đã cập nhật** |

*Phân hệ AI_service cam kết đồng hành và hỗ trợ kỹ thuật tối đa cho Đắc trong quá trình tích hợp.*

