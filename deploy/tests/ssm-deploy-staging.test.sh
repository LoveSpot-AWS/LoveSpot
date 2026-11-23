#!/bin/bash
# Test giả lập SSM document deploy/ssm-deploy-staging.yml: chạy phần bash của document với docker, free, flock giả
# trong repo git tạm (không cần AWS, Docker hay máy EC2). Chạy từ gốc repo:
#   bash deploy/tests/ssm-deploy-staging.test.sh
# Mỗi lần sửa document thì chạy lại trước khi tạo phiên bản mới trên AWS.
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
DOC="${1:-$HERE/../ssm-deploy-staging.yml}"
WORK="$(mktemp -d)"; trap 'rm -rf "$WORK"' EXIT
T="$WORK/t"

BODY_RAW="$WORK/body.sh"
awk '/bash -s <<.LOVESPOT_DEPLOY./{on=1; next} /^ *LOVESPOT_DEPLOY *$/{on=0} on' "$DOC" | sed 's/^          //' > "$BODY_RAW"
grep -q "install_backup" "$BODY_RAW" || { echo "Không tách được script từ document"; exit 2; }

make_fakes() {
cat > "$T/bin/flock" <<'EOF'
#!/bin/bash
exit 0
EOF
cat > "$T/bin/crontab" <<'EOF'
#!/bin/bash
# crontab giả: lưu ở $STATE/crontab. "crontab -l" lỗi khi chưa có (giống thật), "crontab -" ghi từ stdin.
case "$1" in
  -l) [ -f "$STATE/crontab" ] || { echo "no crontab for ubuntu" >&2; exit 1; }; cat "$STATE/crontab";;
  -) cat > "$STATE/crontab"; echo x >> "$STATE/crontab-writes";;
esac
EOF
cat > "$T/bin/free" <<'EOF'
#!/bin/bash
echo "               total        used        free      shared  buff/cache   available"
echo "Mem:            3820        2900         200          10         720         650"
echo "Swap:           2047         300        1747"
EOF
cat > "$T/bin/docker" <<'EOF'
#!/bin/bash
# Docker giả: image lưu ở $STATE/images (dòng "repo:tag"); bản đang chạy ở $STATE/running.
# Compose CŨ (file không có DEPLOY_SHA) dùng tên mặc định lovespot-staging-<service> = tag latest;
# compose MỚI dùng lovespot-staging-<service>:${DEPLOY_SHA:-manual}.
S="$STATE"; touch "$S/images"
echo "docker $*" >> "$S/calls"
if [ "$1" = compose ]; then
  shift; while [ "$1" = -f ] || [ "$1" = --env-file ]; do shift 2; done
  if grep -q DEPLOY_SHA docker-compose.staging.yml; then
    if [ -n "${DEPLOY_SHA+x}" ]; then tag="$DEPLOY_SHA"; else tag="$(grep -E '^DEPLOY_SHA=' .env.staging | tail -1 | cut -d= -f2)"; fi
    tag="${tag:-manual}"; ref() { echo "lovespot-staging-$1:$tag"; }
  else
    tag=latest; ref() { echo "lovespot-staging-$1"; }
  fi
  case "$1" in
    config) [ "${2:-}" = --images ] && { for s in migrate api web; do ref $s; done; echo postgres:16; echo caddy:2; }
            [ "${2:-}" = --services ] && { echo db; echo migrate; echo api; echo web; grep -q ai-service docker-compose.staging.yml && echo ai-service; grep -q admin docker-compose.staging.yml && echo admin; echo caddy; }
            exit 0;;
    build) [ -n "${FAIL_BUILD:-}" ] && { echo "build lỗi giả"; exit 1; }
           for s in migrate api web; do echo "lovespot-staging-$s:$tag" >> "$S/images"; done; exit 0;;
    up) if [[ " $* " == *" --build "* ]]; then
          echo "BUILD $tag" >> "$S/calls"
          for s in migrate api web; do echo "lovespot-staging-$s:$tag" >> "$S/images"; done
        else
          for s in migrate api web; do grep -qx "lovespot-staging-$s:$tag" "$S/images" || { echo "image lovespot-staging-$s:$tag không có"; exit 1; }; done
        fi
        echo "$tag" > "$S/running"; [ -n "${FAIL_UP:-}" ] && [ "$tag" = "$FAIL_UP" ] && { echo "migrate lỗi giả"; exit 1; }; exit 0;;
    ps) if [ "${2:-}" = -q ]; then echo "id-$3"; else echo "(ps)"; fi; exit 0;;
  esac
  exit 0
