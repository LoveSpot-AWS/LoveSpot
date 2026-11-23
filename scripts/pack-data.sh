#!/usr/bin/env bash
# Đóng gói bộ dữ liệu quán, review thành lovespot-data-<phiên bản>.zip và ghi data/manifest.json (sha256, số dòng). Giống pack-data.ps1.
# Chạy từ gốc repo:
#   bash scripts/pack-data.sh --from ../data-release/source-v1 --out-dir ../data-release --version v5
# --from: thư mục có đủ các file trong danh sách bên dưới (cùng bố cục với data/), đúng byte gốc (LF). Mặc định data/.
# --out-dir: nơi để zip, phải NGOÀI repo (zip không commit). Mặc định ../data-release cạnh repo.
# --exclude: danh sách quán bị loại (mặc định data/exclude-venues.json; không có file thì bỏ qua bước này). Từ v4 mỗi file qua
#   "Lovespot.Tools exclude-venues" trước: bỏ dòng của quán trong danh sách, kể cả mọi review của quán đó.
# Làm sạch (từ v2; v3 thêm Instagram, số tài khoản): reviews.csv qua "Lovespot.Tools sanitize-reviews" (bỏ cột author; che số điện
# thoại, email, URL, Instagram, số tài khoản trong review_text bằng [đã ẩn]). Quét lại còn mẫu nào thì dừng, không tạo zip.
# Cần .NET SDK. Đường dẫn project Lovespot.Tools đổi được bằng biến LOVESPOT_TOOLS_PROJECT (test dùng).
# Cần zip, hoặc bsdtar (Windows 10+ có sẵn C:\Windows\System32\tar.exe).
# Commit data/manifest.json; tải zip lên nơi chia sẻ (bucket S3 hoặc link) để người khác chạy scripts/fetch-data.*.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
from="data"; out_dir=""; version="v5"; exclude=""
while [ $# -gt 0 ]; do
  case "$1" in
    --from) from="$2"; shift 2 ;;
    --out-dir) out_dir="$2"; shift 2 ;;
    --version) version="$2"; shift 2 ;;
    --exclude) exclude="$2"; shift 2 ;;
    *) echo "Cách dùng: bash scripts/pack-data.sh [--from <thư mục>] [--out-dir <thư mục ngoài repo>] [--version v5] [--exclude <danh-sách.json>]" >&2; exit 1 ;;
  esac
done

