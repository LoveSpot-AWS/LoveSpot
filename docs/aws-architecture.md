# Kiến trúc AWS của Lovespot

Cập nhật: 18/11/2026 (model ngôn ngữ dùng OpenRouter + NVIDIA Nemotron, bỏ Amazon Bedrock). Kiến trúc production dưới đây **đã chốt** (tài liệu Kiến trúc FE và BE, mục 6 và mục 7).

- Sơ đồ: [`Lovespot-AWS.drawio`](./Lovespot-AWS.drawio). Mở bằng app.diagrams.net hoặc extension Draw.io Integration của VS Code.
- Mỗi mũi tên trên sơ đồ có một số. Phần 2 giải thích từng số.
- Region: **Asia Pacific (Singapore) `ap-southeast-1`**, account `762948750428`.

Những điểm chưa chốt nằm ở phần 5.

---

## 1. Tổng quan

```
Người dùng ──HTTPS──► CloudFront (+ WAF) ─┬─► S3: web tĩnh (web người dùng, web quản trị)
                                          ├─► S3: ảnh
                                          └─► Application Load Balancer ─► ECS Fargate (API, 2 AZ) ─► RDS PostgreSQL (Multi-AZ)
                                                                    └─HTTP nội bộ─► ECS Fargate (AI service FastAPI) ─NAT─► OpenRouter (ngoài AWS)
Trình duyệt ──đăng nhập SRP──► Cognito          API ─► SES, Secrets Manager, CloudWatch (bằng IAM role)
GitHub Actions ──OIDC──► ECR ─► ECS Fargate
```

- **Web người dùng và web quản trị** là file tĩnh trên S3, phát qua CloudFront.
- **API** ASP.NET Core 10 (một khối gồm 3 lớp Api → Business → DataAccess) chạy trên ECS Fargate, trong private subnet ở 2 Availability Zone (AZ).
- **Database**: RDS PostgreSQL Multi-AZ, ở private subnet riêng, không ra Internet được.
- **AI** là service riêng `AI_service` (FastAPI, Python) do nhóm AI viết, chạy container riêng trên ECS Fargate cùng private subnet với API. Backend (module `AiPlans`) kiểm lượt, lấy địa điểm ứng viên từ database rồi gọi AI service qua HTTP nội bộ (`HttpAiClient`, có khóa nội bộ). AI service xếp hạng bằng TOPSIS và gọi model ngôn ngữ **NVIDIA Nemotron qua OpenRouter** ở cả dev lẫn production (chốt 18/11/2026, không dùng Amazon Bedrock). OpenRouter nằm ngoài AWS, AI service gọi ra qua NAT Gateway. AI service riêng: quyết định 17/11/2026, thay quyết định 15/11 "AI gộp vào backend".

---

## 2. Giải thích các mũi tên

