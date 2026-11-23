# Tải bộ dữ liệu quán, review (không có trong git, quyết định 17/11/2026) vào data/ theo data/manifest.json. Giống fetch-data.sh.
# Chạy từ gốc repo: powershell -ExecutionPolicy Bypass -File scripts/fetch-data.ps1
# Nguồn (biến môi trường hoặc file .env ở gốc repo; có cả hai thì dùng URL):
#   LOVESPOT_DATA_URL     link tải thẳng file zip: https (link chia sẻ, presigned URL của S3) hoặc file:///... (thư mục dùng chung)
#   LOVESPOT_DATA_BUCKET  bucket S3 riêng tư: lấy s3://<bucket>/<tên zip trong manifest> bằng AWS CLI (AWS_PROFILE nếu cần)
# Các bước: tải zip → kiểm sha256 của zip → chỉ giải nén các file có trong manifest → kiểm sha256 từng file → chép vào data/.
# Sai ở bước nào thì dừng, không ghi gì vào data/. data/ đã có đủ file đúng sha256 thì bỏ qua.
# Mã thoát: 0 xong hoặc đã có, 1 lỗi.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dataDir = Join-Path $root 'data'

class FetchError : System.Exception { FetchError([string]$m) : base($m) {} }
function Fail([string]$message) { throw [FetchError]::new($message) }
function Sha([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }

function EnvValue([string]$name) {
    $v = [Environment]::GetEnvironmentVariable($name)
    if ($v) { return $v.Trim() }
    $file = Join-Path $root '.env'
    if (-not (Test-Path -LiteralPath $file)) { return '' }
    $line = Get-Content -LiteralPath $file -Encoding UTF8 | Where-Object { $_ -match "^$name=" } | Select-Object -Last 1
    if ($line) { return $line.Substring($name.Length + 1).Trim() } else { return '' }
}

# Chỉ in tên máy chủ: presigned URL chứa chữ ký, không in ra màn hình hay nhật ký.
function Describe([string]$url) {
    try { $u = [Uri]$url; if ($u.IsFile) { 'file cục bộ' } else { "$($u.Scheme)://$($u.Host)/..." } } catch { 'link không hợp lệ' }
}

function Download([string]$url, [string]$target) {
    $where = Describe $url
    Write-Host "Tải dữ liệu từ $where"
    try { $uri = [Uri]$url } catch { Fail "LOVESPOT_DATA_URL không phải URL hợp lệ." }
    if ($uri.IsFile) {
        if (-not (Test-Path -LiteralPath $uri.LocalPath -PathType Leaf)) { Fail "không tải được từ LOVESPOT_DATA_URL ($where): không có file." }
        Copy-Item -LiteralPath $uri.LocalPath $target
        return
    }
    if ($uri.Scheme -ne 'https' -and $uri.Scheme -ne 'http') { Fail "LOVESPOT_DATA_URL chỉ nhận https://, http:// hoặc file:///." }
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
        $ProgressPreference = 'SilentlyContinue'
        Invoke-WebRequest -Uri $url -OutFile $target -UseBasicParsing -TimeoutSec 600
    } catch {
        $status = $_.Exception.Response.StatusCode.value__
        $why = if ($status) { "HTTP $status" } else { $_.Exception.Message }
        Fail "không tải được từ LOVESPOT_DATA_URL ($where): $why. Link sai hoặc đã hết hạn (presigned URL có hạn dùng)?"
    }
}

