# Kiểm bước loại quán của scripts/pack-data.ps1 (từ v4) trên dữ liệu giả nhỏ, trong thư mục tạm. Giống pack-data.test.sh.
# Chạy: powershell -ExecutionPolicy Bypass -File scripts/tests/pack-data.test.ps1     Mã thoát 0 khi mọi trường hợp qua.
# Trường hợp: quán trong danh sách bị loại khỏi venues_master.csv, file nhập và mọi review của quán; manifest ghi excluded_venues,
# số dòng và số dòng đã loại của từng file; dòng không bị loại giữ nguyên từng byte; danh sách sai thì dừng, không tạo zip.
$ErrorActionPreference = 'Stop'
$scripts = Split-Path -Parent $PSScriptRoot
$work = Join-Path ([IO.Path]::GetTempPath()) ("lovespot-pack-test-" + [Guid]::NewGuid().ToString('N'))
$repo = Join-Path $work 'repo'
$release = Join-Path $work 'release'
$src = Join-Path $work 'src'
$out = Join-Path $work 'out'
$failed = 0
$savedTools = $env:LOVESPOT_TOOLS_PROJECT
$env:LOVESPOT_TOOLS_PROJECT = Join-Path (Split-Path -Parent $scripts) 'backend\src\Lovespot.Tools'
$utf8 = New-Object Text.UTF8Encoding $false

function Write-Lf([string]$path, [string]$text) {
    New-Item -ItemType Directory -Force (Split-Path -Parent $path) | Out-Null
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Read-Text([string]$path) { [IO.File]::ReadAllText($path, $utf8) }
function Pack([string[]]$arguments) {
    $ErrorActionPreference = 'Continue'
    $log = & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $repo 'scripts\pack-data.ps1') @arguments 2>&1 | Out-String
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    [pscustomobject]@{ Code = $code; Log = $log }
}
function Check([string]$name, [bool]$ok, [string]$detail) {
    if ($ok) { Write-Host "  ok   $name" -ForegroundColor Green }
    else { Write-Host "  FAIL $name`n$detail" -ForegroundColor Red; $script:failed++ }
}

try {
    New-Item -ItemType Directory -Force (Join-Path $repo 'scripts'), (Join-Path $repo 'data'), $release, $out | Out-Null
    Copy-Item (Join-Path $scripts 'pack-data.ps1') (Join-Path $repo 'scripts')
    Write-Lf (Join-Path $src 'venues_master.csv') "venue_id,uuid,name`nv1,u1,Quán A`nbad_1,u-bad,Văn phòng`nv2,u2,`"Quán B, Q1`"`n"
    Write-Lf (Join-Path $src 'reviews.csv') ("review_id,venue_id,venue_uuid,author,review_text`nr1,v1,u1,An,Ngon`nr2,bad_1,u-bad,Bình,Rác 1`n" +
        "r3,v2,u2,Chi,`"Gọi 0903 123 456`"`nr4,bad_1,u-bad,Dũng,`"Rác 2`nhai dòng`"`n")
    Write-Lf (Join-Path $src 'postgres_import\places_seed_valid_3030.csv') "external_id,name`nv1,Quán A`nbad_1,Văn phòng`nv2,`"Quán B, Q1`"`n"
    Write-Lf (Join-Path $repo 'data\exclude-venues.json') '{ "venues": [ { "venue_id": "bad_1", "uuid": "u-bad", "name": "Văn phòng", "reason": "Dòng rác khi cào" } ] }'

    Write-Host 'pack-data.ps1, bước loại quán:'
    $r = Pack @('-From', $src, '-OutDir', $release, '-Version', 'v9')
    $zip = Join-Path $release 'lovespot-data-v9.zip'
    Check 'đóng gói xong với data/exclude-venues.json mặc định' ($r.Code -eq 0 -and (Test-Path $zip)) $r.Log

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($zip, $out)
    $venues = Read-Text (Join-Path $out 'venues_master.csv')
    $reviews = Read-Text (Join-Path $out 'reviews.csv')
    $seed = Read-Text (Join-Path $out 'postgres_import\places_seed_valid_3030.csv')
    Check 'quán bad_1 không còn trong cả ba file' (-not (($venues + $reviews + $seed) -match 'bad_1|u-bad')) ($venues + $reviews + $seed)
    Check 'dòng còn lại của venues_master và file nhập giữ nguyên từng byte' (
        $venues -ceq "venue_id,uuid,name`nv1,u1,Quán A`nv2,u2,`"Quán B, Q1`"`n" -and
        $seed -ceq "external_id,name`nv1,Quán A`nv2,`"Quán B, Q1`"`n") ($venues + $seed)
    Check 'reviews.csv: bỏ 2 review của quán (kể cả review nhiều dòng), vẫn làm sạch phần còn lại' (
        $reviews -ceq "review_id,venue_id,venue_uuid,review_text`nr1,v1,u1,Ngon`nr3,v2,u2,`"Gọi [đã ẩn]`"`n") $reviews

    $manifest = Read-Text (Join-Path $repo 'data\manifest.json')
    $m = $manifest | ConvertFrom-Json
    $byPath = @{}; foreach ($f in $m.files) { $byPath[$f.path] = $f }
    Check 'manifest ghi excluded_venues, rows và excluded của từng file' (
        (@($m.excluded_venues) -join ',') -eq 'bad_1' -and
        $byPath['venues_master.csv'].rows -eq 2 -and $byPath['venues_master.csv'].excluded -eq 1 -and
        $byPath['reviews.csv'].rows -eq 2 -and $byPath['reviews.csv'].excluded -eq 2 -and
        $byPath['postgres_import/places_seed_valid_3030.csv'].rows -eq 2 -and $byPath['postgres_import/places_seed_valid_3030.csv'].excluded -eq 1) ($manifest + $r.Log)
    Check 'in id quán và số dòng đã loại' ($r.Log -match 'bad_1: 2 dòng') $r.Log

    Write-Lf (Join-Path $work 'sai.json') '{ "venues": [ { "venue_id": "bad_1" } ] }'
    $r = Pack @('-From', $src, '-OutDir', $release, '-Version', 'v10', '-Exclude', (Join-Path $work 'sai.json'))
    Check 'danh sách thiếu reason: dừng, không tạo zip' (
        $r.Code -ne 0 -and -not (Test-Path (Join-Path $release 'lovespot-data-v10.zip')) -and $r.Log -match 'thiếu venue_id hoặc reason') $r.Log
} finally {
    $env:LOVESPOT_TOOLS_PROJECT = $savedTools
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
}

if ($failed -eq 0) { Write-Host 'Tất cả trường hợp qua.'; exit 0 } else { Write-Host "$failed trường hợp hỏng."; exit 1 }
