# Cấu hình Amazon Cognito cho staging (làm trên Console, được trên điện thoại)

User pool đã tạo bằng trình tạo nhanh "Single-page application". Tài liệu này chỉnh lại pool, app client và quyền IAM cho đúng
cách Lovespot dùng: **form đăng nhập của nhóm + Amplify v6 (SRP)**, web gửi **ID token** lên API, **không dùng managed login**.

| Giá trị | |
| --- | --- |
| Region | `ap-southeast-1` (Singapore) |
| Account | `762948750428` |
| User pool ID | `ap-southeast-1_sVj4E2McQ` |
| App client | `lovespot-web`, ID `1r63o1p4v788v0i02kuq2lomkg` (SPA, không có client secret) |
| Staging | `https://18.138.17.19.sslip.io` |

Mở pool: **Console → Amazon Cognito → User pools → bấm pool `ap-southeast-1_sVj4E2McQ`**. Menu bên trái của pool có các nhóm
**Applications**, **User management**, **Authentication**, **Branding**, **Settings** (trên điện thoại bấm ☰ để mở menu).
Không có gì trong tài liệu này là bí mật: pool ID và client ID của SPA vốn được gửi xuống trình duyệt.

---

## A. App client `lovespot-web`

**Applications → App clients** → bấm `lovespot-web` → tab **App client information** → **Edit**.

### A1. Authentication flows

| Flow | Đặt | Lý do |
| --- | --- | --- |
| `ALLOW_USER_SRP_AUTH` (Sign in with secure remote password) | **Bật** | Amplify v6 `signIn` mặc định dùng SRP: mật khẩu không gửi qua mạng |
| `ALLOW_REFRESH_TOKEN_AUTH` (Get new user tokens from existing authenticated sessions) | **Bật** | Amplify tự lấy ID token mới bằng refresh token (nhớ đăng nhập 30 ngày) |
| `ALLOW_USER_PASSWORD_AUTH` (Sign in with username and password) | **Tắt** | Gửi mật khẩu thô tới Cognito; chỉ cần khi chuyển user từ hệ thống cũ, Lovespot không có |
| `ALLOW_ADMIN_USER_PASSWORD_AUTH` | **Tắt** | Đăng nhập bằng quyền IAM phía server; API không đăng nhập thay người dùng |
| `ALLOW_CUSTOM_AUTH` | **Tắt** | Chỉ dùng với Lambda trigger, Lovespot không có |
| `ALLOW_USER_AUTH` (Choice-based sign-in) | **Tắt** | Đăng nhập bằng mã email/passkey; form của nhóm không dùng |

Nếu có ô **Refresh token rotation**: để **tắt** (Amplify v6 tự làm mới token theo cách thường; bật sau nếu cần, sẽ kiểm tra lại).

### A2. Thời hạn token

| Mục | Giá trị | Ghi chú |
| --- | --- | --- |
| Authentication flow session duration | `3` phút | Thời gian giữa các bước đăng nhập (ví dụ bước đổi mật khẩu tạm) |
| Refresh token expiration | `30` ngày | Theo tài liệu kiến trúc: nhớ đăng nhập 30 ngày |
| Access token expiration | `60` phút | |
| ID token expiration | `60` phút | Token web gửi lên API; hết hạn thì Amplify tự làm mới |

ID token nằm trong `localStorage` (đã duyệt), nên thời hạn ngắn giúp giảm thiệt hại nếu bị lộ; khóa tài khoản vẫn có hiệu lực
ngay vì API đọc trạng thái từ bảng `users` ở mỗi request.

### A3. Các ô khác

| Mục | Đặt | Lý do |
| --- | --- | --- |
| **Prevent user existence errors** | **Enabled** (giữ nguyên nếu đã bật) | Đăng nhập, quên mật khẩu không cho biết email có tài khoản hay không (chống dò email). Web hiện thông báo chung "Email hoặc mật khẩu không đúng" |
| **Enable token revocation** | **Bật** | Đăng xuất thu hồi được refresh token |
| **Enable propagation of additional user context data** | Tắt | Chỉ dùng với gói Plus (threat protection) |

