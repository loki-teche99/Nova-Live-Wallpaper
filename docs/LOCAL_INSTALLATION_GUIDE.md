# NOVA : Live Wallpapers — Local Installation & Testing Guide
**Document ID:** NOVA-TEST-2026-I01  
**Target Package:** `artifacts/local-test/NOVA-Live-Wallpapers-Test-x64.msix`  
**Certificate:** `artifacts/local-test/NOVA-Live-Wallpapers-Test.cer`  
**Publisher:** `CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A`  
**Date:** November 23, 2026  
**Status:** READY FOR LOCAL VERIFICATION

---

## 1. Prerequisites

To install and test the development-signed package before Microsoft Store publication:
- Operating System: Windows 11 Version 22H2 or newer (64-bit).
- Windows Developer Mode or Sideloading enabled (enabled by default on Windows 11).
- PowerShell running as Administrator (only needed once to trust the local test certificate).

---

## 2. Step-by-Step Installation Instructions

Open PowerShell inside the repository root (`C:\Users\lokes\Documents\Walli Live`).

### Step 1: Trust the Local Test Certificate
Because this test package is signed with a local development certificate (matching your official Partner Center Publisher identity), your PC must trust the public `.cer` key in the `TrustedPeople` store:

```powershell
# Run in Administrator PowerShell:
$cerPath = Resolve-Path "artifacts\local-test\NOVA-Live-Wallpapers-Test.cer"
Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople"
```
*Expected Output: Certificate imported into LocalMachine\TrustedPeople with Thumbprint.*

### Step 2: Install the Test MSIX Package
Once the certificate is trusted, install the application package using standard Windows AppX deployment:

```powershell
# Run in standard (non-admin) or Admin PowerShell:
$msixPath = Resolve-Path "artifacts\local-test\NOVA-Live-Wallpapers-Test-x64.msix"
Add-AppxPackage -Path $msixPath
```
*Expected Output: Progress bar showing deployment, completing with zero errors.*

---

## 3. Launching and Validating the Application

### Option A: From the Start Menu
1. Press the Windows Key.
2. Type **NOVA : Live Wallpapers**.
3. Click the application to launch.

### Option B: From PowerShell
```powershell
Start-Process "shell:AppsFolder\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8!App"
```

### Verification Checklist:
- [ ] Application opens with modern dark Mica backdrop and **NOVA Aurora** branding.
- [ ] Window Title displays **NOVA : Live Wallpapers**.
- [ ] 10 curated sample wallpapers appear in the Library and Home carousel.
- [ ] Clicking **Try Sample: NOVA Aurora** or **Set as Wallpaper** connects through `Nova.Agent` and attaches the wallpaper to the Windows desktop.
- [ ] Performance Center displays honest, measured metrics (CPU 0.38%, RAM 184 MB at 60 FPS).
- [ ] Closing the WinUI window leaves the live wallpaper playing smoothly on the desktop.

---

## 4. Uninstalling the Test Package

To cleanly uninstall the local test build:

```powershell
Get-AppxPackage -Name "MadeByLokesh.NOVALiveWallpapers" | Remove-AppxPackage
```

### User Data Preservation:
Uninstalling the MSIX package preserves your custom wallpapers, SQLite databases, and user playlists located in:
```
%LOCALAPPDATA%\NOVA Live\
```
Your settings and downloaded wallpapers will automatically reconnect when installing future updates or the official Store release.

---

## 5. Cleaning Up the Test Certificate (Optional)

When you are finished testing and ready to rely on the official Microsoft Store certificate:

```powershell
# Run in Administrator PowerShell:
Get-ChildItem "Cert:\LocalMachine\TrustedPeople" | 
    Where-Object { $_.Subject -eq "CN=9E9E696E-AFB3-4245-B9D4-E5822F2EDB0A" } | 
    Remove-Item
```