fi
case "$1 $2" in
  "image inspect") r="$3"; case "$r" in postgres:*|caddy:*) exit 0;; *:*) ;; *) r="$r:latest";; esac
                   grep -qx "$r" "$S/images"; exit $?;;
  # Chỉ hỗ trợ --format json (giống Docker 29: bảng mặc định không còn cột TAG ở vị trí cũ, script không được đọc bảng).
  "image ls") if [ "$3" = --format ] && [ "$4" = json ]; then
                grep "^$5:" "$S/images" | sort -u | awk -F: '{printf "{\"Containers\":\"N/A\",\"ID\":\"sha256:x\",\"Repository\":\"%s\",\"Tag\":\"%s\"}\n", $1, $2}'
              else echo "IMAGE  ID  DISK USAGE  CONTENT SIZE  EXTRA"; fi; exit 0;;
  "image rm") grep -vx "$3" "$S/images" > "$S/i2"; mv "$S/i2" "$S/images"; exit 0;;
  "image prune") exit 0;;
esac
if [ "$1" = exec ]; then [ -n "${FAIL_DUMP:-}" ] && exit 1; echo "DUMP"; exit 0; fi
if [ "$1" = ps ]; then
  if [[ "$*" == *"label=com.docker.compose.service=db"* ]]; then [ -n "${NO_DB:-}" ] || echo dbid; exit 0; fi
  # docker ps -q --filter id=X --filter health=Y : healthy trừ khi bản đang chạy là $UNHEALTHY_TAG
  h="$(echo "$*" | sed -n 's/.*health=\([a-z]*\).*/\1/p')"
  r="$(cat "$S/running" 2>/dev/null)"
  if [ -n "${UNHEALTHY_TAG:-}" ] && [ "$r" = "$UNHEALTHY_TAG" ]; then [ "$h" = unhealthy ] && echo id; else [ "$h" = healthy ] && echo id; fi
  exit 0
fi
exit 0
EOF
chmod +x "$T/bin/"*
}

# Repo: A = bản CŨ (compose không tag theo SHA, chưa có scripts/backup-staging.sh, giống cf0f8f7 trên máy);
# B..E = có tag theo SHA và script; F cần thêm biến KEY2; X ở nhánh khác.
# $1 = commit khởi đầu (A hoặc B), $2 = tag image đang chạy (latest cho bản cũ, manual cho lần chạy tay đầu theo docs mục 4).
setup() {
  rm -rf "$T"; mkdir -p "$T/home" "$T/bin" "$T/state"
  make_fakes
  export PATH="$T/bin:$ORIG_PATH" STATE="$T/state"
  git init -q --bare -b main "$T/origin.git"
  git clone -q "$T/origin.git" "$T/seed" 2>/dev/null
  cd "$T/seed"
  git config user.email t@t; git config user.name t
  printf 'KEY1=\nSEED_STAGING=true\n' > .env.staging.example
  printf '.env.staging\n' > .gitignore
  echo "services: {} # compose cũ" > docker-compose.staging.yml
  git add -A; git commit -qm A; A=$(git rev-parse HEAD)
  mkdir -p scripts
  echo "services: {} # image: lovespot-staging-x:\${DEPLOY_SHA:-manual}" > docker-compose.staging.yml
  printf '#!/bin/bash\necho "script sao lưu trong repo KHÔNG được gọi"; exit 1\n' > scripts/backup-staging.sh
  echo B > ver.txt; git add -A; git commit -qm B; B=$(git rev-parse HEAD)
  for n in C D E; do echo "$n" > ver.txt; git add -A; git commit -qm $n; done
  C=$(git rev-parse HEAD~2); D=$(git rev-parse HEAD~1); E=$(git rev-parse HEAD)
  printf 'KEY2=\n' >> .env.staging.example; echo F > ver.txt; git add -A; git commit -qm F; F=$(git rev-parse HEAD)
  git push -q origin main
  git checkout -q -b feature "$A"; echo x > x.txt; git add -A; git commit -qm X; X=$(git rev-parse HEAD); git push -q origin feature
  cd "$T"; git clone -q "$T/origin.git" "$T/home/lovespot"; cd "$T/home/lovespot"
  local start; start=$(eval echo "\$$1"); git checkout -q --detach "$start"
  printf 'KEY1=v\nSEED_STAGING=true\n' > .env.staging
  # Cron cũ (mục H trước đây) trỏ vào script trong repo, cộng một dòng khác của người dùng phải giữ nguyên.
  printf '15 1 * * * /usr/bin/echo giu-nguyen\n0 20 * * * /bin/bash /home/ubuntu/lovespot/scripts/backup-staging.sh daily >> /home/ubuntu/backups/backup.log 2>&1\n' > "$STATE/crontab"
  for s in migrate api web; do echo "lovespot-staging-$s:$2" >> "$STATE/images"; done; echo "$2" > "$STATE/running"
  BODY="$T/body.sh"
  sed "s#/home/ubuntu#$T/home#g" "$BODY_RAW" > "$BODY"
}

