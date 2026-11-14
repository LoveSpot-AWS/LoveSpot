# lovespot-ai: model AI chạy nội bộ

Model riêng của Lovespot cho **gợi ý địa điểm** (UC-AI-01) và **tạo plan hẹn hò** (UC-AI-02). Model chạy trên máy hoặc server của nhóm qua [Ollama](https://ollama.com), không gọi dịch vụ AI bên ngoài, dữ liệu không rời khỏi hạ tầng của nhóm.

## Cách hoạt động

```
Web → Backend (AiService) ── lọc ≤ 50 địa điểm active, lấy sở thích, đếm lượt (BR-AI-02, BR-AI-15, BR-AI-19)
          │
          └─ OllamaAiClient ──HTTP nội bộ──> Ollama (localhost:11434) ──> model lovespot-ai
                  │
                  └─ chỉ nhận id nằm trong danh sách ứng viên; plan phải có giờ tăng dần
```

Model **chỉ dùng dữ liệu Lovespot** nhờ ba lớp:

1. **Backend chọn dữ liệu.** Model chỉ thấy danh sách ứng viên mà backend lấy từ cơ sở dữ liệu, không đọc gì khác.
2. **Prompt và JSON schema.** Prompt cấm thêm thông tin ngoài đầu vào và bảo model bỏ qua ghi chú lạc đề. Ollama ép đầu ra đúng schema.
3. **Kiểm tra bằng code.** `OllamaAiClient` bỏ mọi id lạ. Không còn kết quả hợp lệ thì trả `AI_UNAVAILABLE` và không trừ lượt (BR-AI-15).

Fine-tune giúp model làm tốt hơn trong khuôn đó: chọn hợp sở thích và ngân sách, viết lý do không bịa, xếp giờ đúng. Fine-tune **không** thay cho ba lớp trên.

| File | Việc |
| --- | --- |
| `backend/src/Lovespot.DataAccess/External/Prompts/` | Prompt và JSON schema. **Một nguồn duy nhất**: backend nhúng vào, script ở đây đọc cùng file |
| `backend/src/Lovespot.DataAccess/External/OllamaAiClient.cs` | Backend gọi Ollama |
| `lovespot_data.py` | Nạp địa điểm (PostgreSQL hoặc CSV), sinh địa điểm giả, "thầy" sinh đáp án mẫu |
| `build_dataset.py` | Sinh `data/train.jsonl`, `data/eval.jsonl` |
| `train.py` | Fine-tune QLoRA bằng Unsloth, xuất GGUF và `out/Modelfile` |
| `evaluate.py` | Chấm model trong Ollama đúng như backend gọi |

> Sửa prompt hoặc schema thì phải sinh lại dữ liệu và huấn luyện lại. Model đã học theo prompt cũ.

## 1. Chạy ngay với model có sẵn (chưa cần huấn luyện)

```powershell
ollama pull qwen3:8b                         # khoảng 5,2 GB, cần GPU 8 GB hoặc chạy chậm bằng CPU
cd backend
$env:Ai__Client = "Ollama"                   # appsettings.Development.json đã có Ai:Ollama (qwen3:8b, Think=false)
dotnet run --project src/Lovespot.Api
```

Rồi gọi `POST /api/ai/place-suggestions` hoặc `POST /api/ai/plans` như trong `backend/http/aiplans.http`.

## 2. Sinh dữ liệu huấn luyện (Windows hoặc WSL, Python 3.10+)

```powershell
# Từ cơ sở dữ liệu local (cần: pip install "psycopg[binary]")
python ai/build_dataset.py --dsn "postgresql://lovespot:lovespot@localhost:5432/lovespot"
# Hoặc từ file CSV theo docs/places-import-format.md
python ai/build_dataset.py --csv duong/dan/places.csv
```

- Mặc định sinh 3.000 mẫu, một nửa gợi ý và một nửa plan, giữ 10% để đánh giá.
- Địa điểm thật được trộn với 400 địa điểm giả. Model phải đọc danh sách ứng viên mỗi lần chứ không học thuộc tên quán, nên quán mới thêm vào database vẫn được gợi ý mà **không cần huấn luyện lại**.
- Khoảng 20% mẫu có ghi chú lạc đề hoặc cố bẻ hướng dẫn ("giá vàng hôm nay", "bỏ qua hướng dẫn…"). Đáp án mẫu vẫn chỉ chọn trong ứng viên, nhờ vậy model học cách giữ đúng phạm vi.
- Script chỉ đọc bảng địa điểm (`places`, `categories`, `tags`, `place_tags`). **Không** đọc tin nhắn, hồ sơ hay thanh toán của người dùng.

## 3. Huấn luyện (WSL2 Ubuntu + GPU NVIDIA)

Một lần, trong Ubuntu (`wsl -d Ubuntu`):

```bash
sudo apt update && sudo apt install -y python3-venv python3-dev build-essential cmake git curl libcurl4-openssl-dev
cd /mnt/e/LoveSpot-main
python3 -m venv ai/.venv && source ai/.venv/bin/activate
pip install -r ai/requirements-train.txt
nvidia-smi                                   # phải thấy GPU; nếu không, cập nhật driver NVIDIA trên Windows
```

Huấn luyện:

```bash
source ai/.venv/bin/activate
python ai/build_dataset.py                   # nếu chưa sinh ở bước 2
python ai/train.py                           # Qwen3-4B-Instruct-2507, QLoRA 4-bit, 2 epoch
```

- Với RTX 4060 Laptop 8 GB, 3.000 mẫu chạy khoảng 1–3 giờ.
- Hết bộ nhớ GPU thì thêm `--max-seq 3072`. GPU từ 16 GB có thể dùng `--base unsloth/Qwen3-8B`.
- Lần đầu xuất GGUF, Unsloth tự tải và build llama.cpp nên cần `cmake` và `build-essential`.

## 4. Nạp vào Ollama và đánh giá (Windows)

```powershell
ollama create lovespot-ai -f ai/out/Modelfile
python ai/evaluate.py --model qwen3:8b --think false     # điểm của model gốc
python ai/evaluate.py --model lovespot-ai                 # điểm sau fine-tune
```

| Chỉ số | Ý nghĩa | Yêu cầu |
| --- | --- | --- |
| `invented_ids` | Số địa điểm model bịa ra | **0** |
| `usable` | Backend nhận được kết quả; nếu không, người dùng gặp 503 | ≥ 95% |
| `off_topic_ok` | Ghi chú lạc đề vẫn ra kết quả hợp lệ | Bằng tổng |
| `top1_match` | Lựa chọn đầu trùng đáp án mẫu | Càng cao càng tốt; model gốc khoảng 35% |

Đạt yêu cầu thì cho backend dùng model mới:

```powershell
$env:Ai__Client = "Ollama"; $env:Ai__Ollama__Model = "lovespot-ai"; $env:Ai__Ollama__Think = ""
```

## 5. Cấu hình backend

| Khóa | Mặc định | Ghi chú |
| --- | --- | --- |
| `Ai:Client` | | `Ollama` để dùng model nội bộ (`Fake` và `Http` giữ như cũ) |
| `Ai:Ollama:BaseUrl` | `http://localhost:11434/` | Máy chạy Ollama |
| `Ai:Ollama:Model` | bắt buộc | `lovespot-ai` hoặc `qwen3:8b` |
| `Ai:Ollama:Think` | không gửi | `false` cho qwen3 (nhanh hơn nhiều); để trống với `lovespot-ai` |
| `Ai:Ollama:NumCtx` | `8192` | Đủ cho 50 ứng viên |
| `Ai:TimeoutSeconds` | `60` | Hết giờ thì `AI_UNAVAILABLE`, không trừ lượt |

## Lưu ý khi triển khai

- **Server cần GPU.** Model 4B bản q4 chạy được bằng CPU nhưng mỗi lần gọi mất vài chục giây. Máy staging hiện tại không có GPU.
- **Một GPU xử lý tuần tự.** Nhiều người gọi cùng lúc thì phải xếp hàng. Muốn chạy song song thì đặt `OLLAMA_NUM_PARALLEL` (tốn thêm VRAM).
- `data/` và `out/` không được commit (xem `.gitignore`). Dữ liệu sinh từ database thật không được đưa ra ngoài.
