# LoveSpot AI Service (AI_service)

Hệ thống Trí tuệ Nhân tạo & Gợi ý Địa điểm Hẹn hò cho LoveSpot tại TP.HCM.

---

## 1. Tổng quan Kiến trúc

`AI_service` được thiết kế độc lập, bảo mật và hiệu năng cao:
- **LLM Reasoning**: OpenRouter API với mô hình **NVIDIA Nemotron 3.5 Super VL (free tier)** (`nvidia/nemotron-3.5-super-vl:free` mặc định), không cần GPU trên server, tuân thủ nghiêm ngặt chính sách cấm toàn bộ mô hình Google AI (Gemini/Gemma).
- **RAG & Multi-Criteria Ranking**: Kết hợp RAG (Retrieval-Augmented Generation) và thuật toán **TOPSIS** chuẩn toán học với chuẩn hóa vector.
- **Physical Deduplication**: Tự động phát hiện và loại bỏ các quán trùng thực tế (như các node OSM trùng lặp hoặc trùng Foody/OSM) khi xếp hạng mà không sửa xóa dữ liệu gốc.
- **Quy tắc Ưu tiên Quận/Huyện nghiêm ngặt (10 / 7 / 3 Rule)**: Ưu tiên quận chính; chỉ mở rộng sang quận liền kề theo cự ly địa lý khi số quán tại quận chính $< 10$.
- **Tính khả thi Lịch trình**: Buffer di chuyển động 15–45 phút theo cự ly thực tế TP.HCM, chuỗi thời gian không chồng chéo, minh bạch cờ giờ mở cửa.
- **Bảo toàn Dữ liệu & Hỗ trợ Data v2/v4/v5**: Đọc dữ liệu linh hoạt qua biến môi trường `AI_DATA_DIR`; tương thích hoàn toàn với dataset không cột `author` và che thông tin PII.
- **Review Privacy & LLM Safety (BR-PLC-19 & BR-PLC-21)**: Tuyệt đối **không hiển thị review bên ngoài, điểm đánh giá tổng hợp hay số lượng review** trong response (`rating: None`, `review_count: 0`). Không để rò rỉ điểm số Bayesian hay ABSA scores ra lý do gợi ý. Phân định rõ: các tín hiệu `couple_score`, `romantic_pct`, `view_pct`, `rating_bayes` là **tín hiệu xếp hạng nội bộ (internal ranking signals)** cho thuật toán TOPSIS, tuyệt đối không được đưa vào tags, prompt context hay lý do gợi ý người dùng. Toàn bộ lý do gợi ý chỉ dựa trên **thuộc tính khách quan đã kiểm chứng** (danh mục, khoảng giá xác thực, cự ly/quận, giờ mở cửa xác thực, ẩm thực/món đặc trưng). Tuyệt đối cấm các tuyên bố cảm tính suy diễn từ review ("chuyên hẹn hò", "lãng mạn", "view đẹp", "đánh giá cao", "yên tĩnh", "ấm cúng", "riêng tư").
- **Kiểm Thử Động Qua Manifest (Data v5 Readiness)**: Kiểm thử dataset hoàn toàn động qua file `manifest.json` trong `AI_DATA_DIR` (không hardcode số lượng dòng 3.029 hay 3.024; kiểm tra checksum SHA-256 các file do manifest chỉ định). Tách bạch rõ rệt giữa Unit Tests (độc lập dữ liệu) và Data Integration Tests (yêu cầu manifest).
- **Bảo mật API (Fail-Closed)**: Mọi endpoint `/v1/*` bắt buộc xác thực header `X-Api-Key`. Nếu `AI_SERVICE_API_KEY` chưa cấu hình hoặc để trống, server kích hoạt cơ chế Fail-Closed (từ chối 401 Unauthorized trên toàn bộ môi trường).
- **Giới hạn /demo & CORS**: Endpoint `/demo` tự động bị vô hiệu hóa (HTTP 404) trên staging/production; CORS loại bỏ triệt để wildcard `*` trên mọi môi trường (chỉ chấp nhận localhost allowlist rõ ràng ở development).
- **Sanitized Error Handling**: Xử lý lỗi 500 trả về thông điệp chung `An internal server error occurred while processing your request.` kèm log chi tiết stack trace trên server, triệt tiêu nguy cơ rò rỉ thông tin hệ thống qua `str(e)`.
- **Anti-Hallucination Guardrails & Zero-Downtime Fallback**: LLM chỉ được phép chọn địa điểm từ danh sách ID ứng viên có thật; tự động kích hoạt fallback TOPSIS tức thì nếu LLM phản hồi chậm hoặc lỗi.
- **Tương thích 100% C# Backend**: Hỗ trợ nhận danh sách `candidates` từ PostgreSQL và phản hồi chính xác Guid PlaceId của ứng viên; các trường `Order` (int) và `StartTime` (TimeOnly) luôn được khởi tạo đầy đủ.

