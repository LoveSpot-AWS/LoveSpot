# Deploy Staging (một máy EC2, Docker Compose)

Staging chạy toàn bộ trên một máy EC2 (đang chạy: https://18.138.17.19.sslip.io): PostgreSQL 16, API, web tĩnh, Caddy (reverse proxy, HTTPS tự động). Chế độ **Demo**:
đăng nhập bằng email + mã truy cập chung, các dịch vụ ngoài (Cognito, cổng thanh toán, AI) dùng bản giả. **Chỉ dữ liệu thử.**
Gắn Cognito thật ngay sau lần staging đầu (tài liệu kiến trúc, mục 7).

> **Từ 23/11/2026 staging chạy thật** (mục 12): tắt Demo, đăng nhập Cognito, thêm `ai-service` (AI_service + OpenRouter), dữ liệu
> quán v5 đầy đủ. Web quản trị ở `/admin` và kho ảnh quán S3 + CloudFront: mục 13. Chạy staging qua tên miền CloudFront, song song địa chỉ sslip.io cũ: mục 14. Các mục 3, 4, 9 dưới đây mô tả lần dựng đầu ở chế độ Demo; biến môi trường hiện hành theo `.env.staging.example`
> và mục 12.

```text
Internet ──443/80──► Caddy ──/api, /hubs, /health──► api:8080 (ASP.NET Core, Staging + Demo)
                         └──────── / ────────────► web:80 (nginx, bản build Vite)
                                                     api ──► db:5432 (PostgreSQL 16, volume pgdata)
migrate (chạy một lần lúc khởi động): efbundle (migration EF) → 001, 002 (trigger nhật ký) → staging_seed.sql
```

> **Hai quy ước cho mọi lệnh trong tài liệu này**
>
> - Repo nằm ở **`~/lovespot`** (chữ thường). Phiên SSH mới bắt đầu ở `~`, nên luôn `cd ~/lovespot` trước khi chạy lệnh.
> - Mọi lệnh `docker compose` đều có `-f docker-compose.staging.yml --env-file .env.staging`. Thiếu `--env-file` thì compose
>   không đọc được khóa, báo thiếu biến hoặc tạo container với giá trị rỗng.

## 1. Tạo máy EC2

| Mục | Giá trị |
| --- | --- |
| Region | ap-southeast-1 (Singapore) |
| AMI | Ubuntu Server 26.04 LTS (x86_64) |
| Loại máy | t3.medium (2 vCPU, 4 GB RAM) + swap 2 GB; t3.small (2 GB) quá sát khi build image và chạy cả API, PostgreSQL |
| Ổ đĩa | gp3 30 GB |
| Key pair | Tạo mới (giữ file .pem riêng, không đưa vào repo); hoặc chỉ dùng EC2 Instance Connect |
| User data | Nội dung [`scripts/ec2-user-data.sh`](../scripts/ec2-user-data.sh) (Advanced details → User data) |
| Elastic IP | Cấp và gắn vào máy, để IP không đổi khi khởi động lại (cần cho `<ip>.sslip.io` và chứng chỉ HTTPS) |

**Security group** (inbound):

| Cổng | Nguồn | Dùng cho |
| --- | --- | --- |
| 22 (SSH) | Chỉ IP của nhóm | SSH bằng key pair |
| 22 (SSH) | Prefix list `com.amazonaws.ap-southeast-1.ec2-instance-connect` | Nút **Connect → EC2 Instance Connect** trên Console |
| 80 (HTTP) | 0.0.0.0/0 | Caddy lấy chứng chỉ (HTTP-01) và chuyển hướng sang HTTPS |
| 443 (HTTPS) | 0.0.0.0/0 | Web và API |

Không mở 5432 hay 8080 ra ngoài: PostgreSQL và API chỉ nằm trong mạng nội bộ của compose.

## 2. Cài Docker (user data làm sẵn)

`scripts/ec2-user-data.sh` chạy một lần khi máy khởi động lần đầu (bằng root):

- cài `docker.io`, `docker-compose-v2`, `docker-buildx`, `git` **từ kho Ubuntu** (không dùng kho của Docker), bật dịch vụ docker,
  thêm user `ubuntu` vào nhóm `docker`. **Ubuntu 26.04: gói `docker.io` không kèm buildx**, phải cài thêm `docker-buildx`,
  thiếu thì `up --build` không build được image;
- tạo swap 2 GB (`/swapfile`, ghi vào `/etc/fstab`);
- tạo deploy key `~/.ssh/lovespot_deploy` (ed25519) của user `ubuntu` và `~/.ssh/config` cho `github.com`.

Kiểm tra sau khi SSH vào (nhật ký ở `/var/log/cloud-init-output.log`):

```bash
cloud-init status --wait          # status: done
docker --version && docker compose version && docker buildx version
swapon --show                     # /swapfile 2G
```

Máy tạo không kèm user data thì chạy tay: `sudo bash scripts/ec2-user-data.sh` (chép file lên máy trước), rồi đăng xuất, đăng nhập lại.
Thiếu riêng buildx: `sudo apt-get install -y docker-buildx`.

## 3. Lấy code và cấu hình

Repo `LoveSpot-AWS/LoveSpot` là repo riêng tư; máy staging clone bằng **deploy key chỉ đọc** `~/.ssh/lovespot_deploy`:

1. Chủ tổ chức bật deploy key cho tổ chức: GitHub → **LoveSpot-AWS → Settings → Member privileges → "Allow deploy keys"**.
   **Chưa bật thì repo không có mục thêm deploy key.**
2. Trên máy staging: `cat ~/.ssh/lovespot_deploy.pub`.
3. Repo → **Settings → Deploy keys → Add deploy key**: dán khóa công khai, tên `lovespot-staging`, **không** tick "Allow write access".
4. Clone vào `~/lovespot`:

```bash
cd ~
ssh -T git@github.com              # "Hi LoveSpot-AWS/LoveSpot! You've successfully authenticated..."
git clone git@github.com:LoveSpot-AWS/LoveSpot.git lovespot
cd ~/lovespot
```

Tạo `.env.staging` (file này không commit). Dùng `openssl rand -hex`, **không dùng base64**: ký tự `+ / =` của base64 làm hỏng
chuỗi kết nối PostgreSQL và biến môi trường.

```bash
cd ~/lovespot
IP=$(curl -fsS https://checkip.amazonaws.com)   # Elastic IP đã gắn
cp .env.staging.example .env.staging
sed -i \
  -e "s|^SITE_ADDRESS=.*|SITE_ADDRESS=${IP}.sslip.io|" \
  -e "s|^PUBLIC_URL=.*|PUBLIC_URL=https://${IP}.sslip.io|" \
  -e "s|^POSTGRES_PASSWORD=.*|POSTGRES_PASSWORD=$(openssl rand -hex 24)|" \
  -e "s|^AUTH_SIGNING_KEY=.*|AUTH_SIGNING_KEY=$(openssl rand -hex 32)|" \
  -e "s|^DEMO_ACCESS_CODE=.*|DEMO_ACCESS_CODE=$(openssl rand -hex 8)|" \
  -e "s|^FAKE_PAYMENT_SECRET=.*|FAKE_PAYMENT_SECRET=$(openssl rand -hex 32)|" \
  -e "s|^IDENTIFIER_HASH_KEY=.*|IDENTIFIER_HASH_KEY=$(openssl rand -hex 32)|" \
  -e "s|^CLIENT_IP_HASH_KEY=.*|CLIENT_IP_HASH_KEY=$(openssl rand -hex 32)|" \
  .env.staging
chmod 600 .env.staging
grep DEMO_ACCESS_CODE .env.staging              # mã đăng nhập Demo: gửi riêng cho nhóm
```

Ý nghĩa các biến:

- `SITE_ADDRESS`: chưa có domain thì `<ELASTIC_IP>.sslip.io` để Caddy lấy được chứng chỉ HTTPS; hoặc `:80` nếu chỉ chạy HTTP
  qua IP. Có domain thì trỏ bản ghi A về Elastic IP rồi đặt tên miền ở đây.
- `PUBLIC_URL`: URL người dùng mở (`https://<SITE_ADDRESS>`, hoặc `http://<ELASTIC_IP>` khi dùng `:80`).
- `POSTGRES_PASSWORD`, `AUTH_SIGNING_KEY`, `FAKE_PAYMENT_SECRET`, `IDENTIFIER_HASH_KEY`, `CLIENT_IP_HASH_KEY`: chuỗi hex ngẫu nhiên.
  `IDENTIFIER_HASH_KEY` không đổi sau khi đã dùng (BR-ACC-19); `POSTGRES_PASSWORD` không đổi sau lần chạy đầu (volume đã khởi tạo).
  `CLIENT_IP_HASH_KEY` băm IP của Guest để đếm lượt AI (BR-AI-19); đổi khóa thì lượt đã dùng trong ngày được tính lại từ đầu.
- `DEMO_ACCESS_CODE`: mã chung để nhóm đăng nhập thử (tối thiểu 12 ký tự; `hex 8` cho 16 ký tự); không đăng công khai.
- `SEED_STAGING=true`: nạp tài khoản demo và địa điểm mẫu.

## 4. Chạy lần đầu

```bash
cd ~/lovespot
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
docker compose -f docker-compose.staging.yml --env-file .env.staging logs -f migrate   # phải kết thúc bằng "== Xong"
docker compose -f docker-compose.staging.yml --env-file .env.staging ps                # api, web, caddy, db: running/healthy; migrate: Exited (0)
curl -fsS https://<SITE_ADDRESS>/health                                                # Healthy
```

Lần đầu chưa có `DEPLOY_SHA` trong `.env.staging`: image được gắn tag `manual` (`lovespot-staging-api:manual`…), chạy bình thường.
Từ lần auto-deploy đầu tiên, tag là SHA của commit (mục 6).

Lần đầu Caddy cần vài chục giây để lấy chứng chỉ. Mở `PUBLIC_URL`: cuối trang có dải **DEMO – dữ liệu thử**.

`db`, `api`, `web`, `caddy` có `restart: unless-stopped` nên tự chạy lại sau khi máy khởi động lại; `migrate` là `restart: "no"`
(chỉ chạy khi `up`), sau reboot vẫn ở trạng thái `Exited (0)` là bình thường.

**Tài khoản demo** (mật khẩu là mã truy cập `DEMO_ACCESS_CODE`):

| Email | Vai trò |
| --- | --- |
| an.demo@lovespot.vn | Member |
| binh.demo@lovespot.vn | Member |
| quan.demo@lovespot.vn | Shop đã duyệt (quán hư cấu "Quán Thử LoveSpot (demo)") |
| staff.demo@lovespot.vn | Staff |
| admin.demo@lovespot.vn | Admin |

Đăng nhập bằng một email khác chưa có trong hệ thống thì đi qua bước hoàn tất hồ sơ và đồng ý chính sách như người dùng mới.
Web quản trị (`admin/`) chưa có; Staff, Admin thử qua API.

## 5. Cập nhật bản mới bằng tay, rollback bằng tay

Bình thường dùng auto-deploy (mục 6). Làm tay khi chưa cấu hình AWS, hoặc khi auto-deploy hỏng.

**Tag image theo commit.** Compose đặt tên image `lovespot-staging-<service>:${DEPLOY_SHA:-manual}` cho `migrate`, `api`, `web`.
`DEPLOY_SHA` là một dòng trong `.env.staging` (auto-deploy tự ghi). Mọi lệnh `docker compose ... up` đọc dòng này, nên sau
reboot hay `up -d` tay vẫn dùng đúng image đang chạy.

Auto-deploy để repo ở trạng thái *detached HEAD* (đứng ở một commit, không ở nhánh), nên cập nhật tay dùng `fetch` + `checkout`
thay cho `git pull`:

```bash
cd ~/lovespot
git fetch origin
git checkout --detach origin/main
SHA=$(git rev-parse HEAD)
sed -i '/^DEPLOY_SHA=/d' .env.staging && echo "DEPLOY_SHA=$SHA" >> .env.staging
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
```

`migrate` chạy lại mỗi lần `up`: chỉ áp migration mới; `001`, `002`, seed chạy lại được, không tạo trùng.

**Rollback bằng tay về một commit cũ** còn image (auto-deploy giữ image của 3 lần deploy gần nhất), không build lại:

```bash
cd ~/lovespot
docker image ls 'lovespot-staging-api'                     # các tag (SHA) còn giữ
OLD=<sha đầy đủ 40 ký tự>
git checkout --detach "$OLD"                               # compose file khớp với bản cũ
sed -i '/^DEPLOY_SHA=/d' .env.staging && echo "DEPLOY_SHA=$OLD" >> .env.staging
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --no-build
```

Image đã bị dọn thì bỏ `--no-build`, thay bằng `--build`. Rollback không lùi database: migration chỉ thêm (CLAUDE.md), code cũ
vẫn chạy được với schema mới. Cần khôi phục dữ liệu thì dùng bản sao lưu (mục 8).

**Bản thêm biến môi trường mới** (ví dụ `CLIENT_IP_HASH_KEY`): compose báo `Đặt ... trong .env.staging`, auto-deploy dừng trước khi
build và in tên biến thiếu. Thêm một dòng, không sửa các khóa cũ:

```bash
cd ~/lovespot
grep -q '^CLIENT_IP_HASH_KEY=.\+' .env.staging || { sed -i '/^CLIENT_IP_HASH_KEY=/d' .env.staging; echo "CLIENT_IP_HASH_KEY=$(openssl rand -hex 32)" >> .env.staging; }
```

**Bản đổi mạng của compose** (bản có AI cho Guest đặt dải `172.30.0.0/24` và IP cố định `172.30.0.10` cho Caddy, để API chỉ tin
`X-Forwarded-For` từ Caddy): chạy `down` rồi `up` để tạo lại mạng. `down` không có `-v` nên giữ nguyên dữ liệu PostgreSQL và chứng chỉ:

```bash
cd ~/lovespot
docker compose -f docker-compose.staging.yml --env-file .env.staging down
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
```

Không dùng `down -v`: lệnh đó xóa volume, mất dữ liệu.

## 6. Tự động deploy (GitHub Actions + SSM Run Command + OIDC)

```text
push main ──► Actions: build + unit test ──► deploy: OIDC → role AWS tạm thời (không có access key, không có SSH key)
                                                   └► SSM SendCommand "Lovespot-DeployStaging" (tham số: commit SHA)
                                                         └► EC2: kiểm tra → sao lưu → build tag SHA → up → chờ healthy
                                                                  lỗi sau khi checkout → tự rollback về bản trước
          ──► smoke test: /health, /api/packages
```

Các file: [`.github/workflows/deploy-staging.yml`](../.github/workflows/deploy-staging.yml),
[`deploy/ssm-deploy-staging.yml`](../deploy/ssm-deploy-staging.yml) (SSM document, tạo trên AWS).
Phần tạo OIDC provider, IAM role, SSM document, biến GitHub trên AWS Console (từng bước, làm được trên điện thoại):
[`deploy/aws-setup.md`](../deploy/aws-setup.md). Chưa đặt biến `AWS_ROLE_ARN` thì workflow tự bỏ qua.

Role AWS chỉ tin token của **nhánh `main`**, chạy được với mọi gói GitHub; workflow **không dùng GitHub Environment**.
GitHub gửi `sub` dạng **có ID** (immutable subject), trust policy phải ghi đúng dạng này:

```
repo:LoveSpot-AWS@355210741/LoveSpot@1444766730:ref:refs/heads/main
```

(`355210741` là ID tổ chức `LoveSpot-AWS`, `1444766730` là ID repo `LoveSpot`; dạng không có ID bị AWS từ chối.)
Dạng có ID an toàn hơn: tạo lại tổ chức hoặc repo cùng tên thì ID khác, không dùng được role. **Chuyển repo sang tổ chức khác**
thì ID tổ chức đổi, phải sửa lại `sub` trong trust policy (`deploy/aws-setup.md` bước B2).
Cả ba trigger đều chạy trên `main` nên `sub` khớp; chạy workflow trên nhánh khác thì AWS từ chối.

**Khi nào chạy**

| Trigger | Khi nào | Commit deploy |
| --- | --- | --- |
| `push` lên `main` | Mỗi lần push, trừ khi chỉ đổi `docs/**` hoặc `*.md` | Commit vừa push |
| `workflow_run` | Sau khi workflow `CI` trên `main` thành công. Chỉ dùng khi đặt repository variable `DEPLOY_AFTER_CI = true` (sau phần C); khi đó push không tự deploy nữa | Commit CI vừa test |
| `workflow_dispatch` | Bấm **Actions → Deploy staging → Run workflow**, chọn nhánh `main` | Ô `sha` (bỏ trống là commit mới nhất của main) |

Mỗi lúc chỉ một lần deploy; lần sau xếp hàng. Chưa đặt biến `AWS_ROLE_ARN` thì workflow bỏ qua, không báo lỗi.

**Trên máy EC2, document làm theo thứ tự** (nhật ký đầy đủ ở `/home/ubuntu/deploy-logs/`, quyền 700):

1. Khóa: một lần deploy mỗi lúc.
2. Repo không có file bị sửa tay; commit phải thuộc `origin/main` (ô `sha` không deploy được commit của nhánh khác).
3. Ghi script sao lưu (nằm trong document) ra `~/bin/lovespot-backup.sh` (ngoài repo, quyền 700), cài cron hằng ngày gọi file đó
   nếu chưa có (thay dòng cũ trỏ vào `scripts/backup-staging.sh`, không tạo dòng trùng), rồi sao lưu database
   (`backups/lovespot-*-predeploy.dump`, tính chung 7 bản). Không gọi file nào trong repo: lúc này repo trên máy còn là commit cũ.
   Không sao lưu được (db không chạy, `pg_dump` lỗi) thì dừng, không đổi gì.
4. `git checkout --detach <sha>` trong subshell `umask 077` → `022`, rồi sửa quyền file git theo dõi (`a+r`) và thư mục chứa chúng
   (`a+rx`), để nginx, AI_service đọc được file mới (mục 12, bước 1); `.env.staging` phải có đủ các biến của `.env.staging.example`
   (thiếu thì dừng, in tên biến).
5. Build image tag SHA trong khi bản cũ vẫn chạy (bỏ qua nếu image tag đó đã có, ví dụ khi rollback).
6. `up -d --no-build` (migrate chạy trước api), chờ `api`, `web` (và `ai-service` nếu compose của commit có) healthy tối đa 180 giây.
7. Thành công: ghi `DEPLOY_SHA=<sha>` vào `.env.staging`, giữ image của 3 lần deploy gần nhất, xóa mọi tag khác của
   `lovespot-staging-*` (kể cả `latest` của compose cũ, `manual`), in dòng `Xóa image ...` cho từng image. Tag đọc bằng
   `docker image ls --format json`, không đọc bảng (Docker 29 đổi bảng của `docker image ls`).
8. Lỗi ở bước 4–5: trả repo về commit cũ, bản cũ vẫn chạy. Lỗi ở bước 6: **tự rollback** về commit và tag trước đó
   (không build lại nếu còn image), rồi báo thất bại về Actions. Rollback hỏi chính compose của commit cũ cần image nào
   (`docker compose config --images`), nên cũng chạy được khi bản trước là bản dựng tay (`:manual`) hoặc bản dựng bằng compose cũ
   trước khi có tag theo SHA (image `lovespot-staging-<service>:latest`). Thiếu image thì build lại từ commit cũ (lâu hơn).
9. In RAM, swap cao nhất trong lúc chạy, ví dụ `RAM cao nhất: 3410/3820 MB (available thấp nhất 280 MB); swap cao nhất: 900/2047 MB`.
   Available dưới 300 MB hoặc swap trên 1 GB thì in **CẢNH BÁO**: báo lại nhóm, không tự đổi loại máy.

**Rollback qua Actions:** Run workflow trên nhánh `main`, ô `sha` = commit cũ.

> **`skip_tests` chỉ dùng khi rollback về một commit đã từng deploy thành công** (đã qua build, test lúc deploy trước đó; xem
> `~/deploy-history` trên máy hoặc lịch sử Actions). Deploy commit mới, hoặc commit chưa từng deploy: **không** tick `skip_tests`.
Image còn giữ (3 lần gần nhất) thì không build lại, xong trong khoảng 1 phút.

**Sửa `deploy/ssm-deploy-staging.yml`:** chạy test giả lập trước (không cần AWS, Docker), rồi tạo phiên bản mới của document trên
AWS (`deploy/aws-setup.md` mục E):

```bash
bash deploy/tests/ssm-deploy-staging.test.sh     # phải in "... đạt, 0 sai"
```

Trước bước checkout, document **không được gọi file nào trong repo** (lúc đó repo còn là commit cũ).

**Xem lại một lần deploy:** log của job *Deploy qua SSM* trên Actions; hoặc trên máy `ls -t ~/deploy-logs | head`;
hoặc AWS Console → Systems Manager → Run Command → Command history.

## 7. Cập nhật bản vá hệ điều hành

Làm khi Ubuntu báo có bản vá (thông báo lúc SSH vào), tối thiểu mỗi tháng một lần. Trang staging gián đoạn khoảng 1–2 phút nếu phải reboot.

```bash
# 1. Cài bản vá
sudo apt update && sudo apt upgrade -y

# 2. Có cần khởi động lại không (thường do kernel, libc, systemd)
if [ -f /var/run/reboot-required ]; then cat /var/run/reboot-required.pkgs; else echo "Không cần reboot"; fi

# 3. Trước khi reboot: các container phải tự chạy lại được
cd ~/lovespot
docker inspect -f '{{.Name}} {{.HostConfig.RestartPolicy.Name}}' \
  $(docker compose -f docker-compose.staging.yml --env-file .env.staging ps -aq)
#   /lovespot-staging-db-1 unless-stopped, ...-api-1, ...-web-1, ...-caddy-1: unless-stopped
#   /lovespot-staging-migrate-1 no   (đúng: migrate chỉ chạy khi up)
systemctl is-enabled docker        # enabled

# 4. Sao lưu database trước khi reboot (mục 8)
~/bin/lovespot-backup.sh manual

# 5. Khởi động lại
sudo reboot
```

Sau khi máy lên lại (SSH vào, phiên mới ở `~`):

```bash
cd ~/lovespot
docker compose -f docker-compose.staging.yml --env-file .env.staging ps    # db, api, web, caddy: Up (healthy)
curl -fsS https://18.138.17.19.sslip.io/health                            # Healthy
```

Container nào không lên: `docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --no-build`.

## 8. Sao lưu, khôi phục

Script **`/home/ubuntu/bin/lovespot-backup.sh`**: `pg_dump` (định dạng custom) vào **`/home/ubuntu/backups`**, giữ **7 bản mới nhất**
(tính chung bản hằng ngày, bản trước khi deploy, bản chạy tay). Bản sao lưu chứa dữ liệu người dùng: thư mục quyền **700**, file quyền
**600**. Ghi ra file tạm rồi mới đổi tên, nên lỗi giữa chừng không để lại bản dở.

Script **không nằm trong repo**: SSM document (`deploy/ssm-deploy-staging.yml`) chứa nội dung script, ghi lại ra `~/bin` ở mỗi lần
deploy và tự cài cron (một dòng, không trùng; thay dòng cũ trỏ vào `scripts/backup-staging.sh` nếu còn):

```text
0 20 * * * /bin/bash /home/ubuntu/bin/lovespot-backup.sh daily >> /home/ubuntu/backups/backup.log 2>&1
```

20:00 UTC là 03:00 giờ Việt Nam. Vì script ở ngoài repo, rollback về commit cũ (kể cả commit chưa có phần sao lưu) không làm hỏng cron.
**Không sửa tay** `~/bin/lovespot-backup.sh` (lần deploy sau ghi đè); muốn đổi thì sửa document và tạo phiên bản mới
(`deploy/aws-setup.md` mục E). Máy chưa từng chạy auto-deploy thì chưa có script và cron: chạy auto-deploy một lần.

> **Giới hạn:** bản sao lưu nằm **cùng ổ EBS** với database. Nó giúp khi dữ liệu bị lỗi hoặc xóa nhầm, nhưng **không** giúp khi mất
> máy, mất ổ hay xóa nhầm instance. Chép lên S3 (hoặc snapshot EBS định kỳ) làm sau.

Kiểm tra:

```bash
crontab -l                         # đúng một dòng lovespot-backup.sh
ls -l ~/backups                    # drwx------ ; các file -rw-------
tail ~/backups/backup.log          # dòng "OK lovespot-...-daily.dump"
```

Sao lưu tay: `~/bin/lovespot-backup.sh manual`.

Khôi phục vào database đang chạy (**ghi đè** dữ liệu staging; chỉ làm khi cần và đã thống nhất với nhóm):

```bash
cd ~/lovespot
ls -t ~/backups/*.dump | head      # chọn bản
docker compose -f docker-compose.staging.yml --env-file .env.staging exec -T db \
  pg_restore -U lovespot -d lovespot --clean --if-exists < ~/backups/lovespot-YYYYMMDDTHHMMSSZ-daily.dump
```

## 9. An toàn của chế độ Demo

> Từ 23/11/2026 staging tắt Demo (mục 12): `Demo__Enabled=false`, không còn `/api/demo/token`, mã truy cập chung, bản giả. Mục này
> giữ lại cho trường hợp bật Demo ở môi trường thử khác.

- API chỉ bật Demo khi `ASPNETCORE_ENVIRONMENT=Staging` và `Demo__Enabled=true`; bật ở Production thì API **từ chối khởi động**
  (có unit test). Đăng nhập dev (`/api/dev/token`) và trang Scalar chỉ có ở Development.
- Ai có mã truy cập đều đăng nhập được với bất kỳ email nào: không nhập dữ liệu thật, đổi `DEMO_ACCESS_CODE` khi nghi bị lộ
  (sửa `.env.staging` rồi `docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --no-build`).
- Cổng thanh toán, AI, Cognito đều là bản giả; không có giao dịch thật.

## 10. Xử lý sự cố

Các lệnh dưới đây chạy trong `~/lovespot`; `dc` là viết tắt của `docker compose -f docker-compose.staging.yml --env-file .env.staging`.

| Hiện tượng | Kiểm tra |
| --- | --- |
| `no configuration file provided` hoặc `.env.staging: no such file` | Đang không ở `~/lovespot`: `cd ~/lovespot` |
| Compose báo thiếu biến dù `.env.staging` có | Thiếu `--env-file .env.staging` trong lệnh |
| `up --build` báo cần buildx | `sudo apt-get install -y docker-buildx` |
| `git pull` báo `You are not currently on a branch` | Bình thường sau auto-deploy: dùng `git fetch origin && git checkout --detach origin/main` (mục 5) |
| `git fetch` báo `Permission denied (publickey)` | Deploy key chưa thêm vào repo, hoặc tổ chức chưa bật "Allow deploy keys" (mục 3) |
| Auto-deploy: "có file trong repo bị sửa tay" | `git status`; bỏ thay đổi tay (`git diff` để xem trước) rồi chạy lại workflow |
| Auto-deploy: "thiếu biến trong .env.staging" | Thêm biến (mục 5), chạy lại workflow |
| Auto-deploy: SSM `Undeliverable`, `Pending` mãi | Máy chưa Online trong Fleet Manager: role EC2 thiếu `AmazonSSMManagedInstanceCore`, hoặc `sudo snap services amazon-ssm-agent` |
| Auto-deploy: AWS báo `Not authorized to perform sts:AssumeRoleWithWebIdentity` | `sub` trong trust policy khác `sub` thật. Xem `sub` thật: **CloudTrail → Event history**, lọc Event name = `AssumeRoleWithWebIdentity`, mở sự kiện lỗi, trường `userName`; so với trust policy (dạng có ID tổ chức/repo, nhánh `main`) |
| `api` không lên | `dc logs api`: thiếu biến môi trường thì API báo rõ tên biến |
| `migrate` lỗi | `dc logs migrate`; sửa rồi `dc up -d` lại (migrate chạy lại được) |
| Không có HTTPS | Cổng 80, 443 đã mở chưa; `SITE_ADDRESS` đúng Elastic IP chưa; `dc logs caddy` |
| Web trắng trang | `dc logs web`; mở DevTools xem lỗi gọi `/api` |
| `network ... needs to be recreated`, hoặc `Pool overlaps` | Bản mới đổi mạng: `dc down` rồi `dc up -d --build` (mục 5). Trùng dải `172.30.0.0/24` với mạng khác: `docker network ls`, đổi dải trong compose và `ForwardedHeaders__KnownProxies__0` cho khớp |
| Mọi Guest dùng chung lượt AI | API chưa nhận IP thật: kiểm tra `ForwardedHeaders__KnownProxies__0` đúng IP của Caddy (`docker inspect lovespot-staging-caddy-1`) |
| Sau reboot container không chạy | `systemctl status docker`; `dc ps -a`; `dc up -d --no-build` |
| Ổ đầy | `df -h`; `docker system df`; `docker image prune -f`; xem `~/backups`, `~/deploy-logs` |
| Còn image `lovespot-staging-*:latest` (hoặc tag SHA cũ hơn 3 lần deploy) | Document trên AWS còn phiên bản đọc bảng `docker image ls` (không xóa được gì với Docker 29): tạo phiên bản mới (`deploy/aws-setup.md` mục E). Xóa ngay bằng tay: `docker image rm lovespot-staging-migrate:latest lovespot-staging-api:latest lovespot-staging-web:latest` |

## 11. Content-Security-Policy (đang ở chế độ chỉ báo cáo)

Caddy (`deploy/Caddyfile`) gửi header **`Content-Security-Policy-Report-Only`** cho mọi trang: trình duyệt **không chặn gì**, chỉ ghi
vi phạm vào console. Mục đích: token đăng nhập Cognito nằm trong `localStorage`, nên nếu trang bị chèn script lạ thì token bị lộ;
CSP chặn script lạ và chặn gửi dữ liệu ra địa chỉ ngoài danh sách. Chính sách không có `'unsafe-inline'`, `'unsafe-eval'` cho script.

### Nguồn được phép và lý do

| Chỉ thị | Cho phép | Web dùng ở đâu |
| --- | --- | --- |
| `script-src` | `'self'` | Bản build của Vite: một file JS, không có script inline |
| `style-src` | `'self'`, `fonts.googleapis.com` | CSS của bản build (Tailwind, Leaflet); Google Fonts trong `index.html` |
| `style-src-attr` | `'unsafe-inline'` | Marker và popup bản đồ (`ItineraryMap.tsx`, `ManualRouteMapView.tsx`) dựng HTML có thuộc tính `style="..."`. Chỉ áp dụng cho thuộc tính style; thẻ `<style>` inline vẫn bị cấm. `style={{...}}` của React gán qua JS nên không tính |
| `font-src` | `'self'`, `fonts.gstatic.com` | File font của Google Fonts |
| `img-src` | `'self'`, `data:`, `blob:`, `images.unsplash.com`, `https:` | Ảnh bài viết, ảnh đại diện là URL https bất kỳ do người dùng nhập (chưa có S3); ảnh Unsplash ở trang chủ; ảnh minh họa theo danh mục cho quán chưa có ảnh (hotlink `images.unsplash.com`, `web/src/data/placeholder-photos.json`; ghi riêng để còn khi thu hẹp `https:`); ô bản đồ `*.tile.openstreetmap.fr`, `server.arcgisonline.com`; poster video; favicon `data:` |
| `media-src` | `'self'`, `assets.mixkit.co` | Video nền trang chủ (`HeroSection.tsx`) |
| `connect-src` | `'self'`, `cognito-idp.<region>.amazonaws.com` | API và SignalR cùng origin; Amplify gọi Cognito user pool. Region ghi cứng `ap-southeast-1` trong Caddyfile (đổi pool sang region khác thì sửa). Không có `cognito-identity`: web không dùng identity pool |
| `frame-ancestors`, `frame-src`, `object-src` | `'none'` | Không cho trang khác nhúng web, web không nhúng trang nào |
| `base-uri`, `form-action`, `worker-src`, `default-src` | `'self'` | |

Link mở Google Maps là chuyển trang, CSP không quản. Ảnh `http://` bị trình duyệt chặn sẵn vì trang chạy HTTPS (mixed content).

> **Thêm `https://images.unsplash.com` vào `img-src` (23/11/2026, ảnh minh họa theo danh mục):** auto-deploy **không** áp Caddyfile
> mới. Sau khi bản có thay đổi này lên staging, áp tay theo mục "Áp dụng thay đổi của Caddyfile" bên dưới (kiểm cú pháp bằng container
> tạm, rồi `dc restart caddy`). Đến lúc đó Caddy vẫn chạy header cũ; vì header cũ đã có `https:` nên ảnh Unsplash vẫn hiện, không có vi
> phạm.

### Đọc vi phạm

1. Mở staging bằng Chrome hoặc Edge, bấm F12 → tab **Console** (Firefox: tab Console, bật mục "Errors/Warnings").
2. Đi qua các màn hình: trang chủ, bản đồ và lịch trình (mở popup của marker), đăng ký, đăng nhập, quên mật khẩu, bảng tin có ảnh.
3. Mỗi vi phạm là một dòng bắt đầu bằng `[Report Only]`, ví dụ:
   `[Report Only] Refused to load the image 'https://…' because it violates the following Content Security Policy directive: "img-src …"`.
   Dòng này cho biết **địa chỉ bị từ chối** và **chỉ thị** vi phạm. Vì đang ở chế độ báo cáo, trang vẫn chạy bình thường.
4. Với mỗi dòng: nguồn là của web (thư viện, ảnh, font của nhóm) thì thêm đúng host đó vào đúng chỉ thị trong `deploy/Caddyfile`.
   Nguồn do tiện ích trình duyệt chèn vào (thường có dạng `chrome-extension://…`) thì bỏ qua; mở cửa sổ ẩn danh (không có tiện
   ích) để loại các dòng này. Địa chỉ không rõ nguồn gốc thì báo lại để rà.

Kiểm header đang gửi: mở DevTools → tab **Network** → bấm request đầu tiên (trang `/`) → **Response Headers**, tìm
`content-security-policy-report-only`.

### Áp dụng thay đổi của Caddyfile (bắt buộc làm tay, kể cả lần đầu bật header này)

Auto-deploy **không** khởi động lại Caddy khi chỉ `deploy/Caddyfile` đổi, và chỉ chờ `api`, `web` healthy, không kiểm Caddy. Caddyfile
sai cú pháp mà khởi động lại thì web không vào được, nên luôn **kiểm cú pháp trước** bằng một container tạm (không đụng Caddy đang chạy):

```bash
cd ~/lovespot
dc() { docker compose -f docker-compose.staging.yml --env-file .env.staging "$@"; }
docker run --rm -e SITE_ADDRESS=:80 -v "$PWD/deploy/Caddyfile:/etc/caddy/Caddyfile:ro" caddy:2 \
  caddy validate --config /etc/caddy/Caddyfile        # phải in "Valid configuration"
dc restart caddy                                      # chỉ chạy khi dòng trên báo Valid
dc ps caddy                                           # STATUS là Up, không phải Restarting
```

Báo lỗi ở bước validate: không restart, bản đang chạy vẫn dùng cấu hình cũ; sửa file (hoặc `git checkout` về bản trước) rồi kiểm lại.
Lỡ restart mà Caddy `Restarting` liên tục: `git checkout <SHA trước> -- deploy/Caddyfile && dc restart caddy`.
Lưu ý: máy khởi động lại hoặc `dc down`/`dc up` cũng nạp Caddyfile mới, nên sau mỗi lần deploy có sửa Caddyfile hãy chạy bước kiểm ở trên.

### Chuyển sang chặn thật (chỉ làm khi đã được duyệt)

1. Chạy ở chế độ báo cáo ít nhất vài ngày, cả khi đã bật Cognito; đi hết các màn hình ở bước "Đọc vi phạm" trên Chrome, Firefox và
   Safari (điện thoại). Console không còn dòng `[Report Only]` nào của web.
2. Trong `deploy/Caddyfile`, đổi tên header `Content-Security-Policy-Report-Only` thành `Content-Security-Policy` (giữ nguyên giá trị).
3. Deploy, rồi kiểm cú pháp và `dc restart caddy` như mục trên; mở lại các màn hình: lúc này vi phạm hiện là `Refused to …` không có
   `[Report Only]` và **bị chặn thật**.
4. Có màn hình hỏng: đổi lại tên header về `-Report-Only`, kiểm cú pháp, restart Caddy (quay lại ngay, không cần rollback bản), sửa
   chính sách, thử lại.
5. Sau khi có S3: thu `img-src` từ `https:` về đúng bucket/CDN của nhóm cùng các host bản đồ, Unsplash.

## 12. Staging chạy thật (23/11/2026)

Quyết định 23/11/2026 (tài liệu kiến trúc mục 7, bàn giao mục quyết định): staging chạy thật trước, production sau. Vẫn một máy EC2 +
Docker Compose; **tắt Demo**, đăng nhập Cognito thật (pool `lovespot-staging`), **AI_service + OpenRouter thật**, dữ liệu quán **v5
đầy đủ** (BR-PLC-23 cho phép nguồn độc quyền ở staging). Production dựng sau, chỉ dữ liệu OSM.

```text
Internet ──443/80──► Caddy ──/api, /hubs, /health──► api:8080 (Staging, Demo tắt, Cognito) ──X-Api-Key──► ai-service:8000
                         └──────── / ────────────► web:80                                                  │ (không publish cổng)
                                                     api ──► db:5432                                         └──► OpenRouter (HTTPS)
ai-service, tools đọc dữ liệu v5 chỉ đọc từ ~/lovespot-data/v5 (ngoài repo)
```

Tắt Demo thì API **từ chối khởi động** nếu còn một bản giả (`Auth:Mode=Dev`, `Payments:Gateway=Fake`, `Identity:Admin=Fake`,
`Ai:Client=Fake`), nên compose staging cố định Cognito, AI Http và không đặt cổng thanh toán (bản báo lỗi; Shop đang ẩn trên web).
Web không cần build lại: web hỏi `GET /api/auth/config` lúc mở trang, nhận `mode: "cognito"`, `demo: false` (không còn dải DEMO).

Không cần SSH: mọi lệnh trên máy chạy trong **SSM Session Manager**. Không cấp quyền AWS cho Actions ngoài phần đã có (mục 6).

### Thứ tự (làm đúng thứ tự, mỗi bước có lệnh kiểm)

| Bước | Ở đâu | Việc | Khi nào |
| --- | --- | --- | --- |
| 1 | Máy của bạn (AWS CLI) | Tạo phiên bản mới của SSM document, đặt mặc định | Trước khi merge |
| 2 | Máy của bạn, rồi EC2 | `aws s3 presign` ở máy bạn, `curl` trên EC2; kiểm sha256, giải nén vào `~/lovespot-data/v5` | Trước khi merge |
| 3 | EC2 | Thêm biến mới vào `.env.staging` (khóa nội bộ sinh trên máy, khóa OpenRouter dán tay) | Trước khi merge |
| 4 | GitHub | Merge PR; Actions: CI xanh rồi Deploy staging xanh | |
| 5 | EC2 | Kiểm bản mới: ai-service healthy, Cognito, ảnh 200 | Sau deploy |
| 6 | EC2 | Sao lưu, **kiểm bản sao lưu đọc được** (sai thì dừng), rồi làm sạch database (drop, tạo lại, migrate) | Sau bước 5 |
| 7 | EC2 | Chính sách `staging-1` (trang `#chinh-sach` của web), 11 sở thích (`deploy/staging-real/01-settings.sql`) | |
| 8 | EC2 | Nạp v5 bằng Lovespot.Tools (`DOTNET_ENVIRONMENT=Staging`), ẩn 4 quán sai tọa độ (`02-hide-places.sql`) | |
| 9 | EC2 | Tạo Admin, Staff thật (`03-staff-account.sql` + `scripts/link-cognito-user.sh`) | |
| 10 | Trình duyệt | Kiểm vai Guest, Member | |
| 11 | EC2 | Xóa các biến Demo không còn dùng khỏi `.env.staging` | Khi bước 10 đạt |

Bước 1–3 không đổi gì bản đang chạy: document mới chạy được cả commit cũ (chỉ chờ `ai-service` khi compose của commit có service này),
biến mới thừa thì compose cũ bỏ qua. **Chưa xóa** `AUTH_SIGNING_KEY`, `DEMO_ACCESS_CODE`, `FAKE_PAYMENT_SECRET` trước bước 11: deploy
lỗi thì document rollback về commit cũ, compose cũ còn cần ba biến đó.

### Bước 1. SSM document mới (umask 022 chỉ cho git checkout)

Document `Lovespot-DeployStaging` (`deploy/ssm-deploy-staging.yml`) đổi ở bản này:

- Cả document vẫn chạy với `umask 077` (sao lưu, `.env.staging`, nhật ký chỉ `ubuntu` đọc được). Riêng `git checkout` chạy trong
  subshell `umask 022`, sau đó sửa quyền: mọi file git theo dõi `a+r`, mọi thư mục chứa chúng `a+rx` (chạy lại không đổi gì; bỏ qua
  symlink; không đụng `.env.staging`, `~/backups`, `~/bin`, file không thuộc git). `git fetch` vẫn 077: chỉ ghi vào `.git`.
  Lý do: file mới tạo với umask 077 có quyền 600, Docker chép nguyên quyền vào image, nginx (và AI_service, chạy bằng user
  `aiservice`) không đọc được: ảnh Tarot, Góc Tình Yêu, `profile-*.png` trả 403 (kiểm ngày 23/11/2026: 32 ảnh).
- Chờ `ai-service` healthy cùng `api`, `web` khi compose của commit có service này; dọn image cũ của `ai-service`, `tools`.

Kiểm trước (máy dev, không cần AWS): `bash deploy/tests/ssm-deploy-staging.test.sh` phải in `... đạt, 0 sai`.

Chạy ở **thư mục repo trên máy của bạn** (nhánh có bản document mới), AWS CLI đăng nhập bằng tài khoản có quyền
`ssm:UpdateDocument`, `ssm:UpdateDocumentDefaultVersion`, `ssm:DescribeDocument`, `ssm:GetDocument` (hoặc AWS CloudShell: Actions →
Upload file `deploy/ssm-deploy-staging.yml`, bỏ `deploy/` trong đường dẫn bên dưới):

```bash
aws ssm update-document --region ap-southeast-1 --name Lovespot-DeployStaging \
  --content file://deploy/ssm-deploy-staging.yml --document-format YAML --document-version '$LATEST' \
  --query 'DocumentDescription.[DocumentVersion,Status]' --output text
# In ra: <N>  Creating (hoặc Active). Ghi lại số N.
aws ssm update-document-default-version --region ap-southeast-1 --name Lovespot-DeployStaging --document-version <N>
```

Kiểm:

```bash
aws ssm describe-document --region ap-southeast-1 --name Lovespot-DeployStaging \
  --query 'Document.[DocumentVersion,DefaultVersion,LatestVersion,Status]' --output text   # <N> <N> <N> Active
aws ssm get-document --region ap-southeast-1 --name Lovespot-DeployStaging --document-version '$DEFAULT' \
  --query Content --output text | grep -c 'checkout_tree'                                   # 3 (bản cũ: 0)
```

PowerShell: giữ nguyên dấu nháy đơn quanh `'$LATEST'`, `'$DEFAULT'`; thay `\` cuối dòng bằng dấu backtick hoặc viết một dòng.
Báo lỗi `DuplicateDocumentContent`: phiên bản này đã có, chỉ cần đặt mặc định. Làm trên Console: `deploy/aws-setup.md` mục E.

### Mở phiên trên máy (Session Manager, không SSH)

AWS Console → **EC2 → Instances** → chọn máy staging → **Connect** → tab **Session Manager** → **Connect** (hoặc
`aws ssm start-session --region ap-southeast-1 --target <instance-id>` nếu đã cài session-manager-plugin). Phiên mở bằng user
`ssm-user`; chuyển sang `ubuntu` rồi đặt hàm tắt cho các bước sau:

```bash
sudo -iu ubuntu
cd ~/lovespot
dc() { docker compose -f docker-compose.staging.yml --env-file .env.staging "$@"; }
```

### Bước 2. Dữ liệu v5 lên máy

Zip không có trong git (quyết định 17/11/2026). Máy staging **không cần thêm quyền AWS**: bạn tạo link tải tạm ở máy mình, máy
staging tải bằng `curl`.

Ở **máy của bạn** (AWS CLI đăng nhập bằng tài khoản đọc được bucket; link hết hạn sau 10 phút, có chữ ký nên không gửi qua chat):

```bash
aws s3 presign s3://<BUCKET>/lovespot-data-v5.zip --expires-in 600 --region ap-southeast-1
```

Trên **máy staging** (Session Manager, user `ubuntu`). `read -rs` không hiện link khi dán và không ghi vào lịch sử lệnh:

```bash
mkdir -p ~/lovespot-data && cd ~/lovespot-data
read -rs -p 'Dán link tải: ' URL; echo; curl -fsS -o lovespot-data-v5.zip "$URL"; unset URL
ls -l lovespot-data-v5.zip                                  # 3957396 byte
```

Link hết hạn (`curl: (22) ... 403`): tạo link mới ở máy bạn rồi dán lại.

> **Phương án dự phòng (không dùng trong luồng chính):** cho role `lovespot-staging-ec2` đúng một quyền rồi tải thẳng từ S3 trên máy.
> IAM → Roles → `lovespot-staging-ec2` → Add permissions → Create inline policy → JSON (thay `<BUCKET>`):
> `{"Version": "2012-10-17", "Statement": [{"Sid": "LovespotDataV5", "Effect": "Allow", "Action": "s3:GetObject",
> "Resource": "arn:aws:s3:::<BUCKET>/lovespot-data-v5.zip"}]}`. Bucket mã hóa bằng KMS key riêng (SSE-KMS) thì thêm `kms:Decrypt`
> trên đúng key đó; không cần `s3:ListBucket`. Trên máy (cần AWS CLI, `deploy/cognito-setup.md` mục F1):
> `aws s3 cp s3://<BUCKET>/lovespot-data-v5.zip ~/lovespot-data/lovespot-data-v5.zip`. Xong thì gỡ inline policy.

**Kiểm, giải nén** (Ubuntu có sẵn `python3`; không cần cài `unzip`):

```bash
cd ~/lovespot-data
echo "62187c2e00af01283830cc3b89c85a02613f85a95ab81ce4514b9f5d0732f018  lovespot-data-v5.zip" | sha256sum -c -   # ...: OK
rm -rf v5.tmp && mkdir v5.tmp && python3 -m zipfile -e lovespot-data-v5.zip v5.tmp
( cd v5.tmp && sha256sum -c - <<'SUMS'
c679da48837818e95dfbac1f987d46a96a51d1ee145221002553bdef10e02c73  venues_master.csv
c19eeb51fb0ca4764babe002ed250a8182cd0e7a744e5fd4aed4028a5c807280  reviews.csv
ce9faa2b49578288878b9498779f9560d850dbd784534b428168f484ee53ba54  postgres_import/places_seed_valid_3030.csv
SUMS
)                                                          # 3 dòng OK (giá trị lấy từ data/manifest.json)
rm -rf v5 && mv v5.tmp v5
find v5 -type d -exec chmod 755 {} + && find v5 -type f -exec chmod 644 {} +
ls -lR v5                                                  # 3 file, -rw-r--r--
```

Sai sha256 ở bất kỳ dòng nào: dừng, xóa `v5.tmp` và zip, tải lại. Quyền 644/755 để container chạy bằng user khác root (`aiservice`)
đọc được; thư mục `~` của `ubuntu` vẫn chặn user khác trên máy. Có thể xóa zip sau khi giải nén.

### Bước 3. Biến mới trong `.env.staging`

Thêm hoặc thay từng dòng (không in giá trị bí mật ra màn hình). Khóa nội bộ `AI_SERVICE_API_KEY` sinh trên máy, ghi thẳng vào file;
compose dùng cùng giá trị cho `Ai__ApiKey` của `api` và `AI_SERVICE_API_KEY` của `ai-service`. Khóa OpenRouter dán bằng `read -rs`
(không hiện, không vào lịch sử lệnh).

```bash
cd ~/lovespot
umask 077
cp -p .env.staging ~/env.staging.bak-$(date -u +%Y%m%dT%H%M%SZ)       # bản sao để quay lại (600)
set_env() { sed -i "/^$1=/d" .env.staging && printf '%s=%s\n' "$1" "$2" >> .env.staging; }

# Khóa nội bộ: chỉ sinh khi chưa có (sinh lại thì phải up lại cả api và ai-service).
grep -qE '^AI_SERVICE_API_KEY=.+' .env.staging || set_env AI_SERVICE_API_KEY "$(openssl rand -hex 32)"
# Khóa OpenRouter
read -rs -p 'Dán khóa OpenRouter: ' K; echo; set_env OPENROUTER_API_KEY "$K"; unset K
set_env OPENROUTER_MODEL nvidia/nemotron-3.5-lightning:free             # hoặc model trả phí bạn chọn
set_env AI_DATA_HOST_DIR /home/ubuntu/lovespot-data/v5
set_env COGNITO_REGION ap-southeast-1
set_env COGNITO_USER_POOL_ID ap-southeast-1_sVj4E2McQ
set_env COGNITO_APP_CLIENT_ID 1r63o1p4v788v0i02kuq2lomkg
set_env SEED_STAGING false
chmod 600 .env.staging
```

Kiểm (chỉ in tên biến và độ dài, không in giá trị):

```bash
ls -l .env.staging                                                     # -rw-------
awk -F= '/^(AI_SERVICE_API_KEY|OPENROUTER_API_KEY)=/{print $1, length($2), "ký tự"}' .env.staging   # 64; khóa OpenRouter > 0
grep -cE '^(AI_SERVICE_API_KEY|OPENROUTER_API_KEY|OPENROUTER_MODEL|AI_DATA_HOST_DIR|COGNITO_REGION|COGNITO_USER_POOL_ID|COGNITO_APP_CLIENT_ID|SEED_STAGING)=' .env.staging   # 8
# Sau khi PR đã merge (trước khi deploy chạy xong cũng được): đủ biến theo mẫu mới, in tên biến còn thiếu (không in gì là đủ).
git fetch -q origin main && git show origin/main:.env.staging.example | grep -oE '^[A-Z][A-Z0-9_]*=' | tr -d = \
  | while read -r k; do grep -qE "^$k=.+" .env.staging || echo "THIẾU $k"; done
```

### Bước 4. Merge, deploy

Merge PR trên GitHub. Actions: **CI** xanh, rồi **Deploy staging** xanh (log job *Deploy qua SSM* có dòng `Quyền: … file a+r`,
`Chờ api web ai-service healthy`, `XONG`). Lần này build thêm image `ai-service` (cài pandas, khoảng vài phút). Có dòng
**CẢNH BÁO: RAM gần hết khi build**: chép dòng `RAM cao nhất…` gửi lại nhóm.

Deploy dừng ở `thiếu biến trong .env.staging: …`: thêm biến đó (bước 3), chạy lại Deploy staging (Run workflow, ô `sha` để trống).

### Bước 5. Kiểm bản mới

```bash
cd ~/lovespot; dc() { docker compose -f docker-compose.staging.yml --env-file .env.staging "$@"; }
dc ps                                   # api, web, ai-service: (healthy); caddy, db: Up; migrate: Exited (0); không có cổng 8000 ra ngoài
dc port ai-service 8000 || echo "không publish cổng (đúng)"
dc exec -T ai-service python -c "import json,urllib.request as u;d=json.load(u.urlopen('http://127.0.0.1:8000/health'));print(d['status'],d['total_venues'],d['total_reviews'],d['openrouter_api_available'],d['model_configured'])"
#   healthy 3024 20517 True nvidia/nemotron-3.5-lightning:free
SITE=$(grep -E '^PUBLIC_URL=' .env.staging | cut -d= -f2)
curl -fsS "$SITE/api/auth/config"; echo   # "mode":"cognito","demo":false
curl -s -o /dev/null -w '%{http_code}\n' -X POST "$SITE/api/demo/token" -H 'Content-Type: application/json' -d '{}'   # 404
for f in $(git ls-files web/public/picture | sed 's|^web/public||'); do
  printf '%s %s\n' "$(curl -s -o /dev/null -I -w '%{http_code}' "$SITE$f")" "$f"
done | awk '{c[$1]++} $1!=200{print} END{for(k in c) print k, c[k]}'   # chỉ một dòng: 200 44
dc exec -T web sh -c 'find /usr/share/nginx/html -type f ! -perm -444 | head'  # không in gì
```

`total_venues` là 0: kiểm `AI_DATA_HOST_DIR` và bước 2, rồi `dc up -d --no-build ai-service`. `openrouter_api_available` là False:
khóa OpenRouter chưa vào (bước 3), sửa rồi `dc up -d --no-build ai-service`.

### Bước 6. Sao lưu, làm sạch database

Xóa toàn bộ dữ liệu thử (tài khoản demo, quán mẫu, bài viết, plan…). Trang không dùng được trong vài phút. **Chỉ drop khi bản sao lưu
vừa tạo đã được kiểm**: đúng file `manual` vừa tạo, kích thước > 0, `pg_restore -l` (chạy trong container `db`) đọc được và có dữ liệu
bảng `users`, `places`. Một điều kiện sai thì in `DỪNG: …` và **không** chạy lệnh drop nào.

```bash
cd ~/lovespot; dc() { docker compose -f docker-compose.staging.yml --env-file .env.staging "$@"; }
before=$(date +%s)
~/bin/lovespot-backup.sh manual                  # "OK lovespot-...-manual.dump"
BK="$(ls -t ~/backups/lovespot-*-manual.dump 2>/dev/null | head -n 1)"; echo "Bản sao lưu: $BK"
backup_ok() {
  local toc
  [ -n "$BK" ] && [ -s "$BK" ] || { echo "DỪNG: không có file sao lưu manual hoặc file rỗng"; return 1; }
  [ "$(stat -c %Y "$BK")" -ge "$before" ] || { echo "DỪNG: file manual mới nhất không phải bản vừa tạo"; return 1; }
  toc="$(dc exec -T db pg_restore -l < "$BK")" || { echo "DỪNG: pg_restore không đọc được $BK"; return 1; }
  printf '%s\n' "$toc" | head -n 8
  printf '%s\n' "$toc" | grep -q 'TABLE DATA public users ' && printf '%s\n' "$toc" | grep -q 'TABLE DATA public places ' \
    || { echo "DỪNG: bản sao lưu không có dữ liệu bảng users hoặc places"; return 1; }
  echo "SAO LƯU HỢP LỆ: $BK ($(du -h "$BK" | cut -f1))"
}
backup_ok \
  && dc stop api \
  && dc exec -T db dropdb -U lovespot --force lovespot \
  && dc exec -T db createdb -U lovespot lovespot \
  && dc up -d --no-build                         # migrate chạy lại (SEED_STAGING=false: không seed), rồi api
```

`head` in vài dòng đầu mục lục (`; Archive created at …`, `;     dbname: lovespot`). Kiểm sau khi làm sạch:

```bash
dc logs migrate | tail -3                        # "== Xong", không có dòng "staging_seed.sql"
dc exec -T db psql -U lovespot -d lovespot -tAc "SELECT count(*) FROM places; SELECT count(*) FROM users;"   # 0 và 0
dc ps api                                        # (healthy)
echo "$BK"                                       # ghi lại tên file để khôi phục nếu cần
```

**Khôi phục từ đúng file đó** (quay về dữ liệu trước khi làm sạch; ghi đè mọi thứ đã nạp sau đó). Phiên mới thì đặt lại `BK` bằng
tên file đã ghi:

```bash
cd ~/lovespot; dc() { docker compose -f docker-compose.staging.yml --env-file .env.staging "$@"; }
BK=~/backups/lovespot-YYYYMMDDTHHMMSSZ-manual.dump   # file in ở dòng "Bản sao lưu:" phía trên
dc stop api
dc exec -T db dropdb -U lovespot --force lovespot
dc exec -T db createdb -U lovespot lovespot
dc exec -T db pg_restore -U lovespot -d lovespot --no-owner < "$BK"
dc up -d --no-build                              # migrate chạy lại trên dữ liệu đã khôi phục (chỉ thêm migration còn thiếu)
dc exec -T db psql -U lovespot -d lovespot -tAc "SELECT count(*) FROM users;"   # như trước khi làm sạch
```

### Bước 7. Chính sách, sở thích

Database sạch chưa có `accounts.policy_version`, `accounts.policy_url` (thiếu thì Member không hoàn tất hồ sơ được, BR-ACC-02) và các
sở thích để chọn. Phiên bản `staging-1`; URL là trang chính sách của web (`#chinh-sach`, nội dung `docs/policy/chinh-sach-staging-1.md`,
xem được khi chưa đăng nhập; bước đồng ý chính sách có link "Đọc toàn văn" tới URL này):

```bash
dc exec -T db psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 \
  -v policy_version='staging-1' -v policy_url='https://18.138.17.19.sslip.io/#chinh-sach' < deploy/staging-real/01-settings.sql
# accounts.policy_url = https://18.138.17.19.sslip.io/#chinh-sach
# accounts.policy_version = staging-1
# số sở thích = 11
# Thiếu -v thì báo "LỖI: thiếu -v ..." và không ghi gì.
curl -s -o /dev/null -w '%{http_code}\n' https://18.138.17.19.sslip.io/api/policy   # 200
```

Đổi domain hoặc IP thì sửa `policy_url` bằng `PUT /api/admin/settings/accounts.policy_url`.

Sở thích (tên trùng đúng tên đang dùng, đếm trên dữ liệu v5):

| Sở thích | Khớp ở đâu | Số quán |
| --- | --- | --- |
| Cà phê, Bánh & tráng miệng | Danh mục quán (backend chọn ứng viên) | 938, 268 |
| Món Việt, Món Hàn, Món Nhật | Tag món ăn: backend và AI_service | 414, 25, 18 |
| Pizza | Tag món ăn (backend 1 quán) và cuisine của AI_service (51) | 1 / 51 |
| Trà sữa | Tag món ăn (backend) | 4 |
| Lãng mạn, View đẹp, Yên tĩnh, Riêng tư | Tag không khí của AI_service (backend không có tag này) | 268, 263, 248, 252 |

Backend so tên sở thích (viết thường) **trùng** tên tag hoặc danh mục của quán; AI_service tìm tên sở thích **trong** chuỗi
category + cuisine + tags. Tên không khớp quán nào (Ẩm thực, Âm nhạc, Xem phim của database dev; nhạc sống, rooftop, đồ ăn đường phố,
bánh ngọt) không dùng.

### Bước 8. Nạp quán v5, ẩn quán sai tọa độ

Lovespot.Tools chạy trong container `tools` (profile `tools`, không chạy khi up hay deploy), `DOTNET_ENVIRONMENT=Staging`: chỉ nạp
nguồn `osm`, `prod_r`, `pilot_p` (`backend/src/Lovespot.Tools/appsettings.Staging.json`, BR-PLC-23). File đọc từ `/data` (chính là
`AI_DATA_HOST_DIR`, chỉ đọc).

```bash
dc --profile tools build tools                   # lần đầu vài phút (dùng lại cache build của api)
dc --profile tools run --rm tools import-places /data/postgres_import/places_seed_valid_3030.csv --map scraped --dry-run
#   == CHẠY THỬ (không ghi gì) ==  Dòng dữ liệu: 3024 (hợp lệ 3024, lỗi 0)  Địa điểm tạo mới: 3024
dc --profile tools run --rm tools import-places /data/postgres_import/places_seed_valid_3030.csv --map scraped
#   == ĐÃ NẠP ==  Địa điểm tạo mới: 3024; Danh mục tạo mới: 2; Tag tạo mới: 40
dc exec -T db psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 < deploy/staging-real/02-hide-places.sql
#   4 dòng, đều hidden (prod_r_28c98843b807, prod_r_5355560380a0, prod_r_61c9171f634e, prod_r_757ecb714966)
dc exec -T db psql -U lovespot -d lovespot -tAc "SELECT data_provider, status, count(*) FROM places GROUP BY 1, 2 ORDER BY 1, 2"
#   osm|active|2149   pilot_p|active|70   prod_r|active|801   prod_r|hidden|4
```

Quán đã ẩn ở database dev: 10 quán. 6 quán (Foody HCM và 5 quán sai tọa độ trong `data/exclude-venues.json`) đã bị loại khỏi gói v5
nên không được nạp; 4 quán Quận 2 có tọa độ ở Quận 1 (README mục dữ liệu) ẩn bằng `02-hide-places.sql`, lý do "Tọa độ sai: địa chỉ
Quận 2, tọa độ ở Quận 1" (như Staff ẩn quán, BR-PLC-16; chưa có Shop nên không có thông báo). Nhật ký ghi người thực hiện `import`.
Chạy lại hai lệnh nạp: "đã có, bỏ qua: 3024", không tạo trùng. AI_service đọc CSV, không cần khởi động lại.

Diễn tập ngày 23/11/2026 trên database PostgreSQL local sạch (migration, 001, 002, Tools với `DOTNET_ENVIRONMENT=Staging`, ba file
SQL): đúng các số ở trên; chạy lại không đổi gì.

### Bước 9. Tài khoản Admin, Staff thật

Web quản trị (`admin/`) chưa chạy trên staging và chưa đăng nhập bằng Cognito, nên Admin, Staff tạo bằng script. Với mỗi người:

```bash
dc exec -T db psql -U lovespot -d lovespot -v ON_ERROR_STOP=1 \
  -v email='<email>' -v full_name='<Họ tên>' -v role=admin < deploy/staging-real/03-staff-account.sql   # role=staff cho Staff
#   1 dòng: <email> | admin | active | pending:<email>
bash scripts/link-cognito-user.sh '<email>'
#   "Đã tạo tài khoản Cognito ..." (Cognito gửi mật khẩu tạm tới email) rồi "Đã ghi cognito_sub = ..."
dc exec -T db psql -U lovespot -d lovespot -tAc "SELECT email, role, cognito_sub NOT LIKE 'pending:%' FROM users WHERE role IN ('admin','staff')"
#   ... | t
```

Người đó đăng nhập web bằng email và mật khẩu tạm, đổi mật khẩu ở lần đầu. `link-cognito-user.sh` cần AWS CLI và quyền
`AdminGetUser`, `AdminCreateUser` của role máy (`deploy/cognito-setup.md` mục D, F1).

### Bước 10. Kiểm trên trình duyệt

Vai **Guest** (cửa sổ ẩn danh, mở `PUBLIC_URL`):

- Không còn dải "DEMO – dữ liệu thử" ở cuối trang.
- Góc Tình Yêu: rút 1 lá, 3 lá, Thần số học; mọi ảnh hiện (DevTools → Network → Img: tất cả 200).
- Lên lịch trình → "Tìm Quán Phù Hợp": có kết quả; DevTools → Network → `place-suggestions` → Response: `"fallback": false`, lý do
  từng quán do model viết (không chép nguyên văn review, không lộ tên người viết review). Tạo plan 2–3 chặng từ một quán.
- Bấm tìm 6 lần trong 1 phút: lần 6 hiện "Bạn thao tác quá nhanh, thử lại sau ít phút." (429 `AI_RATE_LIMITED`).

- Chân trang có "Điều Khoản và Chính Sách"; bấm vào mở `#chinh-sach` (phiên bản staging-1) khi chưa đăng nhập.

Vai **Member**: đăng ký bằng email thật → nhập mã 6 số Cognito gửi → đăng nhập → hoàn tất hồ sơ: bước đồng ý ghi "(phiên bản
staging-1)", link "Đọc toàn văn" mở trang chính sách ở tab mới; chọn sở thích (11 mục ở bước 7) → đồng ý → vào được trang hồ sơ.