fail() { echo "LỖI: $*" >&2; exit 1; }
sha() {
  if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1; else shasum -a 256 "$1" | cut -d' ' -f1; fi
}
abs() { case "$1" in /*) printf '%s' "$1" ;; *) printf '%s' "$root/$1" ;; esac; }
native() { if command -v cygpath >/dev/null 2>&1; then cygpath -w "$1"; else printf '%s' "$1"; fi; }

# Danh sách file của bộ dữ liệu (giữ giống pack-data.ps1): đường dẫn|làm sạch|mô tả (không dùng dấu nháy kép).
files=(
  "venues_master.csv|false|Quán cho AI_service (TOPSIS, gợi ý): venue_id, uuid, tọa độ, giá, điểm ABSA, nguồn và giấy phép"
  "reviews.csv|true|Review quán cho AI_service, đã làm sạch: bỏ cột author; số điện thoại, email, URL, tên Instagram, số tài khoản ngân hàng trong review_text thay bằng [đã ẩn]. Chỉ đưa vào prompt khi có model ngôn ngữ; TOPSIS không cần"
  "postgres_import/places_seed_valid_3030.csv|false|File nhập PostgreSQL: Lovespot.Tools import-places --map scraped. Tên file giữ như bản xuất của nhóm AI; số dòng thật ở rows"
)

[[ "$version" =~ ^v[0-9]+$ ]] || fail "phiên bản phải có dạng v1, v2...: \"$version\"."
source_dir="$(abs "$from")"
[ -d "$source_dir" ] || fail "không thấy thư mục nguồn $source_dir."
source_dir="$(cd "$source_dir" && pwd)"
out="$(abs "${out_dir:-../data-release}")"
mkdir -p "$out"
out="$(cd "$out" && pwd)"
case "$out/" in "$root"/*) fail "thư mục zip $out nằm trong repo; chọn --out-dir ở ngoài repo (zip không commit)." ;; esac
tools="${LOVESPOT_TOOLS_PROJECT:-$root/backend/src/Lovespot.Tools}"
if [ -n "$exclude" ]; then
  exclude="$(abs "$exclude")"
  [ -f "$exclude" ] || fail "không thấy danh sách loại quán $exclude."
elif [ -f "$root/data/exclude-venues.json" ]; then
  exclude="$root/data/exclude-venues.json"
fi

staging="$(mktemp -d "${TMPDIR:-/tmp}/lovespot-pack-XXXXXX")"
work="$(mktemp -d "${TMPDIR:-/tmp}/lovespot-pack-work-XXXXXX")"
trap 'rm -rf "$staging" "$work"' EXIT

# venue_id của các quán bị loại, dạng "a", "b" để ghi vào manifest.
excluded_ids=""
if [ -n "$exclude" ]; then
  excluded_ids="$(sed -n 's/.*"venue_id": *"\([^"]*\)".*/"\1"/p' "$exclude" | paste -sd, - | sed 's/,/, /g')"
  echo "Loại quán theo $exclude: ${excluded_ids:-(danh sách rỗng)}"
else
  echo "Không có danh sách loại quán (data/exclude-venues.json), bỏ qua bước loại."
fi

paths=(); excluded_rows=()
for entry in "${files[@]}"; do
  p="${entry%%|*}"; rest="${entry#*|}"; clean="${rest%%|*}"
  [ -f "$source_dir/$p" ] || fail "thiếu file $p trong $source_dir."
  # Git trên Windows (core.autocrlf) đổi LF thành CRLF khi checkout: đóng gói bản đó thì sha256 khác máy khác.
  if head -c 65536 "$source_dir/$p" | grep -q $'\r'; then
    echo "CẢNH BÁO: $p xuống dòng CRLF (thường do git đổi khi checkout trên Windows). Nên đóng gói bản gốc LF: git cat-file blob <nhánh>:AI_service/data/$p > <file>" >&2
  fi
  mkdir -p "$(dirname "$staging/$p")" "$(dirname "$work/$p")"
  input="$source_dir/$p"; removed=0
  if [ -n "$exclude" ]; then
    log="$(dotnet run --project "$(native "$tools")" -- exclude-venues "$(native "$exclude")" "$(native "$input")" "$(native "$work/$p")")" \
      || fail "loại quán khỏi $p không xong; không tạo zip."
    echo "$log"
    removed="$(printf '%s\n' "$log" | sed -n 's/.*; loại \([0-9]*\) dòng\..*/\1/p' | head -n 1)"
    input="$work/$p"
  fi
  if [ "$clean" = true ]; then
    dotnet run --project "$(native "$tools")" -- sanitize-reviews "$(native "$input")" "$(native "$staging/$p")" \
      || fail "làm sạch $p không xong; không tạo zip."
  else
    cp "$input" "$staging/$p"
  fi
  paths+=("$p"); excluded_rows+=("${removed:-0}")
done

zip_name="lovespot-data-$version.zip"
zip_path="$out/$zip_name"
rm -f "$zip_path"
if command -v zip >/dev/null 2>&1; then
  (cd "$staging" && zip -q -X "$zip_path" "${paths[@]}")
else
  bsdtar=""
  if command -v bsdtar >/dev/null 2>&1; then bsdtar="bsdtar"
  elif [ -x /c/Windows/System32/tar.exe ]; then bsdtar="/c/Windows/System32/tar.exe"; fi
  [ -n "$bsdtar" ] || fail "cần zip hoặc bsdtar để đóng gói."
  if [ "$bsdtar" = "/c/Windows/System32/tar.exe" ]; then
    (cd "$staging" && "$bsdtar" -a -c -f "$(native "$zip_path")" "${paths[@]}")
  else
    (cd "$staging" && "$bsdtar" -a -c -f "$zip_path" "${paths[@]}")
  fi
fi

zip_sha="$(sha "$zip_path")"
zip_bytes="$(wc -c < "$zip_path" | tr -d ' ')"
manifest="$root/data/manifest.json"
mkdir -p "$root/data"
{
  echo '{'
  echo "  \"version\": \"$version\","
  echo "  \"zip\": { \"name\": \"$zip_name\", \"sha256\": \"$zip_sha\", \"bytes\": $zip_bytes },"
  echo "  \"excluded_venues\": [$excluded_ids],"
  echo '  "files": ['
  n=${#files[@]}
  for i in "${!files[@]}"; do
    p="${files[$i]%%|*}"; rest="${files[$i]#*|}"; clean="${rest%%|*}"; desc="${rest#*|}"; f="$staging/$p"
    # Số dòng dữ liệu, không tính dòng tiêu đề (awk đếm cả dòng cuối không có ký tự xuống dòng).
    r=$(( $(awk 'END { print NR }' "$f") - 1 ))
    comma=","; [ "$i" -eq $((n - 1)) ] && comma=""
    echo "    { \"path\": \"$p\", \"sha256\": \"$(sha "$f")\", \"bytes\": $(wc -c < "$f" | tr -d ' '), \"rows\": $r, \"excluded\": ${excluded_rows[$i]}, \"sanitized\": $clean, \"description\": \"$desc\" }$comma"
  done
  echo '  ]'
  echo '}'
} > "$manifest"

echo "Đã đóng gói $zip_path"
echo "  $zip_bytes byte, sha256 $zip_sha"
echo "Đã ghi data/manifest.json. Commit manifest, KHÔNG commit zip; tải zip lên nơi chia sẻ (bucket S3 hoặc link)."