Bấm **Save changes**.

### A4. Attribute read and write permissions (tab **Attribute permissions**)

Không cần sửa. Họ tên, ngày sinh, giới tính lưu ở bảng `users` của Lovespot, không lưu ở Cognito; Cognito chỉ giữ `email`.

---

## B. Callback URL mẫu, scope `phone`, managed login domain

Trình tạo nhanh đặt sẵn đăng nhập kiểu OAuth (managed login) với callback `https://d84l1y8p4kdic.cloudfront.net`. Lovespot
đăng nhập bằng form của nhóm qua SRP, **không đi qua các URL này**. Nhưng **không để URL mẫu**: đó là địa chỉ CloudFront không phải
của nhóm; nếu ai đó mở trang managed login của pool và đăng nhập, Cognito sẽ gửi mã đăng nhập (authorization code) tới địa chỉ đó.

**Giữ domain, đổi URL về staging** (không xóa domain): BR-ACC-13 có đăng nhập bằng Google, Facebook; phần đó cần domain của pool
và callback về web. Domain không tốn phí, không dùng được để đăng nhập khi callback chỉ trỏ về web của nhóm.

1. **Applications → App clients → `lovespot-web`** → tab **Login pages** → **Edit** (mục *Managed login pages configuration*).
2. **Allowed callback URLs**: xóa `https://d84l1y8p4kdic.cloudfront.net`, thêm `https://18.138.17.19.sslip.io/auth/callback`.
3. **Allowed sign-out URLs**: xóa URL mẫu (nếu có), thêm `https://18.138.17.19.sslip.io/`.
4. **Identity providers**: chỉ `Cognito user pool` (Google, Facebook thêm sau).
5. **OAuth 2.0 grant types**: chỉ **Authorization code grant** (bỏ Implicit nếu có).
6. **OpenID Connect scopes**: giữ **`openid`**, **`email`**; **bỏ `phone`** (Lovespot không lấy số điện thoại từ Cognito; số điện thoại
   là tùy chọn, lưu ở bảng `users`). Không thêm `aws.cognito.signin.user.admin`.
7. **Save changes**.

Domain: **Branding → Domain** chỉ để xem, không sửa. Đổi máy staging (Elastic IP khác) thì sửa lại hai URL ở bước 2, 3.

---

## C. Mật khẩu, xác thực email, email mặc định

### C1. Chính sách mật khẩu: **Authentication → Authentication methods → Password policy → Edit**

| Mục | Giá trị |
| --- | --- |
| Password policy mode | **Custom** |
| Minimum length | `8` |
| Yêu cầu | số, chữ thường, chữ hoa, ký tự đặc biệt: **bật cả bốn** (mặc định của Cognito) |
| Prevent use of previous passwords | Bỏ trống (chỉ có ở gói Essentials trở lên; BR không yêu cầu) |
| Temporary passwords set by administrators expire in | `7` ngày (mật khẩu tạm gửi cho Staff, BR-ADM-13) |

Web kiểm tra cùng quy tắc trước khi gửi để báo lỗi tiếng Việt rõ ràng.

### C2. Đăng ký, xác thực email: **Authentication → Sign-up → Edit** (từng mục)

| Mục | Giá trị | Lý do |
| --- | --- | --- |
| Self-service sign-up | **Enabled** | Member, Shop tự đăng ký (BR-ACC-13) |
| Cognito-assisted verification and confirmation | **Allow Cognito to automatically send messages to verify and confirm** | |
| Attributes to verify | **Send email message, verify email address** | Đăng ký phải nhập mã 6 số gửi qua email mới đăng nhập được |
| Keep original attribute value active when an update is pending | **Bật**, chọn `email` | BR-ACC-20: đổi email chỉ có hiệu lực sau khi nhập mã gửi tới email mới; trước đó email cũ vẫn dùng để đăng nhập |
| Required attributes | chỉ `email` (không thêm được sau khi tạo pool, không cần thêm) | |

**Authentication → Sign-in**:

| Mục | Giá trị |
| --- | --- |
| Multi-factor authentication | **No MFA** (BR chưa yêu cầu; bật sau được) |
| User account recovery | **Enable self-service account recovery**, **Email only** |

BR-ACC-12 cho phép quên mật khẩu "qua email hoặc số điện thoại": staging chỉ dùng email (đủ điều kiện "hoặc"); qua số điện thoại cần
gửi SMS (tốn phí, phải đăng ký với AWS), để sau.

### C3. Email mặc định của Cognito: **Authentication → Email**

Giữ **Send email with Cognito** (đã duyệt cho staging), người gửi `no-reply@verificationemail.com`.

**Giới hạn: khoảng 50 email/ngày cho cả tài khoản AWS** (xem số hiện tại ở **Service Quotas → Amazon Cognito user pools →
"Email messages sent daily per account"**). Tính chung mọi email: mã xác thực khi đăng ký, gửi lại mã, quên mật khẩu, mật khẩu tạm
cho Staff, xác nhận đổi email. Ảnh hưởng tới staging:

- Đủ cho nhóm thử, **không đủ** nếu mời nhiều người dùng thử cùng ngày. Vượt giới hạn thì Cognito báo `LimitExceededException`,
  web hiện "Hệ thống tạm thời không gửi được email, thử lại sau"; người đã đăng ký vẫn đăng nhập bình thường.
- Email hay vào thư mục Spam/Quảng cáo: nhắc người thử kiểm tra ở đó.
- Không đổi được tên người gửi. Production chuyển sang Amazon SES (đã ghi trong kế hoạch).

**Message templates** (không bắt buộc): **Authentication → Message templates → Verification message → Edit**, kiểu **Code**, sửa
tiêu đề và nội dung sang tiếng Việt, giữ `{####}` (chỗ điền mã), ví dụ: tiêu đề `Mã xác thực Lovespot`, nội dung
`Mã xác thực Lovespot của bạn là {####}. Mã hết hạn sau 24 giờ.` Mẫu **Invitation message** (mật khẩu tạm cho Staff) để mặc định.

### C4. Không cần đổi

- **Settings → Deletion protection**: đã bật, giữ nguyên.
- **Settings → Feature plan**: trình tạo nhanh thường chọn **Essentials**. Lovespot chỉ dùng tính năng của gói **Lite** (mật khẩu,
  SRP, đăng nhập Google/Facebook sau này); cả hai gói đều có bậc miễn phí theo số người dùng hoạt động mỗi tháng, staging dùng rất ít.
  Giữ nguyên hoặc đổi sang Lite đều được; xem bảng giá Cognito nếu muốn chắc.

---

## D. Quyền cho role của máy EC2 `lovespot-staging-ec2`

API (trong container, lấy credential của role qua IMDSv2, hop limit 2 đã đặt) và script liên kết tài khoản trên máy gọi các API
quản trị của Cognito. Chỉ cấp đúng 5 thao tác, chỉ trên đúng user pool này:

| Thao tác | Ai dùng | Dùng khi |
| --- | --- | --- |
| `AdminCreateUser` | API, script | Admin tạo Staff: Cognito gửi mật khẩu tạm (BR-ADM-13); script tạo tài khoản cho Staff/Admin seed |
| `AdminDisableUser` | API | Admin vô hiệu Staff: khóa đăng nhập ở Cognito |
| `AdminEnableUser` | API | Admin mở lại Staff |
| `AdminDeleteUser` | API | Tự xóa tài khoản (BR-ACC-09); bù lại khi tạo Staff lỗi giữa chừng |
| `AdminGetUser` | script | Tìm `sub` của tài khoản Cognito đã có theo email để liên kết với dòng `users` |

Không cấp `cognito-idp:*`, `AdminSetUserPassword`, `AdminInitiateAuth`, `ListUsers`, `AdminUpdateUserAttributes`: Lovespot không đặt
mật khẩu thay người dùng, không đăng nhập thay, không sửa thuộc tính trên Cognito.

