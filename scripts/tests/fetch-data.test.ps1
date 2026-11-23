# Kiểm scripts/fetch-data.ps1 (và pack-data.ps1) trên dữ liệu giả nhỏ, trong thư mục tạm; không mạng ngoài, không AWS.
# Chạy: powershell -ExecutionPolicy Bypass -File scripts/tests/fetch-data.test.ps1     Mã thoát 0 khi mọi trường hợp qua.
# Trường hợp: thiếu biến, link hỏng (file:// không có, http không kết nối được), sai sha256 của zip, sai sha256 của file trong zip,
# tải thành công, đã có dữ liệu đúng phiên bản thì bỏ qua, file ở máy bị sửa thì tải lại. Presigned URL không bị in ra.
$ErrorActionPreference = 'Stop'
$scripts = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ("lovespot-fetch-test-" + [Guid]::NewGuid().ToString('N'))
$repo = Join-Path $work 'repo'
$release = Join-Path $work 'release'
$src = Join-Path $work 'src'
$failed = 0
$saved = @{}
foreach ($n in 'LOVESPOT_DATA_URL', 'LOVESPOT_DATA_BUCKET', 'AWS_PROFILE', 'LOVESPOT_TOOLS_PROJECT') { $saved[$n] = [Environment]::GetEnvironmentVariable($n) }
# pack-data làm sạch reviews.csv bằng Lovespot.Tools của repo thật (repo giả trong thư mục tạm không có backend/).
$env:LOVESPOT_TOOLS_PROJECT = Join-Path (Split-Path -Parent $scripts) 'backend\src\Lovespot.Tools'

