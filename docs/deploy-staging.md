# Deploy Staging (một máy EC2, Docker Compose)

Staging chạy toàn bộ trên một máy EC2 (đang chạy: https://18.138.17.19.sslip.io): PostgreSQL 16, API, web tĩnh, Caddy (reverse proxy, HTTPS tự động). Chế độ **Demo**:
đăng nhập bằng email + mã truy cập chung, các dịch vụ ngoài (Cognito, cổng thanh toán, AI) dùng bản giả. **Chỉ dữ liệu thử.**
Gắn Cognito thật ngay sau lần staging đầu (tài liệu kiến trúc, mục 7).

```text
Internet ──443/80──► Caddy ──/api, /hubs, /health──► api:8080 (ASP.NET Core, Staging + Demo)
                         └──────── / ────────────► web:80 (nginx, bản build Vite)
                                                     api ──► db:5432 (PostgreSQL 16, volume pgdata)
migrate (chạy một lần lúc khởi động): efbundle (migration EF) → 001, 002 (trigger nhật ký) → staging_seed.sql
```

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
  thêm user `ubuntu` vào nhóm `docker`;
- tạo swap 2 GB (`/swapfile`, ghi vào `/etc/fstab`);
- tạo deploy key `~ubuntu/.ssh/lovespot_deploy` (ed25519) và `~/.ssh/config` cho `github.com`.

Kiểm tra sau khi SSH vào (nhật ký ở `/var/log/cloud-init-output.log`):

```bash
cloud-init status --wait          # status: done
docker --version && docker compose version && docker buildx version
swapon --show                     # /swapfile 2G
```

Máy tạo không kèm user data thì chạy tay: `sudo bash scripts/ec2-user-data.sh` (chép file lên máy trước), rồi đăng xuất, đăng nhập lại.

## 3. Lấy code và cấu hình

Repo `LoveSpot-AWS/LoveSpot` là repo riêng tư; máy staging clone bằng **deploy key chỉ đọc**:

1. Chủ tổ chức bật deploy key cho tổ chức: GitHub → **LoveSpot-AWS → Settings → Member privileges → "Allow deploy keys"**.
   Chưa bật thì repo không có mục thêm deploy key.
2. Trên máy staging: `cat ~/.ssh/lovespot_deploy.pub`.
3. Repo → **Settings → Deploy keys → Add deploy key**: dán khóa công khai, tên `lovespot-staging`, **không** tick "Allow write access".
4. Clone:

```bash
ssh -T git@github.com              # "Hi LoveSpot-AWS/LoveSpot! You've successfully authenticated..."
git clone git@github.com:LoveSpot-AWS/LoveSpot.git
cd LoveSpot
```

Tạo `.env.staging` (file này không commit). Dùng `openssl rand -hex`, **không dùng base64**: ký tự `+ / =` của base64 làm hỏng
chuỗi kết nối PostgreSQL và biến môi trường.

```bash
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

## 4. Chạy

```bash
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
docker compose -f docker-compose.staging.yml logs -f migrate     # phải kết thúc bằng "== Xong"
docker compose -f docker-compose.staging.yml ps                  # api, web, caddy, db: running/healthy
curl -fsS https://<SITE_ADDRESS>/health                          # Healthy
```

Lần đầu Caddy cần vài chục giây để lấy chứng chỉ. Mở `PUBLIC_URL`: cuối trang có dải **DEMO – dữ liệu thử**.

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

## 5. Cập nhật bản mới

```bash
cd ~/LoveSpot
git pull                     # dùng deploy key chỉ đọc
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
docker image prune -f
```

`migrate` chạy lại mỗi lần `up`: chỉ áp migration mới; `001`, `002`, seed chạy lại được, không tạo trùng.

**Bản thêm biến môi trường mới** (ví dụ `CLIENT_IP_HASH_KEY`): compose báo `Đặt ... trong .env.staging` và không chạy cho tới khi
thêm biến. Thêm một dòng, không sửa các khóa cũ:

```bash
grep -q '^CLIENT_IP_HASH_KEY=.\+' .env.staging || { sed -i '/^CLIENT_IP_HASH_KEY=/d' .env.staging; echo "CLIENT_IP_HASH_KEY=$(openssl rand -hex 32)" >> .env.staging; }
```

**Bản đổi mạng của compose** (bản có AI cho Guest đặt dải `172.30.0.0/24` và IP cố định `172.30.0.10` cho Caddy, để API chỉ tin
`X-Forwarded-For` từ Caddy): chạy `down` rồi `up` để tạo lại mạng. `down` không có `-v` nên giữ nguyên dữ liệu PostgreSQL và chứng chỉ:

```bash
docker compose -f docker-compose.staging.yml --env-file .env.staging down
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
```

Không dùng `down -v`: lệnh đó xóa volume, mất dữ liệu.

## 6. Sao lưu, khôi phục

```bash
# Sao lưu (nên đặt cron hằng ngày, chép file ra S3 khi đã có bucket)
docker compose -f docker-compose.staging.yml exec -T db pg_dump -U lovespot -Fc lovespot > backup-$(date +%F).dump

# Khôi phục vào database đang chạy (ghi đè dữ liệu staging, chỉ làm khi cần)
docker compose -f docker-compose.staging.yml exec -T db pg_restore -U lovespot -d lovespot --clean --if-exists < backup-YYYY-MM-DD.dump
```

## 7. An toàn của chế độ Demo

- API chỉ bật Demo khi `ASPNETCORE_ENVIRONMENT=Staging` và `Demo__Enabled=true`; bật ở Production thì API **từ chối khởi động**
  (có unit test). Đăng nhập dev (`/api/dev/token`) và trang Scalar chỉ có ở Development.
- Ai có mã truy cập đều đăng nhập được với bất kỳ email nào: không nhập dữ liệu thật, đổi `DEMO_ACCESS_CODE` khi nghi bị lộ
  (sửa `.env.staging` rồi `up -d`).
- Cổng thanh toán, AI, Cognito đều là bản giả; không có giao dịch thật.

## 8. Xử lý sự cố

| Hiện tượng | Kiểm tra |
| --- | --- |
| `api` không lên | `docker compose ... logs api`: thiếu biến môi trường thì API báo rõ tên biến |
| `migrate` lỗi | `docker compose ... logs migrate`; sửa rồi `up -d` lại (migrate chạy lại được) |
| Không có HTTPS | Cổng 80, 443 đã mở chưa; `SITE_ADDRESS` đúng Elastic IP chưa; `docker compose ... logs caddy` |
| Web trắng trang | `docker compose ... logs web`; mở DevTools xem lỗi gọi `/api` |
| `network ... needs to be recreated`, hoặc `Pool overlaps` | Bản mới đổi mạng: `down` rồi `up` (mục 5). Trùng dải `172.30.0.0/24` với mạng khác: `docker network ls`, đổi dải trong compose và `ForwardedHeaders__KnownProxies__0` cho khớp |
| Mọi Guest dùng chung lượt AI | API chưa nhận IP thật: kiểm tra `ForwardedHeaders__KnownProxies__0` đúng IP của Caddy (`docker inspect lovespot-staging-caddy-1`) |
