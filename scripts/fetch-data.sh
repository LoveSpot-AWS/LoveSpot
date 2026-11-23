#!/usr/bin/env bash
# Tải bộ dữ liệu quán, review (không có trong git, quyết định 17/11/2026) vào data/ theo data/manifest.json. Giống fetch-data.ps1.
# Chạy từ gốc repo: bash scripts/fetch-data.sh
# Nguồn (biến môi trường hoặc file .env ở gốc repo; có cả hai thì dùng URL):
#   LOVESPOT_DATA_URL     link tải thẳng file zip: https (link chia sẻ, presigned URL của S3) hoặc file:///... (thư mục dùng chung)
#   LOVESPOT_DATA_BUCKET  bucket S3 riêng tư: lấy s3://<bucket>/<tên zip trong manifest> bằng AWS CLI (AWS_PROFILE nếu cần)
# Các bước: tải zip → kiểm sha256 của zip → chỉ giải nén các file có trong manifest → kiểm sha256 từng file → chép vào data/.
# Sai ở bước nào thì dừng, không ghi gì vào data/. data/ đã có đủ file đúng sha256 thì bỏ qua.
# Cần: curl, unzip, sha256sum (hoặc shasum). Không cần jq: manifest do scripts/pack-data.* ghi, mỗi file một dòng.
# Mã thoát: 0 xong hoặc đã có, 1 lỗi.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
data_dir="$root/data"
manifest="$data_dir/manifest.json"
tmp=""
cleanup() { if [ -n "$tmp" ] && [ -d "$tmp" ]; then rm -rf "$tmp"; fi; }
trap cleanup EXIT

fail() { echo "LỖI: $*" >&2; exit 1; }

env_value() {
  local name="$1" value="${!1:-}"
  if [ -z "$value" ] && [ -f "$root/.env" ]; then
    value="$(grep -E "^$name=" "$root/.env" | tail -n 1 | cut -d= -f2- | tr -d '\r' || true)"
  fi
  printf '%s' "$value" | sed -e 's/^[[:space:]]*//' -e 's/[[:space:]]*$//'
}

sha() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1
  elif command -v shasum >/dev/null 2>&1; then shasum -a 256 "$1" | cut -d' ' -f1
  else fail "cần sha256sum hoặc shasum để kiểm file."; fi
}

# Giá trị chuỗi của khóa "$1" trong dòng JSON "$2".
json_str() { printf '%s\n' "$2" | sed -n "s/.*\"$1\": *\"\\([^\"]*\\)\".*/\\1/p" | head -n 1; }

# Chỉ in tên máy chủ: presigned URL chứa chữ ký, không in ra màn hình hay nhật ký.
describe() {
  case "$1" in
    file://*) echo "file cục bộ" ;;
    http://*|https://*) echo "$(printf '%s' "$1" | sed -E 's#^(https?://[^/?]*).*#\1#')/..." ;;
    *) echo "link không hợp lệ" ;;
  esac
}

[ -f "$manifest" ] || fail "không thấy data/manifest.json (lấy code mới nhất của repo)."
version="$(json_str version "$(grep -m1 '"version"' "$manifest" || true)")"
zip_line="$(grep -m1 '"zip"' "$manifest" || true)"
zip_name="$(json_str name "$zip_line")"
zip_sha="$(json_str sha256 "$zip_line" | tr 'A-F' 'a-f')"
[ -n "$version" ] && [ -n "$zip_name" ] && [ -n "$zip_sha" ] || fail "data/manifest.json thiếu version, zip.name hoặc zip.sha256."

paths=(); shas=(); rows=()
while IFS= read -r line; do
  p="$(json_str path "$line")"; s="$(json_str sha256 "$line" | tr 'A-F' 'a-f')"
  r="$(printf '%s\n' "$line" | sed -n 's/.*"rows": *\([0-9]*\).*/\1/p')"
  [ -n "$p" ] && [ -n "$s" ] || fail "dòng file trong data/manifest.json thiếu path hoặc sha256: $line"
  case "$p" in /*|..|../*|*/../*|*/..) fail "đường dẫn không hợp lệ trong manifest: $p" ;; esac
  paths+=("$p"); shas+=("$s"); rows+=("${r:-?}")
done < <(grep '"path"' "$manifest")
[ "${#paths[@]}" -gt 0 ] || fail "data/manifest.json không có file nào."

all_ok=1
for i in "${!paths[@]}"; do
  f="$data_dir/${paths[$i]}"
  if [ ! -f "$f" ] || [ "$(sha "$f")" != "${shas[$i]}" ]; then all_ok=0; break; fi