function Write-Lf([string]$path, [string]$text) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $path) | Out-Null
    [IO.File]::WriteAllText($path, $text, (New-Object Text.UTF8Encoding $false))
}
function Sha([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
function FileUrl([string]$path) { ([Uri]$path).AbsoluteUri }

function Fetch([hashtable]$vars) {
    foreach ($n in 'LOVESPOT_DATA_URL', 'LOVESPOT_DATA_BUCKET', 'AWS_PROFILE') { [Environment]::SetEnvironmentVariable($n, $null) }
    foreach ($k in $vars.Keys) { [Environment]::SetEnvironmentVariable($k, $vars[$k]) }
    $ErrorActionPreference = 'Continue'
    $out = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\fetch-data.ps1') 2>&1 | Out-String
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    [pscustomobject]@{ Code = $code; Out = $out }
}

function Check([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { Write-Host "  ok   $name" -ForegroundColor Green }
    else { Write-Host "  FAIL $name`n$detail" -ForegroundColor Red; $script:failed++ }
}

function DataFiles { @(Get-ChildItem -LiteralPath (Join-Path $repo 'data') -Recurse -File | Where-Object { $_.Name -notin 'manifest.json', 'README.md' }) }

try {
    # Repo giả: chỉ có scripts/ và data/ trống.
    New-Item -ItemType Directory -Force (Join-Path $repo 'scripts'), (Join-Path $repo 'data'), $release | Out-Null
    Copy-Item (Join-Path $scripts 'fetch-data.ps1'), (Join-Path $scripts 'pack-data.ps1') (Join-Path $repo 'scripts')
    Write-Lf (Join-Path $src 'venues_master.csv') "venue_id,name`nv1,Quán A`nv2,Quán B`n"
    Write-Lf (Join-Path $src 'reviews.csv') "review_id,venue_id,author,review_text`nr1,v1,Nguyễn A,Ngon gọi 0903 123 456`n"
    Write-Lf (Join-Path $src 'postgres_import\places_seed_valid_3030.csv') "external_id,name`nosm_1,Quán A`n"

    $pack = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\pack-data.ps1') -From $src -OutDir $release -Version v1 2>&1 | Out-String
    $zip = Join-Path $release 'lovespot-data-v1.zip'
    $manifestPath = Join-Path $repo 'data\manifest.json'
    if (-not (Test-Path $zip) -or -not (Test-Path $manifestPath)) { throw "pack-data.ps1 không tạo được zip, manifest:`n$pack" }
    $manifest = Get-Content $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    Check 'pack-data: manifest ghi sha256, số dòng, zip' (
        $manifest.version -eq 'v1' -and $manifest.zip.sha256 -eq (Sha $zip) -and
        ($manifest.files | Where-Object path -eq 'venues_master.csv').rows -eq 2 -and
        ($manifest.files | Where-Object path -eq 'venues_master.csv').sha256 -eq (Sha (Join-Path $src 'venues_master.csv'))) $pack
    $goodManifest = Get-Content $manifestPath -Raw -Encoding UTF8

    Write-Host 'fetch-data.ps1:'
    $r = Fetch @{}
    Check 'thiếu LOVESPOT_DATA_URL và LOVESPOT_DATA_BUCKET: dừng, báo rõ' ($r.Code -eq 1 -and $r.Out -match 'chưa đặt LOVESPOT_DATA_URL') $r.Out

    $r = Fetch @{ LOVESPOT_DATA_URL = (FileUrl (Join-Path $release 'khong-co.zip')) }
    Check 'link hỏng (file không có): dừng, không ghi data/' ($r.Code -eq 1 -and $r.Out -match 'không tải được' -and (DataFiles).Count -eq 0) $r.Out

    $r = Fetch @{ LOVESPOT_DATA_URL = 'http://127.0.0.1:9/lovespot-data-v1.zip?X-Amz-Signature=bimat123' }
    Check 'link hỏng (http không kết nối): dừng, không in chữ ký của link' (
        $r.Code -eq 1 -and $r.Out -match 'không tải được' -and $r.Out -notmatch 'bimat123' -and (DataFiles).Count -eq 0) $r.Out

    $bad = Join-Path $release 'hong.zip'
    Copy-Item $zip $bad
    $s = [IO.File]::Open($bad, 'Append'); $s.WriteByte(0); $s.Dispose()
    $r = Fetch @{ LOVESPOT_DATA_URL = (FileUrl $bad) }
    Check 'sai sha256 của zip: dừng, không giải nén' ($r.Code -eq 1 -and $r.Out -match 'sha256 của lovespot-data-v1.zip không khớp' -and (DataFiles).Count -eq 0) $r.Out

    $wrong = $goodManifest.Replace(($manifest.files | Where-Object path -eq 'reviews.csv').sha256, ('0' * 64))
    [IO.File]::WriteAllText($manifestPath, $wrong, (New-Object Text.UTF8Encoding $false))
    $r = Fetch @{ LOVESPOT_DATA_URL = (FileUrl $zip) }
    Check 'sai sha256 của một file trong zip: dừng, không ghi file nào vào data/' (
        $r.Code -eq 1 -and $r.Out -match 'sha256 của reviews.csv trong zip không khớp' -and (DataFiles).Count -eq 0) $r.Out
    [IO.File]::WriteAllText($manifestPath, $goodManifest, (New-Object Text.UTF8Encoding $false))

    $r = Fetch @{ LOVESPOT_DATA_URL = (FileUrl $zip); LOVESPOT_DATA_BUCKET = 'khong-dung-toi' }
    $okFiles = @($manifest.files | Where-Object { (Sha (Join-Path $repo "data\$($_.path)")) -eq $_.sha256 }).Count -eq 3
    Check 'tải thành công (URL được ưu tiên hơn bucket), đủ 3 file đúng sha256' ($r.Code -eq 0 -and $okFiles -and $r.Out -notmatch 's3://') $r.Out
    $reviews = [IO.File]::ReadAllText((Join-Path $repo 'data\reviews.csv'))
    Check 'reviews.csv trong gói đã làm sạch: bỏ author, che số điện thoại' ($reviews -eq "review_id,venue_id,review_text`nr1,v1,Ngon gọi [đã ẩn]`n") $reviews

    $r = Fetch @{ LOVESPOT_DATA_URL = (FileUrl (Join-Path $release 'khong-co.zip')) }
    Check 'đã có dữ liệu đúng phiên bản: bỏ qua, không tải' ($r.Code -eq 0 -and $r.Out -match 'đã có trong data/ và đúng sha256, bỏ qua') $r.Out

    Write-Lf (Join-Path $repo 'data\reviews.csv') "bi sua`n"
    $r = Fetch @{ LOVESPOT_DATA_URL = (FileUrl $zip) }
    Check 'file ở máy bị sửa: tải lại, đúng sha256' (
        $r.Code -eq 0 -and (Sha (Join-Path $repo 'data\reviews.csv')) -eq ($manifest.files | Where-Object path -eq 'reviews.csv').sha256) $r.Out
} finally {
    foreach ($n in $saved.Keys) { [Environment]::SetEnvironmentVariable($n, $saved[$n]) }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}

if ($failed -gt 0) { Write-Host "$failed trường hợp hỏng." -ForegroundColor Red; exit 1 }
Write-Host 'Tất cả trường hợp qua.' -ForegroundColor Green
exit 0