| Số | Từ → Tới | Nội dung |
| --- | --- | --- |
| 1 | Người dùng ↔ CloudFront | Mọi truy cập web và API đều đi qua HTTPS tới CloudFront. Đây là lối vào duy nhất từ Internet. |
| 2 | WAF → CloudFront | AWS WAF gắn vào CloudFront, chặn tấn công web phổ biến (SQL injection, XSS, bot, gọi quá nhiều lần) trước khi request tới hệ thống. |
| 3 | CloudFront → S3 (web tĩnh) | Trả file HTML, JS, CSS của web người dùng và web quản trị. Hai web đặt ở hai tên miền con riêng, nên trang quản trị không nằm chung với web công khai. |
| 4 | CloudFront → S3 (ảnh) | Trả ảnh đại diện, ảnh bài viết, ảnh địa điểm. Ảnh được cache ở CloudFront nên tải nhanh và giảm tải cho S3. |
| 5 | CloudFront → ALB | Đường `/api/*` (REST) và `/hubs/*` (SignalR WebSocket cho tin nhắn, thông báo) được chuyển tới Application Load Balancer. |
| 6 | ALB → ECS Fargate | ALB chia request cho các task API ở 2 AZ, và giữ kết nối WebSocket. Task nào không qua health check (`/health`) thì không nhận request. |
| 7 | ECS Fargate → RDS (primary) | API đọc ghi dữ liệu bằng EF Core + Npgsql. Nhật ký thay đổi (`audit_logs`) được ghi bằng trigger ngay trong database. |
| 8 | RDS primary → RDS standby | Multi-AZ: RDS tự sao chép dữ liệu sang AZ thứ hai. Bản chính hỏng thì RDS tự chuyển sang bản dự phòng. |
| 9 | Người dùng → Cognito | Web đăng nhập trực tiếp với Cognito bằng Amplify (SRP, mật khẩu không gửi qua mạng) và nhận ID token. Web gửi ID token kèm mỗi lần gọi API. |
| 10 | ECS Fargate → Cognito | API kiểm chữ ký token bằng khóa công khai (JWKS) của pool, có cache. API gọi các thao tác Admin* (tạo Staff, khóa, mở, xóa tài khoản) bằng IAM role của task. |
| 11 | ECS Fargate → S3 Gateway Endpoint → S3 (ảnh) | API ghi và tạo đường dẫn tải ảnh lên S3 qua Gateway Endpoint. Lưu lượng đi trong mạng AWS, không qua NAT Gateway, nên không tốn phí NAT. |
| 12 | ECS Fargate → NAT Gateway → Internet Gateway | Đường ra Internet duy nhất của task ở private subnet: gọi API của AWS (SES, Cognito…) và OpenRouter và tải gói khi cần. Từ Internet không gọi ngược vào task được. |
| 13 | API → AI service (FastAPI) | AI gợi ý địa điểm, tạo plan, trợ lý chat. API kiểm lượt AI (BR-AI), lấy địa điểm ứng viên từ database, gọi AI service qua HTTP nội bộ trong VPC (khóa nội bộ `X-Api-Key` lấy từ Secrets Manager). API chỉ giữ các `place_id` có trong danh sách gửi đi. AI service không mở ra Internet, không gắn vào ALB. |
| 14 | ECS Fargate → SES | Gửi email thông báo khi người dùng không mở web (BR thông báo). Email xác thực và quên mật khẩu do Cognito gửi; khi lên production, Cognito được cấu hình gửi qua SES. |
| 15 | ECS Fargate → Secrets Manager | API đọc chuỗi kết nối database, khóa nội bộ gọi AI service và các khóa bí mật (khóa băm định danh, khóa băm IP) lúc khởi động. AI service đọc khóa nội bộ và API key OpenRouter. Không có bí mật nào nằm trong code hay image. |
| 16 | ECS Fargate → CloudWatch | Log ứng dụng, chỉ số, cảnh báo (lỗi 5xx, CPU, bộ nhớ, task khởi động lại). |
| 17 | GitHub Actions → ECR | Sau khi build và test qua (unit test + integration test), workflow đẩy image API, gắn tag theo commit SHA, lên ECR. Xác thực bằng OIDC: GitHub không giữ access key nào. |
| 18 | ECR → ECS Fargate | ECS kéo image theo SHA (image API và image AI service) để chạy bản mới. Bản mới không qua health check thì ECS giữ bản cũ (rollback). |
| 19 | ALB, CloudTrail → S3 (logs) | Log truy cập của ALB và nhật ký mọi thao tác trên tài khoản AWS (CloudTrail) được lưu vào bucket log riêng. |
| 20 | Trình duyệt → Ô bản đồ | Trình duyệt tải ô bản đồ từ OpenStreetMap/ArcGIS. Dữ liệu này không đi qua AWS. |
| 21 | AI service → NAT Gateway → Internet Gateway → OpenRouter | AI service gọi model NVIDIA Nemotron trên OpenRouter (dịch vụ ngoài AWS). Xác thực bằng API key OpenRouter, đọc từ Secrets Manager lúc khởi động (mũi tên 15 từ AI service). Prompt không chứa nguyên văn review, tên người viết hay điểm sao nguồn ngoài (BR-PLC-19, BR-PLC-21). Ở chế độ TOPSIS thuần thì không gọi model. |

---

## 3. Dịch vụ đã dùng

