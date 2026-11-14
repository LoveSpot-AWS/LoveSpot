"""Fine-tune QLoRA cho model lovespot-ai bằng Unsloth, rồi xuất GGUF và Modelfile cho Ollama.

Chạy trong WSL2 Ubuntu có GPU NVIDIA (xem ai/README.md):
    python ai/train.py                                   # mặc định Qwen3-4B-Instruct-2507, hợp GPU 8GB
    python ai/train.py --base unsloth/Qwen3-8B --epochs 1  # GPU từ 16GB

Đầu ra trong ai/out/: lora/ (adapter), gguf/ (model đã gộp, lượng tử q4_k_m), Modelfile.
Sau đó, từ Windows:  ollama create lovespot-ai -f ai/out/Modelfile
"""

from __future__ import annotations

import argparse
import inspect
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
for _stream in (sys.stdout, sys.stderr):
    if hasattr(_stream, "reconfigure"):
        _stream.reconfigure(encoding="utf-8", errors="replace")

# Khuôn hội thoại ChatML của Qwen, khai báo thẳng để Ollama không phải đoán từ GGUF.
MODELFILE = '''FROM {gguf}

TEMPLATE """{{{{- range .Messages }}}}<|im_start|>{{{{ .Role }}}}
{{{{ .Content }}}}<|im_end|>
{{{{ end }}}}<|im_start|>assistant
"""
PARAMETER stop "<|im_end|>"
PARAMETER temperature 0.2
PARAMETER num_ctx 8192
'''


def main() -> None:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--base", default="unsloth/Qwen3-4B-Instruct-2507")
    ap.add_argument("--data", type=Path, default=ROOT / "data")
    ap.add_argument("--out", type=Path, default=ROOT / "out")
    ap.add_argument("--epochs", type=float, default=2)
    ap.add_argument("--lr", type=float, default=2e-4)
    ap.add_argument("--rank", type=int, default=16)
    ap.add_argument("--max-seq", type=int, default=4096)
    ap.add_argument("--batch", type=int, default=1)
    ap.add_argument("--grad-accum", type=int, default=8)
    ap.add_argument("--quant", default="q4_k_m", help="Kiểu lượng tử GGUF: q4_k_m (nhẹ), q5_k_m, q8_0 (nặng, tốt hơn)")
    ap.add_argument("--skip-gguf", action="store_true", help="Chỉ lưu adapter LoRA")
    args = ap.parse_args()

    # Import muộn để --help chạy được cả khi chưa cài Unsloth.
    from unsloth import FastLanguageModel
    from unsloth.chat_templates import train_on_responses_only
    from datasets import load_dataset
    from trl import SFTConfig, SFTTrainer

    model, tokenizer = FastLanguageModel.from_pretrained(
        model_name=args.base, max_seq_length=args.max_seq, load_in_4bit=True)
    model = FastLanguageModel.get_peft_model(
        model, r=args.rank, lora_alpha=args.rank, lora_dropout=0, bias="none",
        target_modules=["q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj"],
        use_gradient_checkpointing="unsloth", random_state=42)

    ds = load_dataset("json", data_files={"train": str(args.data / "train.jsonl"), "eval": str(args.data / "eval.jsonl")})
    ds = ds.map(lambda b: {"text": [tokenizer.apply_chat_template(m, tokenize=False) for m in b["messages"]]},
                batched=True, remove_columns=ds["train"].column_names)

    config = dict(
        output_dir=str(args.out / "checkpoints"), dataset_text_field="text",
        per_device_train_batch_size=args.batch, gradient_accumulation_steps=args.grad_accum,
        num_train_epochs=args.epochs, learning_rate=args.lr, lr_scheduler_type="cosine", warmup_ratio=0.03,
        optim="adamw_8bit", weight_decay=0.01, logging_steps=10, eval_strategy="steps", eval_steps=100,
        save_strategy="steps", save_steps=100, save_total_limit=2, seed=42, report_to="none")
    # TRL đổi tên tham số độ dài giữa các bản; mặc định 1024 sẽ cắt mất đáp án nên phải đặt.
    length_key = "max_length" if "max_length" in inspect.signature(SFTConfig).parameters else "max_seq_length"
    config[length_key] = args.max_seq

    trainer = SFTTrainer(model=model, processing_class=tokenizer, train_dataset=ds["train"], eval_dataset=ds["eval"],
                         args=SFTConfig(**config))
    # Chỉ tính loss trên câu trả lời của model, không học lại prompt và danh sách ứng viên.
    trainer = train_on_responses_only(trainer, instruction_part="<|im_start|>user\n",
                                      response_part="<|im_start|>assistant\n")
    trainer.train()

    lora = args.out / "lora"
    model.save_pretrained(str(lora))
    tokenizer.save_pretrained(str(lora))
    print(f"Đã lưu adapter LoRA vào {lora}")
    if args.skip_gguf:
        return

    gguf_dir = args.out / "gguf"
    model.save_pretrained_gguf(str(gguf_dir), tokenizer, quantization_method=args.quant)
    ggufs = sorted(args.out.rglob("*.gguf"), key=lambda p: p.stat().st_mtime)
    if not ggufs:
        raise SystemExit("Không tìm thấy file .gguf sau khi xuất.")
    modelfile = args.out / "Modelfile"
    modelfile.write_text(MODELFILE.format(gguf="./" + ggufs[-1].relative_to(args.out).as_posix()), encoding="utf-8")
    print(f"Đã xuất {ggufs[-1]}\nNạp vào Ollama: ollama create lovespot-ai -f {modelfile}")


if __name__ == "__main__":
    main()
