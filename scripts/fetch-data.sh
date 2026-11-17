#!/bin/bash
# Tải dữ liệu quán cào và review từ bucket S3 riêng tư về máy (không có trong git, quyết định 17/11/2026):
#   s3://<bucket>/ai-service/venues_master.csv        → AI_service/data/venues_master.csv   (AI_service đọc khi khởi động)
#   s3://<bucket>/ai-service/reviews.csv              → AI_service/data/reviews.csv         (tín hiệu nội bộ, BR-PLC-21)
#   s3://<bucket>/import/places_seed_valid_3030.csv   → data/import/places_seed_valid_3030.csv (nạp bằng Lovespot.Tools)
# Chạy từ gốc repo: bash scripts/fetch-data.sh
# Biến (môi trường hoặc file .env ở gốc repo): LOVESPOT_DATA_BUCKET (bắt buộc), AWS_PROFILE (tùy chọn). Đăng nhập AWS bằng tài khoản
# của chính người chạy (aws configure hoặc aws sso login); script không nhận khóa.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
die() { echo "LỖI: $*" >&2; exit 1; }

# Đọc từng biến trong .env (không source cả file).
env_value() { [ -f "$ROOT/.env" ] && { grep -E "^$1=" "$ROOT/.env" || true; } | tail -n 1 | cut -d= -f2- | tr -d '\r' || true; }
BUCKET="${LOVESPOT_DATA_BUCKET:-$(env_value LOVESPOT_DATA_BUCKET)}"
PROFILE="${AWS_PROFILE:-$(env_value AWS_PROFILE)}"
if [ -n "$PROFILE" ]; then export AWS_PROFILE="$PROFILE"; else unset AWS_PROFILE || true; fi

[ -n "$BUCKET" ] || die "chưa đặt LOVESPOT_DATA_BUCKET (biến môi trường hoặc file .env, xem .env.example). Bucket chưa tạo thì hỏi chủ dự án."
command -v aws >/dev/null || die "chưa cài AWS CLI v2 (https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html)."

if ! err="$(aws s3api head-bucket --bucket "$BUCKET" 2>&1)"; then
  case "$err" in
    *404*|*NotFound*|*NoSuchBucket*) die "bucket \"$BUCKET\" không tồn tại (chưa tạo hoặc sai tên).";;
    *403*|*Forbidden*|*AccessDenied*) die "tài khoản AWS hiện tại không có quyền đọc bucket \"$BUCKET\" (kiểm tra AWS_PROFILE, quyền s3:ListBucket, s3:GetObject).";;
    *credentials*|*Unable\ to\ locate*|*expired*|*Token*) die "chưa đăng nhập AWS hoặc phiên đã hết hạn: chạy aws configure hoặc aws sso login${PROFILE:+ --profile $PROFILE}.";;
    *) die "không kiểm tra được bucket \"$BUCKET\": $err";;
  esac
fi

fetch() { # <khóa trong bucket> <đích>
  mkdir -p "$(dirname "$ROOT/$2")"
  aws s3 cp --only-show-errors "s3://$BUCKET/$1" "$ROOT/$2" || die "không tải được s3://$BUCKET/$1 (thiếu file trong bucket?)."
  echo "Đã tải $2 ($(wc -l < "$ROOT/$2") dòng)"
}

fetch ai-service/venues_master.csv AI_service/data/venues_master.csv
fetch ai-service/reviews.csv AI_service/data/reviews.csv
fetch import/places_seed_valid_3030.csv data/import/places_seed_valid_3030.csv
echo "Xong. Các file này nằm trong .gitignore, không commit."
