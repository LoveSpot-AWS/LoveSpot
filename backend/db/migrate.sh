#!/bin/sh
# Container migrate (docker-compose.staging.yml): chạy một lần rồi thoát; API chỉ khởi động khi bước này thành công.
# Cần: ConnectionStrings__Default (cho efbundle) và PGHOST, PGPORT, PGDATABASE, PGUSER, PGPASSWORD (cho psql).
set -eu

echo "== Migration EF"
./efbundle --connection "$ConnectionStrings__Default"

echo "== 001_audit_logs.sql, 002_enable_audit.sql (chạy lại được)"
psql -v ON_ERROR_STOP=1 -q -f sql/001_audit_logs.sql
psql -v ON_ERROR_STOP=1 -q -f sql/002_enable_audit.sql

if [ "${SEED_STAGING:-false}" = "true" ]; then
  echo "== staging_seed.sql (dữ liệu thử)"
  psql -v ON_ERROR_STOP=1 -q -f sql/staging_seed.sql
fi

echo "== Xong"
