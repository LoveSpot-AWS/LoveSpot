# Chạy Lovespot trên máy local với AI nội bộ (Ollama): bật PostgreSQL, Ollama, backend, web rồi mở web (có khung chat trợ lý).
# Chạy lại nhiều lần được: phần nào đang chạy thì bỏ qua.
#
#   .\scripts\run-local-ai.ps1                      # model qwen3:8b
#   .\scripts\run-local-ai.ps1 -Model lovespot-ai   # model đã fine-tune (ai/README.md)
#   .\scripts\run-local-ai.ps1 -Stop                # tắt web, backend và PostgreSQL (Ollama để nguyên)
#
# Hoặc bấm đúp Chay-Lovespot-AI.cmd ở thư mục gốc repo.
# Cần: PostgreSQL portable ở PgHome (đã có database lovespot), .NET SDK 10, Ollama, Node 22.

param(
    [string]$Model = 'qwen3:8b',
    [string]$PgHome = (Join-Path $env:USERPROFILE 'pgsql-portable'),
    [int]$PgPort = 55432,
    [int]$ApiPort = 5080,
    [int]$WebPort = 5174,
    [switch]$Stop,
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$pgBin = Join-Path $PgHome 'pgsql\bin'
$pgData = Join-Path $PgHome 'data'
$apiUrl = "http://localhost:$ApiPort"
$webUrl = "http://localhost:$WebPort"

function Step($text) { Write-Host "`n> $text" -ForegroundColor Cyan }
function Ok($text) { Write-Host "  OK  $text" -ForegroundColor Green }
function Fail($text) { Write-Host "  LỖI $text" -ForegroundColor Red; Read-Host 'Nhấn Enter để đóng'; exit 1 }

function Test-Url($url) {
    try { Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 3 | Out-Null; return $true } catch { return $false }
}

# Tiến trình backend của repo này (dotnet run chạy Lovespot.Api.exe trong bin/). Dò theo tên và đường dẫn,
# không theo cổng: Get-NetTCPConnection không phải máy nào cũng thấy cổng đang nghe.
function Get-ApiProcess {
    Get-Process -Name 'Lovespot.Api' -ErrorAction SilentlyContinue |
        Where-Object { -not $_.Path -or $_.Path -like "$repo\backend\*" }
}

# Vite dev server của web/ trong repo này.
function Get-WebProcess {
    Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -like '*vite*' -and $_.CommandLine -like "*$repo\web*" }
}

function Test-Postgres {
    & (Join-Path $pgBin 'pg_isready.exe') -h 127.0.0.1 -p $PgPort -q
    return $LASTEXITCODE -eq 0
}

# ---------------------------------------------------------------- Tắt
if ($Stop) {
    Step 'Tắt web'
    $web = @(Get-WebProcess)
    if ($web.Count) { $web | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }; Ok 'Đã tắt' } else { Ok 'Web không chạy' }
    Step 'Tắt backend'
    $procs = @(Get-ApiProcess)
    if ($procs.Count) {
        $procs | Stop-Process -Force -ErrorAction SilentlyContinue
        Ok "Đã tắt $($procs.Count) tiến trình (PID $($procs.Id -join ', ')). Cửa sổ Lovespot API có thể đóng."
    } else { Ok 'Backend không chạy' }
    Step 'Tắt PostgreSQL'
    if (Test-Postgres) { & (Join-Path $pgBin 'pg_ctl.exe') -D $pgData stop -m fast | Out-Null; Ok 'Đã tắt' } else { Ok 'PostgreSQL không chạy' }
    exit 0
}

