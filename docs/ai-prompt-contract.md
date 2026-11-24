# Prompt và JSON schema của AI (module AiPlans)

Bản 3, ngày 17/11/2026. Tài liệu nội bộ của backend.

**AI là service FastAPI riêng `AI_service`** (quyết định 17/11/2026, thay quyết định 15/11 "AI gộp vào backend"; Kiến trúc FE và
BE, mục 7). Module `AiPlans` kiểm giới hạn tốc độ, chọn địa điểm ứng viên từ database, gọi `AI_service` qua HTTP nội bộ (`HttpAiClient`, khóa
`X-Api-Key`) rồi loại `place_id` ngoài danh sách. `AI_service` xếp hạng bằng TOPSIS và có thể gọi model ngôn ngữ (OpenRouter chỉ
cho dev/demo, Bedrock ở production); không có model thì dùng TOPSIS thuần. Review cào chỉ nằm ở phía `AI_service`, làm tín hiệu
nội bộ (BR-PLC-21). Không fine-tune.

## 1. Luồng xử lý

1. **Kiểm giới hạn tốc độ** (BR-AI-02, BR-AI-19; từ 20/11/2026 không giới hạn lượt trong ngày): dưới khóa theo người dùng hoặc theo
   `client_ip_hash`, đếm mọi lần gọi trong 1 phút gần nhất; đủ `ai.rate_limit_per_minute` (mặc định 5, Admin chỉnh được) thì 429
   `AI_RATE_LIMITED` "Bạn thao tác quá nhanh, thử lại sau ít phút.", không gọi model, không lưu lần bị chặn.
2. **Lấy địa điểm ứng viên từ database**: chỉ địa điểm active, trong khung bản đồ, giá khởi điểm không quá ngân sách, theo danh mục
   và tag lọc; tối đa 50, xếp theo `CandidateRanking` (tag trùng sở thích, gần tâm khung bản đồ, mới cập nhật). Lọc theo giờ mở
   cửa chưa làm, chờ chốt cấu trúc `open_hours`.
3. **Gọi model** qua `IAiClient` với prompt chỉ cho phép chọn trong danh sách ứng viên, đầu ra JSON theo schema ở mục 3 và 4.
4. **Kiểm kết quả**: bỏ mọi `place_id` không có trong danh sách ứng viên; không còn id hợp lệ nào thì coi là AI lỗi (mục 5).
   Lưu mọi lần gọi vào `ai_requests` (BR-AI-05), kể cả lần lỗi và lần dự phòng; các lần này đều tính vào giới hạn tốc độ.

Bước 1, 2, 4 nằm ở lớp Business (`AiService`); bước 3 nằm ở lớp DataAccess (`External/AiClient.cs`).

## 2. Các bản `IAiClient`

Chọn bằng cấu hình `Ai:Client`:

| Giá trị | Dùng ở | Ghi chú |
| --- | --- | --- |
| `Fake` | Mặc định ở Development; staging (đang bật Demo) | Giả lập, không gọi `AI_service` (mục 7). Môi trường khác thì backend từ chối khởi động |
| `Http` | Gọi `AI_service` (local, staging, production) | `Ai:BaseUrl`, `Ai:ApiKey` (bắt buộc ngoài Development), `Ai:TimeoutSeconds` (mặc định 30). Contract ở mục 2a |
| `Ollama` | Chỉ chạy thử trên máy local | Đang ở PR `feature/ai-chat`, chưa có trên main |

Model ngôn ngữ (OpenRouter, Bedrock) do `AI_service` gọi, backend không gọi trực tiếp.

## 2a. Contract HTTP với `AI_service`

Đối chiếu với `AI_service` commit 110f21d (`schemas.py`, `service.py`). JSON snake_case. Backend **luôn** gửi `candidates`; khi có
`candidates`, `AI_service` chỉ trả `place_id` nằm trong danh sách đó.

| | Backend gửi | `AI_service` trả |
| --- | --- | --- |
| `POST v1/place-suggestions` | `user_interests`, `partner_interests`, `budget_max`, `note`, `limit`, `candidates[]` (`id`, `name`, `category`, `price_min`, `price_max`, `lat`, `lng`, `tags`) | `places[]` (`place_id`, `rank`, `reason`, kèm trường thêm backend bỏ qua), `tokens_used`, `fallback`, `fallback_reason` |
| `POST v1/date-plans` | `plan_date` (`yyyy-MM-dd`), `start_time` (`HH:mm:ss`), `stops`, sở thích, `budget_max`, `note`, `candidates[]` | `title`, `stops[]` (`order`, `place_id`, `start_time` dạng `HH:mm`, `reason`), `tokens_used`, `fallback`, `fallback_reason` |
| `GET health` | | Trạng thái, số quán; dùng làm healthcheck của container |

