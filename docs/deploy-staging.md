# Deploy Staging (một máy EC2, Docker Compose)

Staging chạy toàn bộ trên một máy EC2: PostgreSQL 16, API, web tĩnh, Caddy (reverse proxy, HTTPS tự động). Chế độ **Demo**:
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
| AMI | Ubuntu Server 24.04 LTS (x86_64) |
| Loại máy | t3.medium (2 vCPU, 4 GB RAM); t3.small (2 GB) quá sát khi build image và chạy cả API, PostgreSQL |
| Ổ đĩa | gp3 30 GB |
| Key pair | Tạo mới (giữ file .pem riêng, không đưa vào repo) |
| Elastic IP | Cấp và gắn vào máy, để IP không đổi khi khởi động lại (cần cho `<ip>.sslip.io` và chứng chỉ HTTPS) |

**Security group** (inbound):

| Cổng | Nguồn | Dùng cho |
| --- | --- | --- |
| 22 (SSH) | Chỉ IP của nhóm | Quản trị máy |
| 80 (HTTP) | 0.0.0.0/0 | Caddy lấy chứng chỉ (HTTP-01) và chuyển hướng sang HTTPS |
| 443 (HTTPS) | 0.0.0.0/0 | Web và API |

Không mở 5432 hay 8080 ra ngoài: PostgreSQL và API chỉ nằm trong mạng nội bộ của compose.

## 2. Cài Docker

```bash
ssh -i lovespot-staging.pem ubuntu@<ELASTIC_IP>

sudo apt-get update && sudo apt-get install -y ca-certificates curl git
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo $VERSION_CODENAME) stable" \
  | sudo tee /etc/apt/sources.list.d/docker.list > /dev/null
sudo apt-get update && sudo apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo usermod -aG docker ubuntu   # đăng xuất, đăng nhập lại để dùng docker không cần sudo
```

## 3. Lấy code và cấu hình

```bash
git clone https://github.com/LoveSpot-AWS/LoveSpot.git
cd LoveSpot
cp .env.staging.example .env.staging
nano .env.staging
```

Điền `.env.staging` (file này không commit):

- `SITE_ADDRESS`: chưa có domain thì dùng `<ELASTIC_IP>.sslip.io` (ví dụ `13.250.0.10.sslip.io`) để Caddy lấy được chứng chỉ HTTPS;
  hoặc `:80` nếu chỉ chạy HTTP qua IP. Có domain thì trỏ bản ghi A về Elastic IP rồi đặt tên miền ở đây.
- `PUBLIC_URL`: URL người dùng mở, ví dụ `https://13.250.0.10.sslip.io` (hoặc `http://<ELASTIC_IP>` khi dùng `:80`).
- `POSTGRES_PASSWORD`, `AUTH_SIGNING_KEY`, `FAKE_PAYMENT_SECRET`, `IDENTIFIER_HASH_KEY`: sinh ngẫu nhiên, ví dụ `openssl rand -base64 48`.
- `DEMO_ACCESS_CODE`: mã chung để nhóm đăng nhập thử (tối thiểu 12 ký tự); gửi riêng cho nhóm, không đăng công khai.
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
git pull
docker compose -f docker-compose.staging.yml --env-file .env.staging up -d --build
docker image prune -f
```

`migrate` chạy lại mỗi lần `up`: chỉ áp migration mới; `001`, `002`, seed chạy lại được, không tạo trùng.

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
