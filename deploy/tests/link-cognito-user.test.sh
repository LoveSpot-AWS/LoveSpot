#!/bin/bash
# Test scripts/link-cognito-user.sh với aws và docker giả: aws giả trả kết quả Cognito đặt trước; docker giả chạy psql trên
# PostgreSQL local, database *_test, schema tạm (không đụng database dev, không cần AWS hay Docker). Chạy từ gốc repo:
#   bash deploy/tests/link-cognito-user.test.sh
# Biến: PSQL (đường dẫn psql), LINK_TEST_DB (mặc định lovespot_test), PGHOST/PGPORT/PGUSER/PGPASSWORD (mặc định máy dev).
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
SCRIPT="$HERE/../../scripts/link-cognito-user.sh"
export PSQL="${PSQL:-psql}"
export LINK_TEST_DB="${LINK_TEST_DB:-lovespot_test}"
export PGHOST="${PGHOST:-localhost}" PGPORT="${PGPORT:-5432}" PGUSER="${PGUSER:-lovespot}" PGPASSWORD="${PGPASSWORD:-lovespot}"
case "$LINK_TEST_DB" in *_test) ;; *) echo "Chỉ chạy trên database *_test"; exit 2;; esac
command -v "$PSQL" >/dev/null || { echo "Không thấy psql (đặt biến PSQL)"; exit 2; }

WORK="$(mktemp -d)"
SCHEMA="link_test_$$"
export STATE="$WORK/state" PGOPTIONS="-c search_path=$SCHEMA"
mkdir -p "$STATE" "$WORK/bin" "$WORK/repo"
cleanup() { "$PSQL" -d "$LINK_TEST_DB" -qc "DROP SCHEMA IF EXISTS $SCHEMA CASCADE" >/dev/null 2>&1; rm -rf "$WORK"; }
trap cleanup EXIT