# ---------------------------------------------------------------- 1. PostgreSQL
Step "PostgreSQL (127.0.0.1:$PgPort)"
if (-not (Test-Path (Join-Path $pgBin 'pg_ctl.exe'))) { Fail "Không thấy PostgreSQL ở $PgHome" }
if (Test-Postgres) {
    Ok 'Đang chạy'
} else {
    # Start-Process để pg_ctl không giữ cửa sổ này.
    Start-Process -FilePath (Join-Path $pgBin 'pg_ctl.exe') -WindowStyle Hidden -ArgumentList @(
        '-D', "`"$pgData`"", '-l', "`"$(Join-Path $PgHome 'postgres.log')`"",
        '-o', "`"-p $PgPort -c listen_addresses=127.0.0.1`"", 'start')
    foreach ($i in 1..30) { if (Test-Postgres) { break }; Start-Sleep 1 }
    if (Test-Postgres) { Ok 'Đã bật' } else { Fail "Không bật được. Xem $(Join-Path $PgHome 'postgres.log')" }
}

# ---------------------------------------------------------------- 2. Ollama và model
Step "Ollama, model $Model"
$ollama = Get-Command ollama -ErrorAction SilentlyContinue
if (-not $ollama) { Fail 'Chưa cài Ollama (https://ollama.com)' }
if (-not (Test-Url 'http://localhost:11434/api/version')) {
    Start-Process -FilePath $ollama.Source -ArgumentList 'serve' -WindowStyle Hidden
    foreach ($i in 1..30) { if (Test-Url 'http://localhost:11434/api/version') { break }; Start-Sleep 1 }
    if (-not (Test-Url 'http://localhost:11434/api/version')) { Fail 'Không bật được Ollama' }
}
$models = (Invoke-RestMethod 'http://localhost:11434/api/tags').models.name
if ($models -notcontains $Model -and $models -notcontains "${Model}:latest") {
    if ($Model -eq 'lovespot-ai') { Fail 'Chưa có model lovespot-ai: huấn luyện và nạp theo ai/README.md' }
    Write-Host "  Tải model $Model (lần đầu, vài GB)..."
    & $ollama.Source pull $Model
}
Ok 'Sẵn sàng'

# ---------------------------------------------------------------- 3. Backend
Step "Backend ($apiUrl)"
if (Test-Url "$apiUrl/api/ai/quota") {
    Ok 'Đang chạy. Muốn đổi model thì chạy với -Stop rồi chạy lại.'
} else {
    # Bản cũ treo (chưa nghe cổng) thì tắt trước, tránh hai bản giành cổng.
    Get-ApiProcess | Stop-Process -Force -ErrorAction SilentlyContinue
    $dotnet = @((Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'), (Join-Path $env:ProgramFiles 'dotnet\dotnet.exe')) |
        Where-Object { (Test-Path $_) -and (& $_ --list-sdks | Select-String '^10\.') } | Select-Object -First 1
    if (-not $dotnet) { Fail 'Chưa có .NET SDK 10' }

    # Cấu hình chỉ cho tiến trình này, không sửa appsettings.
    $think = if ($Model -like 'qwen3*') { 'false' } else { '' }
    $envs = @{
        ASPNETCORE_ENVIRONMENT     = 'Development'
        ConnectionStrings__Default = "Host=127.0.0.1;Port=$PgPort;Database=lovespot;Username=lovespot;Password=lovespot"
        Ai__Client                 = 'Ollama'
        Ai__Ollama__Model          = $Model
        Ai__Ollama__Think          = $think
        Ai__TimeoutSeconds         = '120'
    }
    $setEnv = ($envs.GetEnumerator() | ForEach-Object { "`$env:$($_.Key) = '$($_.Value)'" }) -join '; '
    $command = "$setEnv; `$Host.UI.RawUI.WindowTitle = 'Lovespot API - AI: $Model (đóng cửa sổ này để tắt)'; " +
        "Set-Location '$repo\backend'; & '$dotnet' run --project src/Lovespot.Api --no-launch-profile --urls $apiUrl"
    # Cửa sổ riêng để xem log; đóng cửa sổ là tắt backend.
    Start-Process powershell -ArgumentList @('-NoExit', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $command)

    Write-Host '  Đang build và khởi động (lần đầu khoảng 30-60 giây)...'
    foreach ($i in 1..120) { if (Test-Url "$apiUrl/api/ai/quota") { break }; Start-Sleep 1 }
    if (Test-Url "$apiUrl/api/ai/quota") { Ok 'Đã bật' } else { Fail 'Backend chưa lên, xem log ở cửa sổ Lovespot API' }
}

# ---------------------------------------------------------------- 4. Web
Step "Web ($webUrl)"
if (Test-Url $webUrl) {
    Ok 'Đang chạy'
} else {
    $npm = Get-Command npm -ErrorAction SilentlyContinue
    if (-not $npm) { Fail 'Chưa cài Node.js 22 (https://nodejs.org)' }
    if (-not (Test-Path "$repo\web\node_modules")) {
        Write-Host '  Cài thư viện web lần đầu (npm ci)...'
        Push-Location "$repo\web"; & $npm.Source ci --no-audit --no-fund; Pop-Location
    }
    $command = "`$Host.UI.RawUI.WindowTitle = 'Lovespot Web (đóng cửa sổ này để tắt)'; Set-Location '$repo\web'; npx vite --port $WebPort --strictPort"
    Start-Process powershell -ArgumentList @('-NoExit', '-NoProfile', '-ExecutionPolicy', 'Bypass', '-Command', $command)
    foreach ($i in 1..60) { if (Test-Url $webUrl) { break }; Start-Sleep 1 }
    if (Test-Url $webUrl) { Ok 'Đã bật' } else { Fail 'Web chưa lên, xem log ở cửa sổ Lovespot Web' }
}

# ---------------------------------------------------------------- Xong
Write-Host "`nSẵn sàng! Web: $webUrl  (bấm nút 'Hỏi trợ lý' góc phải dưới)   Thử API: $apiUrl/scalar" -ForegroundColor Green
Write-Host @"

  Gợi ý địa điểm:  POST /api/ai/place-suggestions
    { "interests": ["Cà phê", "Ẩm thực"], "budgetMax": 200000, "limit": 3, "note": "muốn chỗ yên tĩnh" }

  Tạo plan:        POST /api/ai/plans
    { "planDate": "2026-11-21", "stops": 3, "startTime": "17:30:00", "interests": ["Cà phê"], "note": "kỷ niệm 1 năm" }

  Khách được 3 lượt/ngày theo IP (BR-AI-19). Thêm lượt: đăng nhập tài khoản demo
    POST /api/dev/token  { "sub": "an.demo@lovespot.vn", "email": "an.demo@lovespot.vn" }
    rồi dán accessToken vào ô Bearer (Member dùng sở thích trong hồ sơ, bỏ trường interests).

  Trợ lý chat:     POST /api/ai/chat  { "message": "Quán cà phê nào yên tĩnh?" }

  Thử nhanh không cần backend:  python -X utf8 ai/playground.py
  Tắt:                          .\scripts\run-local-ai.ps1 -Stop
"@
if (-not $NoBrowser) { Start-Process $webUrl }