1. **IAM → Roles** → bấm `lovespot-staging-ec2` → **Add permissions → Create inline policy** → **JSON**.
2. Xóa nội dung mẫu, dán nguyên khối dưới (đã điền account và pool ID) → **Next**.
3. **Policy name**: `lovespot-staging-cognito-admin` → **Create policy**.

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "LovespotStagingCognitoAdmin",
      "Effect": "Allow",
      "Action": [
        "cognito-idp:AdminCreateUser",
        "cognito-idp:AdminGetUser",
        "cognito-idp:AdminDisableUser",
        "cognito-idp:AdminEnableUser",
        "cognito-idp:AdminDeleteUser"
      ],
      "Resource": "arn:aws:cognito-idp:ap-southeast-1:762948750428:userpool/ap-southeast-1_sVj4E2McQ"
    }
  ]
}
```

Kiểm tra: tab **Permissions** của role có `AmazonSSMManagedInstanceCore` và `lovespot-staging-cognito-admin`.

Lưu ý: quyền gắn vào role của **máy**, nên mọi tiến trình trên máy (kể cả container) đều dùng được 5 thao tác này trên pool staging.
Chấp nhận cho staging (một máy, chỉ nhóm truy cập); production tách quyền theo dịch vụ.

---

## E. Biến môi trường

### E1. API: thêm vào `.env.staging` trên máy EC2

> **Từ 23/11/2026** (staging chạy thật, `docs/deploy-staging.md` mục 12): compose staging cố định `Auth__Mode=Cognito`,
> `Identity__Admin=Cognito` và tắt Demo; chỉ cần ba biến `COGNITO_REGION`, `COGNITO_USER_POOL_ID`, `COGNITO_APP_CLIENT_ID` (bắt buộc).
> `AUTH_MODE`, `IDENTITY_ADMIN`, `AUTH_SIGNING_KEY`, `DEMO_ACCESS_CODE` không còn dùng. Phần dưới đây là cách bật Cognito lúc còn Demo.

Năm biến, không bí mật. **Chưa có các biến này thì staging chạy đăng nhập Demo như cũ**; thêm đủ 5 biến rồi deploy (hoặc khởi
động lại API) là bật Cognito:

| Biến | Giá trị | Compose dựng thành |
| --- | --- | --- |
| `AUTH_MODE` | `Cognito` | `Auth__Mode` |
| `IDENTITY_ADMIN` | `Cognito` | `Identity__Admin` (Admin tạo Staff ở Cognito) |
| `COGNITO_REGION` | `ap-southeast-1` | `Auth__Authority`, `Identity__Cognito__Region` |
| `COGNITO_USER_POOL_ID` | `ap-southeast-1_sVj4E2McQ` | `Auth__Authority`, `Identity__Cognito__UserPoolId` |
| `COGNITO_APP_CLIENT_ID` | `1r63o1p4v788v0i02kuq2lomkg` | `Auth__Audience` |

Không cần access key: SDK trong container tự lấy credential của role qua IMDSv2. Thiếu hoặc sai một biến (ví dụ có `AUTH_MODE` mà
không có `IDENTITY_ADMIN`) thì API từ chối khởi động, auto-deploy rollback về bản trước.

**Chỉ thêm sau khi đã làm xong A–D và F1.** Trên máy (EC2 Instance Connect hoặc Session Manager), user `ubuntu`:

```bash
cd ~/lovespot
grep -qE '^(AUTH_MODE|IDENTITY_ADMIN|COGNITO_)' .env.staging && echo "ĐÃ CÓ biến Cognito, sửa bằng nano thay vì thêm" || cat >> .env.staging <<'EOF'