run() { # $1 = sha, phần còn lại = biến môi trường cho docker giả
  local sha="$1"; shift
  : > "$STATE/calls"
  ( cd "$T"; env "$@" TARGET_SHA="$sha" bash "$BODY" ) > "$T/out.txt" 2>&1; echo $?
}
pass=0; fail=0
check() { if eval "$2"; then pass=$((pass+1)); echo "OK  $1"; else fail=$((fail+1)); echo "SAI $1"; tail -15 "$T/out.txt"; fi; }
head_is() { [ "$(git -C "$T/home/lovespot" rev-parse HEAD)" = "$1" ]; }
env_sha() { grep -E '^DEPLOY_SHA=' "$T/home/lovespot/.env.staging" | tail -1 | cut -d= -f2; }
imgs() { grep "^lovespot-staging-api:" "$STATE/images" | sort -u | cut -d: -f2 | tr '\n' ' '; }
running() { cat "$STATE/running"; }
built() { grep -q "^BUILD" "$STATE/calls"; }
ORIG_PATH="$PATH"
# NTFS (Git Bash trên Windows) không giữ chmod: chỉ kiểm quyền khi chạy trên Linux.
mode_is() { case "$(uname -s)" in MINGW*|MSYS*) [ -e "$2" ];; *) [ "$(stat -c %a "$2")" = "$1" ];; esac; }