### Bước 11. Dọn biến Demo

Khi bước 10 đạt, xóa các biến không còn dùng (compose mới không đọc):

```bash
cd ~/lovespot && umask 077
sed -i -E '/^(AUTH_SIGNING_KEY|DEMO_ACCESS_CODE|FAKE_PAYMENT_SECRET|AUTH_MODE|IDENTITY_ADMIN)=/d' .env.staging && chmod 600 .env.staging
grep -cE '^(AUTH_SIGNING_KEY|DEMO_ACCESS_CODE|FAKE_PAYMENT_SECRET|AUTH_MODE|IDENTITY_ADMIN)=' .env.staging   # 0
```

Từ lúc này không rollback được về commit trước bản này (compose cũ cần các biến Demo); muốn quay lại thì khôi phục
`~/env.staging.bak-*` của bước 3 trước khi rollback.

### Sự cố

| Hiện tượng | Xử lý |
| --- | --- |
| `api` không lên, log `... chỉ dùng ở Development hoặc Staging bật chế độ Demo` | `.env.staging` hoặc compose còn bản giả; dùng compose của bản này |
| `api` log `Ai:Client = Http cần Ai:ApiKey` | thiếu `AI_SERVICE_API_KEY` (bước 3) |
| Gợi ý AI trả 503 `AI_UNAVAILABLE` | `dc ps ai-service`, `dc logs --tail 50 ai-service`; khóa nội bộ hai bên phải giống nhau (cùng một biến) |
| `fallback: true`, `fallbackReason: "llm_unavailable"` | chưa có khóa hoặc model OpenRouter trong `ai-service` (bước 3, bước 5) |
| `fallback: true`, `llm_rate_limited` | OpenRouter giới hạn (gói free khoảng 50 request/ngày); chờ, hoặc đổi model trả phí (`OPENROUTER_MODEL`) |
| `ai-service` bị kill (`dc ps` báo `Exited (137)`) | vượt `mem_limit` 512 MB; báo lại nhóm kèm `docker stats --no-stream` |
| Ảnh vẫn 403 sau deploy | document trên AWS chưa phải bản mới (bước 1, lệnh kiểm `checkout_tree`) |