### Mạng và lối vào

| Dịch vụ | Vai trò trong Lovespot | Cấu hình chốt |
| --- | --- | --- |
| **Amazon VPC** | Mạng riêng chứa toàn bộ API và database. | 2 AZ; mỗi AZ có 1 public subnet và 2 private subnet (app, data). |
| **Internet Gateway** | Cổng nối VPC với Internet. | Chỉ ALB và NAT Gateway (ở public subnet) dùng. |
| **NAT Gateway** | Cho task ở private subnet gọi ra ngoài; không cho Internet gọi vào. | **1 cái** ở AZ a để tiết kiệm. Nếu AZ a lỗi, task ở AZ b vẫn phục vụ người dùng, chỉ tạm mất các lần gọi ra ngoài (AI, email). Thêm cái thứ hai khi cần. |
| **S3 Gateway Endpoint** | Đường riêng từ VPC tới S3. | Miễn phí. Ghi ảnh không đi qua NAT. |
| **Application Load Balancer** | Chia tải cho API, hỗ trợ WebSocket cho SignalR. | Đặt ở public subnet 2 AZ, health check `/health`, log truy cập ghi ra S3. |
| **Amazon CloudFront** | CDN và HTTPS cho web, ảnh, API. | Ba nguồn: S3 web, S3 ảnh, ALB. Gắn WAF. Có Content-Security-Policy như trên staging. |
| **AWS WAF** | Chặn tấn công web. | Bộ quy tắc có sẵn của AWS + giới hạn số request theo IP. |

### Tính toán và triển khai

| Dịch vụ | Vai trò | Cấu hình chốt |
| --- | --- | --- |
| **Amazon ECS trên AWS Fargate** | Chạy container API và container AI service (FastAPI), không phải quản lý máy chủ. | Ít nhất 2 task, mỗi AZ 1 task. Job định kỳ chạy trong API, dùng khóa advisory của PostgreSQL nên nhiều task chạy cùng lúc không bị trùng việc. |
| **Amazon ECR** | Kho image Docker của API và AI service. | Tag theo commit SHA, giữ vài bản gần nhất để rollback. |
| **GitHub Actions + OIDC** | CI/CD: build, test, đẩy image, deploy. | Role IAM chỉ tin nhánh `main` của repo `LoveSpot-AWS/LoveSpot` (`sub` dạng có ID). |

### Dữ liệu

| Dịch vụ | Vai trò | Cấu hình chốt |
| --- | --- | --- |
| **Amazon RDS for PostgreSQL** | Database chính (PostgreSQL 16). | Multi-AZ, private subnet, mã hóa bằng KMS, backup tự động và khôi phục về thời điểm bất kỳ trong 7 ngày (theo SRS). |
| **Amazon S3** | 3 bucket: web tĩnh, ảnh, log. | Chặn truy cập công khai; chỉ CloudFront đọc được web và ảnh (Origin Access Control). Người dùng tải ảnh lên bằng presigned URL. |

### Định danh và bảo mật

| Dịch vụ | Vai trò | Cấu hình chốt |
| --- | --- | --- |
| **Amazon Cognito** | Đăng ký, đăng nhập, xác thực email, quên mật khẩu. | Pool `lovespot-staging` (`ap-southeast-1_sVj4E2McQ`), app client SPA chỉ bật SRP và refresh token, ID token hết hạn sau 60 phút. Production dùng pool riêng. Chi tiết: `deploy/cognito-setup.md`. |
| **AWS IAM** | Quyền cho từng thành phần. | Mỗi thành phần một role, cấp đúng quyền cần dùng: role GitHub (deploy), role task API (Cognito Admin*, SES, S3 ảnh, Secrets Manager), role task AI service (Secrets Manager: khóa nội bộ + API key OpenRouter). Không có access key dài hạn. |
| **AWS Secrets Manager** | Lưu bí mật. | Chuỗi kết nối database, khóa băm định danh, khóa băm IP. |
| **AWS KMS** | Mã hóa dữ liệu đang lưu. | RDS, S3, ổ đĩa. |

### AI và email