---

## 2. Cấu trúc Thư mục

```text
LoveSpot/AI_service/
├── config.py                       # Cấu hình AI_DATA_DIR, AI_SERVICE_API_KEY, APP_ENV, TOPSIS
├── main.py                         # FastAPI App, X-Api-Key security, CORS & Health check
├── schemas.py                      # Pydantic Schemas khớp 100% Contract Backend Đắc
├── service.py                      # Orchestrator trung tâm (suggest_places & generate_plan)
├── requirements.txt                # Thư viện phụ thuộc tối thiểu
├── .env.example                    # Template biến môi trường
├── README.md                       # Tài liệu hướng dẫn này
├── templates/
│   └── demo.html                   # Giao diện Web Demo nội bộ (chỉ bật ở development)
├── data/
│   ├── venues_master.csv           # 3.029 địa điểm chuẩn hóa có GPS hợp lệ (UUID v5)
│   ├── reviews.csv                 # 20.537 đánh giá liên kết chính xác với Foody (0 orphan)
│   └── postgres_import/
│       └── places_seed_valid_3030.csv # File seed chính thức nạp vào PostgreSQL (3.029 quán)
├── scripts/
│   ├── build_venues_master.py      # Pipeline hợp nhất dữ liệu từ dating/ai-service
│   ├── export_for_postgres_import.py # Xuất dữ liệu PostgreSQL seed cho Backend
│   └── verify_data_integrity.py    # Script kiểm toán toàn vẹn dữ liệu tự động
├── ranking/
│   ├── __init__.py
│   ├── district_filter.py          # Bộ lọc quận/huyện 10/7/3, đồ thị 22 quận liền kề
│   └── topsis.py                   # Thuật toán TOPSIS chuẩn hóa vector & xử lý missing data
├── rag/
│   ├── __init__.py
│   ├── retriever.py                # Inverted index tra cứu quán và review trong RAM (hỗ trợ v1/v2)
│   └── context_builder.py          # Đóng gói context tổng hợp (không gửi raw review cho LLM)
├── llm/
│   ├── __init__.py
│   ├── openrouter_client.py        # Client gọi OpenRouter API (NVIDIA Nemotron, retry 429)
│   ├── gemini_client.py            # [DEPRECATED] Shim tương thích ngược, cấm gọi Google
│   ├── prompts.py                  # Prompt chuyên gia hẹn hò Warm Light Saigon (BR-PLC-19/21)
│   └── response_parser.py          # Trích xuất JSON, lọc ảo giác ID & TOPSIS Fallback factual
├── docs/
│   ├── HANDOFF_TO_DAC.md           # Hướng dẫn từng bước cho Đắc tích hợp Backend
│   └── BACKEND_INTEGRATION_GUIDE.md # Bản đồ kỹ thuật, DTO mapping và kiến trúc
└── tests/
    ├── __init__.py
    ├── run_all_tests.py            # Test runner độc lập (66 tests PASS)
    ├── test_integration_readiness.py # 21 tests kiểm thử toàn diện AI_DATA_DIR, v2, X-Api-Key, CORS, BR-PLC
    ├── test_data_integrity.py      # Kiểm tra 3.029 quán, 20.537 review, ID, license
    ├── test_district_filter.py     # Kiểm tra quy tắc lọc quận 10 / 7 / 3 / số thực tế
    ├── test_topsis.py              # Kiểm tra công thức toán TOPSIS & tính công bằng
    ├── test_openrouter_and_fallback.py # Kiểm tra OpenRouter, Anti-Google & Fallback factual
    ├── test_http_endpoints.py      # Kiểm tra toàn bộ endpoint FastAPI (/health, /suggestions, /plans)
    ├── test_backend_candidates_mode.py # Kiểm tra chế độ nhận C# Guid candidates
    ├── test_itinerary_feasibility.py   # Kiểm tra buffer di chuyển và tính liên tục thời gian
    ├── test_deduplication.py       # Kiểm tra khử trùng quán thực tế
    └── test_end_to_end.py          # Kiểm tra luồng gợi ý và tạo lịch trình đầu-cuối
```