## 13. Web quản trị và kho ảnh quán trên staging (23/11/2026)

Quyết định 23/11/2026 (BR-PLC-24, BR-PLC-20 sửa, SRS UC-PLC-10): web quản trị `admin/` lên staging, đăng nhập Cognito, có màn quản lý
ảnh quán; ảnh lưu **S3 riêng tư + CloudFront** (đúng kiến trúc production), tải lên bằng **presigned URL**; quán nổi bật ưu tiên quán
có ảnh thật.

```text
Trình duyệt ──/admin──► Caddy ──► admin:80 (nginx, bản build admin/, base /admin/)
     │        ──/api───► Caddy ──► api:8080 ── xin presigned PUT, xác nhận (HeadObject), xóa (DeleteObject) ──► S3 (role của máy)
     │──PUT presigned URL (Content-Type đã ký) ────────────────────────────────────────────────► S3 lovespot-staging-media-…
     └──GET ảnh ──► CloudFront (OAC) ──► S3                       place_images.url lưu key places/<place_id>/<uuid>.<ext>
```

**Vì sao image admin riêng (không gộp vào web):** build độc lập (lỗi build của một bên không chặn bên kia), nginx của admin chỉ phục
vụ `/admin/` (đường khác trả 404), Caddy chỉ thêm một khối `handle`. Cùng origin với web người dùng nên dùng chung CSP, Cognito pool, API,
không cần CORS cho API. Hệ quả của cùng origin: phiên Cognito dùng chung (đăng xuất ở web quản trị cũng đăng xuất web người dùng); Member
đang đăng nhập mở `/admin` chỉ thấy "không có quyền", phiên ở web người dùng vẫn giữ.

