#!/bin/bash
# Cài (hoặc cài lại) cron sao lưu database hằng ngày cho user ubuntu. Chạy lại nhiều lần không tạo dòng trùng.
#   ~/lovespot/scripts/install-backup-cron.sh
# Giờ chạy: 20:00 UTC = 03:00 giờ Việt Nam (máy EC2 dùng giờ UTC). Nhật ký: /home/ubuntu/backups/backup.log (quyền 600).
set -euo pipefail
umask 077

SCRIPT=/home/ubuntu/lovespot/scripts/backup-staging.sh
LOG=/home/ubuntu/backups/backup.log

if [ "$(id -un)" != "ubuntu" ]; then
  echo "Chạy bằng user ubuntu (không dùng sudo)." >&2
  exit 1
fi

# Không chmod file trong repo (git sẽ thấy đổi quyền và chặn checkout khi deploy); gọi qua bash.
mkdir -p /home/ubuntu/backups && chmod 700 /home/ubuntu/backups
touch "$LOG" && chmod 600 "$LOG"

line="0 20 * * * /bin/bash $SCRIPT daily >> $LOG 2>&1"
{ crontab -l 2>/dev/null | grep -v -F "$SCRIPT" || true; echo "$line"; } | crontab -

echo "Đã cài cron:"
crontab -l | grep -F "$SCRIPT"
