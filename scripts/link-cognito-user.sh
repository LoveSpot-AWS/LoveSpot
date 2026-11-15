#!/bin/bash
# Liên kết một dòng users đã có (Staff, Admin, tài khoản demo của seed staging) với tài khoản Amazon Cognito cùng email
# (deploy/cognito-setup.md mục F2). Chạy trên máy staging, user ubuntu, từ bất kỳ đâu:
#   bash ~/lovespot/scripts/link-cognito-user.sh <email>
#
# 1. Tìm dòng users (chưa xóa) có email này trong database của compose staging.
# 2. Cognito: AdminGetUser theo email; chưa có thì AdminCreateUser (Cognito gửi mật khẩu tạm tới email, đổi ở lần đăng nhập đầu).
# 3. Ghi sub của Cognito vào users.cognito_sub (nhật ký ghi người thực hiện "import", kèm lý do).
#
# Credential: role của máy (lovespot-staging-ec2) qua IMDSv2, không có access key; chỉ cần AdminGetUser, AdminCreateUser.
# Pool lấy từ COGNITO_USER_POOL_ID trong ~/lovespot/.env.staging. Không in hay ghi mật khẩu.
# Chạy lại với cùng email thì không đổi gì. Sau khi liên kết, đăng nhập Demo bằng email này không còn vào đúng tài khoản cũ
# (Demo dùng sub = email); muốn quay lại Demo thì đặt lại cognito_sub = email bằng SQL.
set -euo pipefail

REPO="${LOVESPOT_DIR:-$HOME/lovespot}"
ENV_FILE="$REPO/.env.staging"
AWS="${AWS_CLI:-aws}"

die() { echo "LỖI: $*" >&2; exit 1; }

[ $# -eq 1 ] || die "cách dùng: bash scripts/link-cognito-user.sh <email>"
EMAIL="$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]' | tr -d '[:space:]')"
[[ "$EMAIL" =~ ^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$ ]] || die "email không hợp lệ: $1"

[ -f "$ENV_FILE" ] || die "không thấy $ENV_FILE"
# Đọc từng biến, không source cả file (file có khóa bí mật).
env_value() { { grep -E "^$1=" "$ENV_FILE" || true; } | tail -n 1 | cut -d= -f2-; }
POOL="$(env_value COGNITO_USER_POOL_ID)"
REGION="$(env_value COGNITO_REGION)"
REGION="${REGION:-ap-southeast-1}"
[ -n "$POOL" ] || die "chưa có COGNITO_USER_POOL_ID trong $ENV_FILE (deploy/cognito-setup.md mục E1)"
command -v "$AWS" >/dev/null || die "chưa cài AWS CLI (deploy/cognito-setup.md mục F1: sudo snap install aws-cli --classic)"

psql_db() {
  docker compose -f "$REPO/docker-compose.staging.yml" --env-file "$ENV_FILE" exec -T db \
    psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 -qtA "$@"
}

# ---------- 1. Dòng users ----------
ROW="$(psql_db -v email="$EMAIL" <<'SQL'
SELECT id || '|' || role || '|' || cognito_sub FROM users WHERE email = :'email' AND deleted_at IS NULL;
SQL
)"
[ -n "$ROW" ] || die "không có tài khoản Lovespot nào (chưa xóa) với email $EMAIL"
IFS='|' read -r USER_ID ROLE OLD_SUB <<<"$ROW"
echo "Tài khoản Lovespot: $USER_ID, vai trò $ROLE, cognito_sub hiện tại $OLD_SUB"

# ---------- 2. Tài khoản Cognito ----------
cognito() { "$AWS" cognito-idp "$@" --region "$REGION" --user-pool-id "$POOL" --output text; }
if SUB="$(cognito admin-get-user --username "$EMAIL" --query "UserAttributes[?Name=='sub'].Value | [0]" 2>/tmp/link-cognito.err)"; then
  echo "Cognito đã có tài khoản $EMAIL (sub $SUB)"
elif grep -q "UserNotFoundException" /tmp/link-cognito.err; then
  SUB="$(cognito admin-create-user --username "$EMAIL" \
    --user-attributes Name=email,Value="$EMAIL" Name=email_verified,Value=true \
    --desired-delivery-mediums EMAIL \
    --query "User.Attributes[?Name=='sub'].Value | [0]")"
  echo "Đã tạo tài khoản Cognito $EMAIL (sub $SUB); Cognito gửi mật khẩu tạm tới email, đổi ở lần đăng nhập đầu"
else
  cat /tmp/link-cognito.err >&2
  die "không gọi được Cognito (kiểm tra quyền của role, mục D; region $REGION, pool $POOL)"
fi
rm -f /tmp/link-cognito.err
[[ "$SUB" =~ ^[0-9a-f-]{36}$ ]] || die "sub nhận từ Cognito không hợp lệ: $SUB"

# ---------- 3. Ghi cognito_sub ----------
if [ "$OLD_SUB" = "$SUB" ]; then
  echo "Đã liên kết sẵn, không đổi gì."
  exit 0
fi

OTHER="$(psql_db -v uid="$USER_ID" -v sub="$SUB" <<'SQL'
SELECT email FROM users WHERE cognito_sub = :'sub' AND id <> :'uid';
SQL
)"
[ -z "$OTHER" ] || die "sub $SUB đã gắn với tài khoản Lovespot khác ($OTHER); không ghi đè"

psql_db -v uid="$USER_ID" -v sub="$SUB" >/dev/null <<'SQL'
BEGIN;
SELECT set_config('lovespot.actor_type', 'import', true);
SELECT set_config('lovespot.reason', 'Liên kết tài khoản Cognito (scripts/link-cognito-user.sh)', true);
UPDATE users SET cognito_sub = :'sub', updated_at = now() WHERE id = :'uid';
COMMIT;
SQL
echo "Đã ghi cognito_sub = $SUB cho $EMAIL. Đăng nhập bằng email này trên web (chế độ Cognito)."