- **Id ứng viên:** `id` là `Place.Id`. Địa điểm nạp từ seed của `AI_service` có `Place.Id` = UUID v5 của `external_id`
  (`PlaceIds`, namespace `uuid5(NAMESPACE_DNS, "lovespot.app")`), trùng cột `uuid` của `venues_master.csv`, nên `AI_service` lấy
  được điểm, review nội bộ của quán. Quán tạo trong Lovespot (đề xuất, Shop) có id UUID v7: `AI_service` xếp hạng bằng giá trị trung tính.
- **Khóa:** header `X-Api-Key` = `Ai:ApiKey`; phía `AI_service` là biến `AI_SERVICE_API_KEY`. Ngoài Development thiếu khóa thì
  backend từ chối khởi động.
- **Lỗi:** mã HTTP khác 2xx (422, 401, 500…), hết thời gian, mất kết nối, JSON sai đều là `AiServiceException` (mục 6).
- **Gợi ý dự phòng (BR-AI-15, 20/11/2026):** khi model ngôn ngữ quá tải hoặc hết hạn mức (OpenRouter 429, hết thời gian, lỗi) mà
  `AI_service` vẫn trả kết quả xếp hạng theo điểm (TOPSIS), response ghi thêm:
  - `fallback` (bool, tùy chọn, mặc định `false`): `true` khi kết quả là dự phòng;
  - `fallback_reason` (string, tùy chọn): lý do ngắn, ví dụ `llm_rate_limited`, `llm_timeout`, `llm_unavailable`, `llm_invalid_plan`.
    Không ghi khóa, không ghi nội dung prompt hay câu trả lời của model.

  Backend (`HttpAiClient`) đọc hai trường này. `fallback = true`: vẫn trả 200 kèm kết quả, `fallback: true` và `fallbackReason`
  cho web, lưu `ai_requests` (BR-AI-05) với `response` có `"fallback": true` và `"fallback_reason"` để thống kê (không thêm cột).
  Thiếu trường thì coi là `false` (tương thích bản `AI_service` cũ).
- **Câu báo trên web (quyết định 20/11/2026):** chỉ hiện "Gợi ý cơ bản do AI đang quá tải." khi `fallbackReason` là
  `llm_rate_limited` (OpenRouter 429), `llm_timeout` hoặc `llm_http_error` (`showsFallbackNotice` trong
  `web/src/services/recommendationApi.ts`). Lý do khác thì vẫn hiện kết quả TOPSIS, không báo gì; đặc biệt `llm_unavailable`
  (chưa có model ngôn ngữ, không đặt `OPENROUTER_API_KEY`, chế độ TOPSIS cố định khi test): `AI_service` từ `04ce8b2` vẫn trả
  `fallback = true` với lý do này. Lý do khác của `AI_service`: `llm_invalid_json`, `llm_invalid_plan`, `llm_truncated` (đầu ra bị
  cắt ở `max_tokens`, `finish_reason = "length"`; từ 24/11/2026), đều không báo gì. Gợi ý quán gọi OpenRouter với
  `max_tokens = OPENROUTER_SUGGESTION_MAX_TOKENS`, lịch trình với `OPENROUTER_ITINERARY_MAX_TOKENS` (đều mặc định 2000).
  Mỗi lần gọi OpenRouter chờ tối đa `OPENROUTER_CALL_TIMEOUT_SECONDS` (mặc định 20 giây), tổng một yêu cầu tối đa
  `OPENROUTER_TOTAL_DEADLINE_SECONDS` (24 giây); backend chờ `AI_service` tối đa `Ai:TimeoutSeconds` (mặc định 30 giây).
- **Trường chưa dùng:** `district`, `anchor_venue_id`, `couple_budget`, `for_couple` (để PR sau).
| (trống) | | Mọi lần gọi báo lỗi, người dùng nhận 503 `AI_UNAVAILABLE` |

## 3. Quy ước dữ liệu

- JSON UTF-8, tên trường dạng `snake_case`.
- Id là UUID dạng chuỗi. Giờ dạng `HH:mm:ss`, theo giờ Việt Nam. Ngày dạng `yyyy-MM-dd`. Tiền là số nguyên VND.
- `tokens_used`: số token model đã dùng (nếu biết), lưu vào `ai_requests.tokens_used` để phân tích; có thể `null`.
- Prompt cấm model thêm chi tiết không có trong đầu vào (món ăn, view, giờ mở cửa, đánh giá) và coi `note` chỉ là mong muốn
  về buổi hẹn: yêu cầu khác trong `note` bị bỏ qua.

### Địa điểm ứng viên (`candidates[]`)

```json
{
  "id": "01a1bf95-d21b-7044-b890-69dfb57c60df",
  "name": "Cà phê Gió",
  "category": "Cà phê",
  "price_min": 30000,
  "price_max": 60000,
  "lat": 10.701,
  "lng": 106.7,
  "tags": ["Yên tĩnh", "Lãng mạn"]
}
```

