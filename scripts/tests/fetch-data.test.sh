#!/usr/bin/env bash
# Kiểm scripts/fetch-data.sh (và pack-data.sh) trên dữ liệu giả nhỏ, trong thư mục tạm; không mạng ngoài, không AWS.
# Chạy: bash scripts/tests/fetch-data.test.sh     Mã thoát 0 khi mọi trường hợp qua. Cần curl, unzip, zip hoặc bsdtar.
# Trường hợp: thiếu biến, link hỏng (file:// không có, http không kết nối được), sai sha256 của zip, sai sha256 của file trong zip,
# tải thành công, đã có dữ liệu đúng phiên bản thì bỏ qua, file ở máy bị sửa thì tải lại. Presigned URL không bị in ra.
set -uo pipefail

scripts="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
work="$(mktemp -d "${TMPDIR:-/tmp}/lovespot-fetch-test-XXXXXX")"
trap 'rm -rf "$work"' EXIT
repo="$work/repo"; release="$work/release"; src="$work/src"
failed=0

sha() { if command -v sha256sum >/dev/null 2>&1; then sha256sum "$1" | cut -d' ' -f1; else shasum -a 256 "$1" | cut -d' ' -f1; fi; }
file_url() {
  if command -v cygpath >/dev/null 2>&1; then echo "file:///$(cygpath -m "$1")"; else echo "file://$1"; fi
}
check() {
  if [ "$2" = 0 ]; then echo "  ok   $1"; else echo "  FAIL $1"; echo "$3"; failed=$((failed + 1)); fi
}
data_files() { find "$repo/data" -type f ! -name manifest.json ! -name README.md | wc -l | tr -d ' '; }
fetch() {
  out="$(env -u LOVESPOT_DATA_URL -u LOVESPOT_DATA_BUCKET -u AWS_PROFILE "$@" bash "$repo/scripts/fetch-data.sh" 2>&1)"
  code=$?
}

mkdir -p "$repo/scripts" "$repo/data" "$release" "$src/postgres_import"
cp "$scripts/fetch-data.sh" "$scripts/pack-data.sh" "$repo/scripts/"
printf 'venue_id,name\nv1,Quán A\nv2,Quán B\n' > "$src/venues_master.csv"
printf 'review_id,venue_id,author,review_text\nr1,v1,Nguyễn A,Ngon gọi 0903 123 456\n' > "$src/reviews.csv"
# pack-data làm sạch reviews.csv bằng Lovespot.Tools của repo thật (repo giả trong thư mục tạm không có backend/).
export LOVESPOT_TOOLS_PROJECT="$(cd "$scripts/.." && pwd)/backend/src/Lovespot.Tools"
printf 'external_id,name\nosm_1,Quán A\n' > "$src/postgres_import/places_seed_valid_3030.csv"

pack="$(bash "$repo/scripts/pack-data.sh" --from "$src" --out-dir "$release" --version v1 2>&1)" || { echo "pack-data.sh lỗi:"; echo "$pack"; exit 1; }
zip="$release/lovespot-data-v1.zip"
manifest="$repo/data/manifest.json"
good_manifest="$(cat "$manifest")"
grep -q "\"sha256\": \"$(sha "$zip")\"" "$manifest" && grep -q '"path": "venues_master.csv".*"rows": 2,' "$manifest"
check "pack-data: manifest ghi sha256, số dòng, zip" $? "$(cat "$manifest")"

echo "fetch-data.sh:"
fetch
[ "$code" = 1 ] && grep -q "chưa đặt LOVESPOT_DATA_URL" <<<"$out"
check "thiếu LOVESPOT_DATA_URL và LOVESPOT_DATA_BUCKET: dừng, báo rõ" $? "$out"

fetch LOVESPOT_DATA_URL="$(file_url "$release/khong-co.zip")"
[ "$code" = 1 ] && grep -q "không tải được" <<<"$out" && [ "$(data_files)" = 0 ]
check "link hỏng (file không có): dừng, không ghi data/" $? "$out"

fetch LOVESPOT_DATA_URL="http://127.0.0.1:9/lovespot-data-v1.zip?X-Amz-Signature=bimat123"
[ "$code" = 1 ] && grep -q "không tải được" <<<"$out" && ! grep -q "bimat123" <<<"$out" && [ "$(data_files)" = 0 ]
check "link hỏng (http không kết nối): dừng, không in chữ ký của link" $? "$out"

cp "$zip" "$release/hong.zip"; printf '\0' >> "$release/hong.zip"
fetch LOVESPOT_DATA_URL="$(file_url "$release/hong.zip")"
[ "$code" = 1 ] && grep -q "sha256 của lovespot-data-v1.zip không khớp" <<<"$out" && [ "$(data_files)" = 0 ]
check "sai sha256 của zip: dừng, không giải nén" $? "$out"

reviews_sha="$(grep '"path": "reviews.csv"' "$manifest" | sed 's/.*"sha256": "\([0-9a-f]*\)".*/\1/')"
printf '%s\n' "$good_manifest" | sed "s/$reviews_sha/$(printf '0%.0s' {1..64})/" > "$manifest"
fetch LOVESPOT_DATA_URL="$(file_url "$zip")"
[ "$code" = 1 ] && grep -q "sha256 của reviews.csv trong zip không khớp" <<<"$out" && [ "$(data_files)" = 0 ]
check "sai sha256 của một file trong zip: dừng, không ghi file nào vào data/" $? "$out"
printf '%s\n' "$good_manifest" > "$manifest"

fetch LOVESPOT_DATA_URL="$(file_url "$zip")" LOVESPOT_DATA_BUCKET=khong-dung-toi
[ "$code" = 0 ] && ! grep -q "s3://" <<<"$out" \
  && [ "$(sha "$repo/data/venues_master.csv")" = "$(sha "$src/venues_master.csv")" ] \
  && [ "$(sha "$repo/data/reviews.csv")" = "$reviews_sha" ] \
  && [ "$(sha "$repo/data/postgres_import/places_seed_valid_3030.csv")" = "$(sha "$src/postgres_import/places_seed_valid_3030.csv")" ]
check "tải thành công (URL được ưu tiên hơn bucket), đủ 3 file đúng sha256" $? "$out"

[ "$(cat "$repo/data/reviews.csv")" = "$(printf 'review_id,venue_id,review_text\nr1,v1,Ngon gọi [đã ẩn]')" ]
check "reviews.csv trong gói đã làm sạch: bỏ author, che số điện thoại" $? "$(cat "$repo/data/reviews.csv")"

fetch LOVESPOT_DATA_URL="$(file_url "$release/khong-co.zip")"
[ "$code" = 0 ] && grep -q "đã có trong data/ và đúng sha256, bỏ qua" <<<"$out"
check "đã có dữ liệu đúng phiên bản: bỏ qua, không tải" $? "$out"

printf 'bi sua\n' > "$repo/data/reviews.csv"
fetch LOVESPOT_DATA_URL="$(file_url "$zip")"
[ "$code" = 0 ] && [ "$(sha "$repo/data/reviews.csv")" = "$reviews_sha" ]
check "file ở máy bị sửa: tải lại, đúng sha256" $? "$out"

if [ "$failed" -gt 0 ]; then echo "$failed trường hợp hỏng."; exit 1; fi
echo "Tất cả trường hợp qua."
