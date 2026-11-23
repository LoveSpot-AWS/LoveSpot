# Đóng gói bộ dữ liệu quán, review thành lovespot-data-<phiên bản>.zip và ghi data/manifest.json (sha256, số dòng). Giống pack-data.sh.
# Chạy từ gốc repo:
#   powershell -ExecutionPolicy Bypass -File scripts/pack-data.ps1 -From D:\data-release\source-v1 -OutDir D:\data-release -Version v5
# -From: thư mục có đủ các file trong danh sách bên dưới (cùng bố cục với data/), đúng byte gốc (LF). Mặc định data/.
# -OutDir: nơi để zip, phải NGOÀI repo (zip không commit). Mặc định ../data-release cạnh repo.
# -Exclude: danh sách quán bị loại (mặc định data/exclude-venues.json; không có file thì bỏ qua bước này). Từ v4 mỗi file qua
#   "Lovespot.Tools exclude-venues" trước: bỏ dòng của quán trong danh sách, kể cả mọi review của quán đó.
# Làm sạch (từ v2; v3 thêm Instagram, số tài khoản): reviews.csv qua "Lovespot.Tools sanitize-reviews" (bỏ cột author; che số điện
# thoại, email, URL, Instagram, số tài khoản trong review_text bằng [đã ẩn]). Quét lại còn mẫu nào thì dừng, không tạo zip.
# Cần .NET SDK. Đường dẫn project Lovespot.Tools đổi được bằng biến LOVESPOT_TOOLS_PROJECT (test dùng).
# Commit data/manifest.json; tải zip lên nơi chia sẻ (bucket S3 hoặc link) để người khác chạy scripts/fetch-data.*.
param(
    [string]$From = 'data',
    [string]$OutDir = '',
    [string]$Version = 'v5',
    [string]$Exclude = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Danh sách file của bộ dữ liệu: đường dẫn trong zip và trong data/, có làm sạch không, mô tả ngắn (không dùng dấu nháy kép).
$files = @(
    @{ Path = 'venues_master.csv'; Sanitize = $false; Description = 'Quán cho AI_service (TOPSIS, gợi ý): venue_id, uuid, tọa độ, giá, điểm ABSA, nguồn và giấy phép' },
    @{ Path = 'reviews.csv'; Sanitize = $true; Description = 'Review quán cho AI_service, đã làm sạch: bỏ cột author; số điện thoại, email, URL, tên Instagram, số tài khoản ngân hàng trong review_text thay bằng [đã ẩn]. Chỉ đưa vào prompt khi có model ngôn ngữ; TOPSIS không cần' },
    @{ Path = 'postgres_import/places_seed_valid_3030.csv'; Sanitize = $false; Description = 'File nhập PostgreSQL: Lovespot.Tools import-places --map scraped. Tên file giữ như bản xuất của nhóm AI; số dòng thật ở rows' }
)

function Fail([string]$message) { Write-Host "LỖI: $message" -ForegroundColor Red; exit 1 }
function Sha([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
function Rows([string]$path) {
    # Số dòng dữ liệu, không tính dòng tiêu đề (file CSV của bộ này không có ô xuống dòng).
    $n = 0; foreach ($line in [IO.File]::ReadLines($path)) { $n++ }; [Math]::Max(0, $n - 1)
}
function FullPath([string]$path) {
    if ([IO.Path]::IsPathRooted($path)) { [IO.Path]::GetFullPath($path) } else { [IO.Path]::GetFullPath((Join-Path $root $path)) }
}
function Tools([string[]]$arguments) {
    # Chạy Lovespot.Tools, trả về (mã thoát, các dòng in ra); in lại cho người chạy xem.
    $ErrorActionPreference = 'Continue'
    $output = & dotnet run --project $tools -- @arguments
    $code = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    $output | ForEach-Object { Write-Host $_ }
    return @{ Code = $code; Output = @($output) }
}

if ($Version -notmatch '^v[0-9]+$') { Fail "phiên bản phải có dạng v1, v2...: `"$Version`"." }
$source = FullPath $From
if (-not (Test-Path -LiteralPath $source -PathType Container)) { Fail "không thấy thư mục nguồn $source." }
$out = if ($OutDir) { FullPath $OutDir } else { [IO.Path]::GetFullPath((Join-Path $root '..\data-release')) }
$rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
if (($out.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar).StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)) {
    Fail "thư mục zip $out nằm trong repo; chọn -OutDir ở ngoài repo (zip không commit)."
}
$tools = if ($env:LOVESPOT_TOOLS_PROJECT) { $env:LOVESPOT_TOOLS_PROJECT } else { Join-Path $root 'backend/src/Lovespot.Tools' }
$excludePath = $null
if ($Exclude) {
    $excludePath = FullPath $Exclude
    if (-not (Test-Path -LiteralPath $excludePath -PathType Leaf)) { Fail "không thấy danh sách loại quán $excludePath." }
} elseif (Test-Path -LiteralPath (Join-Path $root 'data/exclude-venues.json') -PathType Leaf) {
    $excludePath = Join-Path $root 'data/exclude-venues.json'
}

# venue_id của các quán bị loại, để ghi vào manifest.
$excludedIds = @()
if ($excludePath) {
    $list = [IO.File]::ReadAllText($excludePath, [Text.Encoding]::UTF8) | ConvertFrom-Json
    $excludedIds = @($list.venues | ForEach-Object { $_.venue_id })
    Write-Host "Loại quán theo ${excludePath}: $($excludedIds -join ', ')"
} else {
    Write-Host 'Không có danh sách loại quán (data/exclude-venues.json), bỏ qua bước loại.'
}

$staging = Join-Path ([IO.Path]::GetTempPath()) ("lovespot-pack-" + [Guid]::NewGuid().ToString('N'))
$work = Join-Path ([IO.Path]::GetTempPath()) ("lovespot-pack-work-" + [Guid]::NewGuid().ToString('N'))
try {
    foreach ($f in $files) {
        $p = Join-Path $source $f.Path
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Fail "thiếu file $($f.Path) trong $source." }
        # Git trên Windows (core.autocrlf) đổi LF thành CRLF khi checkout: đóng gói bản đó thì sha256 khác máy khác.
        $len = [Math]::Min(65536, (Get-Item -LiteralPath $p).Length)
        $head = [byte[]]::new($len); $s = [IO.File]::OpenRead($p); try { [void]$s.Read($head, 0, $len) } finally { $s.Dispose() }
        if ([Text.Encoding]::ASCII.GetString($head).Contains("`r`n")) {
            Write-Host "CẢNH BÁO: $($f.Path) xuống dòng CRLF (thường do git đổi khi checkout trên Windows). Nên đóng gói bản gốc LF, ví dụ: git cat-file blob <nhánh>:AI_service/data/$($f.Path) > <file>" -ForegroundColor Yellow
        }

        $target = Join-Path $staging $f.Path
        New-Item -ItemType Directory -Force (Split-Path -Parent $target) | Out-Null
        $inFile = $p
        $f.Excluded = 0
        if ($excludePath) {
            $filtered = Join-Path $work $f.Path
            New-Item -ItemType Directory -Force (Split-Path -Parent $filtered) | Out-Null
            $r = Tools @('exclude-venues', $excludePath, $p, $filtered)
            if ($r.Code -ne 0) { Fail "loại quán khỏi $($f.Path) không xong (mã $($r.Code)); không tạo zip." }
            $m = $r.Output | Select-String -Pattern '; loại (\d+) dòng\.' | Select-Object -First 1
            if ($m) { $f.Excluded = [int]$m.Matches[0].Groups[1].Value }
            $inFile = $filtered
        }

        if ($f.Sanitize) {
            $r = Tools @('sanitize-reviews', $inFile, $target)
            if ($r.Code -ne 0) { Fail "làm sạch $($f.Path) không xong (mã $($r.Code)); không tạo zip." }
        } else {
            Copy-Item -LiteralPath $inFile $target
        }

        $f.Full = $target
        $f.Sha = Sha $target
        $f.Bytes = (Get-Item -LiteralPath $target).Length
        $f.Rows = Rows $target
    }

    New-Item -ItemType Directory -Force $out | Out-Null
    $zipName = "lovespot-data-$Version.zip"
    $zipPath = Join-Path $out $zipName
    if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }

    # ZipArchive thay cho Compress-Archive: tên mục trong zip dùng dấu "/" (Compress-Archive của PowerShell 5.1 ghi dấu "\").
    Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
    $stream = [IO.File]::Open($zipPath, [IO.FileMode]::CreateNew)
    try {
        $zip = New-Object IO.Compression.ZipArchive($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($f in $files) {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $f.Full, $f.Path, [IO.Compression.CompressionLevel]::Optimal)
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
} finally {
    foreach ($d in @($staging, $work)) {
        if (Test-Path -LiteralPath $d) { Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue }
    }
}

$zipSha = Sha $zipPath
$zipBytes = (Get-Item -LiteralPath $zipPath).Length

# Mỗi file một dòng để scripts/fetch-data.sh đọc được bằng sed (không cần jq).
$ids = ($excludedIds | ForEach-Object { "`"$_`"" }) -join ', '
$lines = @('{', "  `"version`": `"$Version`",", "  `"zip`": { `"name`": `"$zipName`", `"sha256`": `"$zipSha`", `"bytes`": $zipBytes },",
    "  `"excluded_venues`": [$ids],", '  "files": [')
for ($i = 0; $i -lt $files.Count; $i++) {
    $f = $files[$i]
    $comma = if ($i -lt $files.Count - 1) { ',' } else { '' }
    $lines += "    { `"path`": `"$($f.Path)`", `"sha256`": `"$($f.Sha)`", `"bytes`": $($f.Bytes), `"rows`": $($f.Rows), `"excluded`": $($f.Excluded), `"sanitized`": $($f.Sanitize.ToString().ToLowerInvariant()), `"description`": `"$($f.Description)`" }$comma"
}
$lines += @('  ]', '}')
$manifest = Join-Path $root 'data/manifest.json'
New-Item -ItemType Directory -Force (Split-Path -Parent $manifest) | Out-Null
[IO.File]::WriteAllText($manifest, ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))

Write-Host "Đã đóng gói $zipPath"
Write-Host ("  {0:N0} byte, sha256 {1}" -f $zipBytes, $zipSha)
foreach ($f in $files) { Write-Host ("  {0}: {1:N0} dòng, loại {2} dòng, {3:N0} byte{4}" -f $f.Path, $f.Rows, $f.Excluded, $f.Bytes, $(if ($f.Sanitize) { ', đã làm sạch' } else { '' })) }
Write-Host "Đã ghi data/manifest.json. Commit manifest, KHÔNG commit zip; tải zip lên nơi chia sẻ (bucket S3 hoặc link)."
