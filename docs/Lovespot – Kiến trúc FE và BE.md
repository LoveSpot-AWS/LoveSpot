# Lovespot – Kiến trúc FE và BE

Oct 27, 2026 · @Dac

Lovespot gồm một backend ASP.NET Core dạng modular monolith, một web người dùng React + Vite cho Guest, Member và Shop, và một web quản trị React + Vite cho Staff và Admin, cùng dùng PostgreSQL trên AWS. Phase 1 chỉ làm web; app mobile chưa làm. Tài liệu bám theo [SRS](https://claude.ai/artifact/VsnSBEcVYct1UXTmGKTZho) và [Business Rules](https://claude.ai/artifact/8GUHqxBay9Bzi8AsKpjYFy).

## 1. Tổng quan

&#91;embedded content: Kiến trúc tổng quan · 2 web, 1 API, 5 dịch vụ ngoài\]

Hai ứng dụng chỉ nói chuyện với API; API là nơi duy nhất đọc ghi cơ sở dữ liệu và gọi dịch vụ ngoài, trừ bản đồ do trình duyệt gọi thẳng và ảnh do trình duyệt tải thẳng lên S3 bằng presigned URL.

## 2. Công nghệ

Năm lựa chọn đã chốt; các thư viện còn lại là đề xuất, duyệt ở mục 7.

| Phần | Công nghệ | Trạng thái |
| --- | --- | --- |
| Backend | ASP.NET Core 10 (C#), Web API | Đã chốt |
| Kiến trúc backend | Ba lớp: Presentation (Api) → Business Logic (Business) → Data Access (DataAccess) | Đã chốt |
| Cơ sở dữ liệu | PostgreSQL trên AWS | Đã chốt |
| Web người dùng (Guest, Member, Shop) | React + Vite, TypeScript; giao diện responsive cho cả máy tính và điện thoại | Đã chốt |
| Web quản trị (Staff, Admin) | React + Vite, TypeScript | Đã chốt |
| Truy cập dữ liệu | Entity Framework Core + Npgsql, tên bảng và cột dạng snake\_case | Đề xuất |
| Xác thực | JWT access token ngắn hạn + refresh token; xác minh ID token của Google, Facebook ở server | Đề xuất |
| Nhắn tin, thông báo thời gian thực | SignalR | Đề xuất |
| Việc định kỳ | `BackgroundService` trong API (3 việc: tự đóng đơn, tự mở khóa, gói hết hạn) | Đề xuất |
| Kiểm tra dữ liệu vào | FluentValidation | Đề xuất |
| Hai web: điều hướng, gọi API | React Router; TanStack Query | Đề xuất |
| Kiểu dữ liệu dùng chung FE | Sinh từ OpenAPI của backend | Đề xuất |

## 3. Cấu trúc repo

Một monorepo chứa cả ba ứng dụng, để một thay đổi API và màn hình dùng nó nằm chung một pull request.

```text
lovespot/
├── backend/                      ASP.NET Core 10, ba lớp
│   ├── Lovespot.slnx
│   ├── LAYERS.md                    Quy tắc ba lớp, module, cách thêm use case
│   ├── src/
│   │   ├── Lovespot.Api/            Presentation: controller, JWT, SignalR hub, hẹn giờ việc định kỳ
│   │   ├── Lovespot.Business/       Business Logic: service theo use case, quy tắc BR, DTO, validation
│   │   └── Lovespot.DataAccess/     Data Access: entity, DbContext, repository, dịch vụ ngoài
│   ├── tests/Lovespot.UnitTests/    Gồm test kiểm tra hướng phụ thuộc giữa các lớp
│   └── db/sql/                      Script SQL viết tay (trigger nhật ký)
├── web/                          React + Vite (Guest, Member, Shop)
├── admin/                        React + Vite (Staff, Admin)
├── docker-compose.yml            Postgres chạy local
└── README.md
```

| Thư mục | Ai làm chủ yếu | Ghi chú |
| --- | --- | --- |
| `backend/` | Team BE | Ba lớp, phụ thuộc một chiều: Api → Business → DataAccess |
| `web/` | Team FE | Gọi API dưới `/api/*`, không gọi `/api/admin/*`; một bản build cho Guest, Member, Shop, menu đổi theo `role` |
| `admin/` | Team FE | Chỉ gọi API dưới `/api/admin/*` và các API dùng chung |

## 4. Backend

Backend chia ba lớp, mỗi lớp là một project; lớp trên chỉ gọi lớp ngay dưới, không gọi ngược và không nhảy cóc. Toàn bộ vẫn chạy trong một tiến trình, một cơ sở dữ liệu.

**Ba lớp**

| Lớp (project) | Chứa | Không được chứa |
| --- | --- | --- |
| Presentation (`Lovespot.Api`) | Controller, xác thực JWT và chặn quyền thô bằng `[Authorize]`, SignalR hub, hẹn giờ việc định kỳ, đổi lỗi sang ProblemDetails | Quy tắc nghiệp vụ; entity, DbContext, repository |
| Business Logic (`Lovespot.Business`) | Service theo use case, quy tắc BR (ghi mã BR trong comment), kiểm tra quyền đầy đủ, validation, DTO, nội dung việc định kỳ | HTTP; SQL hay DbContext trực tiếp |
| Data Access (`Lovespot.DataAccess`) | Entity, `AppDbContext`, repository, `IUnitOfWork`, khóa advisory, kết nối dịch vụ ngoài (email, SMS, AI, cổng thanh toán) | Quy tắc nghiệp vụ; điều kiện nghiệp vụ được truyền xuống bằng tham số |

Dữ liệu đi qua các lớp: request → controller → service nhận và trả DTO → repository nhận và trả entity. Entity không đi lên tới lớp API. Test `LayerDependencyTests` kiểm tra hướng phụ thuộc mỗi lần chạy test.

Hai điểm dở cần biết: lớp Business phụ thuộc trực tiếp lớp Data Access, nên test đơn vị cho service phải giả lập repository qua interface; và repository thêm một lớp bọc quanh EF Core, nên mỗi truy vấn mới phải thêm một hàm repository.

Module là thư mục cùng tên ở cả ba lớp, khớp 9 nhóm use case trong SRS.

**Module**

| Module (thư mục) | Use case | Bảng chính |
| --- | --- | --- |
| `Accounts` | UC-ACC | users, consents, genders, user\_seeking\_genders, user\_interests |
| `Relationships` | UC-MAT | swipes, matches, couples, connections, follows, blocks |
| `Messaging` | UC-MSG | conversations, messages |
| `Places` | UC-PLC | places, categories, tags, place\_tags, place\_images, saved\_places, shops |
| `Social` | UC-SOC | posts, post\_images, comments, reactions, reaction\_types, mentions, saved\_posts |
| `AiPlans` | UC-AI (AI, plan) | ai\_requests, date\_plans, plan\_items |
| `Billing` | UC-AI (gói) | packages, subscriptions, payments |
| `Bookings` | UC-BKG | bookings |
| `Moderation` | UC-MOD | reports, user\_sanctions, violation\_types, appeals |
| `Admin` | UC-ADM | audit\_logs (chỉ đọc), thống kê |
| `Notifications` | Dùng chung | notifications |

`AiPlans` và `Billing` tách khỏi nhóm 6 của SRS vì một bên gọi mô hình AI, một bên gọi cổng thanh toán; chúng chỉ gặp nhau ở việc đọc hạn mức AI của gói.

**Quy ước**

- **API**: REST dưới `/api`; API cho web quản trị dưới `/api/admin`; lỗi trả theo chuẩn ProblemDetails (RFC 9457) kèm mã lỗi nghiệp vụ, ví dụ `BKG_SHOP_NOT_APPROVED`.
- **Phân quyền**: kiểm tra đầy đủ ở lớp Business, controller chỉ chặn thô; mọi quyền gửi tin, đặt chỗ, xem hồ sơ kiểm tra cả trạng thái chặn (BR-MSG-05, BR-MAT-11).
- **Nhật ký**: trigger PostgreSQL ghi `audit_logs`. Mỗi request mở transaction và đặt `SET LOCAL lovespot.actor_type`, `lovespot.actor_id`; trigger đọc hai giá trị này để biết ai thay đổi (BR-ADM-03). Cột mật khẩu bị loại khỏi JSON (BR-ADM-04).
- **Xóa mềm**: entity có `deleted_at` dùng global query filter của EF Core, nên truy vấn mặc định không thấy dòng đã xóa.
- **Thời gian**: lưu `timestamptz` UTC; quy đổi giờ Việt Nam chỉ ở chỗ cần, như đếm hạn mức AI (BR-AI-02).
- **Đồng thời**: thao tác dễ trùng (tạo match, chấp nhận Couple, ghi nhận giao dịch) dựa vào unique index và `SELECT … FOR UPDATE`, không dựa vào kiểm tra ở code.
- **Phân trang**: bảng tin, tin nhắn, thông báo dùng phân trang theo con trỏ (cursor), không dùng số trang.
- **Việc định kỳ**: chạy trong API bằng `BackgroundService`, mỗi việc lấy khóa advisory của PostgreSQL để nhiều bản API chạy cùng lúc không làm trùng.

## 5. Frontend

Hai web cùng React + Vite và TypeScript, cùng cách gọi API (TanStack Query qua một API client chung), nhưng tách hai bản build để trang quản trị không nằm trong web công khai. Phase 1 chưa làm app mobile; web người dùng dựng responsive để dùng được trên điện thoại.

**Web người dùng (`web/`)**: dùng chung cho Guest, Member và Shop; sau khi đăng nhập, `role` quyết định menu.

| Mục | Guest | Member | Shop |
| --- | --- | --- | --- |
| Khám phá | Bản đồ, địa điểm, chỉ đường | Thêm lưu, đề xuất địa điểm, AI gợi ý, plan | Thêm trang quán, cấu hình cọc |
| Ghép đôi | Không | Quẹt, match, Couple, kết nối, chặn, tìm kiếm | Không |
| Bảng tin | Xem | Đăng bài, reaction, bình luận, repost | Bài giới thiệu quán, bình luận |
| Tin nhắn | Không | Với người dùng, với Shop | Với khách |
| Đặt chỗ | Không | Đơn của tôi | Đơn của quán |
| Tài khoản | Đăng ký, đăng nhập | Hồ sơ, gói, cài đặt | Hồ sơ quán, gói |

```text
web/src/
├── app/        Router, layout, menu theo vai trò, chặn mục cần đăng nhập
├── api/        API client, hook theo module
├── auth/       Phiên đăng nhập, vai trò
├── features/   places, matching, social, messaging, bookings, account
└── components/ Thành phần dùng chung
```

**Web quản trị (`admin/`)**: dành cho Staff và Admin; menu ẩn mục mà Staff không có quyền.

| Mục | Staff | Admin |
| --- | --- | --- |
| Báo cáo, xử phạt, kháng nghị | Có (trừ ban vĩnh viễn) | Có |
| Duyệt địa điểm đề xuất | Có | Có |
| Duyệt Shop | Không | Có |
| Gói và tham số | Không | Có |
| Tài khoản và Staff | Không | Có |
| Thống kê | Không | Có |
| Nhật ký và khôi phục | Không | Có |

```text
admin/src/
├── app/        Router, layout, bảo vệ route theo vai trò
├── api/        API client, hook theo module
├── auth/       Phiên đăng nhập, vai trò
├── features/   moderation, places, shops, billing, users, stats, audit
└── components/ Bảng, form, hộp xác nhận dùng chung
```

Web đăng nhập bằng Amazon Cognito qua thư viện Amplify (giữ form của web), gửi ID token của Cognito lên API; token lưu trong `localStorage` để nhớ đăng nhập (refresh token 30 ngày). Vì vậy web phải chặn XSS chặt: không chèn HTML thô từ người dùng, có Content-Security-Policy. Thông báo khi đang mở web đi qua SignalR; khi không mở web thì gửi email.

## 6. Môi trường và triển khai AWS

Ba môi trường: máy local chạy Postgres bằng Docker, `staging` và `production` trên AWS; dịch vụ AWS dưới đây **đã chốt (16/11/2026), trừ SMS và hạ tầng dạng mã. Sơ đồ: docs/Lovespot-AWS.drawio; giải thích từng dịch vụ và từng mũi tên: docs/aws-architecture.md**.

| Thành phần | Dịch vụ AWS | Lý do |
| --- | --- | --- |
| API ASP.NET Core | ECS Fargate sau Application Load Balancer | Chạy container, không quản lý máy chủ; ALB hỗ trợ WebSocket cho SignalR |
| Cơ sở dữ liệu | RDS for PostgreSQL, Multi-AZ | Đơn giản và rẻ hơn Aurora ở quy mô đầu; chuyển Aurora sau nếu cần |
| Ảnh (avatar, bài, quán) | S3 + CloudFront; trình duyệt tải ảnh lên bằng presigned URL | API không phải chuyển file |
| Web người dùng, web quản trị | S3 + CloudFront, hai tên miền con riêng | Web tĩnh; tách tên miền để giới hạn truy cập trang quản trị |
| Email | Amazon SES | Xác thực email, quên mật khẩu, thông báo khi không mở web |
| SMS | Amazon SNS hoặc nhà mạng Việt Nam | Mã xác thực số điện thoại; chưa chọn |
| Bí mật (chuỗi kết nối, khóa API) | AWS Secrets Manager | Không để bí mật trong code |
| Log, cảnh báo | CloudWatch |  |
| Dựng hạ tầng | Terraform hoặc AWS CDK | Chưa chọn |

Thông báo đẩy trên trình duyệt (Web Push) chưa làm ở phase 1.

## 7. Quyết định cần duyệt

Những điểm dưới đây là đề xuất của tài liệu này; duyệt xong thì ghi vào tài liệu Bàn giao ngữ cảnh.

- [x] Backend ba lớp (Api → Business → DataAccess) chạy trong một tiến trình, thay vì microservice; truy cập dữ liệu qua repository.
- [ ] EF Core + Npgsql, đặt tên snake\_case khớp ERD.
- [ ] Ghi người thay đổi cho trigger nhật ký bằng `SET LOCAL` trong mỗi transaction.
- [ ] JWT + refresh token; refresh token web trong cookie `HttpOnly`.
- [ ] SignalR cho nhắn tin và thông báo thời gian thực.
- [ ] Việc định kỳ chạy trong API với khóa advisory, chưa dùng Hangfire hay hàng đợi riêng.
- [x] Đăng nhập bằng Amazon Cognito theo kiến trúc AWS: USERS thêm `cognito_sub`, bỏ `password_hash`, không dùng `USER_IDENTITIES` (ERD bản 12).
- [x] Backend (module `AiPlans`) kiểm tra lượt AI mỗi ngày trước khi gọi `couple-ai-api`; `couple-ai-api` chỉ chấm điểm, chọn quán và gọi Bedrock (BR-AI-02). Đã thay bằng quyết định 15/11/2026 bên dưới: bỏ service riêng.
- [x] Backend tạo dòng `users` ở lần gọi API hoàn tất hồ sơ đầu tiên và kiểm tra đủ 18 tuổi tại đó (BR-ACC-14); không dùng Lambda Post Confirmation.
- [x] Tham số vận hành lưu ở bảng `system_settings`, Admin chỉnh trên web quản trị (BR-ADM-12).
- [x] Không bật trigger nhật ký cho `swipes`, `reactions`, `messages`, `ai_requests` (BR-ADM-09).
- [x] `audit_logs.record_id` là text: trigger đọc khóa chính của bảng, khóa đơn ghi dạng chuỗi, khóa ghép ghi JSON (BR-ADM-02).
- [x] Thứ tự làm: xong cả 10 module backend rồi mới làm `web/` và `admin/`. Trong lúc đó thử API bằng trang OpenAPI (Development) và file `.http` trong `backend/http/`.
- [x] Backend xong 10 module (11/11/2026): 177 endpoint, 209 ca unit test. Tiếp theo làm `web/` và `admin/` với backend local; Cognito, S3, SES, cổng thanh toán, `couple-ai-api` vẫn giả lập, chốt AWS sau.
- [x] FE người dùng lấy từ FE mẫu của nhóm (repo couple-assistant), đưa vào repo LoveSpot thay `web/` và sửa theo API hiện có. `admin/` làm sau nếu FE mẫu không có phần quản trị (12/11/2026).
- [x] Deploy cơ bản cho nhóm xem: một máy EC2 (ap-southeast-1) chạy Docker Compose gồm API, PostgreSQL, web; đây là môi trường thử (staging), chưa phải kiến trúc AWS đầy đủ. Bước sau tách dần sang RDS, S3, Cognito, CloudFront theo mục 6.
- [x] Staging đăng nhập bằng chế độ Demo: chỉ bật được khi môi trường là Staging, cần mã truy cập chung, cho phép các bản giả (thanh toán, AI, Cognito); API từ chối khởi động nếu bật ở Production. Chỉ dùng dữ liệu thử. Gắn Cognito thật ngay sau lần staging đầu. Proxy dùng Caddy (tự lấy chứng chỉ HTTPS).
- [x] FE mẫu được sửa theo API hiện có: AI gợi ý dùng một khu vực và ngân sách chung, không có vị trí và trọng số riêng từng người.
- [x] Đăng nhập: Cognito + Amplify, dùng ID token, lưu localStorage (thay quyết định cũ “refresh token trong cookie HttpOnly”). Staging: email mặc định của Cognito; có Cognito thì tắt đăng nhập bằng mã Demo, giữ Demo cho thanh toán/AI giả và dải banner; giữ các tài khoản seed cũ, Staff/Admin liên kết bằng script.
- [x] Miễn phí (BR-AI-18): tắt bán gói bằng tham số `billing.sales_enabled = false`, code Billing giữ nguyên. Guest dùng AI theo giới hạn IP (BR-AI-19).
- [x] Auto-deploy staging: GitHub Actions + SSM Run Command + OIDC, không SSH key, không access key. Trust policy theo nhánh main với `sub` dạng có ID (`repo:LoveSpot-AWS@355210741/LoveSpot@1444766730:ref:refs/heads/main`), không dùng GitHub Environment (gói Free). Image gắn tag theo commit SHA, giữ 3 bản, lỗi thì tự rollback. Sao lưu pg\_dump trước mỗi lần deploy và hằng ngày, giữ 7 bản, logic sao lưu nằm trong SSM document (chưa chép lên S3).
- [x] Cognito user pool `lovespot-staging` (`ap-southeast-1_sVj4E2McQ`, gói Essentials, deletion protection bật), app client SPA `lovespot-web` chỉ bật SRP + refresh token. Đăng nhập bằng email; khôi phục tài khoản chỉ qua email. Đổi email giữ email cũ tới khi xác nhận (BR-ACC-20). Role EC2 `lovespot-staging-ec2` có SSM + 5 quyền Admin\* trên đúng pool này.
- [x] &#91;Đã thay bằng quyết định 17/11/2026 bên dưới\] AI gộp vào backend (15/11/2026): bỏ service `couple-ai-api` riêng. Module `AiPlans` tự làm đủ bốn bước: kiểm lượt → lấy địa điểm ứng viên từ database (active, đúng khu vực, tag, giá, giờ mở cửa) → gọi model với prompt chỉ cho phép chọn trong danh sách, trả JSON theo schema cố định → loại mọi `place_id` ngoài danh sách. Không fine-tune. Model qua `IAiClient`: `Fake` (staging hiện tại), `Ollama` (chỉ chạy thử local), `Bedrock` (production, xác thực bằng IAM role của máy với quyền `bedrock:InvokeModel`, không API key; chọn model sau khi kiểm tra model có ở Singapore và giá). Thay quyết định cũ về `couple-ai-api`; hợp đồng `couple-ai-api-contract.md` đã đổi thành docs/ai-prompt-contract.md (mô tả prompt và JSON schema nội bộ).
- [x] FE còn thiếu (15/11/2026: web có 10/66 use case, đối chiếu trong `docs/fe-coverage.md`): Agent làm theo 5 nhóm ưu tiên — (1) tài khoản, bản đồ địa điểm UC-PLC-01, quản lý plan, màn hình bị khóa và kháng nghị, xem bảng tin; (2) ghép đôi, nhắn tin, Couple, thông báo, đăng bài; (3) đặt chỗ và phía Shop; (4) gói, chat AI; (5) web quản trị. Mỗi nhóm có e2e Playwright; nhóm xem trên staging.
- [x] Kiến trúc production chốt (16/11/2026): CloudFront + AWS WAF trước S3 (web, ảnh) và Application Load Balancer; API chạy ECS Fargate ở private subnet 2 Availability Zone; RDS PostgreSQL 16 Multi-AZ; ECR nhận image từ GitHub Actions qua OIDC; Cognito; SES; Secrets Manager; KMS; CloudWatch; CloudTrail; Budgets. Một NAT Gateway (tiết kiệm, chấp nhận mất đường ra Internet khi AZ đó lỗi; thêm cái thứ hai khi cần) và S3 Gateway Endpoint. Chưa dùng Route 53 (chưa có tên miền). SMS và hạ tầng dạng mã vẫn chưa chọn.
- [x] AI service riêng (17/11/2026, thay quyết định 15/11 "AI gộp vào backend"): `AI_service` viết bằng FastAPI (Python) do nhóm AI làm, chạy container riêng (ECS Fargate ở private subnet khi lên production). Backend `AiPlans` vẫn kiểm giới hạn (từ 20/11/2026 chỉ còn giới hạn tốc độ mỗi phút, không giới hạn lượt, BR-AI-02), lấy địa điểm ứng viên từ database, gọi FastAPI qua HTTP nội bộ (`HttpAiClient`, có khóa nội bộ) để xếp hạng (TOPSIS) và tạo lịch trình, rồi loại `place_id` ngoài danh sách. Model ngôn ngữ: OpenRouter với model NVIDIA Nemotron cho cả dev và production (chốt 18/11/2026, không dùng Amazon Bedrock); AI service gọi OpenRouter ra Internet qua NAT Gateway, khóa OpenRouter đặt trong Secrets Manager; chế độ TOPSIS không cần model để test. Không dùng AI của Google (yêu cầu của mentor). Review cào từ nguồn ngoài chỉ là tín hiệu nội bộ cho AI (BR-PLC-21).
- [x] Tích hợp AI service (17/11/2026, nhánh `feature/ai-service-integration`, chờ PR của nhóm AI): `HttpAiClient` gọi `POST /v1/place-suggestions` và `POST /v1/date-plans`, JSON snake\_case, header `X-Api-Key`. Cấu hình `Ai:Client` (`Fake` mặc định, `Http`), `Ai:BaseUrl`, `Ai:ApiKey`, `Ai:TimeoutSeconds` (mặc định 30); khóa chỉ đặt qua biến môi trường hoặc user-secrets. AI service lỗi hoặc quá thời gian thì API trả 503 và không trừ lượt (BR-AI). Docker Compose có service `ai-service` (profile `ai`, cổng chỉ mở ở 127.0.0.1, biến `AI_SERVICE_API_KEY`). Dữ liệu cào không nằm trong git, nằm ở bucket S3 riêng tư (`LOVESPOT_DATA_BUCKET`), tải bằng `scripts/fetch-data.*`. Nhập quán: `PLACES.id` = UUID v5 của `external_id`, namespace `uuid5(NAMESPACE_DNS, "lovespot.app")`; chạy lại thì bỏ qua quán đã có. Ghi nguồn OSM theo BR-PLC-22.
- [ ] Staging chạy thật (23/11/2026), làm trước production: vẫn một máy EC2 + Docker Compose; tắt Demo (`Demo__Enabled=false`), đăng nhập bằng Cognito pool `lovespot-staging`; thêm `ai-service` vào compose staging, chỉ nằm trong mạng nội bộ, `Ai:Client=Http`, khóa OpenRouter và khóa nội bộ nằm trong `.env.staging` (quyền 600); dữ liệu quán v5 đầy đủ (staging được dùng nguồn độc quyền theo BR-PLC-23). Script deploy chỉ dùng umask 022 cho bước git checkout (lỗi 403 ảnh do umask 077), file nhạy cảm vẫn 077. Production dựng sau theo mục 6, chỉ dữ liệu OSM.
- [ ] Hai web tách riêng: web người dùng chung cho Guest, Member, Shop (menu đổi theo vai trò) và web quản trị cho Staff, Admin.
- [x] Dịch vụ AWS ở mục 6: ECS Fargate, RDS for PostgreSQL, S3 + CloudFront, SES — đã chốt 16/11/2026 (xem mục kiến trúc production chốt).
- [x] AWS region: Singapore (ap-southeast-1), chốt 16/11/2026 (staging đã chạy ở đây); yêu cầu lưu dữ liệu trong nước cần kiểm tra lại trước khi mở cho người dùng thật.