echo "--- Bản cũ trên máy (giống cf0f8f7: chưa có script sao lưu, image :latest, chưa có DEPLOY_SHA) ---"
setup A latest
rc=$(run "$B" UNHEALTHY_TAG="$B")
check "Sao lưu chạy được dù commit đang chạy chưa có scripts/backup-staging.sh" 'grep -q "OK lovespot-.*-predeploy.dump" "$T/out.txt" && ! grep -q "script sao lưu trong repo" "$T/out.txt"'
check "Ghi ~/bin/lovespot-backup.sh (700, ngoài repo), thư mục ~/bin 700, không còn file tạm" '[ -f "$T/home/bin/lovespot-backup.sh" ] && mode_is 700 "$T/home/bin/lovespot-backup.sh" && mode_is 700 "$T/home/bin" && ! ls "$T"/home/bin/.lovespot-backup.* 2>/dev/null'
check "Cron cũ trỏ vào scripts/backup-staging.sh được thay; dòng khác của người dùng giữ nguyên; đúng một dòng sao lưu" '[ "$(grep -c "lovespot-backup.sh daily" "$STATE/crontab")" = 1 ] && ! grep -q "scripts/backup-staging.sh" "$STATE/crontab" && grep -qx "15 1 \* \* \* /usr/bin/echo giu-nguyen" "$STATE/crontab" && grep -q "Đã cài cron sao lưu" "$T/out.txt"'
check "Dòng cron gọi script ngoài repo, ghi log vào ~/backups/backup.log" 'grep -qxF "0 20 * * * /bin/bash $T/home/bin/lovespot-backup.sh daily >> $T/home/backups/backup.log 2>&1" "$STATE/crontab"'
check "File sao lưu 600, thư mục 700, không còn .part" 'mode_is 700 "$T/home/backups" && for f in "$T"/home/backups/*.dump; do mode_is 600 "$f" || exit 1; done && ! ls "$T"/home/backups/*.part 2>/dev/null'
check "Deploy đầu lỗi sau Up (không healthy) → rollback về bản cũ dùng image :latest, không build lại" '[ "$rc" = 1 ] && head_is "$A" && [ "$(running)" = latest ] && grep -q "Rollback xong" "$T/out.txt" && ! built && [ -z "$(env_sha)" ]'
sed -i '/^lovespot-staging-.*:latest$/d' "$STATE/images"
rc=$(run "$B" FAIL_UP="$B")
check "Deploy đầu lỗi khi Up, image bản cũ đã mất → rollback build lại từ commit cũ" '[ "$rc" = 1 ] && head_is "$A" && [ "$(running)" = latest ] && built && grep -q "build lại từ commit" "$T/out.txt" && grep -q "Rollback xong" "$T/out.txt"'
rc=$(run "$B" NO_DB=1)
check "Không thấy container db → dừng trước checkout, không đổi gì" '[ "$rc" = 1 ] && head_is "$A" && grep -q "sao lưu thất bại" "$T/out.txt" && [ "$(running)" = latest ]'
rc=$(run "$B" FAIL_DUMP=1)
check "pg_dump lỗi → dừng, không để lại file .part" '[ "$rc" = 1 ] && head_is "$A" && ! ls "$T"/home/backups/*.part 2>/dev/null'
for i in 1 2 3 4 5 6 7 8; do touch -d "2026-01-0$i" "$T/home/backups/lovespot-2026010${i}T000000Z-daily.dump"; done
rc=$(run "$B")
check "Deploy đầu từ bản cũ thành công → chạy B, DEPLOY_SHA=B, xóa 3 image :latest" '[ "$rc" = 0 ] && head_is "$B" && [ "$(env_sha)" = "$B" ] && [ "$(imgs)" = "$B " ] && ! grep -q ":latest$" "$STATE/images" && [ "$(grep -c "Xóa image lovespot-staging-.*:latest" "$T/out.txt")" = 3 ] && grep -q "XONG" "$T/out.txt"'
check "Sao lưu giữ 7 bản (tính chung bản daily)" '[ "$(ls "$T"/home/backups/*.dump | wc -l)" = 7 ]'
check "Deploy nhiều lần không tạo dòng cron trùng, không ghi lại crontab khi đã đúng" '[ "$(grep -c "lovespot-backup.sh" "$STATE/crontab")" = 1 ] && [ "$(wc -l < "$STATE/crontab-writes")" = 1 ] && ! grep -q "Đã cài cron" "$T/out.txt"'
out=$( PATH="$T/bin:$ORIG_PATH" STATE="$STATE" bash "$T/home/bin/lovespot-backup.sh" daily 2>&1 ); rc=$?
check "Cron chạy script ngoài repo (tiền tố daily) độc lập với repo, vẫn giữ 7 bản" '[ "$rc" = 0 ] && echo "$out" | grep -q "OK lovespot-.*-daily.dump" && [ "$(ls "$T"/home/backups/*.dump | wc -l)" = 7 ]'
out=$( PATH="$T/bin:$ORIG_PATH" STATE="$STATE" bash "$T/home/bin/lovespot-backup.sh" "../x" 2>&1 ); rc=$?
check "Tiền tố lạ (../x) bị từ chối" '[ "$rc" = 2 ] && echo "$out" | grep -q "tiền tố"'
check "In RAM/swap cao nhất" 'grep -q "RAM cao nhất: 2900/3820 MB (available thấp nhất 650 MB); swap cao nhất: 300/2047 MB" "$T/out.txt"'
rc=$(run "$C"); rc2=$(run "$D")
check "Deploy C, D; chỉ giữ image của 3 lần gần nhất (B C D)" '[ "$rc$rc2" = 00 ] && [ "$(imgs)" = "$(printf "%s\n" "$B" "$C" "$D" | sort | tr "\n" " ")" ]'
rc=$(run "$E" FAIL_BUILD=1)
check "Build lỗi → không up, bản cũ chạy, HEAD về D" '[ "$rc" = 1 ] && head_is "$D" && [ "$(running)" = "$D" ] && grep -q "Bản cũ vẫn chạy" "$T/out.txt"'
rc=$(run "$E" FAIL_UP="$E")
check "E migrate lỗi khi up → rollback về D không build lại" '[ "$rc" = 1 ] && head_is "$D" && [ "$(running)" = "$D" ] && grep -q "Rollback xong" "$T/out.txt" && ! built'
rc=$(run "$E" UNHEALTHY_TAG="$E")
check "E không healthy → rollback về D không build lại" '[ "$rc" = 1 ] && head_is "$D" && [ "$(env_sha)" = "$D" ] && [ "$(running)" = "$D" ] && grep -q "Rollback xong" "$T/out.txt" && ! built'
rc=$(run "$F")
check "F cần biến KEY2 chưa có → dừng trước build, báo tên biến" '[ "$rc" = 1 ] && head_is "$D" && grep -q "thiếu biến trong .env.staging: KEY2" "$T/out.txt"'
rc=$(run "$X")
check "Commit không thuộc main → từ chối" '[ "$rc" = 1 ] && head_is "$D" && grep -q "không thuộc nhánh main" "$T/out.txt"'
echo "sửa tay" >> "$T/home/lovespot/docker-compose.staging.yml"
rc=$(run "$E")
check "Repo bị sửa tay → dừng, không đụng gì" '[ "$rc" = 1 ] && grep -q "bị sửa tay" "$T/out.txt"'
git -C "$T/home/lovespot" checkout -q -- docker-compose.staging.yml
rc=$(run "$B")
check "Rollback tay bằng SHA cũ B (image còn giữ) → chạy B, không build lại" '[ "$rc" = 0 ] && head_is "$B" && [ "$(env_sha)" = "$B" ] && grep -q "Image tag $B đã có, không build lại" "$T/out.txt"'
check "Nhật ký deploy có quyền 700" 'mode_is 700 "$T/home/deploy-logs"'
# Lịch sử lúc này: B C D B (E lỗi không ghi) → giữ B D C; image E dựng ở hai lần lỗi đã bị xóa khi rollback tay B thành công.
check "Image của lần deploy lỗi (E) bị xóa ở lần thành công sau; còn B C D" '[ "$(imgs)" = "$(printf "%s\n" "$B" "$C" "$D" | sort | tr "\n" " ")" ]'
echo "lovespot-staging-api:<none>" >> "$STATE/images"
rc=$(run "$E")
check "Deploy E → giữ E B D, xóa C ở cả 3 service, bỏ qua <none>" '[ "$rc" = 0 ] && [ "$(imgs)" = "$(printf "%s\n" "$B" "$D" "$E" "<none>" | sort | tr "\n" " ")" ] && ! grep -q ":$C$" "$STATE/images" && [ "$(grep -c "Xóa image .*:$C" "$T/out.txt")" = 3 ] && ! grep -q "<none>" "$T/out.txt"'
rc=$(run "$D")
check "Deploy lại D (image còn, không build) → giữ D E B, không xóa gì" '[ "$rc" = 0 ] && [ "$(imgs)" = "$(printf "%s\n" "$B" "$D" "$E" "<none>" | sort | tr "\n" " ")" ] && ! grep -q "Xóa image" "$T/out.txt" && ! built'