# Cognito (deploy/cognito-setup.md)
AUTH_MODE=Cognito
IDENTITY_ADMIN=Cognito
COGNITO_REGION=ap-southeast-1
COGNITO_USER_POOL_ID=ap-southeast-1_sVj4E2McQ
COGNITO_APP_CLIENT_ID=1r63o1p4v788v0i02kuq2lomkg
EOF
chmod 600 .env.staging
grep -E '^(AUTH_MODE|IDENTITY_ADMIN|COGNITO_)' .env.staging   # in ra đúng 5 dòng
```

`AUTH_SIGNING_KEY`, `DEMO_ACCESS_CODE` giữ nguyên (Demo vẫn bật cho thanh toán, AI giả và dải banner; đăng nhập bằng mã truy cập
tự tắt khi `Auth:Mode=Cognito`). Tắt Cognito, quay lại Demo: xóa 5 dòng trên rồi deploy lại.

### E2. Web: không có biến build

Web **không** nhận pool ID, client ID lúc build. Khi mở trang, web gọi `GET /api/auth/config` (API trả về chế độ đăng nhập, region,
pool ID, client ID lấy từ chính các biến ở E1) rồi mới cấu hình Amplify. Nhờ vậy:

- Một image web dùng được cho mọi môi trường; đổi pool chỉ cần sửa `.env.staging` và khởi động lại API, không build lại web.
- Không có chỗ thứ hai phải giữ khớp với API (web và API luôn dùng cùng pool).

Chạy local (`npm run dev`) vẫn dùng API ở Development, chế độ đăng nhập Dev như hiện nay.

---

## F. Sau khi deploy bản có Cognito

Phần này dùng khi code Cognito đã xong (sẽ bổ sung chi tiết cùng code).

### F1. Cài AWS CLI trên máy (một lần, cho script liên kết tài khoản)

Trên máy EC2 (user `ubuntu`):

```bash
sudo snap install aws-cli --classic
aws --version                                  # aws-cli/2.x
aws sts get-caller-identity                    # "Arn" có assumed-role/lovespot-staging-ec2/... (credential của role, không có access key)
```

Không chạy `aws configure`, không tạo access key: CLI tự lấy credential của role `lovespot-staging-ec2` qua IMDSv2; script tự truyền
`--region ap-southeast-1`.

### F2. Liên kết và thử

1. Liên kết Staff/Admin seed (và tài khoản demo nào muốn giữ): `bash ~/lovespot/scripts/link-cognito-user.sh <email>` tìm dòng
   `users` có email đó, tìm tài khoản Cognito theo email (chưa có thì tạo, Cognito gửi mật khẩu tạm qua email), rồi ghi
   `cognito_sub`; nhật ký ghi người thực hiện `import`. Email seed phải là email thật nhận được thư (đổi email của dòng seed trước
   nếu cần). Chạy lại không đổi gì; `sub` đã gắn tài khoản khác thì dừng. Tài khoản không liên kết thì không đăng nhập được bằng
   Cognito (muốn dùng thì đăng ký bằng email thật). Test của script: `bash deploy/tests/link-cognito-user.test.sh` (máy dev).
2. Thử: đăng ký bằng email thật → nhận mã → xác nhận → hoàn tất hồ sơ; đăng xuất, đăng nhập lại; quên mật khẩu; Admin tạo Staff →
   Staff nhận mật khẩu tạm → đổi mật khẩu ở lần đầu.

---

## Lỗi thường gặp

| Hiện tượng | Nguyên nhân, cách sửa |
| --- | --- |
| Đăng ký báo "không gửi được email" (`LimitExceededException`) | Hết hạn mức email mặc định trong ngày (C3); chờ sang ngày (giờ UTC) |
| Không thấy email mã xác thực | Xem thư mục Spam; người gửi `no-reply@verificationemail.com` |
| Đăng nhập báo sai dù mật khẩu đúng | Tài khoản chưa xác nhận email (web chuyển sang bước nhập mã) hoặc bị vô hiệu ở Cognito |
| Admin tạo Staff báo lỗi quyền (`AccessDeniedException ... cognito-idp:AdminCreateUser`) | Chưa tạo inline policy D, hoặc sai pool ID/account trong `Resource` |
| API báo không lấy được credential (`Unable to get IAM security credentials`) | Role chưa gắn vào máy, hoặc IMDS hop limit còn 1 (`deploy/aws-setup.md` C2, C4) |
| API trả 401 với token mới đăng nhập | `COGNITO_USER_POOL_ID`/`COGNITO_APP_CLIENT_ID` trong `.env.staging` sai, hoặc web lấy token của pool khác |
