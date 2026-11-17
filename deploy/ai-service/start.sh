#!/bin/sh
# Khởi động AI_service. Bắt buộc có khóa nội bộ AI_SERVICE_API_KEY (backend gửi header X-Api-Key cùng giá trị, Ai:ApiKey).
# OPENROUTER_API_KEY để trống thì AI_service dùng TOPSIS (không gọi model ngôn ngữ).
set -eu

if [ -z "${AI_SERVICE_API_KEY:-}" ]; then
  echo "LỖI: chưa đặt AI_SERVICE_API_KEY (file .env ở gốc repo, xem .env.example và README mục \"Chạy trên máy mới\")." >&2
  exit 1
fi

if [ ! -f /app/data/venues_master.csv ]; then
  echo "CẢNH BÁO: không thấy /app/data/venues_master.csv; AI_service chạy nhưng không có dữ liệu xếp hạng nội bộ." >&2
  echo "          Tải dữ liệu: scripts/fetch-data.sh (hoặc .ps1), rồi khởi động lại container." >&2
fi

exec uvicorn main:app --host 0.0.0.0 --port 8000
