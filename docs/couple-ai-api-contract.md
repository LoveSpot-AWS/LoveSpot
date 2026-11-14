# Hợp đồng couple-ai-api

Bản 1, ngày 09/11/2026. Dành cho nhóm làm dịch vụ AI (`couple-ai-api`) và backend Lovespot (module AiPlans).

## 1. Phân việc

| Việc | Ai làm |
| --- | --- |
| Kiểm tra người dùng đã đăng nhập, là Member (BR-AI-01, BR-AI-11) | Backend |
| Đếm lượt AI mỗi ngày, chặn khi hết lượt (BR-AI-02, BR-AI-04, BR-AI-15) | Backend |
| Lưu mỗi lần gọi vào `ai_requests` (BR-AI-05) | Backend |
| Lọc địa điểm ứng viên: chỉ địa điểm đang hoạt động, theo khu vực, ngân sách, danh mục; tối đa 50 | Backend |
| Lấy sở thích của người dùng, và của người kia khi là Couple (BR-AI-06) | Backend |
| Chấm điểm, chọn quán trong danh sách ứng viên, xếp thứ tự, gợi ý giờ, viết lý do; gọi Bedrock | couple-ai-api |

couple-ai-api **không** đọc cơ sở dữ liệu Lovespot, **không** đếm lượt và **chỉ** được trả id nằm trong danh sách ứng viên backend gửi. Backend bỏ mọi id lạ; nếu không còn id hợp lệ nào, backend coi là AI lỗi (không trừ lượt).

## 2. Quy ước chung

- Giao thức: HTTPS, `POST`, thân JSON UTF-8, tên trường dạng `snake_case`.
- Xác thực: header `X-Api-Key: <khóa>` (backend đọc từ cấu hình `Ai:ApiKey`).
- Địa chỉ gốc: cấu hình `Ai:BaseUrl` ở backend, ví dụ `https://couple-ai.internal/`.
- Thời gian chờ: backend chờ tối đa 30 giây (`Ai:TimeoutSeconds`). Quá thời gian thì coi là lỗi.
- Id là UUID dạng chuỗi. Giờ dạng `HH:mm:ss`, theo giờ Việt Nam. Ngày dạng `yyyy-MM-dd`. Tiền là số nguyên VND.
- Kết quả: `200` kèm JSON như mục 3, 4. Mọi mã khác `2xx`, hoặc JSON sai dạng, đều được backend coi là lỗi: người dùng nhận 503 `AI_UNAVAILABLE` và không bị trừ lượt.
- `tokens_used`: số token Bedrock đã dùng (nếu biết), backend lưu vào `ai_requests.tokens_used` để phân tích; có thể để `null`.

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

## 3. Gợi ý địa điểm: `POST v1/place-suggestions`

Yêu cầu:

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
| `partner_interests` | Sở thích của người kia khi gợi ý cho Couple; rỗng khi không phải Couple |
| `budget_max` | Ngân sách mỗi người; `null` là không giới hạn. Backend đã lọc theo `price_min` |
| `note` | Mô tả tự do của người dùng (tối đa 500 ký tự); có thể `null` |
| `limit` | Số địa điểm tối đa trả về (1–10) |

Kết quả:

```json
{
  "places": [
    { "place_id": "01a1bf95-d21b-7044-b890-69dfb57c60df", "rank": 1, "reason": "Quán yên tĩnh, hợp sở thích cà phê của hai bạn." }
  ],
  "tokens_used": 812
}
```

- `rank` bắt đầu từ 1, không trùng. Không quá `limit` phần tử.
- `reason`: một đến hai câu tiếng Việt, hiển thị thẳng cho người dùng.

## 4. Tạo plan hẹn hò: `POST v1/date-plans`

Yêu cầu:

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
| `stops` | Số chặng cần tạo (2–5); backend chỉ gọi khi có ít nhất `stops` ứng viên |

Kết quả:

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

## 5. Lỗi

couple-ai-api trả mã `4xx` hoặc `5xx` kèm JSON `{ "error": "<mã>", "message": "<mô tả>" }` để ghi log. Backend không phân biệt các mã: mọi lỗi đều thành 503 `AI_UNAVAILABLE` cho người dùng, không trừ lượt (BR-AI-15).