# docker giả: "docker compose ... exec -T db psql <tham số>" → psql local, -d luôn là database test.
cat > "$WORK/bin/docker" <<'EOF'
#!/bin/bash
while [ $# -gt 0 ] && [ "$1" != "psql" ]; do shift; done
shift
args=()
while [ $# -gt 0 ]; do
  if [ "$1" = "-d" ]; then args+=("-d" "$LINK_TEST_DB"); shift 2; else args+=("$1"); shift; fi
done
exec "$PSQL" "${args[@]}"
EOF

# aws giả: tài khoản Cognito đã có nằm trong $STATE/cognito (dòng "email sub"); admin-create-user ghi lại lần gọi.
cat > "$WORK/bin/aws" <<'EOF'
#!/bin/bash
op="$2"; user=""
while [ $# -gt 0 ]; do [ "$1" = "--username" ] && user="$2"; shift; done
echo "$op $user" >> "$STATE/calls"
case "$op" in
  admin-get-user)
    sub="$(grep -E "^$user " "$STATE/cognito" 2>/dev/null | cut -d' ' -f2)"
    [ -n "$sub" ] && { echo "$sub"; exit 0; }
    echo "An error occurred (UserNotFoundException) when calling the AdminGetUser operation: User does not exist." >&2; exit 254;;
  admin-create-user)
    sub="$(cat "$STATE/next-sub")"; echo "$user $sub" >> "$STATE/cognito"; echo "$sub";;
esac
EOF
chmod +x "$WORK/bin/docker" "$WORK/bin/aws"

cat > "$WORK/repo/.env.staging" <<'EOF'
POSTGRES_PASSWORD=x
COGNITO_REGION=ap-southeast-1
COGNITO_USER_POOL_ID=ap-southeast-1_TestPool1
EOF
touch "$WORK/repo/docker-compose.staging.yml"

"$PSQL" -d "$LINK_TEST_DB" -v ON_ERROR_STOP=1 -q <<SQL >/dev/null || { echo "Không tạo được schema test"; exit 2; }
CREATE SCHEMA $SCHEMA;
CREATE TABLE $SCHEMA.users (id uuid PRIMARY KEY, email text NOT NULL, role text NOT NULL, cognito_sub text NOT NULL UNIQUE,
  deleted_at timestamptz, updated_at timestamptz);
INSERT INTO $SCHEMA.users VALUES
  ('00000000-0000-0000-0000-000000000002', 'staff@lovespot.local', 'staff', 'staff@lovespot.local', NULL, NULL),
  ('00000000-0000-0000-0000-000000000001', 'admin@lovespot.local', 'admin', 'admin@lovespot.local', NULL, NULL),
  ('00000000-0000-0000-0000-000000000003', 'clash@lovespot.local', 'staff', 'clash@lovespot.local', NULL, NULL),
  ('00000000-0000-0000-0000-000000000004', 'taken@lovespot.local', 'member', 'cccccccc-0000-4000-8000-000000000003', NULL, NULL),
  ('00000000-0000-0000-0000-000000000005', 'gone@lovespot.local', 'member', 'deleted:5', now(), NULL);
SQL

run() { PATH="$WORK/bin:$PATH" LOVESPOT_DIR="$WORK/repo" AWS_CLI="$WORK/bin/aws" bash "$SCRIPT" "$@" > "$WORK/out" 2>&1; }
sub_of() { "$PSQL" -d "$LINK_TEST_DB" -qtAc "SELECT cognito_sub FROM users WHERE email = '$1'"; }
calls() { grep -c "^$1" "$STATE/calls" 2>/dev/null || true; }
fails=0
check() { if eval "$2"; then echo "ĐẠT  $1"; else echo "HỎNG $1"; sed 's/^/     /' "$WORK/out"; fails=$((fails + 1)); fi; }

# 1. Chưa có ở Cognito: tạo (gửi mật khẩu tạm), ghi sub. Email viết hoa vẫn khớp.
echo "aaaaaaaa-0000-4000-8000-000000000001" > "$STATE/next-sub"
run "Staff@Lovespot.local"; rc=$?
check "chưa có ở Cognito thì tạo và ghi sub" '[ $rc -eq 0 ] && [ "$(calls admin-create-user)" = 1 ] && [ "$(sub_of staff@lovespot.local)" = aaaaaaaa-0000-4000-8000-000000000001 ]'

# 2. Chạy lại: không tạo thêm, không đổi.
run "staff@lovespot.local"; rc=$?
check "chạy lại không tạo thêm" '[ $rc -eq 0 ] && [ "$(calls admin-create-user)" = 1 ] && grep -q "Đã liên kết sẵn" "$WORK/out"'

# 3. Đã có ở Cognito: chỉ AdminGetUser, ghi sub.
echo "admin@lovespot.local bbbbbbbb-0000-4000-8000-000000000002" >> "$STATE/cognito"
run "admin@lovespot.local"; rc=$?
check "đã có ở Cognito thì chỉ liên kết" '[ $rc -eq 0 ] && [ "$(calls admin-create-user)" = 1 ] && [ "$(sub_of admin@lovespot.local)" = bbbbbbbb-0000-4000-8000-000000000002 ]'

# 4. sub đã gắn với dòng users khác: dừng, không ghi đè.
echo "clash@lovespot.local cccccccc-0000-4000-8000-000000000003" >> "$STATE/cognito"
run "clash@lovespot.local"; rc=$?
check "sub đã gắn tài khoản khác thì dừng" '[ $rc -ne 0 ] && [ "$(sub_of clash@lovespot.local)" = clash@lovespot.local ]'

# 5. Không có tài khoản Lovespot (hoặc đã xóa): dừng, không gọi Cognito.
before="$(wc -l < "$STATE/calls")"
run "gone@lovespot.local"; rc=$?
check "tài khoản đã xóa thì dừng trước khi gọi Cognito" '[ $rc -ne 0 ] && [ "$(wc -l < "$STATE/calls")" = "$before" ]'
run "khongco@lovespot.local"; rc=$?
check "email không có tài khoản thì dừng" '[ $rc -ne 0 ] && grep -q "không có tài khoản Lovespot" "$WORK/out"'

# 6. Email sai, thiếu pool id.
run "not-an-email"; rc=$?
check "email sai thì dừng" '[ $rc -ne 0 ]'
sed -i '/^COGNITO_USER_POOL_ID=/d' "$WORK/repo/.env.staging"
run "staff@lovespot.local"; rc=$?
check "thiếu COGNITO_USER_POOL_ID thì dừng" '[ $rc -ne 0 ] && grep -q "COGNITO_USER_POOL_ID" "$WORK/out"'

[ $fails -eq 0 ] && echo "Tất cả đạt." || { echo "$fails ca hỏng."; exit 1; }
