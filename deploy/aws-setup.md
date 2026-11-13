# Cấu hình AWS cho auto-deploy staging (làm trên Console, được trên điện thoại)

Kết quả: GitHub Actions deploy lên máy EC2 staging qua **SSM Run Command**, xác thực bằng **OIDC**. Không có SSH key, không có
access key nào lưu trong GitHub. Cách workflow chạy, rollback: [docs/deploy-staging.md](../docs/deploy-staging.md) mục 6.

> **Trước khi bắt đầu, lấy hai giá trị và thay vào mọi chỗ ghi `<ACCOUNT_ID>`, `<INSTANCE_ID>` bên dưới**
>
> | Giá trị | Lấy ở đâu | Dạng | Dùng ở bước |
> | --- | --- | --- | --- |
> | `<ACCOUNT_ID>` | Console → bấm tên tài khoản ở góc trên bên phải → dòng **Account ID** (bỏ dấu `-`) | 12 chữ số, ví dụ `123456789012` | B2, B3, F |
> | `<INSTANCE_ID>` | **EC2 → Instances** → máy staging → cột **Instance ID** | `i-` + 17 ký tự, ví dụ `i-0abc123def4567890` | B3, F |
>
> Region luôn là **Asia Pacific (Singapore) ap-southeast-1** (chọn ở góc trên bên phải, trước mỗi phần EC2 và Systems Manager).
> **Không tạo access key** ở bất kỳ bước nào.

Thứ tự: A → B → C → D → E → F → G → H. Đặt biến GitHub (F) **sau cùng** vì đặt xong là workflow bắt đầu chạy khi push.

---

## A. OIDC provider của GitHub

1. Console → tìm **IAM** → menu (☰) → **Identity providers** → **Add provider**.
2. **Provider type**: chọn **OpenID Connect**.
3. **Provider URL**: `https://token.actions.githubusercontent.com`
4. **Audience**: `sts.amazonaws.com`
5. Bấm **Add provider**.

Đã có provider `token.actions.githubusercontent.com` thì bỏ qua bước A (mỗi tài khoản chỉ cần một).

---

## B. Role cho GitHub: `lovespot-github-deploy-staging`

### B1. Tạo role

1. **IAM → Roles → Create role**.
2. **Trusted entity type**: **Web identity**.
3. **Identity provider**: `token.actions.githubusercontent.com`. **Audience**: `sts.amazonaws.com`.
4. Nếu có các ô GitHub: **GitHub organization** `LoveSpot-AWS`, **GitHub repository** `LoveSpot`, **GitHub branch** `main`
   (không có các ô này cũng được, bước B2 dán lại trust policy đầy đủ). Bấm **Next**.
5. Màn hình **Add permissions**: không chọn gì, bấm **Next**.
6. **Role name**: `lovespot-github-deploy-staging`. Bấm **Create role**.

### B2. Trust policy (chỉ nhánh main của đúng repo)

