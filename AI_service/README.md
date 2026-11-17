# LoveSpot AI Service (AI_service)

Hệ thống Trí tuệ Nhân tạo & Gợi ý Địa điểm Hẹn hò cho LoveSpot tại TP.HCM.

---

## 1. Tổng quan Kiến trúc

`AI_service` được thiết kế độc lập, bảo mật và hiệu năng cao:
- **LLM Reasoning**: OpenRouter API với mô hình **NVIDIA Nemotron 3.5 Super VL (free tier)** (`nvidia/nemotron-3.5-super-vl:free` mặc định), không cần GPU trên AWS, tuân thủ nghiêm ngặt chính sách cấm toàn bộ mô hình Google AI (Gemini/Gemma).
- **RAG & Multi-Criteria Ranking**: Kết hợp RAG (Retrieval-Augmented Generation) và thuật toán **TOPSIS** chuẩn toán học với chuẩn hóa vector.
- **Physical Deduplication**: Tự động phát hiện và loại bỏ các quán trùng thực tế (như các node OSM trùng lặp hoặc trùng Foody/OSM) khi xếp hạng mà không sửa xóa dữ liệu gốc.
- **Quy tắc Ưu tiên Quận/Huyện nghiêm ngặt**: Ưu tiên quận chính; chỉ mở rộng sang quận liền kề theo cự ly địa lý khi số quán tại quận chính $< 10$.
- **Tính khả thi Lịch trình**: Buffer di chuyển động 15–45 phút theo cự ly thực tế TP.HCM, chuỗi thời gian không chồng chéo, minh bạch cờ giờ mở cửa.
- **Bảo toàn dữ liệu gốc**: Giữ nguyên toàn bộ điểm ABSA và điểm Bayesian từ Foody, xử lý công bằng các quán OpenStreetMap (OSM) bằng neutral prior mean imputation, tuyệt đối không gán điểm 0 hay tạo dữ liệu giả.
- **Anti-Hallucination Guardrails**: LLM chỉ được phép chọn địa điểm từ danh sách ID ứng viên có thật; tự động kích hoạt fallback TOPSIS tức thì nếu LLM phản hồi chậm hoặc lỗi.
- **Tương thích 100% C# Backend**: Hỗ trợ nhận danh sách `candidates` từ PostgreSQL và phản hồi chính xác Guid PlaceId của ứng viên.

---

## 2. Cấu trúc Thư mục

```text
LoveSpot/AI_service/
├── config.py                       # Cấu hình trọng số TOPSIS, model OpenRouter, đường dẫn
├── schemas.py                      # Pydantic Schemas khớp 100% Contract Backend Đắc
├── service.py                      # Orchestrator trung tâm (suggest_places & generate_plan)
├── requirements.txt                # Thư viện phụ thuộc tối thiểu
├── README.md                       # Tài liệu hướng dẫn này
├── data/
│   ├── venues_master.csv           # 3.030 địa điểm chuẩn hóa có GPS hợp lệ (UUID v5)
│   └── reviews.csv                 # 20.542 đánh giá liên kết chính xác với Foody (0 orphan)
├── scripts/
│   ├── build_venues_master.py      # Pipeline hợp nhất dữ liệu từ dating/ai-service
│   └── verify_data_integrity.py    # Script kiểm toán toàn vẹn dữ liệu tự động
├── ranking/
│   ├── __init__.py
│   ├── district_filter.py          # Bộ lọc quận/huyện 10/7/3, đồ thị 22 quận liền kề
│   └── topsis.py                   # Thuật toán TOPSIS chuẩn hóa vector & xử lý missing data
├── rag/
│   ├── __init__.py
│   ├── retriever.py                # Inverted index tra cứu quán và review trong RAM
│   └── context_builder.py          # Đóng gói context có cấu trúc cho prompt OpenRouter
├── llm/
│   ├── __init__.py
│   ├── openrouter_client.py        # Client gọi OpenRouter API (NVIDIA Nemotron, retry 429)
│   ├── gemini_client.py            # [DEPRECATED] Shim tương thích ngược, cấm gọi Google
│   ├── prompts.py                  # Prompt chuyên gia hẹn hò Warm Light Saigon
│   └── response_parser.py          # Trích xuất JSON, lọc ảo giác ID & TOPSIS Fallback
└── tests/
    ├── __init__.py
    ├── run_all_tests.py            # Test runner độc lập (không cần pytest, 49 tests)
    ├── test_data_integrity.py      # Kiểm tra 3.030 quán, 20.542 review, ID, license
    ├── test_district_filter.py     # Kiểm tra quy tắc lọc quận 10 / 7 / 3 / số thực tế
    ├── test_topsis.py              # Kiểm tra công thức toán TOPSIS & tính công bằng
    ├── test_openrouter_and_fallback.py # Kiểm tra OpenRouter, Anti-Google & Fallback
    ├── test_http_endpoints.py      # Kiểm tra toàn bộ endpoint FastAPI (/health, /suggestions, /plans)
    └── test_end_to_end.py          # Kiểm tra luồng gợi ý và tạo lịch trình đầu-cuối
```

---

## 3. Thống kê Dữ liệu Master (`venues_master.csv`)