Mọi lệnh AWS dưới đây chạy trong **AWS CloudShell** (region **ap-southeast-1**, đăng nhập bằng tài khoản quản trị của bạn). Lệnh trên máy
staging chạy trong Session Manager như mục 12. Không lệnh nào in khóa.

### Thứ tự

| Bước | Ở đâu | Việc | Khi nào |
| --- | --- | --- | --- |
| 1 | CloudShell | Tạo bucket (chặn public, SSE-S3, CORS chỉ origin staging, PUT/GET) | Trước khi merge |
| 2 | CloudShell | CloudFront distribution với OAC, bucket policy chỉ cho CloudFront đọc | Trước khi merge |
| 3 | CloudShell | Quyền tối thiểu cho role `lovespot-staging-ec2` trên `places/*` | Trước khi merge |
| 4 | CloudShell | SSM document mới (chờ `admin` healthy) | Trước khi merge |
| 5 | EC2 | Biến `MEDIA_*` trong `.env.staging`; kiểm cú pháp Caddyfile của nhánh | Trước khi merge |
| 6 | GitHub | Merge PR; CI xanh, Deploy staging xanh | |
| 7 | EC2, trình duyệt | Kiểm `/admin`, CSP, tải ảnh thử, xóa ảnh thử | Sau deploy |

