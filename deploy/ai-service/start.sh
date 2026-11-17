#!/bin/sh
# Khởi động AI_service. Bắt buộc có khóa nội bộ AI_SERVICE_API_KEY (backend gửi header X-Api-Key cùng giá trị, Ai:ApiKey).
# OPENROUTER_API_KEY để trống thì AI_service dùng TOPSIS (không gọi model ngôn ngữ).
# Dữ liệu: AI_DATA_DIR (compose đặt /data, mount từ ./data); bỏ trống là /app/data.
set -eu

if [ -z "${AI_SERVICE_API_KEY:-}" ]; then
  echo "LỖI: chưa đặt AI_SERVICE_API_KEY (file .env ở gốc repo, xem .env.example và README mục \"Chạy trên máy mới\")." >&2
  exit 1
fi

data_dir="${AI_DATA_DIR:-/app/data}"
if [ ! -f "$data_dir/venues_master.csv" ]; then
  echo "CẢNH BÁO: không thấy $data_dir/venues_master.csv; AI_service chạy nhưng không có dữ liệu xếp hạng (0 quán)." >&2
  echo "          Tải dữ liệu: scripts/fetch-data.sh (hoặc .ps1) ở gốc repo, rồi khởi động lại container." >&2
fi

exec uvicorn main:app --host 0.0.0.0 --port 8000
