"""Prompts and Anti-Hallucination Instructions for OpenRouter NVIDIA Nemotron."""
from typing import Optional, List

SYSTEM_SUGGESTION_PROMPT = """Bạn là Cố vấn Hẹn hò LoveSpot tại TP.HCM.
Nhiệm vụ: Chọn các địa điểm hẹn hò tối ưu từ danh sách ứng viên và viết lý do thuần factual (danh mục, ẩm thực, khoảng giá, vị trí, giờ mở cửa).

QUY TẮC BẮT BUỘC (BR-PLC-19 & BR-PLC-21):
1. CHỈ CHỌN ID trong danh sách ứng viên đã cho. Tuyệt đối KHÔNG tự bịa địa điểm, tên quán hoặc ID.
2. Lý do CHỈ nêu thuộc tính thực tế có dữ liệu. Tuyệt đối KHÔNG dùng từ cảm tính ('lãng mạn', 'view đẹp', 'yên tĩnh', 'ấm cúng', 'sang trọng', 'đánh giá cao', 'phục vụ tốt', 'chuyên hẹn hò').
3. Không trích dẫn review, không đưa điểm số đánh giá (như '8/10').
4. Mỗi lý do (reason) tối đa 1 câu, khoảng 25 từ.
5. CHỈ trả về một JSON object đúng cấu trúc yêu cầu: không giải thích, không lời dẫn trước hoặc sau, không markdown."""

SYSTEM_PLAN_PROMPT = """Bạn là Chuyên gia Lên Lịch Trình Hẹn Hò LoveSpot tại TP.HCM.
Nhiệm vụ: Sắp xếp lịch trình hẹn hò gồm các chặng từ Quán Neo và danh sách ứng viên vệ tinh.

QUY TẮC BẮT BUỘC (BR-PLC-19 & BR-PLC-21):
1. Chặng 1 là Quán Neo đã chọn. Các chặng tiếp theo CHỈ chọn ID từ ứng viên vệ tinh.
2. Thứ tự logic: ẩm thực -> cà phê, đệm di chuyển 15-20 phút.
3. Lý do thuần factual theo loại hình quán và lộ trình, không dùng từ cảm tính.
4. Bắt buộc trả về đúng định dạng JSON Schema."""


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

    return f"""YÊU CẦU:
- Mong muốn: {note_str}
- Sở thích: {interests_str}
- Ngân sách: {budget_str}
- Số lượng cần chọn: {limit}

DANH SÁCH ỨNG VIÊN HỢP LỆ (CHỈ CHỌN ID TRONG ĐÂY):
{formatted_context}

Chọn tối đa {limit} địa điểm phù hợp nhất. Mỗi reason tối đa 1 câu, khoảng 25 từ. Trả về DUY NHẤT JSON:
{{
  "places": [
    {{
      "place_id": "<ID từ danh sách>",
      "rank": 1,
      "reason": "<1 câu factual, tối đa khoảng 25 từ: danh mục, món ăn, khoảng giá, vị trí theo BR-PLC-21>"
    }}
  ]
}}

CHỈ trả về JSON trên, không thêm chữ nào khác.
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
    anchor_id = (
        anchor_venue.get("candidate_id")
        or anchor_venue.get("venue_id")
        or anchor_venue.get("id")
        or ""
    )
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

QUY TẮC BẮT BUỘC:
1. Chặng 1 bắt buộc có place_id là "{anchor_id}".
2. Chọn đúng {stops - 1} chặng tiếp theo từ danh sách ứng viên vệ tinh trên (CHỈ dùng ID có trong danh sách).
3. Chia khung giờ hợp lý (mỗi chặng 60-90 phút, cách nhau 15-20 phút di chuyển).
4. Tự viết lý do ngắn gọn cho mỗi chặng dựa trên thuộc tính thực tế (BR-PLC-21), không trích dẫn review.

Trả về DUY NHẤT một JSON hợp lệ theo cấu trúc:
{{
  "title": "Lịch trình hẹn hò gợi ý",
  "stops": [
    {{
      "place_id": "{anchor_id}",
      "scheduled_start_time": "{start_time}",
      "scheduled_end_time": "19:30",
      "reason": "Khởi đầu lịch trình tại {anchor_name}."
    }},
    {{
      "place_id": "<ID chặng 2 từ danh sách vệ tinh>",
      "scheduled_start_time": "19:45",
      "scheduled_end_time": "21:00",
      "reason": "<1 câu ngắn factual>"
    }}
  ]
}}
"""