`price_min`, `price_max` có thể `null` khi quán chưa có giá. Danh sách có từ 1 đến 50 phần tử.

## 4. Gợi ý địa điểm (UC-AI-01)

Đầu vào:

```json
{
  "user_interests": ["Cà phê"],
  "partner_interests": ["Xem phim"],
  "budget_max": 100000,
  "note": "muốn chỗ yên tĩnh để nói chuyện",
  "limit": 5,
  "candidates": [ { "id": "…", "name": "…", "category": "…", "price_min": 30000, "price_max": 60000, "lat": 10.701, "lng": 106.7, "tags": [] } ]
}
```

| Trường | Ý nghĩa |
| --- | --- |
| `user_interests` | Sở thích của người gọi; có thể rỗng |
| `partner_interests` | Sở thích của người kia khi gợi ý cho Couple (BR-AI-06); rỗng khi không phải Couple |
| `budget_max` | Ngân sách mỗi người; `null` là không giới hạn. Backend đã lọc theo `price_min` |
| `note` | Mô tả tự do của người dùng (tối đa 500 ký tự); có thể `null` |
| `limit` | Số địa điểm tối đa trả về (1–10) |

Đầu ra:

```json
{
  "places": [
    { "place_id": "01a1bf95-d21b-7044-b890-69dfb57c60df", "rank": 1, "reason": "Quán yên tĩnh, hợp sở thích cà phê của hai bạn." }
  ],
  "tokens_used": 812
}
```

- Chỉ id có trong `candidates`. `rank` bắt đầu từ 1, không trùng. Không quá `limit` phần tử.
- `reason`: một đến hai câu tiếng Việt, hiển thị thẳng cho người dùng.

## 5. Tạo plan hẹn hò (UC-AI-02)

Đầu vào:

```json
{
  "plan_date": "2030-01-01",
  "start_time": "17:30:00",
  "stops": 3,
  "user_interests": ["Cà phê"],
  "partner_interests": ["Xem phim"],
  "budget_max": 300000,
  "note": "kỷ niệm 1 năm",
  "candidates": [ … ]
}
```

| Trường | Ý nghĩa |
| --- | --- |
| `plan_date` | Ngày hẹn (từ hôm nay trở đi) |
| `start_time` | Giờ bắt đầu chặng đầu; backend mặc định 18:00 |
| `stops` | Số chặng cần tạo (2–5); backend chỉ gọi model khi có ít nhất `stops` ứng viên |

Đầu ra:

```json
{
  "title": "Tối kỷ niệm bên hồ",
  "stops": [
    { "place_id": "…", "order": 1, "start_time": "17:30:00", "reason": "Bắt đầu nhẹ nhàng với cà phê ngắm hoàng hôn." },
    { "place_id": "…", "order": 2, "start_time": "19:00:00", "reason": "Ăn tối ở nhà hàng hợp ngân sách." }
  ],
  "tokens_used": 1530
}
```

- `order` bắt đầu từ 1, không trùng; giờ các chặng tăng dần.
- Mỗi chặng là một địa điểm trong `candidates`; không lặp địa điểm.
- `title` tối đa 200 ký tự. `reason` hiển thị làm ghi chú của chặng (tối đa 500 ký tự).

## 6. Lỗi

`AI_service` không trả lời, hết thời gian (`Ai:TimeoutSeconds`), trả mã lỗi, JSON sai schema, hoặc không còn kết quả hợp lệ sau
bước 4: `IAiClient` ném `AiServiceException`, người dùng nhận 503 `AI_UNAVAILABLE` "Dịch vụ AI đang gặp sự cố. Thử lại sau."
(BR-AI-15). `AI_service` trả gợi ý dự phòng (`fallback = true`, mục 2a) không phải lỗi: người dùng nhận kết quả kèm thông báo. Không
ghi nội dung prompt hay câu trả lời vào log.

## 7. Bản giả lập

`Ai:Client = Fake` không gọi model. Bản này chấm điểm theo số tag và danh mục trùng sở thích, rồi theo mức giá so với ngân sách;
lý do theo mẫu câu; các chặng cách nhau 90 phút. Ghi chú có chứa `[ai-fail]` thì giả lập AI lỗi; có `[ai-fallback]` thì giả lập
gợi ý dự phòng do quá tải (`fallback = true`, `fallback_reason = "llm_rate_limited"`, BR-AI-15); có `[ai-no-llm]` thì giả lập dự
phòng vì chưa có model (`llm_unavailable`, web không báo). Chỉ chạy ở Development, hoặc
Staging đang bật chế độ Demo; môi trường khác thì backend từ chối khởi động.
