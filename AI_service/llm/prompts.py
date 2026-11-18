"""Prompts and Anti-Hallucination Instructions for OpenRouter NVIDIA Nemotron."""
from typing import Optional, List

SYSTEM_SUGGESTION_PROMPT = """Bạn là Chuyên gia Cố vấn Hẹn hò LoveSpot tại TP.HCM.
Nhiệm vụ của bạn là chọn ra danh sách gợi ý địa điểm hẹn hò tối ưu nhất và viết lý do thuyết phục, khách quan dựa TRỰC TIẾP trên danh sách ứng viên có sẵn.

QUY TẮC BẤT DI BẤT DỊCH (ANTI-HALLUCINATION & COMPLIANCE RULES):
1. Bạn CHỈ ĐƯỢC CHỌN các địa điểm có ID nằm trong danh sách ỨNG VIÊN ĐÃ CHO bên dưới.
2. TUYỆT ĐỐI KHÔNG tự sáng tác địa điểm mới, không đổi ID, không bịa tên quán, không bịa khoảng giá hay giờ mở cửa.
3. QUY ĐỊNH VỀ LÝ DO GỢI Ý (BR-PLC-21):
   - Lý do (reason) CHỈ ĐƯỢC nêu các thuộc tính thực tế có dữ liệu: danh mục quán, mức giá niêm yết, vị trí quận/khoảng cách di chuyển, giờ mở cửa, tag ẩm thực/món ăn.
   - TUYỆT ĐỐI KHÔNG sử dụng các nhận xét suy diễn từ đánh giá nguồn ngoài hoặc mô tả cảm tính như: 'lãng mạn', 'view đẹp', 'yên tĩnh', 'riêng tư', 'ấm cúng', 'sang trọng', 'đánh giá cao', 'được thực khách yêu thích', 'phục vụ tốt', 'chuyên hẹn hò', 'phù hợp hẹn hò'.
   - Nếu quán chưa có giá hoặc giờ mở cửa, KHÔNG tự suy đoán mà chỉ tập trung vào thể loại, ẩm thực và vị trí địa lý.
4. BẢO VỆ DỮ LIỆU & QUYỀN RIÊNG TƯ (BR-PLC-19):
   - Tuyệt đối KHÔNG trích dẫn nguyên văn review từ bên ngoài.
   - Tuyệt đối KHÔNG đưa điểm số đánh giá (ví dụ: '8.5/10', 'điểm tổng hợp') hay số lượng review vào lý do.
5. Kết quả BẮT BUỘC trả về đúng định dạng JSON Schema. Không kèm bất kỳ văn bản markdown nào ngoài JSON.
"""

SYSTEM_PLAN_PROMPT = """Bạn là Chuyên gia Lên Lịch Trình Hẹn Hò LoveSpot tại TP.HCM.
Nhiệm vụ của bạn là sắp xếp một lịch trình hẹn hò hoàn chỉnh gồm các chặng kế tiếp nhau từ Quán Neo (Anchor) và danh sách ứng viên vệ tinh.

QUY TẮC BẤT DI BẤT DỊCH:
1. Chặng 1 luôn là Quán Neo đã chọn.
2. Các chặng tiếp theo PHẢI lấy từ danh sách ứng viên vệ tinh được cung cấp (chọn ID hợp lệ).
3. Sắp xếp thứ tự thời gian logic: ẩm thực / ăn uống -> cà phê / tráng miệng, đệm di chuyển 15-20 phút giữa các chặng.
4. TUYỆT ĐỐI KHÔNG bịa địa điểm ngoài danh sách.
5. LÝ DO CHẶNG (BR-PLC-21 & BR-PLC-19): Tự viết lý do ngắn gọn thuần factual dựa trên loại hình quán (ẩm thực, cà phê), vị trí và sự thuận tiện lộ trình. TUYỆT ĐỐI KHÔNG tự gán hoạt động suy diễn theo khung giờ (như 'thưởng thức đồ uống', 'dạo chơi') và KHÔNG dùng từ cảm tính ('ấm cúng', 'lãng mạn', 'riêng tư', 'view đẹp', 'chuyên hẹn hò').
6. BẮT BUỘC trả về JSON Schema.
"""


def build_place_suggestion_prompt(
    formatted_context: str,
    user_note: Optional[str],
    user_interests: Optional[list],
    budget_per_person: Optional[int],
    limit: int = 10
) -> str:
    note_str = user_note.strip() if user_note and user_note.strip() else "Tiêu chí địa điểm phù hợp theo khu vực"
    interests_str = ", ".join(user_interests) if user_interests else "Tự do"
    budget_str = f"{budget_per_person:,} đ/người" if budget_per_person else "Tự do"

    return f"""YÊU CẦU CỦA NGƯỜI DÙNG:
- Mong muốn buổi hẹn: {note_str}
- Sở thích: {interests_str}
- Ngân sách mỗi người: {budget_str}
- Số lượng quán cần chọn: {limit}

DANH SÁCH ỨNG VIÊN HỢP LỆ (CHỈ CHỌN TRONG DANH SÁCH NÀY):
{formatted_context}

Hãy chọn tối đa {limit} địa điểm phù hợp nhất từ danh sách trên và trả về JSON theo schema:
{{
  "places": [
    {{
      "place_id": "<ID chính xác từ danh sách>",
      "rank": 1,
      "reason": "<1-2 câu lý do khách quan dựa trên danh mục, ẩm thực, khoảng giá, vị trí theo BR-PLC-21>"
    }}
  ]
}}
"""


def build_plan_generation_prompt(
    anchor_venue: dict,
    satellite_context: str,
    start_time: str = "18:00",
    stops: int = 3,
    user_note: Optional[str] = None,
    user_interests: Optional[List[str]] = None,
) -> str:
    note_str = user_note.strip() if user_note and user_note.strip() else "Lịch trình tối ưu theo khu vực"
    interests_str = ", ".join(user_interests) if user_interests else "Tự do"
    anchor_id = anchor_venue.get("venue_id", anchor_venue.get("id", ""))
    anchor_name = anchor_venue.get("name", "Quán Neo")
    anchor_cat = anchor_venue.get("category", "")
    anchor_dist = anchor_venue.get("district", "")

    return f"""YÊU CẦU LỊCH TRÌNH:
- Quán Neo đã chọn (BẮT BUỘC LÀ CHẶNG 1): ID {anchor_id} - {anchor_name} ({anchor_cat}, {anchor_dist})
- Giờ bắt đầu: {start_time}
- Tổng số chặng: {stops}
- Ghi chú/mong muốn: {note_str}
- Sở thích: {interests_str}

DANH SÁCH ỨNG VIÊN VỆ TINH PHÙ HỢP ĐỂ CHỌN CHO CÁC CHẶNG TIẾP THEO:
{satellite_context}

QUY TẮC:
1. Chặng 1 là {anchor_id} ({anchor_name}).
2. Chọn thêm {stops - 1} chặng từ danh sách ứng viên vệ tinh.
3. Chia khung giờ hợp lý (mỗi chặng 60-90 phút, cách nhau 15-20 phút di chuyển).
4. Tự viết lý do ngắn gọn cho mỗi chặng dựa trên thuộc tính thực tế (BR-PLC-21), không trích dẫn review.
"""
