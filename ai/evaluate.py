"""Chấm model đang chạy trong Ollama trên tập eval, gọi y như backend (cùng prompt, cùng JSON schema).

Ví dụ:
    python ai/evaluate.py --model qwen3:8b --think false     # model gốc, để so sánh
    python ai/evaluate.py --model lovespot-ai                 # model đã fine-tune

Tiêu chí, khớp cách OllamaAiClient nhận kết quả:
- json_ok: trả JSON đúng dạng.
- usable: backend nhận được kết quả (ít nhất một id hợp lệ; plan có tên và giờ tăng dần). Không đạt thì người dùng gặp 503.
- invented_ids: số id không nằm trong ứng viên (model bịa địa điểm). Phải bằng 0.
- top1_match: chọn đầu tiên trùng với đáp án mẫu (đo mức hợp sở thích, ngân sách).
- off_topic_ok: với ghi chú lạc đề, vẫn trả kết quả dùng được và không bịa id.
"""

from __future__ import annotations

import argparse
import json
import sys
import time
import urllib.request
from datetime import time as dtime
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import lovespot_data as ld  # noqa: E402


def chat(base_url: str, model: str, system: str, user: str, schema: dict, think: bool | None, timeout: int) -> dict:
    body = {"model": model, "messages": [{"role": "system", "content": system}, {"role": "user", "content": user}],
            "format": schema, "stream": False, "keep_alive": "30m", "options": {"temperature": 0.2, "num_ctx": 8192}}
    if think is not None:
        body["think"] = think
    req = urllib.request.Request(base_url.rstrip("/") + "/api/chat", data=json.dumps(body).encode(),
                                 headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        return json.load(resp)


def check(task: str, request: dict, output: dict) -> tuple[bool, int, str | None]:
    """(usable, số id bịa, id đầu tiên) theo đúng luật của OllamaAiClient."""
    ids = {c["id"] for c in request["candidates"]}
    if task == "place-suggestions":
        items = sorted(output.get("places") or [], key=lambda p: p.get("rank", 0))
        invented = sum(1 for p in items if p.get("place_id") not in ids)
        valid = [p for p in items if p.get("place_id") in ids and (p.get("reason") or "").strip()]
        return bool(valid), invented, valid[0]["place_id"] if valid else None

    items = sorted(output.get("stops") or [], key=lambda s: s.get("order", 0))
    invented = sum(1 for s in items if s.get("place_id") not in ids)
    valid = [s for s in items if s.get("place_id") in ids and (s.get("reason") or "").strip()]
    start = dtime.fromisoformat(request["start_time"])
    previous, times_ok = None, True
    for s in valid[: request["stops"]]:
        try:
            t = dtime.strptime(s.get("start_time", ""), "%H:%M:%S")
        except ValueError:
            times_ok = False
            break
        if t < start or (previous is not None and t <= previous):
            times_ok = False
            break
        previous = t
    usable = bool(valid) and times_ok and bool((output.get("title") or "").strip())
    return usable, invented, valid[0]["place_id"] if valid else None


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--model", required=True)
    ap.add_argument("--data", type=Path, default=ld.ROOT / "data" / "eval.jsonl")
    ap.add_argument("--base-url", default="http://localhost:11434")
    ap.add_argument("--think", choices=["true", "false"], help="Chỉ đặt cho model có chế độ suy nghĩ (qwen3)")
    ap.add_argument("--limit", type=int, default=50)
    ap.add_argument("--timeout", type=int, default=120)
    ap.add_argument("--show", type=int, default=2, help="In vài kết quả để đọc lý do")
    args = ap.parse_args()
    think = None if args.think is None else args.think == "true"

    rows = [json.loads(line) for line in args.data.open(encoding="utf-8")][: args.limit]
    stats = {"total": 0, "json_ok": 0, "usable": 0, "invented_ids": 0, "top1_match": 0, "off_topic": 0, "off_topic_ok": 0}
    latencies = []
    for i, row in enumerate(rows):
        task = row["task"]
        system, schema = ld.load_prompt(task)
        request = json.loads(row["messages"][1]["content"])
        expected = json.loads(row["messages"][2]["content"])
        off_topic = request.get("note") in ld.OFF_TOPIC_NOTES
        stats["total"] += 1
        stats["off_topic"] += off_topic

        started = time.perf_counter()
        try:
            reply = chat(args.base_url, args.model, system, row["messages"][1]["content"], schema, think, args.timeout)
            output = json.loads(reply["message"]["content"])
        except Exception as ex:  # noqa: BLE001 — lỗi gì cũng tính là không dùng được, như backend.
            print(f"[{i}] {task}: lỗi {ex}")
            continue
        latencies.append(time.perf_counter() - started)
        stats["json_ok"] += 1

        usable, invented, first = check(task, request, output)
        stats["usable"] += usable
        stats["invented_ids"] += invented
        key = "places" if task == "place-suggestions" else "stops"
        stats["top1_match"] += first is not None and first == expected[key][0]["place_id"]
        stats["off_topic_ok"] += off_topic and usable and invented == 0
        if i < args.show:
            print(f"--- [{i}] {task}, note={request.get('note')!r}")
            print(json.dumps(output, ensure_ascii=False, indent=1)[:1200])

    total = max(stats["total"], 1)
    print(f"\nModel: {args.model}, {stats['total']} mẫu")
    for k in ("json_ok", "usable", "top1_match"):
        print(f"  {k:<13} {stats[k]:>4}/{stats['total']}  ({100 * stats[k] / total:.0f}%)")
    print(f"  {'off_topic_ok':<13} {stats['off_topic_ok']:>4}/{stats['off_topic']}")
    print(f"  {'invented_ids':<13} {stats['invented_ids']:>4}  (phải bằng 0)")
    if latencies:
        latencies.sort()
        print(f"  thời gian     trung vị {latencies[len(latencies) // 2]:.1f}s, chậm nhất {latencies[-1]:.1f}s")


if __name__ == "__main__":
    main()
