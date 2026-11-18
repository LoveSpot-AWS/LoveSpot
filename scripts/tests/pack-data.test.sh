#!/usr/bin/env bash
# Kiểm bước loại quán của scripts/pack-data.sh (từ v4) trên dữ liệu giả nhỏ, trong thư mục tạm.
# Chạy: bash scripts/tests/pack-data.test.sh     Mã thoát 0 khi mọi trường hợp qua. Cần .NET SDK, unzip, zip hoặc bsdtar.
# Trường hợp: quán trong danh sách bị loại khỏi venues_master.csv, file nhập và mọi review của quán; manifest ghi excluded_venues,
# số dòng và số dòng đã loại của từng file; dòng không bị loại giữ nguyên từng byte; danh sách sai thì dừng, không tạo zip.
set -uo pipefail

scripts="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
work="$(mktemp -d "${TMPDIR:-/tmp}/lovespot-pack-test-XXXXXX")"
trap 'rm -rf "$work"' EXIT
repo="$work/repo"; release="$work/release"; src="$work/src"; out="$work/out"
failed=0

check() {
  if [ "$2" = 0 ]; then echo "  ok   $1"; else echo "  FAIL $1"; echo "$3"; failed=$((failed + 1)); fi
}

mkdir -p "$repo/scripts" "$repo/data" "$release" "$src/postgres_import" "$out"
cp "$scripts/pack-data.sh" "$repo/scripts/"
export LOVESPOT_TOOLS_PROJECT="$(cd "$scripts/.." && pwd)/backend/src/Lovespot.Tools"

printf 'venue_id,uuid,name\nv1,u1,Quán A\nbad_1,u-bad,Văn phòng\nv2,u2,"Quán B, Q1"\n' > "$src/venues_master.csv"
printf 'review_id,venue_id,venue_uuid,author,review_text\nr1,v1,u1,An,Ngon\nr2,bad_1,u-bad,Bình,Rác 1\nr3,v2,u2,Chi,"Gọi 0903 123 456"\nr4,bad_1,u-bad,Dũng,"Rác 2\nhai dòng"\n' > "$src/reviews.csv"
printf 'external_id,name\nv1,Quán A\nbad_1,Văn phòng\nv2,"Quán B, Q1"\n' > "$src/postgres_import/places_seed_valid_3030.csv"
cat > "$repo/data/exclude-venues.json" <<'JSON'
{ "venues": [ { "venue_id": "bad_1", "uuid": "u-bad", "name": "Văn phòng", "reason": "Dòng rác khi cào" } ] }
JSON

echo "pack-data.sh, bước loại quán:"
log="$(bash "$repo/scripts/pack-data.sh" --from "$src" --out-dir "$release" --version v9 2>&1)"
code=$?
manifest="$repo/data/manifest.json"
[ "$code" = 0 ] && [ -f "$release/lovespot-data-v9.zip" ]
check "đóng gói xong với data/exclude-venues.json mặc định" $? "$log"

(cd "$out" && unzip -qq -o "$release/lovespot-data-v9.zip")
! grep -q 'bad_1\|u-bad' "$out/venues_master.csv" "$out/reviews.csv" "$out/postgres_import/places_seed_valid_3030.csv"
check "quán bad_1 không còn trong cả ba file" $? "$(cat "$out"/*.csv "$out"/postgres_import/*.csv)"

[ "$(cat "$out/venues_master.csv")" = "$(printf 'venue_id,uuid,name\nv1,u1,Quán A\nv2,u2,"Quán B, Q1"')" ] \
  && [ "$(cat "$out/postgres_import/places_seed_valid_3030.csv")" = "$(printf 'external_id,name\nv1,Quán A\nv2,"Quán B, Q1"')" ]
check "dòng còn lại của venues_master và file nhập giữ nguyên từng byte" $? "$(cat "$out/venues_master.csv")"

grep -q '^r1,v1,u1,Ngon$' "$out/reviews.csv" && grep -q '^r3,v2,u2,"Gọi \[đã ẩn\]"$' "$out/reviews.csv" \
  && [ "$(grep -c '^r[0-9]' "$out/reviews.csv")" = 2 ] && ! grep -q 'author' "$out/reviews.csv"
check "reviews.csv: bỏ 2 review của quán (kể cả review nhiều dòng), vẫn làm sạch phần còn lại" $? "$(cat "$out/reviews.csv")"

grep -q '"excluded_venues": \["bad_1"\],' "$manifest" \
  && grep -q '"path": "venues_master.csv".*"rows": 2, "excluded": 1,' "$manifest" \
  && grep -q '"path": "reviews.csv".*"rows": 2, "excluded": 2,' "$manifest" \
  && grep -q '"path": "postgres_import/places_seed_valid_3030.csv".*"rows": 2, "excluded": 1,' "$manifest"
check "manifest ghi excluded_venues, rows và excluded của từng file" $? "$(cat "$manifest")$log"

grep -q 'bad_1: 2 dòng' <<<"$log"
check "in id quán và số dòng đã loại" $? "$log"

printf '{ "venues": [ { "venue_id": "bad_1" } ] }' > "$work/sai.json"
rm -f "$release/lovespot-data-v10.zip"
log="$(bash "$repo/scripts/pack-data.sh" --from "$src" --out-dir "$release" --version v10 --exclude "$work/sai.json" 2>&1)"
code=$?
[ "$code" != 0 ] && [ ! -f "$release/lovespot-data-v10.zip" ] && grep -q 'thiếu venue_id hoặc reason' <<<"$log"
check "danh sách thiếu reason: dừng, không tạo zip" $? "$log"

if [ "$failed" = 0 ]; then echo "Tất cả trường hợp qua."; else echo "$failed trường hợp hỏng."; exit 1; fi
