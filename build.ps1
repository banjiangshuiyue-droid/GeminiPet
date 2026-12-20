param(
    [switch]$Release,
    [switch]$SelfContained,
    [switch]$SkipTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

function Resolve-Dotnet {
    $candidates = @(
        (Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"),
        (Join-Path $env:ProgramFiles "dotnet\dotnet.exe")
    )
    foreach ($c in $candidates) {
        if (Test-Path $c) {
            $sdks = & $c --list-sdks 2>$null
            if ($sdks) { return $c }
        }
    }
    $cmd = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    throw "No .NET 8 SDK found. Install via: winget install Microsoft.DotNet.SDK.8"
}

$dotnet = Resolve-Dotnet
Write-Host "Using dotnet SDK: $dotnet" -ForegroundColor Cyan

if (-not $SkipTests) {
    Write-Host "Running unit tests..." -ForegroundColor Cyan
    & $dotnet test (Join-Path $root "tests\GeminiPet.Tests\GeminiPet.Tests.csproj") --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

function Stop-RunningPet {
    $procs = Get-Process -Name "GeminiPet" -ErrorAction SilentlyContinue
    if ($procs) {
        Write-Host "Stopping running GeminiPet.exe before updating..." -ForegroundColor Yellow
        $procs | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 450
    }
}

$proj = Join-Path $root "src\GeminiPet\GeminiPet.csproj"

if ($SelfContained) {
    $outDir = Join-Path $root "dist\GeminiPet-win-x64-standalone"
    Write-Host "Publishing self-contained standalone build to $outDir..." -ForegroundColor Cyan
    & $dotnet publish $proj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o $outDir --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host "Standalone release built: $outDir\GeminiPet.exe" -ForegroundColor Green
}
elseif ($Release) {
    $outDir = Join-Path $root "dist\GeminiPet-win-x64-lite"
    Write-Host "Publishing lightweight framework-dependent single-file build to $outDir..." -ForegroundColor Cyan
    & $dotnet publish $proj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o $outDir --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Stop-RunningPet
    Copy-Item (Join-Path $outDir "GeminiPet.exe") (Join-Path $root "GeminiPet.exe") -Force
    $sizeKb = [math]::Round((Get-Item (Join-Path $root "GeminiPet.exe")).Length / 1KB, 1)
    Write-Host "Release built successfully: $root\GeminiPet.exe ($sizeKb KB)" -ForegroundColor Green
}
else {
    $outDir = Join-Path $root "dist\dev-publish"
    Write-Host "Building lightweight single-file GeminiPet.exe..." -ForegroundColor Cyan
    & $dotnet publish $proj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o $outDir --nologo
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Stop-RunningPet
    Copy-Item (Join-Path $outDir "GeminiPet.exe") (Join-Path $root "GeminiPet.exe") -Force
    $sizeKb = [math]::Round((Get-Item (Join-Path $root "GeminiPet.exe")).Length / 1KB, 1)
    Write-Host "Built v3.0 successfully: $root\GeminiPet.exe ($sizeKb KB)" -ForegroundColor Green
}
