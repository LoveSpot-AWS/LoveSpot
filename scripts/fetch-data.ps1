# Tải dữ liệu quán cào và review từ bucket S3 riêng tư về máy (không có trong git, quyết định 17/11/2026). Giống scripts/fetch-data.sh:
#   s3://<bucket>/ai-service/venues_master.csv        -> AI_service/data/venues_master.csv
#   s3://<bucket>/ai-service/reviews.csv              -> AI_service/data/reviews.csv
#   s3://<bucket>/import/places_seed_valid_3030.csv   -> data/import/places_seed_valid_3030.csv
# Chạy từ gốc repo: powershell -ExecutionPolicy Bypass -File scripts/fetch-data.ps1
# Biến (môi trường hoặc file .env ở gốc repo): LOVESPOT_DATA_BUCKET (bắt buộc), AWS_PROFILE (tùy chọn). Đăng nhập AWS bằng tài khoản
# của chính người chạy (aws configure hoặc aws sso login); script không nhận khóa.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Fail([string]$message) { Write-Host "LỖI: $message" -ForegroundColor Red; exit 1 }

function EnvValue([string]$name) {
    $file = Join-Path $root '.env'
    if (-not (Test-Path $file)) { return '' }
    $line = Get-Content $file -Encoding UTF8 | Where-Object { $_ -match "^$name=" } | Select-Object -Last 1
    if ($line) { return $line.Substring($name.Length + 1).Trim() } else { return '' }
}

$bucket = if ($env:LOVESPOT_DATA_BUCKET) { $env:LOVESPOT_DATA_BUCKET } else { EnvValue 'LOVESPOT_DATA_BUCKET' }
$awsProfile = if ($env:AWS_PROFILE) { $env:AWS_PROFILE } else { EnvValue 'AWS_PROFILE' }
if ($awsProfile) { $env:AWS_PROFILE = $awsProfile } else { Remove-Item Env:AWS_PROFILE -ErrorAction SilentlyContinue }

if (-not $bucket) { Fail 'chưa đặt LOVESPOT_DATA_BUCKET (biến môi trường hoặc file .env, xem .env.example). Bucket chưa tạo thì hỏi chủ dự án.' }
if (-not (Get-Command aws -ErrorAction SilentlyContinue)) {
    Fail 'chưa cài AWS CLI v2 (https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html).'
}

# PowerShell 5.1 coi dòng stderr của lệnh ngoài là lỗi chặn khi ErrorActionPreference = Stop: tạm hạ xuống khi gọi aws.
$ErrorActionPreference = 'Continue'
$err = & aws s3api head-bucket --bucket $bucket 2>&1 | Out-String
$headExit = $LASTEXITCODE
if ($headExit -ne 0) {
    if ($err -match '404|NotFound|NoSuchBucket') { Fail "bucket `"$bucket`" không tồn tại (chưa tạo hoặc sai tên)." }
    if ($err -match '403|Forbidden|AccessDenied') { Fail "tài khoản AWS hiện tại không có quyền đọc bucket `"$bucket`" (kiểm tra AWS_PROFILE, quyền s3:ListBucket, s3:GetObject)." }
    if ($err -match 'credentials|Unable to locate|expired|Token') { Fail 'chưa đăng nhập AWS hoặc phiên đã hết hạn: chạy aws configure hoặc aws sso login.' }
    Fail "không kiểm tra được bucket `"$bucket`": $err"
}

function Fetch([string]$key, [string]$target) {
    $path = Join-Path $root $target
    New-Item -ItemType Directory -Force (Split-Path -Parent $path) | Out-Null
    & aws s3 cp --only-show-errors "s3://$bucket/$key" $path
    if ($LASTEXITCODE -ne 0) { Fail "không tải được s3://$bucket/$key (thiếu file trong bucket?)." }
    $lines = (Get-Content $path -Encoding UTF8 | Measure-Object -Line).Lines
    Write-Host "Đã tải $target ($lines dòng)"
}

Fetch 'ai-service/venues_master.csv' 'AI_service/data/venues_master.csv'
Fetch 'ai-service/reviews.csv' 'AI_service/data/reviews.csv'
Fetch 'import/places_seed_valid_3030.csv' 'data/import/places_seed_valid_3030.csv'
Write-Host 'Xong. Các file này nằm trong .gitignore, không commit.'
