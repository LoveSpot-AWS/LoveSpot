#!/bin/bash
# Sao lưu database staging: pg_dump (định dạng custom) vào /home/ubuntu/backups, giữ 7 bản mới nhất.
# Bản sao lưu chứa dữ liệu người dùng: thư mục 700, file 600 (umask 077). Chạy bằng user ubuntu (nhóm docker).
#   Chạy tay:  ~/lovespot/scripts/backup-staging.sh [tiền-tố]      (tiền tố mặc định "daily"; auto-deploy dùng "predeploy")
#   Cron:      xem scripts/install-backup-cron.sh
# LƯU Ý: bản sao lưu nằm cùng ổ EBS với database: chống lỗi dữ liệu, xóa nhầm; KHÔNG chống mất máy hay mất ổ. Chép lên S3 làm sau.
set -euo pipefail
umask 077

REPO_DIR="${REPO_DIR:-/home/ubuntu/lovespot}"
BACKUP_DIR="${BACKUP_DIR:-/home/ubuntu/backups}"
KEEP="${KEEP:-7}"
PREFIX="${1:-daily}"

mkdir -p "$BACKUP_DIR"
chmod 700 "$BACKUP_DIR"

cd "$REPO_DIR"
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
target="$BACKUP_DIR/lovespot-${stamp}-${PREFIX}.dump"
tmp="$target.part"

# Ghi ra file tạm rồi mới đổi tên: lỗi giữa chừng không để lại bản sao lưu dở dang trông như bản tốt.
if ! docker compose -f docker-compose.staging.yml --env-file .env.staging exec -T db \
    pg_dump -U lovespot -d lovespot -Fc > "$tmp"; then
  rm -f "$tmp"
  echo "$(date -u +%FT%TZ) LỖI: pg_dump thất bại" >&2
  exit 1
fi
if [ ! -s "$tmp" ]; then
  rm -f "$tmp"
  echo "$(date -u +%FT%TZ) LỖI: bản sao lưu rỗng" >&2
  exit 1
fi
mv "$tmp" "$target"
chmod 600 "$target"

# Giữ KEEP bản mới nhất (tính chung bản hằng ngày và bản trước khi deploy).
ls -1t "$BACKUP_DIR"/lovespot-*.dump 2>/dev/null | tail -n +"$((KEEP + 1))" | while read -r old; do rm -f -- "$old"; done

echo "$(date -u +%FT%TZ) OK $(basename "$target") $(du -h "$target" | cut -f1)"