## 6. Bản giả lập ở backend

Môi trường Development dùng bản giả lập (`Ai:Client = Fake`), không gọi couple-ai-api. Bản này chấm điểm theo số tag và danh mục trùng sở thích, rồi theo mức giá so với ngân sách; lý do theo mẫu câu; các chặng cách nhau 90 phút. Ghi chú có chứa `[ai-fail]` thì giả lập dịch vụ lỗi. Backend không khởi động nếu bật bản giả lập ở môi trường khác Development.

## 7. Model chạy nội bộ (Ollama)

Thay cho couple-ai-api, backend có thể gọi thẳng model chạy nội bộ qua Ollama (`Ai:Client = Ollama`), không dùng dịch vụ AI bên ngoài. Hướng dẫn chạy, huấn luyện và đánh giá ở `ai/README.md`.

- Đầu vào của model là JSON yêu cầu ở mục 3 và mục 4, giữ nguyên chữ tiếng Việt. Đầu ra như mục 3 và mục 4, trừ `tokens_used`: backend tự tính bằng `prompt_eval_count + eval_count` của Ollama.
- Prompt và JSON schema đầu ra nằm ở `backend/src/Lovespot.DataAccess/External/Prompts`, được nhúng vào backend và dùng chung với script huấn luyện. Ollama ép đầu ra đúng schema.
- Backend (`OllamaAiClient`) bỏ id lạ, id trùng và chặng thiếu lý do, rồi đánh lại `rank` và `order` từ 1. Plan có giờ không tăng dần, sớm hơn `start_time` hoặc sai định dạng `HH:mm:ss` thì coi là lỗi, không tự sửa giờ.
- Lỗi xử lý như mục 5: mọi lỗi (Ollama không chạy, hết thời gian `Ai:TimeoutSeconds` (mặc định 60 giây), JSON sai, không còn kết quả hợp lệ) đều thành 503 `AI_UNAVAILABLE` và không trừ lượt (BR-AI-15).

## 8. Trợ lý chat (BR-AI-20..23)

Chỉ có ở `Ai:Client = Ollama` (và bản giả lập `Fake`); couple-ai-api chưa có, gọi thì backend trả 503 `AI_UNAVAILABLE`. Prompt và schema: `Prompts/chat.txt`, `Prompts/chat.schema.json`.

- Backend chọn tối đa 30 địa điểm active liên quan câu hỏi: cụm 1–3 từ của câu hỏi (và câu hỏi trước) so với tên tag, danh mục như sở thích, rồi theo thứ tự `CandidateRanking`. Không có địa điểm nào thì trả câu từ chối, không gọi AI.
- Đầu vào model: `{ "history": [{ "role", "content" }], "question", "places": [{ "id", "name", "category", "address", "price_min", "price_max", "tags" }] }`. Đầu ra: `{ "in_scope", "answer", "place_ids" }`.
- `in_scope = false`: backend trả câu từ chối cố định (BR-AI-21), không lấy lời model. `place_ids` lạ bị bỏ.
- Không trừ lượt AI mỗi ngày (BR-AI-22): phép đếm lượt bỏ qua `ai_requests` loại `chat`, nhưng mọi lần gọi vẫn được lưu (BR-AI-05). Member không giới hạn. Guest tối đa `ai.guest_chat_daily_limit` tin mỗi ngày cho mỗi IP (mặc định 10, migration `AiGuestChatLimit`, Admin chỉnh qua `PUT /api/admin/settings/ai.guest_chat_daily_limit`); hết thì 429 `AI_CHAT_LOGIN_REQUIRED` kèm `limit`, `used`, `resetsAt`, web mời đăng nhập. Kết quả trả `guestChatsRemaining` (null với Member).
- API: `POST /api/ai/chat` (Guest và Member), `GET /api/ai/chat/conversations`, `GET`/`DELETE /api/ai/chat/conversations/{id}` (Member, BR-AI-23). Bảng `ai_chat_conversations`, `ai_chat_messages` (migration `AiChat`).