done
if [ "$all_ok" = 1 ]; then
  echo "Dữ liệu $version đã có trong data/ và đúng sha256, bỏ qua."
  exit 0
fi

url="$(env_value LOVESPOT_DATA_URL)"
bucket="$(env_value LOVESPOT_DATA_BUCKET)"
if [ -z "$url" ] && [ -z "$bucket" ]; then
  fail "chưa đặt LOVESPOT_DATA_URL (link tải zip, không cần AWS) hoặc LOVESPOT_DATA_BUCKET (bucket S3, cần AWS CLI). Đặt trong biến môi trường hoặc file .env (xem .env.example); hỏi người giữ dữ liệu để lấy link."
fi
command -v unzip >/dev/null 2>&1 || fail "cần unzip để giải nén."

tmp="$(mktemp -d "${TMPDIR:-/tmp}/lovespot-data-XXXXXX")"
zip_path="$tmp/$zip_name"

if [ -n "$url" ]; then
  where="$(describe "$url")"
  echo "Tải dữ liệu từ $where"
  case "$url" in
    https://*|http://*|file://*) ;;
    *) fail "LOVESPOT_DATA_URL chỉ nhận https://, http:// hoặc file:///." ;;
  esac
  command -v curl >/dev/null 2>&1 || fail "cần curl để tải."
  if ! curl -fsSL --retry 2 --max-time 600 -o "$zip_path" "$url" 2>"$tmp/curl.err"; then
    fail "không tải được từ LOVESPOT_DATA_URL ($where): $(tr -d '\r' < "$tmp/curl.err" | tail -n 1). Link sai hoặc đã hết hạn (presigned URL có hạn dùng)?"
  fi
else
  command -v aws >/dev/null 2>&1 || fail "chưa cài AWS CLI v2 (https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html), hoặc dùng LOVESPOT_DATA_URL."
  aws_profile="$(env_value AWS_PROFILE)"
  if [ -n "$aws_profile" ]; then export AWS_PROFILE="$aws_profile"; fi
  echo "Tải s3://$bucket/$zip_name"
  if ! aws s3 cp --only-show-errors "s3://$bucket/$zip_name" "$zip_path" 2>"$tmp/aws.err"; then
    err="$(cat "$tmp/aws.err")"
    case "$err" in
      *NoSuchBucket*) fail "bucket \"$bucket\" không tồn tại (chưa tạo hoặc sai tên)." ;;
      *404*|*"Not Found"*|*NoSuchKey*) fail "không có s3://$bucket/$zip_name (chưa tải zip lên bucket?)." ;;
      *403*|*Forbidden*|*AccessDenied*) fail "tài khoản AWS hiện tại không có quyền đọc s3://$bucket/$zip_name (kiểm tra AWS_PROFILE, quyền s3:GetObject)." ;;
      *credentials*|*"Unable to locate"*|*expired*|*Token*) fail "chưa đăng nhập AWS hoặc phiên đã hết hạn: chạy aws configure hoặc aws sso login." ;;
      *) fail "không tải được s3://$bucket/$zip_name: $err" ;;
    esac
  fi
fi

actual="$(sha "$zip_path")"
if [ "$actual" != "$zip_sha" ]; then
  fail "sha256 của $zip_name không khớp manifest (mong đợi $zip_sha, nhận $actual). File tải về bị hỏng, khác phiên bản hoặc link trỏ tới file khác; không giải nén gì."
fi

# Chỉ lấy các file có trong manifest (bỏ qua mục khác trong zip).
staging="$tmp/files"
mkdir -p "$staging"
for p in "${paths[@]}"; do
  unzip -qq -o "$zip_path" "$p" -d "$staging" 2>/dev/null || fail "zip không có $p như manifest ghi."
done
for i in "${!paths[@]}"; do
  actual="$(sha "$staging/${paths[$i]}")"
  if [ "$actual" != "${shas[$i]}" ]; then
    fail "sha256 của ${paths[$i]} trong zip không khớp manifest (mong đợi ${shas[$i]}, nhận $actual); không ghi gì vào data/."
  fi
done

for i in "${!paths[@]}"; do
  mkdir -p "$(dirname "$data_dir/${paths[$i]}")"
  cp -f "$staging/${paths[$i]}" "$data_dir/${paths[$i]}"
  echo "Đã có data/${paths[$i]} (${rows[$i]} dòng)"
done
echo "Xong: dữ liệu $version đã kiểm sha256. Các file này nằm trong .gitignore, không commit."
