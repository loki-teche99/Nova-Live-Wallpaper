# NOVA Live — Desktop Attachment Test Harness
# Blueprint: Section 6 – DesktopBridge, Section 23 – Acceptance Testing, T-05 to T-10
# Safety Rule: NEVER modifies user desktop without explicit -Consent flag. Defaults to non-destructive -WindowedPreview.

param(
    [switch]$Consent,
    [switch]$WindowedPreview = $true,
    [string]$EngineKind = "video",
    [string]$WallpaperPath = "",
    [int]$DurationSeconds = 5
)

$ErrorActionPreference = "Stop"

Write-Host "==================================================" -ForegroundColor Cyan
Write-Host "     NOVA Live — Desktop Attachment Test Harness  " -ForegroundColor Cyan
Write-Host "==================================================" -ForegroundColor Cyan

$rendererExe = Join-Path $PSScriptRoot "..\build\native\Debug\nova-renderer.exe"
if (-not (Test-Path $rendererExe)) {
    $rendererExe = Join-Path $PSScriptRoot "..\build\native\Release\nova-renderer.exe"
}

if (-not (Test-Path $rendererExe)) {
    Write-Error "Renderer executable not found. Please build the native solution first."
    exit 1
}

# Resolve sample media if none provided
if ([string]::IsNullOrWhiteSpace($WallpaperPath)) {
    if ($EngineKind -eq "video") {
        $WallpaperPath = "$env:TEMP\nova_test_sample.mp4"
        if (-not (Test-Path $WallpaperPath)) {
            Write-Host "[*] Generating synthetic H.264 test video..." -ForegroundColor Yellow
            & (Join-Path $PSScriptRoot "..\build\native\Debug\nova-native-tests.exe") | Out-Null
        }
    } elseif ($EngineKind -eq "web" -or $EngineKind -eq "interactive") {
        $WallpaperPath = Join-Path $PSScriptRoot "..\packages\web-runtime\model-viewer.html"
    } elseif ($EngineKind -eq "parallax") {
        $WallpaperPath = Join-Path $PSScriptRoot "..\packages\web-runtime\parallax.html"
    } elseif ($EngineKind -eq "audio") {
        $WallpaperPath = Join-Path $PSScriptRoot "..\packages\web-runtime\audio-reactive.html"
    }
}

if (-not $Consent) {
    Write-Host "`n[SAFETY GUARANTEE]" -ForegroundColor Green
    Write-Host "No -Consent flag detected. Running in SAFE WINDOWED PREVIEW mode."
    Write-Host "Your physical Windows desktop wallpaper will NOT be modified or attached to." -ForegroundColor Green
    $argsList = @("--kind", $EngineKind, "--preview", "--wallpaper", $WallpaperPath)
} else {
    Write-Host "`n[USER CONSENT ACTIVE]" -ForegroundColor Magenta
    Write-Host "Explicit consent provided. Testing WorkerW desktop attachment for $DurationSeconds seconds." -ForegroundColor Yellow
    $argsList = @("--kind", $EngineKind, "--wallpaper", $WallpaperPath)
}

Write-Host "`nLaunching: $rendererExe $($argsList -join ' ')" -ForegroundColor Gray
$proc = Start-Process -FilePath $rendererExe -ArgumentList $argsList -PassThru

try {
    Write-Host "[+] Renderer running (PID: $($proc.Id)). Observing for $DurationSeconds seconds..." -ForegroundColor Green
    Start-Sleep -Seconds $DurationSeconds
} finally {
    if (-not $proc.HasExited) {
        Write-Host "[*] Stopping test renderer session..." -ForegroundColor Gray
        Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
    }

    if ($Consent) {
        Write-Host "[*] Restoring desktop state..." -ForegroundColor Gray
        $panicScript = Join-Path $PSScriptRoot "panic-restore.ps1"
        if (Test-Path $panicScript) {
            & $panicScript
        }
    }
}

Write-Host "[✓] Test harness finished safely." -ForegroundColor Green
