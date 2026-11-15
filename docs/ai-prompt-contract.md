# Prompt và JSON schema của AI (module AiPlans)

Bản 2, ngày 15/11/2026. Tài liệu nội bộ của backend, thay cho "Hợp đồng couple-ai-api" bản 1 (09/11/2026).

**Không còn service AI riêng.** Từ 15/11/2026 (Kiến trúc FE và BE, mục 7) bỏ `couple-ai-api`: module `AiPlans` trong backend tự
chọn địa điểm ứng viên, gọi model và kiểm kết quả. Tài liệu này mô tả dữ liệu backend đưa cho model và dữ liệu model phải trả.
Không fine-tune: chất lượng dựa vào prompt, schema và danh sách ứng viên.

## 1. Luồng xử lý

1. **Kiểm lượt** (BR-AI-02, BR-AI-04, BR-AI-19): dưới khóa theo người dùng hoặc theo `client_ip_hash`, hết lượt thì 429, không gọi model.
2. **Lấy địa điểm ứng viên từ database**: chỉ địa điểm active, trong khung bản đồ, giá khởi điểm không quá ngân sách, theo danh mục
   và tag lọc; tối đa 50, xếp theo `CandidateRanking` (tag trùng sở thích, gần tâm khung bản đồ, mới cập nhật). Lọc theo giờ mở
   cửa chưa làm, chờ chốt cấu trúc `open_hours`.
3. **Gọi model** qua `IAiClient` với prompt chỉ cho phép chọn trong danh sách ứng viên, đầu ra JSON theo schema ở mục 3 và 4.
4. **Kiểm kết quả**: bỏ mọi `place_id` không có trong danh sách ứng viên; không còn id hợp lệ nào thì coi là AI lỗi (mục 5).
   Lưu mọi lần gọi vào `ai_requests` (BR-AI-05), chỉ lần có kết quả mới tính lượt (BR-AI-15).

Bước 1, 2, 4 nằm ở lớp Business (`AiService`); bước 3 nằm ở lớp DataAccess (`External/AiClient.cs`).

## 2. Các bản `IAiClient`

Chọn bằng cấu hình `Ai:Client`:

| Giá trị | Dùng ở | Ghi chú |
| --- | --- | --- |
| `Fake` | Development, staging (đang bật Demo) | Giả lập, không gọi model (mục 6). Môi trường khác thì backend từ chối khởi động |
| `Ollama` | Chỉ chạy thử trên máy local | Đang ở PR `feature/ai-chat`, chưa có trên main |
| `Bedrock` | Production | Chưa làm. Xác thực bằng IAM role của máy (quyền `bedrock:InvokeModel`), không API key; chọn model sau khi kiểm tra có ở Singapore và giá |
| `Http` | Không dùng nữa | Bản gọi `couple-ai-api` cũ (`Ai:BaseUrl`, `Ai:ApiKey`), chờ bỏ (xem `TODO.md`) |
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

Model không trả lời, hết thời gian, JSON sai schema, hoặc không còn kết quả hợp lệ sau bước 4: `IAiClient` ném
`AiServiceException`, người dùng nhận 503 `AI_UNAVAILABLE` và không bị trừ lượt (BR-AI-15). Không ghi nội dung prompt hay câu
trả lời vào log.

## 7. Bản giả lập

`Ai:Client = Fake` không gọi model. Bản này chấm điểm theo số tag và danh mục trùng sở thích, rồi theo mức giá so với ngân sách;
lý do theo mẫu câu; các chặng cách nhau 90 phút. Ghi chú có chứa `[ai-fail]` thì giả lập AI lỗi. Chỉ chạy ở Development, hoặc
Staging đang bật chế độ Demo; môi trường khác thì backend từ chối khởi động.
