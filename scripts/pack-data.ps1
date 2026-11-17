# Đóng gói bộ dữ liệu quán, review thành lovespot-data-<phiên bản>.zip và ghi data/manifest.json (sha256, số dòng). Giống pack-data.sh.
# Chạy từ gốc repo:
#   powershell -ExecutionPolicy Bypass -File scripts/pack-data.ps1 -From AI_service/data -OutDir D:\data-release -Version v1
# -From: thư mục có đủ các file trong danh sách bên dưới (cùng bố cục với data/). Mặc định data/.
# -OutDir: nơi để zip, phải NGOÀI repo (zip không commit). Mặc định ../data-release cạnh repo.
# Commit data/manifest.json; tải zip lên nơi chia sẻ (bucket S3 hoặc link) để người khác chạy scripts/fetch-data.*.
param(
    [string]$From = 'data',
    [string]$OutDir = '',
    [string]$Version = 'v1'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# Danh sách file của bộ dữ liệu: đường dẫn trong zip và trong data/, mô tả ngắn (không dùng dấu nháy kép).
$files = @(
    @{ Path = 'venues_master.csv'; Description = 'Quán cho AI_service (TOPSIS, gợi ý): venue_id, uuid, tọa độ, giá, điểm ABSA, nguồn và giấy phép' },
    @{ Path = 'reviews.csv'; Description = 'Review quán cho AI_service: chỉ đưa vào prompt khi có model ngôn ngữ; TOPSIS không cần' },
    @{ Path = 'postgres_import/places_seed_valid_3030.csv'; Description = 'File nhập PostgreSQL: Lovespot.Tools import-places --map scraped' }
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

if ($Version -notmatch '^v[0-9]+$') { Fail "phiên bản phải có dạng v1, v2...: `"$Version`"." }
$source = FullPath $From
if (-not (Test-Path -LiteralPath $source -PathType Container)) { Fail "không thấy thư mục nguồn $source." }
$out = if ($OutDir) { FullPath $OutDir } else { [IO.Path]::GetFullPath((Join-Path $root '..\data-release')) }
$rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
if (($out.TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar).StartsWith($rootFull, [StringComparison]::OrdinalIgnoreCase)) {
    Fail "thư mục zip $out nằm trong repo; chọn -OutDir ở ngoài repo (zip không commit)."
}

foreach ($f in $files) {
    $p = Join-Path $source $f.Path
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Fail "thiếu file $($f.Path) trong $source." }
    $f.Full = $p
    $f.Sha = Sha $p
    $f.Bytes = (Get-Item -LiteralPath $p).Length
    $f.Rows = Rows $p
    # Git trên Windows (core.autocrlf) đổi LF thành CRLF khi checkout: đóng gói bản đó thì sha256 khác máy khác.
    $head = [byte[]]::new([Math]::Min(65536, $f.Bytes)); $s = [IO.File]::OpenRead($p); try { [void]$s.Read($head, 0, $head.Length) } finally { $s.Dispose() }
    if ([Text.Encoding]::ASCII.GetString($head).Contains("`r`n")) {
        Write-Host "CẢNH BÁO: $($f.Path) xuống dòng CRLF (thường do git đổi khi checkout trên Windows). Nên đóng gói bản gốc LF, ví dụ: git cat-file blob <nhánh>:AI_service/data/$($f.Path) > <file>" -ForegroundColor Yellow
    }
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

$zipSha = Sha $zipPath
$zipBytes = (Get-Item -LiteralPath $zipPath).Length

# Mỗi file một dòng để scripts/fetch-data.sh đọc được bằng sed (không cần jq).
$lines = @('{', "  `"version`": `"$Version`",", "  `"zip`": { `"name`": `"$zipName`", `"sha256`": `"$zipSha`", `"bytes`": $zipBytes },", '  "files": [')
for ($i = 0; $i -lt $files.Count; $i++) {
    $f = $files[$i]
    $comma = if ($i -lt $files.Count - 1) { ',' } else { '' }
    $lines += "    { `"path`": `"$($f.Path)`", `"sha256`": `"$($f.Sha)`", `"bytes`": $($f.Bytes), `"rows`": $($f.Rows), `"description`": `"$($f.Description)`" }$comma"
}
$lines += @('  ]', '}')
$manifest = Join-Path $root 'data/manifest.json'
New-Item -ItemType Directory -Force (Split-Path -Parent $manifest) | Out-Null
[IO.File]::WriteAllText($manifest, ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))

Write-Host "Đã đóng gói $zipPath"
Write-Host ("  {0:N0} byte, sha256 {1}" -f $zipBytes, $zipSha)
foreach ($f in $files) { Write-Host ("  {0}: {1:N0} dòng, {2:N0} byte" -f $f.Path, $f.Rows, $f.Bytes) }
Write-Host "Đã ghi data/manifest.json. Commit manifest, KHÔNG commit zip; tải zip lên nơi chia sẻ (bucket S3 hoặc link)."