function DownloadS3([string]$bucket, [string]$key, [string]$target) {
    if (-not (Get-Command aws -ErrorAction SilentlyContinue)) {
        Fail 'chưa cài AWS CLI v2 (https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html), hoặc dùng LOVESPOT_DATA_URL.'
    }
    $awsProfile = EnvValue 'AWS_PROFILE'
    if ($awsProfile) { $env:AWS_PROFILE = $awsProfile }
    Write-Host "Tải s3://$bucket/$key"
    # PowerShell 5.1 coi dòng stderr của lệnh ngoài là lỗi chặn khi ErrorActionPreference = Stop: tạm hạ xuống khi gọi aws.
    $ErrorActionPreference = 'Continue'
    $err = & aws s3 cp --only-show-errors "s3://$bucket/$key" $target 2>&1 | Out-String
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($code -eq 0) { return }
    if ($err -match 'NoSuchBucket') { Fail "bucket `"$bucket`" không tồn tại (chưa tạo hoặc sai tên)." }
    if ($err -match '404|Not Found|NoSuchKey') { Fail "không có s3://$bucket/$key (chưa tải zip $key lên bucket?)." }
    if ($err -match '403|Forbidden|AccessDenied') { Fail "tài khoản AWS hiện tại không có quyền đọc s3://$bucket/$key (kiểm tra AWS_PROFILE, quyền s3:GetObject)." }
    if ($err -match 'credentials|Unable to locate|expired|Token') { Fail 'chưa đăng nhập AWS hoặc phiên đã hết hạn: chạy aws configure hoặc aws sso login.' }
    Fail "không tải được s3://$bucket/${key}: $($err.Trim())"
}

$tmp = $null
try {
    $manifestPath = Join-Path $dataDir 'manifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath)) { Fail 'không thấy data/manifest.json (lấy code mới nhất của repo).' }
    try { $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json } catch { Fail 'data/manifest.json không phải JSON hợp lệ.' }
    if (-not $manifest.version -or -not $manifest.zip.name -or -not $manifest.zip.sha256 -or -not $manifest.files) {
        Fail 'data/manifest.json thiếu version, zip.name, zip.sha256 hoặc files.'
    }
    foreach ($f in $manifest.files) {
        if ($f.path -match '(^|[\\/])\.\.([\\/]|$)' -or [IO.Path]::IsPathRooted($f.path)) { Fail "đường dẫn không hợp lệ trong manifest: $($f.path)" }
    }

    $missing = @($manifest.files | Where-Object {
        $p = Join-Path $dataDir $_.path
        -not (Test-Path -LiteralPath $p -PathType Leaf) -or (Sha $p) -ne $_.sha256.ToLowerInvariant()
    })
    if ($missing.Count -eq 0) {
        Write-Host "Dữ liệu $($manifest.version) đã có trong data/ và đúng sha256, bỏ qua."
        exit 0
    }

    $url = EnvValue 'LOVESPOT_DATA_URL'
    $bucket = EnvValue 'LOVESPOT_DATA_BUCKET'
    if (-not $url -and -not $bucket) {
        Fail ('chưa đặt LOVESPOT_DATA_URL (link tải zip, không cần AWS) hoặc LOVESPOT_DATA_BUCKET (bucket S3, cần AWS CLI). ' +
            'Đặt trong biến môi trường hoặc file .env (xem .env.example); hỏi người giữ dữ liệu để lấy link.')
    }

    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("lovespot-data-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $tmp | Out-Null
    $zipPath = Join-Path $tmp $manifest.zip.name
    if ($url) { Download $url $zipPath } else { DownloadS3 $bucket $manifest.zip.name $zipPath }

    $actual = Sha $zipPath
    if ($actual -ne $manifest.zip.sha256.ToLowerInvariant()) {
        Fail ("sha256 của $($manifest.zip.name) không khớp manifest (mong đợi $($manifest.zip.sha256), nhận $actual). " +
            'File tải về bị hỏng, khác phiên bản hoặc link trỏ tới file khác; không giải nén gì.')
    }

    # Chỉ lấy các file có trong manifest (bỏ qua mục khác trong zip, tránh ghi ra ngoài thư mục).
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $staging = Join-Path $tmp 'files'
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($f in $manifest.files) {
            $entry = $zip.GetEntry($f.path)
            if (-not $entry) { Fail "zip không có $($f.path) như manifest ghi." }
            $target = Join-Path $staging $f.path
            New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
        }
    } finally { $zip.Dispose() }

    foreach ($f in $manifest.files) {
        $actual = Sha (Join-Path $staging $f.path)
        if ($actual -ne $f.sha256.ToLowerInvariant()) {
            Fail "sha256 của $($f.path) trong zip không khớp manifest (mong đợi $($f.sha256), nhận $actual); không ghi gì vào data/."
        }
    }

    foreach ($f in $manifest.files) {
        $target = Join-Path $dataDir $f.path
        New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
        Copy-Item -LiteralPath (Join-Path $staging $f.path) $target -Force
        Write-Host ("Đã có data/{0} ({1:N0} dòng)" -f $f.path, [int64]$f.rows)
    }
    Write-Host "Xong: dữ liệu $($manifest.version) đã kiểm sha256. Các file này nằm trong .gitignore, không commit."
    exit 0
} catch [FetchError] {
    Write-Host "LỖI: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
} finally {
    if ($tmp -and (Test-Path -LiteralPath $tmp)) { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
}