Đặt biến dùng chung cho các bước 1–3 (mở CloudShell mới thì đặt lại):

```bash
export AWS_REGION=ap-southeast-1
B=lovespot-staging-media-762948750428
ORIGIN=https://18.138.17.19.sslip.io          # PUBLIC_URL của staging, không có dấu / ở cuối
ACCOUNT=$(aws sts get-caller-identity --query Account --output text); echo "$ACCOUNT"   # 762948750428
```

### Bước 1. Bucket S3

```bash
aws s3api create-bucket --bucket "$B" --create-bucket-configuration LocationConstraint=$AWS_REGION
aws s3api put-public-access-block --bucket "$B" --public-access-block-configuration \
  BlockPublicAcls=true,IgnorePublicAcls=true,BlockPublicPolicy=true,RestrictPublicBuckets=true
aws s3api put-bucket-ownership-controls --bucket "$B" --ownership-controls 'Rules=[{ObjectOwnership=BucketOwnerEnforced}]'
aws s3api put-bucket-encryption --bucket "$B" --server-side-encryption-configuration \
  '{"Rules":[{"ApplyServerSideEncryptionByDefault":{"SSEAlgorithm":"AES256"},"BucketKeyEnabled":true}]}'
cat > /tmp/cors.json <<EOF
{"CORSRules":[{"AllowedOrigins":["$ORIGIN"],"AllowedMethods":["PUT","GET"],"AllowedHeaders":["content-type"],"ExposeHeaders":["ETag"],"MaxAgeSeconds":3000}]}
EOF
aws s3api put-bucket-cors --bucket "$B" --cors-configuration file:///tmp/cors.json
```