| Dịch vụ | Vai trò | Cấu hình chốt |
| --- | --- | --- |
| **OpenRouter + NVIDIA Nemotron** (ngoài AWS) | Model ngôn ngữ cho AI gợi ý, plan, chat. | Gọi từ AI service (FastAPI) qua NAT Gateway, không gọi trực tiếp từ backend. API key trong Secrets Manager. Không dùng AI của Google (yêu cầu của mentor), không dùng Amazon Bedrock. Giới hạn số lượt theo BR-AI giúp kiểm soát chi phí. Rủi ro cần theo dõi: dữ liệu prompt rời khỏi AWS; bản miễn phí có giới hạn tốc độ, không cam kết thời gian hoạt động; AI service lỗi thì API trả 503 và không trừ lượt. |
| **Amazon SES** | Gửi email. | Thay cho email mặc định của Cognito (giới hạn khoảng 50 email/ngày). Phải xác minh tên miền gửi và xin ra khỏi sandbox. |

### Giám sát và vận hành

| Dịch vụ | Vai trò | Cấu hình chốt |
| --- | --- | --- |
| **Amazon CloudWatch** | Log, chỉ số, cảnh báo. | Log của container API, cảnh báo lỗi 5xx và tài nguyên. |
| **AWS CloudTrail** | Ghi lại mọi thao tác trên tài khoản AWS. | Đang bật. Log lưu vào S3. |
| **AWS Budgets** | Cảnh báo chi phí. | Đang có budget `lovespot-monthly` $50/tháng. |
| **AWS Systems Manager** | Chạy lệnh trên máy không cần SSH. | Đang dùng để auto-deploy staging (document `Lovespot-DeployStaging`). |

---

## 4. Staging hiện tại (đang chạy)

Staging là bản thu nhỏ, chạy trên **một máy EC2** để tiết kiệm chi phí. Nó không vẽ trên sơ đồ production.

| Thành phần | Hiện tại |
| --- | --- |
| Máy | EC2 t3.medium, Ubuntu, Elastic IP `18.138.17.19`, ổ gp3 30 GB mã hóa. |
| Chạy | Docker Compose gồm Caddy (HTTPS tự động qua `sslip.io`, có CSP), API, web, PostgreSQL 16. |
| Deploy | GitHub Actions → OIDC → SSM Run Command → build image theo SHA trên máy, tự rollback khi lỗi. Chi tiết: `deploy/aws-setup.md`, `docs/deploy-staging.md`. |
| Sao lưu | `pg_dump` trước mỗi lần deploy và lúc 03:00 hằng ngày, giữ 7 bản, nằm cùng ổ EBS (chưa chép lên S3). |
| Đăng nhập | Demo; Cognito bật sau khi cấu hình xong `deploy/cognito-setup.md` mục A–D. |
| AI | Bản giả (`Fake`). Bước tiếp: thêm container AI service (chế độ TOPSIS) vào Docker Compose. |
| Quyền | Role máy `lovespot-staging-ec2`: SSM + 5 thao tác Cognito Admin* trên pool staging. |

Lộ trình chuyển sang production: database sang RDS → web sang S3 + CloudFront → API sang ECS Fargate.

---

## 5. Chưa chốt

| Mục | Ghi chú |
| --- | --- |
| Tên miền và Route 53 | Chưa có tên miền. Khi có thì thêm Route 53 và chứng chỉ ACM cho CloudFront. |
| SMS (quên mật khẩu qua số điện thoại) | Chưa chọn Amazon SNS hay nhà mạng Việt Nam. Hiện chỉ dùng email. |
| Hạ tầng dạng mã | Chưa chọn Terraform hay AWS CDK. |
| NAT Gateway thứ hai | Thêm khi cần chịu lỗi cả đường ra Internet. |
| Lưu dữ liệu trong nước | Cần kiểm tra yêu cầu pháp lý trước khi mở cho người dùng thật. |
| Chi phí | Chưa ước tính chi tiết theo bảng giá hiện tại. NAT Gateway, RDS Multi-AZ và ALB là ba khoản cố định lớn nhất. |
