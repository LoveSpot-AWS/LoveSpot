"""Sinh dữ liệu huấn luyện cho model lovespot-ai.

Ví dụ:
    # Lấy địa điểm thật từ cơ sở dữ liệu local (cần: pip install "psycopg[binary]")
    python ai/build_dataset.py --dsn "postgresql://lovespot:lovespot@localhost:5432/lovespot"

    # Chưa có cơ sở dữ liệu: dùng file CSV theo docs/places-import-format.md, hoặc chỉ địa điểm giả
    python ai/build_dataset.py --csv duong/dan/places.csv
    python ai/build_dataset.py

Kết quả: ai/data/train.jsonl, ai/data/eval.jsonl. Mỗi dòng là một hội thoại system/user/assistant đúng dạng
backend gửi cho Ollama (OllamaAiClient), nên model học đúng thứ nó sẽ gặp khi chạy thật.
"""

from __future__ import annotations

import argparse
import json
import random
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import lovespot_data as ld  # noqa: E402


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--dsn", help="Chuỗi kết nối PostgreSQL để lấy địa điểm active")
    ap.add_argument("--csv", type=Path, help="File CSV địa điểm theo docs/places-import-format.md")
    ap.add_argument("--examples", type=int, default=3000, help="Tổng số mẫu (một nửa gợi ý, một nửa plan)")
    ap.add_argument("--synthetic-places", type=int, default=400, help="Số địa điểm giả trộn thêm")
    ap.add_argument("--real-share", type=float, default=0.3, help="Tỉ lệ mẫu chỉ dùng địa điểm thật (nếu có ≥ 5 quán)")
    ap.add_argument("--eval-share", type=float, default=0.1)
    ap.add_argument("--seed", type=int, default=42)
    ap.add_argument("--out", type=Path, default=ld.ROOT / "data")
    args = ap.parse_args()

    rng = random.Random(args.seed)
    real: list[ld.Place] = []
    if args.dsn:
        real += ld.load_places_from_db(args.dsn)
    if args.csv:
        real += ld.load_places_from_csv(args.csv)
    fake = ld.synthetic_places(rng, args.synthetic_places)
    print(f"Địa điểm thật: {len(real)}, địa điểm giả: {len(fake)}")
    if len(real) < 5:
        print("Ít hơn 5 địa điểm thật: chỉ dùng địa điểm giả. Model vẫn học được cách chọn trong ứng viên và từ chối ghi chú lạc đề.")

    interests = sorted(ld.INTEREST_MATCHES)
    records = []
    for i in range(args.examples):
        pool = real if len(real) >= 5 and rng.random() < args.real_share else fake
        builder = ld.place_example if i % 2 == 0 else ld.plan_example
        task = "place-suggestions" if i % 2 == 0 else "date-plans"
        request, answer = builder(rng, pool, interests)
        records.append(ld.chat_record(task, request, answer))

    rng.shuffle(records)
    n_eval = max(1, int(len(records) * args.eval_share))
    args.out.mkdir(parents=True, exist_ok=True)
    for name, part in (("eval", records[:n_eval]), ("train", records[n_eval:])):
        path = args.out / f"{name}.jsonl"
        with path.open("w", encoding="utf-8", newline="\n") as f:
            for r in part:
                f.write(json.dumps(r, ensure_ascii=False) + "\n")
        print(f"Đã ghi {len(part)} mẫu vào {path}")


if __name__ == "__main__":
    main()