Kiểm:

```bash
aws s3api get-public-access-block --bucket "$B" --query 'PublicAccessBlockConfiguration' --output text   # True True True True
aws s3api get-bucket-encryption --bucket "$B" --query 'ServerSideEncryptionConfiguration.Rules[0].ApplyServerSideEncryptionByDefault.SSEAlgorithm' --output text   # AES256
aws s3api get-bucket-cors --bucket "$B" --query 'CORSRules[0].[AllowedOrigins,AllowedMethods]' --output text   # đúng ORIGIN; PUT GET
```

CORS chỉ cho trình duyệt của origin staging PUT (tải ảnh bằng presigned URL) và GET; mọi request vẫn phải có chữ ký hợp lệ vì bucket
không public. Đổi domain hoặc IP của staging thì chạy lại lệnh `put-bucket-cors` với origin mới.

### Bước 2. CloudFront với OAC

```bash
OAC=$(aws cloudfront create-origin-access-control --origin-access-control-config \
  Name=lovespot-staging-media-oac,SigningProtocol=sigv4,SigningBehavior=always,OriginAccessControlOriginType=s3 \
  --query OriginAccessControl.Id --output text); echo "$OAC"
cat > /tmp/dist.json <<EOF
{
  "CallerReference": "lovespot-staging-media-$(date +%s)",
  "Comment": "Lovespot staging: ảnh quán (BR-PLC-24)",
  "Enabled": true,
  "PriceClass": "PriceClass_200",
  "HttpVersion": "http2and3",
  "Origins": {"Quantity": 1, "Items": [{
    "Id": "s3-media",
    "DomainName": "$B.s3.$AWS_REGION.amazonaws.com",
    "S3OriginConfig": {"OriginAccessIdentity": ""},
    "OriginAccessControlId": "$OAC"
  }]},
  "DefaultCacheBehavior": {
    "TargetOriginId": "s3-media",
    "ViewerProtocolPolicy": "redirect-to-https",
    "AllowedMethods": {"Quantity": 2, "Items": ["GET", "HEAD"], "CachedMethods": {"Quantity": 2, "Items": ["GET", "HEAD"]}},
    "CachePolicyId": "658327ea-f89d-4fab-a63d-7e88639e58f6",
    "Compress": true
  }
}
EOF
read -r DIST DOMAIN ARN < <(aws cloudfront create-distribution --distribution-config file:///tmp/dist.json \
  --query 'Distribution.[Id,DomainName,ARN]' --output text); echo "$DIST $DOMAIN"
cat > /tmp/bucket-policy.json <<EOF
{"Version":"2012-10-17","Statement":[{"Sid":"CloudFrontReadPlaces","Effect":"Allow",
  "Principal":{"Service":"cloudfront.amazonaws.com"},"Action":"s3:GetObject",
  "Resource":"arn:aws:s3:::$B/places/*","Condition":{"StringEquals":{"AWS:SourceArn":"$ARN"}}}]}
EOF
aws s3api put-bucket-policy --bucket "$B" --policy file:///tmp/bucket-policy.json
aws cloudfront wait distribution-deployed --id "$DIST"     # vài phút
echo "MEDIA_BASE_URL=https://$DOMAIN"                      # ghi lại cho bước 5
```

`658327ea-…` là cache policy có sẵn của AWS `Managed-CachingOptimized`. Bucket policy chỉ cho CloudFront (đúng distribution này, điều kiện
`AWS:SourceArn`) đọc `places/*`; không phải policy public nên Block Public Access vẫn bật.

Kiểm (tạo một file thử rồi xóa):

```bash
echo ok > /tmp/check.txt && aws s3 cp /tmp/check.txt "s3://$B/places/_check/check.txt"
curl -s -o /dev/null -w '%{http_code}\n' "https://$DOMAIN/places/_check/check.txt"                # 200
curl -s -o /dev/null -w '%{http_code}\n' "https://$B.s3.$AWS_REGION.amazonaws.com/places/_check/check.txt"   # 403 (đọc thẳng S3 bị chặn)
aws s3 rm "s3://$B/places/_check/check.txt"
```

### Bước 3. Quyền cho role của máy staging

```bash
cat > /tmp/media-policy.json <<EOF
{"Version":"2012-10-17","Statement":[{"Sid":"PlaceImages","Effect":"Allow",
  "Action":["s3:PutObject","s3:GetObject","s3:DeleteObject"],
  "Resource":"arn:aws:s3:::$B/places/*"}]}
EOF
aws iam put-role-policy --role-name lovespot-staging-ec2 --policy-name lovespot-staging-media --policy-document file:///tmp/media-policy.json
aws iam get-role-policy --role-name lovespot-staging-ec2 --policy-name lovespot-staging-media --query 'PolicyDocument.Statement[0].[Action,Resource]' --output text
```

Chỉ ba quyền trên `places/*`, không có `s3:ListBucket`: API ký presigned PUT (quyền `PutObject` của role), kiểm ảnh đã tải bằng
`HeadObject` (`GetObject`; object chưa có thì S3 trả 403 thay cho 404, API coi là chưa tải), xóa ảnh (`DeleteObject`). Không có access
key: SDK trong container lấy credential của role qua IMDSv2.

### Bước 4. SSM document mới

Document chờ thêm `admin` healthy (khi compose của commit có service này) và dọn image cũ của `admin`. Chạy như mục 12 bước 1 (trong
CloudShell thì Upload file `deploy/ssm-deploy-staging.yml` của nhánh này):

```bash
aws ssm update-document --name Lovespot-DeployStaging --content file://ssm-deploy-staging.yml --document-format YAML \
  --document-version '$LATEST' --query 'DocumentDescription.[DocumentVersion,Status]' --output text      # <N> ...
aws ssm update-document-default-version --name Lovespot-DeployStaging --document-version <N>
aws ssm get-document --name Lovespot-DeployStaging --document-version '$DEFAULT' --query Content --output text \
  | grep -c 'for s in ai-service admin'                                                                     # 1
```

### Bước 5. `.env.staging`, kiểm Caddyfile của nhánh (trên máy staging)

```bash
sudo -iu ubuntu
cd ~/lovespot && umask 077
cp -p .env.staging ~/env.staging.bak-$(date -u +%Y%m%dT%H%M%SZ)
set_env() { sed -i "/^$1=/d" .env.staging && printf '%s=%s\n' "$1" "$2" >> .env.staging; }
set_env MEDIA_BUCKET lovespot-staging-media-762948750428
set_env MEDIA_REGION ap-southeast-1
set_env MEDIA_BASE_URL https://<DOMAIN của bước 2>          # không có dấu / ở cuối
chmod 600 .env.staging
grep -E '^MEDIA_' .env.staging                              # 3 dòng (không bí mật)
```

Caddyfile mới có khối `/admin` và biến `{$MEDIA_BASE_URL}`, `{$MEDIA_UPLOAD_ORIGIN}` trong CSP. Lần deploy này compose đổi biến môi
trường của `caddy` nên container caddy **được tạo lại và đọc Caddyfile mới ngay** (khác mục 11: không cần restart tay). Vì vậy kiểm
cú pháp **trước khi merge** (deploy key chỉ đọc vẫn fetch được nhánh):