| Chỉ số | Giá trị | Ghi chú |
| :--- | :--- | :--- |
| **Tổng số địa điểm** | **3.030** | 100% ID duy nhất, 100% UUID v5 xác định (`lovespot.app`), 100% có GPS |
| **Foody Production** | 811 | Có đầy đủ ABSA (romantic, view, quiet...), Bayesian rating (1-10) |
| **OpenStreetMap (OSM)** | 2.149 | Giấy phép ODbL-1.0; giữ nguyên NaN (không bịa điểm ABSA) |
| **Pilot Directory** | 70 | Dữ liệu kiểm thử ban đầu |
| **Tọa độ GPS xác thực** | 3.030 | 100% tọa độ GPS chuẩn, 0 tọa độ giả |
| **Khoảng giá niêm yết** | 761 | Có cờ `has_price = True` (2.269 quán cờ `False`, dùng neutral fit 0.50) |
| **Tổng số đánh giá** | **20.542** | 0 đánh giá mồ côi (100% liên kết hợp lệ đến 793 quán Foody) |
| **Độ phủ hành chính** | 22/22 Quận/Huyện | Chuẩn hóa theo danh mục chính quyền TP.HCM |

---

## 4. Các Quy tắc Nghiệp vụ Cốt lõi

### 4.1. Quy tắc Ưu tiên Quận/Huyện (District Priority Rule)
1. **Quận chính có $\ge 10$ quán phù hợp**: Trả về Top 10 hoàn toàn thuộc quận chính. Tuyệt đối **không** lấy quán từ quận lân cận (`is_expanded_to_neighbors = False`).
2. **Quận chính có $N < 10$ quán (ví dụ 7 quán)**: Lấy toàn bộ 7 quán quận chính, bổ sung thêm $10 - N = 3$ quán từ các quận liền kề có cự ly gần nhất (`is_expanded_to_neighbors = True`).
3. **Quận chính có 3 quán**: Lấy toàn bộ 3 quán quận chính, bổ sung 7 quán từ các quận liền kề.
4. **Khu vực hẻo lánh tổng cộng $< 10$ quán**: Trả về đúng số lượng thực tế tìm thấy. **Tuyệt đối không tự bịa thêm quán giả**.
5. **Minh bạch nhãn hiển thị**: Giữ nguyên tên quận thực tế của quán và gắn cờ `is_neighbor_district = True` cho quán quận lân cận để UI hiển thị tag phù hợp.

### 4.2. Xử lý Công bằng trong TOPSIS (Fair Imputation)
- **Chuẩn hóa Vector**: $r_{ij} = x_{ij} / \sqrt{\sum x_{kj}^2}$, tính khoảng cách $S_i^+$ đến nghiệm lý tưởng $A^+$ và $S_i^-$ đến nghiệm tồi nhất $A^-$.
- **Không phạt điểm 0**: Quán OSM không có review sẽ được gán kỳ vọng trung lập từ phân phối tổng thể (Prior Bayesian mean = 0.66 trên thang 1.0; ABSA mean = 0.50). Quán thiếu khoảng giá nhận giá trị trung vị phân khúc.
- **Bảo toàn ưu thế Foody**: Các quán Foody có điểm đánh giá thật cao ($\ge 8.5$) và tỷ lệ lãng mạn cao ($\ge 80\%$) sẽ cạnh tranh tự nhiên và xếp hạng trên các quán chưa có review.

### 4.3. Chống Ảo giác (Anti-Hallucination) & Fallback
- Gemini chỉ nhận danh sách ứng viên đã lọc và xếp hạng bởi TOPSIS.
- Prompt yêu cầu trả về ID có trong danh sách.
- Bộ lọc `response_parser.py` sẽ tự động loại bỏ bất kỳ ID nào không thuộc danh sách ứng viên.
- Nếu Gemini API không có key, timeout, hoặc trả về lỗi cú pháp: Hệ thống tự động kích hoạt **TOPSIS Fallback**, sinh lý do tiếng Việt ấm áp, thuyết phục dựa trên các khía cạnh ABSA thật mà không làm gián đoạn trải nghiệm người dùng.

---

## 5. Cài đặt & Chạy Thử nghiệm

### 5.1. Cài đặt môi trường
Yêu cầu Python >= 3.10:
```bash
pip install -r LoveSpot/AI_service/requirements.txt
```

### 5.2. Chạy toàn bộ 22 Unit & Integration Tests
Có thể chạy trực tiếp bằng script kiểm thử độc lập:
```bash
python LoveSpot/AI_service/tests/run_all_tests.py
```
Hoặc dùng pytest:
```bash
pytest LoveSpot/AI_service/tests -v
```

Kết quả: **22/22 tests PASSED 100%**.

### 5.3. Sử dụng trong code Python
```python
from LoveSpot.AI_service.service import LoveSpotAiService
from LoveSpot.AI_service.schemas import PlaceSuggestionRequest

# Khởi tạo service (sử dụng venues_master.csv và reviews.csv)
service = LoveSpotAiService()

# Gợi ý địa điểm theo yêu cầu
request = PlaceSuggestionRequest(
    district="Quận 1",
    budgetMax=350000,
    forCouple=True,
    note="Buổi hẹn đầu lãng mạn, ấm cúng",
    interests=["lãng mạn", "view đẹp"],
    limit=10
)

response = service.suggest_places(request)
for place in response.places:
    print(f"[{place.rank}] {place.name} ({place.district}) - {place.reason}")
```

---

## 6. Khả năng Tương thích với Backend (Đắc)

Contract của `AI_service` tương thích trực tiếp với định nghĩa C# tại:
`LoveSpot/backend/src/Lovespot.DataAccess/External/AiClient.cs`

- `PlaceSuggestionRequest` nhận `district`, `budgetMax`, `coupleBudget`, `forCouple`, `note`, `limit`, `interests`, `area`.
- `PlaceSuggestionsResponse` trả về danh sách `places` với `place_id`, `uuid`, `name`, `district`, `price_min`, `price_max`, `rating`, `reason`, `is_neighbor_district`.
- `PlanGenerationRequest` và `PlanGenerationResponse` hỗ trợ lập kế hoạch với Quán Neo (`anchor_venue_id`) và lịch trình từng chặng có mốc thời gian rõ ràng.