1. **IAM → Roles** → bấm `lovespot-github-deploy-staging` → tab **Trust relationships** → **Edit trust policy**.
2. Xóa hết nội dung cũ, dán khối dưới (đã thay `<ACCOUNT_ID>`), bấm **Update policy**.

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "GitHubActionsMainBranchOnly",
      "Effect": "Allow",
      "Principal": {
        "Federated": "arn:aws:iam::<ACCOUNT_ID>:oidc-provider/token.actions.githubusercontent.com"
      },
      "Action": "sts:AssumeRoleWithWebIdentity",
      "Condition": {
        "StringEquals": {
          "token.actions.githubusercontent.com:aud": "sts.amazonaws.com",
          "token.actions.githubusercontent.com:sub": "repo:LoveSpot-AWS@355210741/LoveSpot@1444766730:ref:refs/heads/main"
        }
      }
    }
  ]
}
```

GitHub gửi `sub` dạng **có ID** (immutable subject): `repo:<tổ chức>@<ID tổ chức>/<repo>@<ID repo>:ref:refs/heads/main`,
ở đây ID tổ chức `LoveSpot-AWS` là `355210741`, ID repo `LoveSpot` là `1444766730`. Dạng cũ không có ID
(`repo:LoveSpot-AWS/LoveSpot:ref:refs/heads/main`) **không khớp**, AWS báo `Not authorized to perform sts:AssumeRoleWithWebIdentity`.

- Dạng có ID an toàn hơn: ai đó xóa rồi tạo lại tổ chức hoặc repo cùng tên thì ID khác, token của họ không dùng được role này.
- **Chuyển repo sang tổ chức khác** thì ID tổ chức (và tên) đổi: phải sửa lại `sub` trong trust policy, nếu không auto-deploy bị từ chối.
- Không chắc `sub` thật là gì: xem CloudTrail (bảng lỗi ở G3).

`sub` theo nhánh chạy được với mọi gói GitHub; workflow không dùng GitHub Environment (có Environment thì `sub` đổi dạng và AWS từ chối).
Cả ba trigger (push lên main, `workflow_run`, Run workflow trên main) đều cho `sub` của nhánh main; chạy workflow trên nhánh khác thì AWS từ chối.

### B3. Quyền: chỉ gửi đúng document tới đúng máy

1. Vẫn ở role đó → tab **Permissions** → **Add permissions** → **Create inline policy**.
2. Chọn **JSON**, xóa nội dung cũ, dán khối dưới (đã thay `<ACCOUNT_ID>` hai chỗ và `<INSTANCE_ID>`), bấm **Next**.
3. **Policy name**: `lovespot-deploy-staging-ssm`. Bấm **Create policy**.

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "SendOnlyDeployDocument",
      "Effect": "Allow",
      "Action": "ssm:SendCommand",
      "Resource": "arn:aws:ssm:ap-southeast-1:<ACCOUNT_ID>:document/Lovespot-DeployStaging"
    },
    {
      "Sid": "SendOnlyToStagingInstance",
      "Effect": "Allow",
      "Action": "ssm:SendCommand",
      "Resource": "arn:aws:ec2:ap-southeast-1:<ACCOUNT_ID>:instance/<INSTANCE_ID>"
    },
    {
      "Sid": "ReadCommandResult",
      "Effect": "Allow",
      "Action": [
        "ssm:GetCommandInvocation",
        "ssm:ListCommandInvocations"
      ],
      "Resource": "*"
    }
  ]
}
```

`SendCommand` cần quyền trên **cả** document và máy, nên hai dòng đầu đi cùng nhau: role không chạy được document khác (ví dụ
`AWS-RunShellScript` để chạy lệnh tùy ý) và không gửi được tới máy khác. Hai quyền đọc kết quả không giới hạn theo tài nguyên được
(AWS không hỗ trợ), chỉ đọc kết quả lệnh. Không có quyền EC2, IAM, Session Manager nào khác.

### B4. Thời hạn phiên 1 giờ

1. Role → phần **Summary** → **Edit**.
2. **Maximum session duration**: **1 hour**. Bấm **Save changes**.

Chép lại **ARN** của role (ở Summary, dạng `arn:aws:iam::<ACCOUNT_ID>:role/lovespot-github-deploy-staging`) để dùng ở bước F.

---

## C. Role của máy EC2: `lovespot-staging-ec2`

### C1. Tạo role (bỏ qua nếu đã có)

1. **IAM → Roles → Create role**.
2. **Trusted entity type**: **AWS service**. **Use case**: **EC2** (dòng "EC2", không phải các dòng EC2 khác). **Next**.
3. Ô tìm kiếm: gõ `AmazonSSMManagedInstanceCore`, tick nó. **Next**.
4. **Role name**: `lovespot-staging-ec2`. **Create role**.

Role đã có sẵn: bấm vào role → **Add permissions** → **Attach policies** → tìm `AmazonSSMManagedInstanceCore` → tick → **Add permissions**.

Gắn Cognito thì thêm inline policy `lovespot-staging-cognito-admin` (5 thao tác `cognito-idp:Admin*`, đúng một user pool) vào chính role này: [deploy/cognito-setup.md](cognito-setup.md) mục D.

### C2. Gắn role vào máy

1. **EC2 → Instances** → tick máy staging → **Actions → Security → Modify IAM role**.
2. Chọn `lovespot-staging-ec2` → **Update IAM role**.

Máy đã có role khác: không đổi role, thêm `AmazonSSMManagedInstanceCore` vào role đang gắn (như C1, dòng "Role đã có sẵn").

### C3. Tag cho máy

1. Máy staging → tab **Tags** → **Manage tags** → **Add new tag**.
2. `Project` = `lovespot`; thêm dòng `Env` = `staging`. **Save**.

### C4. Kiểm tra metadata: IMDSv2, hop limit 2

1. Máy staging → **Actions → Instance settings → Modify instance metadata options**.
2. **Instance metadata service**: Enable. **IMDSv2**: **Required**. **Metadata response hop limit**: **2**. **Save**.