---

## 3. Biến Môi Trường Cấu Hình

| Biến Môi Trường | Mặc Định | Mô Tả |
| :--- | :--- | :--- |
| `AI_DATA_DIR` | `AI_service/data` | Thư mục chứa `venues_master.csv` và `reviews.csv`. Đắc có thể cấu hình thư mục bên ngoài. |
| `AI_SERVICE_API_KEY` | *(Trống)* | Secret API Key xác thực qua header `X-Api-Key`. Bắt buộc trên toàn bộ môi trường (fail-closed nếu thiếu). |
| `APP_ENV` | `development` | Môi trường: `development`, `staging`, `production`. |
| `ENABLE_DEMO` | `true` (dev) / `false` (prod) | Bật/tắt giao diện `/demo`. Tự động tắt trên production. |
| `CORS_ORIGINS` | Local ports | Danh sách origins cho phép CORS. Cấm triệt để wildcard `*` trên mọi môi trường. |
| `OPENROUTER_API_KEY` | *(Trống)* | Key gọi OpenRouter API. Nếu trống, hệ thống chạy TOPSIS fallback 100%. |
| `OPENROUTER_MODEL` | `nvidia/nemotron-3.5-super-vl:free` | Model ID miễn phí trên OpenRouter. |

---

## 4. Kiểm Thử Hệ Thống (Automated Testing)

Toàn bộ hệ thống được bảo vệ bởi bộ test tự động:
- **Pytest**: `81/81 tests PASSED (100%)`
  ```bash
  python -m pytest LoveSpot/AI_service/tests -v
  ```
- **Standalone Test Runner**: `66/66 tests PASSED (100%)`
  ```bash
  python LoveSpot/AI_service/tests/run_all_tests.py
  ```
- **Kiểm toán toàn vẹn dữ liệu**:
  ```bash
  python LoveSpot/AI_service/scripts/verify_data_integrity.py
  ```
- **Kiểm toán toàn vẹn dữ liệu**:
  ```bash
  python LoveSpot/AI_service/scripts/verify_data_integrity.py
  ```

---

## 5. Tương thích API Contract với Backend ASP.NET Core

API Contract khớp 100% với DTO của Backend tại `LoveSpot/backend/src/Lovespot.DataAccess/External/AiClient.cs`:

1. `GET /health`: Báo cáo tình trạng service (`status: "healthy"` hoặc `"degraded"` khi dataset rỗng).
2. `POST /v1/place-suggestions`: Nhận `PlaceSuggestionRequest` (kèm header `X-Api-Key`), trả về `PlaceSuggestionsResponse` với danh sách `places`.
3. `POST /v1/date-plans`: Nhận `PlanGenerationRequest` (kèm header `X-Api-Key`), trả về `PlanGenerationResponse` với danh sách các chặng `stops` có `order` và `start_time` chuẩn.
