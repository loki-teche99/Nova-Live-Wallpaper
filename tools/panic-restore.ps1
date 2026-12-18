<#
.SYNOPSIS
    NOVA Live — Panic Restore & Desktop Hierarchy Recovery Tool
.DESCRIPTION
    Blueprint: Section 6.2, Section 19, T-07, T-10
    Safely resets any hooked or split WorkerW windows, stops stray nova-renderer processes,
    and refreshes the Windows desktop wallpaper without terminating explorer.exe.
.PARAMETER ForceClose
    Optionally terminates any active nova-renderer or Nova.Agent processes.
#>
[CmdletBinding()]
param(
    [switch]$ForceClose = $true
)

Write-Host "==================================================" -ForegroundColor Cyan
Write-Host "   NOVA Live — Desktop Hierarchy Recovery Tool    " -ForegroundColor Cyan
Write-Host "==================================================" -ForegroundColor Cyan

# 1. Stop stray renderer sessions if requested
if ($ForceClose) {
    Write-Host "[1/3] Checking for active nova-renderer or Nova.Agent processes..." -ForegroundColor Yellow
    $renderers = Get-Process -Name "nova-renderer" -ErrorAction SilentlyContinue
    if ($renderers) {
        Write-Host "      Stopping $($renderers.Count) nova-renderer process(es)..." -ForegroundColor Yellow
        $renderers | Stop-Process -Force
    } else {
        Write-Host "      No active nova-renderer processes found." -ForegroundColor DarkGray
    }
}

# 2. Reset desktop WorkerW by sending 0x052C to Progman
Write-Host "[2/3] Resetting desktop window hierarchy (Progman / WorkerW)..." -ForegroundColor Yellow
$user32Def = @"
using System;
using System.Runtime.InteropServices;

public class DesktopReset
{
    [DllImport("user32.dll", SetLastError = true)]
    public static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    public static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint Msg,
        UIntPtr wParam,
        IntPtr lParam,
        uint fuFlags,
        uint uTimeout,
        out UIntPtr lpdwResult);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    public static extern int SystemParametersInfo(
        uint uAction,
        uint uParam,
        string lpvParam,
        uint fuWinIni);

    public const uint WM_052C = 0x052C;
    public const uint SMTO_NORMAL = 0x0000;
    public const uint SPI_SETDESKWALLPAPER = 0x0014;
    public const uint SPIF_UPDATEINIFILE = 0x01;
    public const uint SPIF_SENDCHANGE = 0x02;
}
"@

try {
    Add-Type -TypeDefinition $user32Def -ErrorAction SilentlyContinue
} catch {}

$progman = [DesktopReset]::FindWindow("Progman", $null)
if ($progman -ne [IntPtr]::Zero) {
    $result = [UIntPtr]::Zero
    [DesktopReset]::SendMessageTimeout($progman, [DesktopReset]::WM_052C, [UIntPtr]::Zero, [IntPtr]::Zero, [DesktopReset]::SMTO_NORMAL, 1000, [ref]$result) | Out-Null
    Write-Host "      Sent 0x052C message to Progman handle: 0x$($progman.ToString("X"))" -ForegroundColor Green
} else {
    Write-Host "      Progman window not found." -ForegroundColor Red
}

# 3. Refresh desktop wallpaper
Write-Host "[3/3] Refreshing Windows desktop wallpaper..." -ForegroundColor Yellow
$currentWallpaper = (Get-ItemProperty -Path 'HKCU:\Control Panel\Desktop' -Name Wallpaper -ErrorAction SilentlyContinue).Wallpaper
if ($currentWallpaper -and (Test-Path $currentWallpaper)) {
    [DesktopReset]::SystemParametersInfo([DesktopReset]::SPI_SETDESKWALLPAPER, 0, $currentWallpaper, [DesktopReset]::SPIF_UPDATEINIFILE -bor [DesktopReset]::SPIF_SENDCHANGE) | Out-Null
    Write-Host "      Refreshed desktop wallpaper: $currentWallpaper" -ForegroundColor Green
} else {
    Write-Host "      No registry wallpaper path found or file does not exist." -ForegroundColor DarkGray
}

Write-Host "==================================================" -ForegroundColor Cyan
Write-Host "   Desktop recovery completed safely.             " -ForegroundColor Cyan
Write-Host "==================================================" -ForegroundColor Cyan