Hop limit 2 để container (API sau này gọi Cognito) lấy được credential của role; 1 thì chỉ máy lấy được. Không ảnh hưởng SSM Agent.

---

## D. Kiểm tra SSM Agent

Trên máy staging (SSH, hoặc **EC2 → Connect → EC2 Instance Connect**):

```bash
sudo snap services amazon-ssm-agent          # amazon-ssm-agent.amazon-ssm-agent  enabled  active
sudo snap restart amazon-ssm-agent           # để agent nhận ngay role vừa gắn ở C2
sleep 20; sudo snap logs -n 20 amazon-ssm-agent | grep -iE "registered|error" || true
```

Trên Console: **Systems Manager → Fleet Manager** (menu Node tools / Node management) → máy staging phải có
**SSM Agent ping status: Online**. Có thể mất vài phút sau C2.

Không thấy máy hoặc không Online:

| Nguyên nhân | Sửa |
| --- | --- |
| Role chưa có `AmazonSSMManagedInstanceCore` hoặc chưa gắn vào máy | Làm lại C1, C2 rồi `sudo snap restart amazon-ssm-agent` |
| Agent không chạy | `sudo snap start amazon-ssm-agent` |
| Máy không ra được internet cổng 443 | Security group, phần **Outbound**: phải cho phép HTTPS (mặc định là All traffic) |

Systems Manager có thể mời bật "Quick Setup" hay "Default Host Management": không cần, bỏ qua.

---

## E. Tạo SSM document `Lovespot-DeployStaging`

1. Trên điện thoại mở file trong GitHub: repo → `deploy/ssm-deploy-staging.yml` → nút **Raw** → chọn tất cả, sao chép.
2. Console: **Systems Manager → Documents** (menu Change management tools / Shared resources) → **Create document → Command or Session**.
3. **Name**: `Lovespot-DeployStaging` (đúng chữ hoa, thường; workflow và policy B3 dùng tên này).
4. **Target type**: để trống (hoặc `/AWS::EC2::Instance`). **Document type**: **Command**.
5. **Content**: chọn **YAML**, xóa nội dung mẫu, dán file vừa chép. **Create document**.

Kiểm tra: **Documents → Owned by me** → bấm `Lovespot-DeployStaging` → tab **Parameters** có `sha` với pattern `^[0-9a-f]{40}$`.

**Khi file `deploy/ssm-deploy-staging.yml` trong repo đổi**: document trên AWS **không tự đổi**.

1. Mở file trên GitHub → **Raw** → chọn tất cả, sao chép (lấy bản của nhánh `main`).
2. **Systems Manager → Documents → Owned by me** → bấm `Lovespot-DeployStaging`.
3. **Actions → Create new version** → định dạng **YAML** → xóa hết nội dung cũ, dán nội dung mới → **Create new version**.
4. Tab **Versions** → chọn phiên bản vừa tạo (số lớn nhất) → **Set default version**. Workflow luôn chạy phiên bản **mặc định**;
   quên bước này thì máy vẫn chạy phiên bản cũ.
5. Kiểm tra: tab **Details** (hoặc **Content**) của phiên bản mặc định có nội dung mới (ví dụ tìm `backup_db`).

---

## F. Biến của repo trên GitHub

Cần quyền Admin của repo. Trên điện thoại nên bật "Desktop site" của trình duyệt.

1. GitHub → repo `LoveSpot-AWS/LoveSpot` → **Settings** → **Secrets and variables** → **Actions** → tab **Variables**.
2. **New repository variable**, tạo lần lượt 4 biến (không có dấu cách, không có `/` cuối):

| Name | Value |
| --- | --- |
| `AWS_REGION` | `ap-southeast-1` |
| `STAGING_INSTANCE_ID` | `<INSTANCE_ID>` |
| `STAGING_URL` | `https://18.138.17.19.sslip.io` |
| `AWS_ROLE_ARN` | `arn:aws:iam::<ACCOUNT_ID>:role/lovespot-github-deploy-staging` |

Đặt `AWS_ROLE_ARN` **cuối cùng**: chưa có biến này thì workflow tự bỏ qua; có rồi thì mỗi lần push lên `main` (trừ chỉ đổi tài liệu) là deploy.
Đây là **Variables**, không phải Secrets: không có giá trị bí mật nào (ARN, ID máy không cho phép làm gì nếu không có token OIDC của repo).
Không tạo biến `DEPLOY_AFTER_CI` lúc này (chỉ bật sau khi có CI ở phần C).