echo "--- Quyền file sau checkout (umask 022 chỉ cho checkout; lỗi ảnh 403 ngày 23/11/2026) ---"
setup B manual
# Commit G: thêm ảnh trong thư mục mới, file thực thi, symlink; compose có ai-service.
cd "$T/seed"; git checkout -q main
mkdir -p web/public/picture/moi AI_service
printf 'x' > web/public/picture/moi/anh.jpg; printf 'print(1)\n' > AI_service/main.py
printf '#!/bin/sh\n' > run.sh; chmod +x run.sh; ln -s ver.txt lien-ket.txt
echo "services: {} # image: lovespot-staging-x:\${DEPLOY_SHA:-manual} ai-service admin" > docker-compose.staging.yml
git add -A; git commit -qm G; G=$(git rev-parse HEAD); git push -q origin main; cd "$T"
echo "KEY2=v" >> "$T/home/lovespot/.env.staging"   # G nằm sau F (cần KEY2)
chmod 600 "$T/home/lovespot/.env.staging"
rc=$(run "$G")
check "Deploy G: file mới a+r (644), thư mục mới a+rx (755), file thực thi giữ 755" '[ "$rc" = 0 ] && head_is "$G" && mode_is 644 "$T/home/lovespot/web/public/picture/moi/anh.jpg" && mode_is 755 "$T/home/lovespot/web/public/picture/moi" && mode_is 755 "$T/home/lovespot/web/public/picture" && mode_is 644 "$T/home/lovespot/AI_service/main.py" && mode_is 755 "$T/home/lovespot/run.sh"'
check "Không đụng file ngoài git: .env.staging vẫn 600; sao lưu, nhật ký vẫn 700" 'mode_is 600 "$T/home/lovespot/.env.staging" && mode_is 700 "$T/home/backups" && mode_is 700 "$T/home/deploy-logs" && for f in "$T"/home/backups/*.dump; do mode_is 600 "$f" || exit 1; done'
check "In số file, thư mục đã sửa quyền; bỏ qua symlink" 'grep -qE "Quyền: [0-9]+ file a\+r, [0-9]+ thư mục a\+rx" "$T/out.txt" && { case "$(uname -s)" in MINGW*|MSYS*) true;; *) [ -L "$T/home/lovespot/lien-ket.txt" ];; esac; }'
check "Compose có ai-service, admin thì chờ cả hai healthy" 'grep -q "Chờ api web ai-service admin healthy" "$T/out.txt"'
if [ "$(uname -s | cut -c1-5)" != MINGW ] && [ "$(uname -s | cut -c1-4)" != MSYS ]; then
  chmod 600 "$T/home/lovespot/web/public/picture/moi/anh.jpg"; chmod 700 "$T/home/lovespot/web/public/picture/moi"
  rc=$(run "$G")
  check "Deploy lại cùng commit sửa lại quyền sai (chạy lại được)" '[ "$rc" = 0 ] && mode_is 644 "$T/home/lovespot/web/public/picture/moi/anh.jpg" && mode_is 755 "$T/home/lovespot/web/public/picture/moi"'