```bash
cd ~/lovespot
git fetch -q origin feature/admin-staging-images
git show origin/feature/admin-staging-images:deploy/Caddyfile > /tmp/Caddyfile.new
docker run --rm -e SITE_ADDRESS=:80 -e MEDIA_BASE_URL=https://example.cloudfront.net \
  -e MEDIA_UPLOAD_ORIGIN=https://example.s3.ap-southeast-1.amazonaws.com \
  -v /tmp/Caddyfile.new:/etc/caddy/Caddyfile:ro caddy:2 caddy validate --config /etc/caddy/Caddyfile   # "Valid configuration"
rm /tmp/Caddyfile.new
```

Không báo "Valid configuration" thì **không merge**, gửi lại lỗi cho nhóm.

### Bước 6. Merge, deploy

Merge PR; **CI** xanh rồi **Deploy staging** xanh (log có `Chờ api web ai-service admin healthy`, `XONG`). Lần này build thêm image
`admin`. Deploy dừng ở `thiếu biến trong .env.staging: MEDIA_…`: làm lại bước 5.

### Bước 7. Kiểm trên staging

```bash
cd ~/lovespot; dc() { docker compose -f docker-compose.staging.yml --env-file .env.staging "$@"; }
dc ps admin caddy                                                   # admin (healthy), caddy Up
SITE=$(grep -E '^PUBLIC_URL=' .env.staging | cut -d= -f2)
curl -s -o /dev/null -w '%{http_code}\n' "$SITE/admin/"             # 200
curl -s -o /dev/null -w '%{http_code}\n' "$SITE/admin/places"       # 200 (SPA)
curl -s -o /dev/null -w '%{http_code}\n' "$SITE/administrator"      # 200 của web người dùng (không lọt sang admin)
curl -sI "$SITE/" | grep -i content-security-policy | grep -o "img-src[^;]*;\|connect-src[^;]*;"
#   img-src … https://<id>.cloudfront.net https:;   connect-src … https://lovespot-staging-media-….s3.ap-southeast-1.amazonaws.com;
dc exec -T api printenv Media__Storage Media__Bucket Media__BaseUrl  # S3, tên bucket, https://<id>.cloudfront.net
```

Trên trình duyệt:

1. Mở `https://18.138.17.19.sslip.io/admin/`, đăng nhập bằng tài khoản **Admin** (mục 12 bước 9). Tài khoản Member: báo "Tài khoản
   này không có quyền vào web quản trị".
2. **Địa điểm** → tìm một quán → **Quản lý ảnh** → tick "Tôi xác nhận ảnh do tôi chụp…" → chọn 2 ảnh **do nhóm tự chụp**. DevTools →
   Network: `uploads` 200, `PUT` tới `…s3.ap-southeast-1.amazonaws.com` 200, xác nhận 200. Console không có vi phạm CSP.
3. Đổi thứ tự (← →), **Lưu thứ tự**; xóa 1 ảnh.
4. Mở quán đó ở web người dùng: ảnh là `https://<id>.cloudfront.net/places/<place_id>/<uuid>.<ext>`, **không** có nhãn "Ảnh minh họa".
   Trang chủ: quán có ảnh thật xếp trước trong "quán nổi bật" (BR-PLC-20).
5. CloudShell: `aws s3 ls "s3://$B/places/" --recursive` còn đúng 1 object của quán đó (object của ảnh đã xóa không còn).

**Lưu ý:** ảnh đã xóa vẫn có thể còn trong cache CloudFront tới khi hết hạn (cache policy mặc định tối đa 1 ngày); key ngẫu nhiên nên không
đoán được. Cần gỡ ngay thì `aws cloudfront create-invalidation --distribution-id "$DIST" --paths "/places/<place_id>/*"`.

### Sự cố

| Hiện tượng | Xử lý |
| --- | --- |
| Tải ảnh: `PUT` tới S3 lỗi CORS | Origin trong CORS (bước 1) phải đúng `PUBLIC_URL` (https, không dấu / cuối) |
| `PUT` tới S3 trả 403 `SignatureDoesNotMatch` | Trình duyệt phải gửi đúng `Content-Type` đã ký; máy chưa có quyền `s3:PutObject` (bước 3) |
| Xác nhận ảnh báo "Chưa thấy ảnh trên kho ảnh" dù `PUT` 200 | Role thiếu `s3:GetObject` trên `places/*` (bước 3) |
| Tải ảnh báo "Kho ảnh chưa được cấu hình" (503) | `Media__Storage` của api không phải `S3`: kiểm compose, `.env.staging` |
| Ảnh trên web lỗi 403 | Bucket policy (bước 2) phải có đúng ARN distribution; `MEDIA_BASE_URL` đúng domain CloudFront |
| `/admin` trả 502 | `dc ps admin`, `dc logs --tail 50 admin` |
| Caddy `Restarting` sau deploy | Caddyfile lỗi: `git checkout <SHA trước> -- deploy/Caddyfile && dc restart caddy`, báo nhóm |

## 14. Staging qua CloudFront (25/11/2026)

Mục tiêu: người dùng mở staging qua tên miền mặc định của CloudFront (`https://dxxxx.cloudfront.net`), **không mua tên miền, không
dùng ACM**, đồng thời địa chỉ cũ `https://18.138.17.19.sslip.io` vẫn chạy như trước để quay về ngay nếu có lỗi.

```text
Trình duyệt ──https://dxxxx.cloudfront.net──► CloudFront ──HTTPS (SNI, Host = 18.138.17.19.sslip.io)──► Caddy ──► web, admin, api
Trình duyệt ──https://18.138.17.19.sslip.io──────────────────────────────────────────────────────────► Caddy (như cũ)
```

**Vì sao Caddy không đổi host:** CloudFront gọi về origin bằng tên `18.138.17.19.sslip.io` (chứng chỉ Let's Encrypt của Caddy khớp
tên này) và **không** chuyển tiếp header `Host` của người xem (policy `AllViewerExceptHostHeader`). Caddy vẫn chỉ có một site
`{$SITE_ADDRESS}`. Web, web quản trị gọi API bằng đường dẫn tương đối, CSP dùng `'self'`, nên chạy đúng ở cả hai địa chỉ.

### Khảo sát: chỗ phụ thuộc địa chỉ staging

| Chỗ | Hiện trạng | Việc cho CloudFront |
| --- | --- | --- |
| CORS của API | `Cors__AllowedOrigins__0: ${PUBLIC_URL}` (một origin) | Thêm `PUBLIC_ORIGINS` (danh sách, `Cors__PublicOrigins`), API gộp với `PUBLIC_URL` (`Auth/CorsOrigins.cs`). Web gọi API cùng origin nên thực tế không cần CORS; danh sách để đúng khi có trang gọi chéo |
| Web, web quản trị | Gọi `/api`, `/hubs` bằng đường dẫn tương đối; không có biến build trỏ địa chỉ tuyệt đối | Không đổi |
| Cognito (web, admin) | Amplify đăng nhập SRP (`loginWith: { email: true }`), **không** dùng Hosted UI, không có callback, logout URL | **Không đổi gì trên Cognito** |
| Link chính sách | Tham số `accounts.policy_url` = `https://18.138.17.19.sslip.io/#chinh-sach` (dữ liệu, không phải code) | Vẫn mở được từ CloudFront (chuyển sang địa chỉ cũ). Muốn giữ trên CloudFront thì Admin đổi tham số (bước 6) |
| Caddyfile | Một site `{$SITE_ADDRESS}`; tin `X-Forwarded-For` của ai thì không có (Caddy dùng IP máy kết nối) | Giữ một site. Thêm `trusted_proxies` cho dải IP CloudFront (`TRUSTED_PROXY_RANGES`) để Guest qua CloudFront vẫn tính theo IP thật (BR-AI-19) |
| `docker-compose.staging.yml` | `PUBLIC_URL`, `SITE_ADDRESS` | Thêm `Cors__PublicOrigins` (api), `TRUSTED_PROXY_RANGES` (caddy), đều tùy chọn |
| Script deploy SSM | Kiểm sức khỏe trong máy (`docker compose`), không dùng địa chỉ | Không đổi. Biến mới để dạng `# TÊN=` trong `.env.staging.example` nên deploy không đòi |
| Smoke test sau deploy | `vars.STAGING_URL` | Kiểm thêm `vars.STAGING_CLOUDFRONT_URL` (bỏ qua khi chưa đặt); mỗi địa chỉ kiểm `/health`, `/api/packages`, `/`, `/admin/` |
| CORS bucket `lovespot-staging-media-762948750428` | `AllowedOrigins` = `https://18.138.17.19.sslip.io` | Thêm origin CloudFront (bước 3): web quản trị mở từ CloudFront PUT ảnh thẳng lên S3 với `Origin` là tên CloudFront |
| Presigned PUT ảnh | URL ký trỏ thẳng bucket (`https://<bucket>.s3.ap-southeast-1.amazonaws.com`), không chứa địa chỉ trang | Không đổi; chỉ cần CORS bucket |
| API dựng URL tuyệt đối | Không có (không đọc `Request.Host`; ảnh ghép `MEDIA_BASE_URL`; chưa gửi email có link) | Không cần `X-Forwarded-Host`. API chỉ tin `X-Forwarded-For`, `X-Forwarded-Proto` từ Caddy (`ForwardedHeaders__KnownProxies__0`) như cũ |

### Thứ tự

| Bước | Ở đâu | Việc | Khi nào |
| --- | --- | --- | --- |
| 1 | EC2 | Kiểm cú pháp Caddyfile của nhánh | Trước khi merge |
| 2 | CloudShell | Tạo CloudFront distribution cho trang | Trước hoặc sau khi merge |
| 3 | CloudShell | CORS bucket ảnh thêm origin CloudFront | Sau bước 2 |
| 4 | EC2 | `.env.staging`: `PUBLIC_ORIGINS`, `TRUSTED_PROXY_RANGES` | Sau bước 2 |
| 5 | GitHub | Merge PR; biến `STAGING_CLOUDFRONT_URL` | |
| 6 | Trình duyệt | Kiểm cả hai địa chỉ | Sau deploy |

### Bước 1. Kiểm cú pháp Caddyfile (EC2, trước khi merge)

Lần deploy này compose thêm biến `TRUSTED_PROXY_RANGES` cho `caddy` nên container caddy **được tạo lại và đọc Caddyfile mới ngay**.
Caddyfile mới dùng `trusted_proxies_strict` (Caddy 2.8 trở lên; image `caddy:2` hiện là bản 2.x mới nhất):

```bash
cd ~/lovespot
git fetch -q origin feature/staging-cloudfront
git show origin/feature/staging-cloudfront:deploy/Caddyfile > /tmp/Caddyfile.new
docker run --rm -e SITE_ADDRESS=:80 -e TRUSTED_PROXY_RANGES=127.0.0.1/32 -e MEDIA_BASE_URL=https://example.cloudfront.net \
  -e MEDIA_UPLOAD_ORIGIN=https://example.s3.ap-southeast-1.amazonaws.com \
  -v /tmp/Caddyfile.new:/etc/caddy/Caddyfile:ro caddy:2 caddy validate --config /etc/caddy/Caddyfile   # "Valid configuration"
rm /tmp/Caddyfile.new
```

Không báo "Valid configuration" thì **không merge**, gửi lại lỗi cho nhóm.

### Bước 2. CloudFront distribution (CloudShell)

Cấu hình đề xuất:

| Mục | Giá trị |
| --- | --- |
| Origin | Custom origin `18.138.17.19.sslip.io`, **HTTPS only**, cổng 443, giao thức tối thiểu tới origin **TLSv1.2**, origin response timeout **60 giây** (AI gợi ý, tạo plan có thể tới 30 giây: `Ai:TimeoutSeconds`; mặc định 30 giây của CloudFront sẽ cắt ngang) |
| Viewer | Redirect HTTP to HTTPS; chứng chỉ mặc định `*.cloudfront.net` (không ACM, không alternate domain name) |
| Behavior `/api/*`, `/hubs/*`, `/admin/*`, `/health` | Cache policy **Managed-CachingDisabled**; origin request policy **Managed-AllViewerExceptHostHeader** (chuyển tiếp mọi header của người xem trừ `Host`, gồm `Authorization`, `Origin`; mọi query string, cookie); allowed methods **GET, HEAD, OPTIONS, PUT, POST, PATCH, DELETE**; nén bật. `/hubs/*` là SignalR: CloudFront hỗ trợ WebSocket sẵn, không cần cấu hình thêm |
| Behavior mặc định `*` (web tĩnh) | Cache policy **Managed-CachingOptimized** (theo `Cache-Control` của nginx: file có mã băm `public, immutable` 30 ngày, `index.html` `no-cache`); không origin request policy; GET, HEAD; nén bật |
| Price class | `PriceClass_200` (có châu Á) |

