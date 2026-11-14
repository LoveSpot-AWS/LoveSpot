"""Thử model trong Ollama bằng tay, không cần backend hay cơ sở dữ liệu.

Dùng các địa điểm trong backend/db/sql/staging_seed.sql làm ứng viên, gửi đúng prompt và JSON như backend.

    python ai/playground.py                       # mặc định qwen3:8b
    python ai/playground.py --model lovespot-ai   # model đã fine-tune
"""

from __future__ import annotations

import argparse
import json
import re
import sys
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import lovespot_data as ld  # noqa: E402
from evaluate import chat  # noqa: E402

SEED = ld.ROOT.parent / "backend" / "db" / "sql" / "staging_seed.sql"
STR = r"'((?:[^']|'')*)'"
PLACE_ROW = re.compile(rf"\('(5a[0-9a-f-]+)', {STR}, {STR}, {STR}, ([\d.]+), ([\d.]+), {STR}, (\d+|NULL), (\d+|NULL)")
TAG_ROW = re.compile(r"\('(5a[0-9a-f-]+)', '([^']+)'\)")


def seed_places() -> list[ld.Place]:
    sql = SEED.read_text(encoding="utf-8")
    places = {}
    for m in PLACE_ROW.finditer(sql):
        pid, _ext, name, _addr, lat, lng, cat, pmin, pmax = m.groups()
        places[pid] = ld.Place(pid, name.replace("''", "'"), cat, None if pmin == "NULL" else int(pmin),
                               None if pmax == "NULL" else int(pmax), float(lat), float(lng), [])
    for pid, tag in TAG_ROW.findall(sql.split("INSERT INTO place_tags", 1)[1].split(";", 1)[0]):
        if pid in places:
            places[pid].tags.append(tag)
    return list(places.values())


def ask(prompt: str, default: str = "") -> str:
    value = input(f"{prompt}{f' [{default}]' if default else ''}: ").strip()
    return value or default


def as_list(text: str) -> list[str]:
    return [x.strip() for x in text.split(",") if x.strip()]


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--model", default="qwen3:8b")
    ap.add_argument("--base-url", default="http://localhost:11434")
    args = ap.parse_args()
    think = False if args.model.startswith("qwen3") else None

    places = seed_places()
    names = {p.id: p.name for p in places}
    print(f"Model: {args.model}. Ứng viên ({len(places)} quán trong staging_seed.sql):")
    for p in places:
        price = f"{p.price_min:,}–{p.price_max:,}đ".replace(",", ".") if p.price_min is not None else "chưa có giá"
        print(f"  - {p.name} ({p.category}, {price}){' [' + ', '.join(p.tags) + ']' if p.tags else ''}")

    while True:
        print("\n1) Gợi ý địa điểm   2) Tạo plan   q) Thoát")
        choice = ask("Chọn", "1").lower()
        if choice == "q":
            return
        task = "date-plans" if choice == "2" else "place-suggestions"
        mine = as_list(ask("Sở thích của bạn (phẩy ngăn cách)", "Cà phê"))
        partner = as_list(ask("Sở thích người ấy (bỏ trống nếu đi một mình)", ""))
        budget_text = ask("Ngân sách mỗi người, đồng (bỏ trống = không giới hạn)", "")
        note = ask("Ghi chú (thử cả câu lạc đề)", "") or None
        request: dict
        if task == "place-suggestions":
            request = {"user_interests": mine, "partner_interests": partner,
                       "budget_max": int(budget_text) if budget_text.isdigit() else None, "note": note,
                       "limit": int(ask("Số quán cần gợi ý (1-10)", "3")),
                       "candidates": [p.candidate() for p in places]}
        else:
            request = {"plan_date": ask("Ngày hẹn (yyyy-MM-dd)", "2026-11-21"),
                       "start_time": ask("Giờ bắt đầu (HH:mm:ss)", "18:00:00"),
                       "stops": int(ask("Số chặng (2-5)", "3")), "user_interests": mine, "partner_interests": partner,
                       "budget_max": int(budget_text) if budget_text.isdigit() else None, "note": note,
                       "candidates": [p.candidate() for p in places]}

        system, schema = ld.load_prompt(task)
        started = time.perf_counter()
        try:
            out = json.loads(chat(args.base_url, args.model, system, ld.to_json(request), schema, think, 180)["message"]["content"])
        except Exception as ex:  # noqa: BLE001
            print(f"Lỗi gọi model (backend sẽ trả 503 AI_UNAVAILABLE): {ex}")
            continue
        print(f"\nKết quả sau {time.perf_counter() - started:.1f}s:")
        items = out.get("stops") if task == "date-plans" else out.get("places")
        if task == "date-plans":
            print(f"  Tên plan: {out.get('title')}")
        for it in items or []:
            head = it.get("start_time", "")[:5] if task == "date-plans" else f"#{it.get('rank')}"
            name = names.get(it.get("place_id"), f"ID KHÔNG CÓ TRONG DỮ LIỆU ({it.get('place_id')}), backend sẽ bỏ")
            print(f"  {head}  {name}\n         → {it.get('reason')}")


if __name__ == "__main__":
    try:
        main()
    except (KeyboardInterrupt, EOFError):
        print()
