# deploy/setup.ps1
Write-Host "=== WinGate Remote Desktop Setup ===" -ForegroundColor Cyan

# Check prerequisites
Write-Host "[1/4] Checking prerequisites..." -ForegroundColor Yellow

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Write-Error ".NET 8 SDK is required. Install from https://dotnet.microsoft.com/download"
    exit 1
}

if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
    Write-Error "Node.js is required. Install from https://nodejs.org"
    exit 1
}

# Build frontend first. WinGate.Web.csproj will include ClientApp/dist in the
# publish output automatically; SkipFrontendBuild avoids building it twice.
Write-Host "[2/4] Building React frontend..." -ForegroundColor Yellow
Push-Location src/WinGate.Web/ClientApp
try {
    npm ci
    if ($LASTEXITCODE -ne 0) { throw "npm ci failed" }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "npm run build failed" }
}
finally {
    Pop-Location
}

# Build backend and publish. The SPA is copied to
# publish/WinGate.Web/ClientApp/dist by the csproj publish target.
Write-Host "[3/4] Building and publishing backend..." -ForegroundColor Yellow
dotnet restore
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed" }
dotnet build -c Release
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }
dotnet publish src/WinGate.Web -c Release -o publish/WinGate.Web -p:SkipFrontendBuild=true
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# Create Windows Service
Write-Host "[4/4] Registering Windows Service..." -ForegroundColor Yellow
$dll = Join-Path $pwd 'publish\WinGate.Web\WinGate.Web.dll'
if (-not (Test-Path $dll)) {
    Write-Error "Published assembly not found: $dll"
    exit 1
}
$binaryPath = '"{0}" "{1}"' -f (Get-Command dotnet).Source, $dll
New-Service -Name "WinGate" `
    -BinaryPathName $binaryPath `
    -DisplayName "WinGate Remote Desktop Service" `
    -StartupType Automatic

Write-Host "=== Setup Complete ===" -ForegroundColor Green
Write-Host "Start service: Start-Service WinGate"
Write-Host "Access portal: http://localhost:5000"