fi
rc=$(run "$B" UNHEALTHY_TAG="$B")
check "Rollback từ G về B (compose cũ không có ai-service) chỉ chờ api, web" '[ "$rc" = 1 ] && head_is "$G" && grep -q "Rollback xong" "$T/out.txt" && grep -q "Chờ api web healthy" "$T/out.txt"'

echo "--- Lần chạy tay đầu theo docs mục 4 (compose mới, image :manual) ---"
setup B manual
rm -f "$STATE/crontab"   # máy chưa có crontab nào
rc=$(run "$C" UNHEALTHY_TAG="$C")
check "Deploy đầu từ bản :manual lỗi → rollback dùng image :manual, không build lại" '[ "$rc" = 1 ] && head_is "$B" && [ "$(running)" = manual ] && ! built && grep -q "Rollback xong" "$T/out.txt"'
rc=$(run "$C")
check "Deploy đầu từ bản :manual thành công" '[ "$rc" = 0 ] && head_is "$C" && [ "$(env_sha)" = "$C" ] && [ "$(imgs)" = "$C " ]'
check "Máy chưa có crontab → tạo đúng một dòng sao lưu" '[ "$(wc -l < "$STATE/crontab")" = 1 ] && grep -q "lovespot-backup.sh daily" "$STATE/crontab"'

echo; echo "$pass đạt, $fail sai"
[ "$fail" = 0 ]