`/admin/*` không cache để bản build mới của web quản trị có hiệu lực ngay (file nhỏ, ít người dùng). `/health` không cache để smoke
test thấy trạng thái thật.

Kiểm ID của managed policy (ID cố định của AWS, nên đối chiếu trước khi dùng):

```bash
aws cloudfront list-cache-policies --type managed \
  --query "CachePolicyList.Items[?CachePolicy.CachePolicyConfig.Name=='Managed-CachingDisabled' || CachePolicy.CachePolicyConfig.Name=='Managed-CachingOptimized'].[CachePolicy.CachePolicyConfig.Name,CachePolicy.Id]" --output table
aws cloudfront list-origin-request-policies --type managed \
  --query "OriginRequestPolicyList.Items[?OriginRequestPolicy.OriginRequestPolicyConfig.Name=='Managed-AllViewerExceptHostHeader'].[OriginRequestPolicy.OriginRequestPolicyConfig.Name,OriginRequestPolicy.Id]" --output table
# Mong đợi: CachingDisabled 4135ea2d-6df8-44a3-9df3-4b5a84be39ad, CachingOptimized 658327ea-f89d-4fab-a63d-7e88639e58f6,
#           AllViewerExceptHostHeader b689b0a8-53d0-40ab-baf2-68738e2966ac. Khác thì sửa trong file bên dưới.
```

Tạo distribution:

```bash
export AWS_REGION=ap-southeast-1
ORIGIN_HOST=18.138.17.19.sslip.io
NOCACHE=4135ea2d-6df8-44a3-9df3-4b5a84be39ad
OPTIMIZED=658327ea-f89d-4fab-a63d-7e88639e58f6
ALLVIEWER=b689b0a8-53d0-40ab-baf2-68738e2966ac
dyn() { cat <<EOF
{"PathPattern":"$1","TargetOriginId":"staging","ViewerProtocolPolicy":"redirect-to-https","Compress":true,
 "AllowedMethods":{"Quantity":7,"Items":["GET","HEAD","OPTIONS","PUT","POST","PATCH","DELETE"],
   "CachedMethods":{"Quantity":2,"Items":["GET","HEAD"]}},
 "CachePolicyId":"$NOCACHE","OriginRequestPolicyId":"$ALLVIEWER"}
EOF
}
cat > /tmp/cf-staging.json <<EOF
{
  "CallerReference": "lovespot-staging-$(date +%s)",
  "Comment": "Lovespot staging qua CloudFront (docs/deploy-staging.md muc 14)",
  "Enabled": true,
  "PriceClass": "PriceClass_200",
  "HttpVersion": "http2and3",
  "Origins": {"Quantity": 1, "Items": [{
    "Id": "staging", "DomainName": "$ORIGIN_HOST",
    "CustomOriginConfig": {"HTTPPort": 80, "HTTPSPort": 443, "OriginProtocolPolicy": "https-only",
      "OriginSslProtocols": {"Quantity": 1, "Items": ["TLSv1.2"]},
      "OriginReadTimeout": 60, "OriginKeepaliveTimeout": 5}}]},
  "DefaultCacheBehavior": {"TargetOriginId": "staging", "ViewerProtocolPolicy": "redirect-to-https", "Compress": true,
    "AllowedMethods": {"Quantity": 2, "Items": ["GET","HEAD"], "CachedMethods": {"Quantity": 2, "Items": ["GET","HEAD"]}},
    "CachePolicyId": "$OPTIMIZED"},
  "CacheBehaviors": {"Quantity": 4, "Items": [$(dyn '/api/*'), $(dyn '/hubs/*'), $(dyn '/admin/*'), $(dyn '/health')]}
}
EOF
aws cloudfront create-distribution --distribution-config file:///tmp/cf-staging.json \
  --query 'Distribution.[Id,DomainName,Status]' --output table
```

Ghi lại `DomainName` (dạng `dxxxx.cloudfront.net`; **không ghi vào code**). Đợi `Status` thành `Deployed` (khoảng 5–10 phút):

```bash
CF_ID=<Id ở trên>
aws cloudfront get-distribution --id "$CF_ID" --query 'Distribution.Status' --output text
CF=https://$(aws cloudfront get-distribution --id "$CF_ID" --query 'Distribution.DomainName' --output text); echo "$CF"
curl -fsS "$CF/health"                                   # Healthy
curl -s -o /dev/null -w '%{http_code}\n' "$CF/admin/"    # 200
```

### Bước 3. CORS của bucket ảnh (CloudShell)

Web quản trị mở từ CloudFront PUT ảnh thẳng lên S3; trình duyệt gửi `Origin: https://dxxxx.cloudfront.net`. Thêm origin này, giữ
origin cũ (cấu hình CORS thay toàn bộ, nên ghi đủ cả hai):

```bash
B=lovespot-staging-media-762948750428
OLD=https://18.138.17.19.sslip.io
aws s3api get-bucket-cors --bucket "$B"          # xem cấu hình hiện tại trước khi thay
cat > /tmp/cors.json <<EOF
{"CORSRules":[{"AllowedOrigins":["$OLD","$CF"],"AllowedMethods":["PUT","GET"],"AllowedHeaders":["content-type"],"ExposeHeaders":["ETag"],"MaxAgeSeconds":3000}]}
EOF
aws s3api put-bucket-cors --bucket "$B" --cors-configuration file:///tmp/cors.json
aws s3api get-bucket-cors --bucket "$B" --query 'CORSRules[0].AllowedOrigins'
```

**Cognito: không cần đổi gì** (web, web quản trị đăng nhập bằng SRP, không có Hosted UI, callback, logout URL).

### Bước 4. Biến môi trường trên EC2

```bash
cd ~/lovespot
# Dải IP CloudFront gọi về origin (AWS công bố; đổi theo thời gian, nên cập nhật lại khi Guest báo lượt AI bị chặn bất thường).
RANGES=$(curl -fsS https://ip-ranges.amazonaws.com/ip-ranges.json \
  | python3 -c 'import json,sys; print(" ".join(p["ip_prefix"] for p in json.load(sys.stdin)["prefixes"] if p["service"]=="CLOUDFRONT_ORIGIN_FACING"))')
echo "$RANGES" | wc -w                                   # vài chục dải
CF=https://<dxxxx.cloudfront.net ở bước 2>
OLD=$(grep -E '^PUBLIC_URL=' .env.staging | cut -d= -f2)
sed -i -e '/^PUBLIC_ORIGINS=/d' -e '/^TRUSTED_PROXY_RANGES=/d' .env.staging
printf 'PUBLIC_ORIGINS=%s,%s\nTRUSTED_PROXY_RANGES=%s\n' "$OLD" "$CF" "$RANGES" >> .env.staging
grep -E '^(PUBLIC_URL|PUBLIC_ORIGINS)=' .env.staging     # không in TRUSTED_PROXY_RANGES dài; không có khóa nào ở đây
```

Biến thêm vào `.env.staging`:

| Biến | Giá trị | Bắt buộc |
| --- | --- | --- |
| `PUBLIC_ORIGINS` | `https://18.138.17.19.sslip.io,https://dxxxx.cloudfront.net` | Không (trống thì CORS chỉ có `PUBLIC_URL`) |
| `TRUSTED_PROXY_RANGES` | Các dải `CLOUDFRONT_ORIGIN_FACING`, cách nhau dấu cách | Không (trống thì Guest qua CloudFront bị tính theo IP máy biên CloudFront, giới hạn tốc độ AI dùng chung) |

Giữ nguyên `SITE_ADDRESS`, `PUBLIC_URL`. Không đặt biến trước khi merge cũng được: deploy không đòi hai biến này. Nếu đặt sau khi đã
deploy: `dc up -d api caddy` để tạo lại hai container với biến mới.

**Vì sao chỉ tin dải CloudFront:** Caddy lấy IP người xem từ `X-Forwarded-For` **chỉ khi** kết nối đến từ dải đã khai báo, đọc từ phải
sang trái (`trusted_proxies_strict`), rồi gửi đúng một IP sang API; API chỉ tin header từ Caddy. Người gọi thẳng `18.138.17.19.sslip.io`
tự chèn `X-Forwarded-For` thì bị bỏ qua như cũ.

### Bước 5. Merge, biến GitHub

Merge PR; **CI** xanh rồi **Deploy staging** xanh. Thêm biến repository (Settings → Secrets and variables → Actions → Variables):
`STAGING_CLOUDFRONT_URL` = `https://dxxxx.cloudfront.net` (không dấu `/` cuối). Smoke test sau deploy kiểm cả `STAGING_URL` và
`STAGING_CLOUDFRONT_URL`; chưa đặt thì bỏ qua địa chỉ CloudFront.

### Bước 6. Kiểm cả hai địa chỉ

Với **mỗi** địa chỉ (`https://18.138.17.19.sslip.io` và `https://dxxxx.cloudfront.net`), cửa sổ ẩn danh:

- Trang chủ, `#places`, chi tiết quán (ảnh qua CloudFront của kho ảnh) hiện bình thường; Console không có lỗi CSP mới.
- Đăng nhập Cognito, vào `#profile`; đăng xuất.
- AI gợi ý (Guest): trả kết quả; gọi nhanh hơn 5 lần mỗi phút thì bị chặn theo đúng IP của máy mình (máy khác vẫn gọi được).
- `/admin`: đăng nhập Staff, mở Báo cáo; Admin tải một ảnh quán thử ở mục Địa điểm (PUT lên S3 qua CORS), rồi xóa.
- Thông báo, nhắn tin (SignalR `/hubs`): mở hai tab, gửi tin, tab kia nhận ngay (khi màn nhắn tin có trên web).

Link chính sách (`accounts.policy_url`) đang trỏ `https://18.138.17.19.sslip.io/#chinh-sach`, mở từ CloudFront vẫn được (sang địa chỉ
cũ). Khi CloudFront đã là địa chỉ chính: Admin đổi tham số ở `/admin` → Gói và tham số → `accounts.policy_url`
= `https://dxxxx.cloudfront.net/#chinh-sach` (bắt buộc lý do).

### Quay về nếu lỗi

Địa chỉ cũ không phụ thuộc CloudFront: người dùng mở lại `https://18.138.17.19.sslip.io` là dùng được ngay. Sau đó:

1. Tắt distribution (không xóa, bật lại được):

   ```bash
   aws cloudfront get-distribution-config --id "$CF_ID" > /tmp/cf.json
   ETAG=$(python3 -c 'import json;print(json.load(open("/tmp/cf.json"))["ETag"])')
   python3 -c 'import json;d=json.load(open("/tmp/cf.json"))["DistributionConfig"];d["Enabled"]=False;json.dump(d,open("/tmp/cf-off.json","w"))'
   aws cloudfront update-distribution --id "$CF_ID" --if-match "$ETAG" --distribution-config file:///tmp/cf-off.json \
     --query 'Distribution.Status' --output text
   ```

2. Xóa biến GitHub `STAGING_CLOUDFRONT_URL` (smoke test thôi kiểm CloudFront).
3. Không bắt buộc: bỏ `PUBLIC_ORIGINS`, `TRUSTED_PROXY_RANGES` khỏi `.env.staging` rồi `dc up -d api caddy`; để nguyên cũng không ảnh
   hưởng địa chỉ cũ. CORS bucket có thêm origin CloudFront cũng vô hại.
4. Lỗi do Caddyfile mới (Caddy `Restarting`): `git checkout <SHA trước> -- deploy/Caddyfile && dc restart caddy` (như mục 13), báo nhóm.

### Xử lý sự cố

| Hiện tượng | Kiểm tra |
| --- | --- |
| CloudFront trả 502 | Origin phải là `18.138.17.19.sslip.io`, HTTPS only, TLSv1.2; `curl -fsS https://18.138.17.19.sslip.io/health` từ ngoài |
| CloudFront trả 504 khi gọi AI | `OriginReadTimeout` chưa phải 60 giây |
| Đăng nhập xong, API qua CloudFront trả 401 | Behavior `/api/*` phải dùng `Managed-AllViewerExceptHostHeader` (chuyển tiếp `Authorization`) và `Managed-CachingDisabled` |
| Caddy trả 404 hoặc lỗi chứng chỉ qua CloudFront | Origin request policy không được chuyển tiếp `Host` của người xem (đừng dùng `Managed-AllViewer`) |
| Web cũ sau deploy qua CloudFront | `index.html` có `no-cache`; vẫn cũ thì `aws cloudfront create-invalidation --distribution-id "$CF_ID" --paths '/' '/index.html'` |
| Tải ảnh từ CloudFront lỗi CORS | Bước 3: `AllowedOrigins` có đúng `https://dxxxx.cloudfront.net` (không dấu `/` cuối) |
| Guest qua CloudFront bị chặn AI dù gọi ít | `TRUSTED_PROXY_RANGES` trống hoặc cũ: làm lại bước 4, `dc up -d caddy` |
| API không khởi động, log `CORS origin không hợp lệ` | `PUBLIC_ORIGINS` có giá trị có đường dẫn hoặc dấu `/` cuối |