---

## G. Deploy đầu tiên

### G1. Chuẩn bị trên máy (một lần)

```bash
cd ~/lovespot
git status --short          # phải trống (không có file bị sửa tay); có thì xem `git diff` rồi xử lý trước
git fetch origin            # deploy key còn dùng được
docker compose ls           # có project lovespot-staging đang chạy (bước sao lưu tìm container db theo tên project này)
```

Máy đang chạy bản dựng tay (theo docs/deploy-staging.md mục 4) hoặc bản dựng bằng compose cũ, trước khi có tag theo SHA
(image `lovespot-staging-<service>:latest`), đều deploy được, không cần tag lại image. Lần deploy đầu lỗi sau bước Up thì
máy rollback về đúng bản đó (dùng image cũ nếu còn, không thì build lại từ commit cũ).

### G2. Chạy

1. GitHub → repo → **Actions** → bên trái chọn **Deploy staging** → **Run workflow**.
2. **Use workflow from**: `Branch: main`. Ô **sha**: để trống (commit mới nhất của main). **skip_tests**: không tick.
3. Bấm **Run workflow**. Một lần chạy mất khoảng 10–20 phút (build/test trên GitHub, rồi build image trên máy).

### G3. Đọc kết quả

Bấm vào lần chạy. Bốn job phải xanh theo thứ tự:

| Job | Ý nghĩa |
| --- | --- |
| Chọn commit | SHA được deploy (xem Summary) |
| Build và unit test | Backend build, unit test, web build |
| Deploy qua SSM | Gửi lệnh tới máy, chờ, in nhật ký của máy |
| Kiểm tra sau deploy | `/health` = Healthy, `/api/packages` = 200 |

Bấm job **Deploy qua SSM** → bước **Gửi lệnh deploy và chờ kết quả**. Nhật ký của máy có dạng:

```text
== 03:12:01 Đang chạy: commit 1a2b3c4d5e6f, DEPLOY_SHA (chưa có: image manual hoặc bản dựng bằng compose cũ). Deploy: <sha>
== 03:12:01 Sao lưu database
Đã cài cron sao lưu: 0 20 * * * /bin/bash /home/ubuntu/bin/lovespot-backup.sh daily >> /home/ubuntu/backups/backup.log 2>&1
2026-11-13T03:12:03Z OK lovespot-20261113T031201Z-predeploy.dump 48K
== 03:12:03 Checkout <sha>
== 03:12:04 Build image tag <sha>
== 03:19:40 Up (migrate chạy trước api)
== 03:19:58 Chờ api, web healthy
...
RAM cao nhất: 3410/3820 MB (available thấp nhất 280 MB); swap cao nhất: 900/2047 MB
== 03:20:31 XONG: staging chạy <sha>
```

**Số liệu RAM/swap** (đo mỗi 2 giây suốt lần deploy, máy 3820 MB RAM + 2047 MB swap):

| Chỉ số | Ý nghĩa | Ổn | Cần báo lại |
| --- | --- | --- | --- |
| `available thấp nhất` | RAM còn dùng được lúc căng nhất (tính cả cache có thể giải phóng) | trên 500 MB | dưới 300 MB |
| `swap cao nhất` | Phần tràn sang ổ đĩa (chậm) | dưới 500 MB | trên 1024 MB |
| `RAM cao nhất` | RAM đã dùng lúc cao nhất | để tham khảo | |

Có dòng **CẢNH BÁO: RAM gần hết khi build** thì chép nguyên dòng `RAM cao nhất…` gửi lại nhóm; **không tự đổi loại máy**.

**Thất bại**: dòng `LỖI: …` cho biết bước nào. Lỗi trước bước Up thì bản cũ vẫn chạy, không đổi gì; lỗi từ bước Up trở đi thì máy
**tự rollback** (dòng `ROLLBACK về …`, `Rollback xong`). Lỗi thường gặp:

| Thông báo | Nguyên nhân, cách sửa |
| --- | --- |
| `Not authorized to perform sts:AssumeRoleWithWebIdentity` | `sub` trong trust policy (B2) khác `sub` thật. Xem `sub` thật: **CloudTrail → Event history** → lọc **Event name** = `AssumeRoleWithWebIdentity` → mở sự kiện lỗi, trường `userName` chính là `sub` GitHub gửi. So từng ký tự với B2 (ID tổ chức/repo, chữ hoa/thường, nhánh `main`), kiểm tra cả `<ACCOUNT_ID>` trong `Federated` |
| `AccessDeniedException ... ssm:SendCommand` | Policy B3 sai `<ACCOUNT_ID>`, `<INSTANCE_ID>` hoặc tên document |
| `InvalidInstanceId` | Máy chưa Online trong Fleet Manager (D), hoặc `STAGING_INSTANCE_ID` sai |
| `InvalidDocument` | Chưa tạo document E, hoặc tên khác `Lovespot-DeployStaging`, hoặc khác region |
| `có file trong repo bị sửa tay` | Làm G1 rồi chạy lại |
| `LỖI: sao lưu thất bại, dừng deploy` | Dòng ngay trên cho biết lý do. `không thấy container db`: `docker compose ls` phải có `lovespot-staging`. `bash: scripts/backup-staging.sh: No such file`: document trên AWS còn phiên bản cũ, làm lại mục E (Create new version, **Set default version**) |
| `LỖI: không ghi được /home/ubuntu/bin/lovespot-backup.sh hoặc không cài được cron` | `ls -ld ~/bin` phải thuộc `ubuntu`, quyền `drwx------`; `crontab -l` chạy được bằng user `ubuntu` |
| `thiếu biến trong .env.staging: …` | Thêm biến (docs/deploy-staging.md mục 5) rồi chạy lại |

Nhật ký đầy đủ trên máy: `ls -t ~/deploy-logs | head -3`, rồi `less ~/deploy-logs/<tên file>`. Lịch sử lệnh trên AWS:
**Systems Manager → Run Command → Command history**.

Sau lần đầu thành công, kiểm tra trên máy:

```bash
cd ~/lovespot
grep '^DEPLOY_SHA=' .env.staging                               # SHA vừa deploy
docker image ls 'lovespot-staging-*'                           # image tag theo SHA
docker compose -f docker-compose.staging.yml --env-file .env.staging ps
```

---

## H. Sao lưu hằng ngày (tự cài, chỉ cần kiểm tra)

**Không cần cài tay.** Mỗi lần deploy, document ghi script sao lưu ra **`/home/ubuntu/bin/lovespot-backup.sh`** (ngoài repo, chủ
`ubuntu`, quyền 700) và tự cài cron 20:00 UTC (03:00 giờ Việt Nam) gọi file đó. Sao lưu trước mỗi lần deploy cũng gọi chính file đó.
Script nằm ngoài repo nên rollback về commit cũ không làm hỏng cron. Đã có dòng cron cũ trỏ vào `~/lovespot/scripts/backup-staging.sh`
(cách cài tay trước đây) thì document thay bằng dòng mới; chạy lại không tạo dòng trùng; các dòng cron khác giữ nguyên.

Script do document ghi lại mỗi lần deploy: **không sửa tay** `~/bin/lovespot-backup.sh` (lần deploy sau ghi đè). Muốn đổi thì sửa
`deploy/ssm-deploy-staging.yml`, chạy `bash deploy/tests/ssm-deploy-staging.test.sh`, rồi tạo phiên bản mới của document (mục E).

Kiểm tra sau lần deploy đầu tiên (user `ubuntu`, không dùng `sudo`):

```bash
crontab -l                                   # đúng MỘT dòng: 0 20 * * * /bin/bash /home/ubuntu/bin/lovespot-backup.sh daily >> ...
ls -l ~/bin/lovespot-backup.sh               # -rwx------ ubuntu
~/bin/lovespot-backup.sh manual              # chạy thử ngay: dòng "... OK lovespot-...-manual.dump"
ls -l ~/backups                              # drwx------ ; các file .dump -rw-------
tail -3 ~/backups/backup.log                 # sáng hôm sau: dòng "OK lovespot-...-daily.dump"
```

Giữ 7 bản mới nhất ở `/home/ubuntu/backups` (tính chung bản hằng ngày, bản trước mỗi lần deploy, bản chạy tay). Bản sao lưu nằm
**cùng ổ EBS** với database: không chống mất máy; chép lên S3 làm sau.

---

## Gỡ (khi không dùng nữa)

Xóa biến `AWS_ROLE_ARN` trên GitHub (workflow tự bỏ qua) → xóa role `lovespot-github-deploy-staging` → xóa document
`Lovespot-DeployStaging`. Giữ OIDC provider nếu repo khác còn dùng.
