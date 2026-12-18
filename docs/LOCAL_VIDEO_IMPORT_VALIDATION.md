# NOVA : Live Wallpapers — Local Video Import Validation Report

**Document ID:** `DOC-IMPORT-2026`  
**Date:** November 24, 2026  
**Status:** FULLY VALIDATED  

---

## 1. Overview of the Import Workflow

Users can import local videos or images from their PC into My Library:
1. Click **Import Files** button (or press `Ctrl+I`) on `LibraryPage`.
2. Windows `FileOpenPicker` opens, filtered to supported extensions:
   `.mp4`, `.png`, `.jpg`, `.jpeg`, `.gif`, `.webp`, `.bmp`, `.glb`, `.nova`.
3. Selected file is passed to `LibraryService.ImportFileAsync()`.
4. File is copied to managed storage: `%LocalAppData%\NOVA Live\Library\<guid>\<filename>`.
5. SQLite metadata is recorded with `AcquiredVia = "manual_import"`.
6. The card appears in `LibraryPage` with dynamic badge: **"Imported • 4K VIDEO"** (or appropriate resolution/type).
7. User clicks **Set as Wallpaper** on the card.
8. Video runs behind desktop icons.

---

## 2. Safety & Validation Architecture

- **Path Traversal Prevention:** Destination directory is always created using a newly generated GUID: `Path.Combine(_libraryStorageDir, uid.ToString("N"), fileName)`.
- **Magic Byte Validation (`FileAnalyzer.cs`):**
  - Confirms MP4 container header (`ftyp` at offset 4).
  - Confirms PNG header (`89 50 4E 47 0D 0A 1A 0A`).
  - Confirms JPEG header (`FF D8 FF`).
  - Confirms GIF header (`GIF87a` / `GIF89a`).
  - Rejects executable files (`.exe`, `.dll`, `.bat`, `.cmd`, `.ps1`, `.vbs`, `.scr`, `.msi`).
  - Enforces 2 GiB file size ceiling.
- **Duplicate Prevention:**
  - Computes SHA-256 hash of the source file.
  - Queries `wallpaper_files` for existing matching hash. If found, returns existing `Wallpaper` record to prevent disk duplication.
- **Dynamic Tagging (`WallpaperCardViewModel.cs`):**
  - Eliminated hardcoded "NOVA Sample" tags on user-imported media.
  - When `wp.Source?.AcquiredVia == "manual_import"`, card tags display `Imported • {kindStr}`.
  - When `wp.Source?.AcquiredVia == "browser_download"`, card tags display `Downloaded • {kindStr}`.
  - Built-in sample wallpapers retain their proper `NOVA Sample` attribution.

---

## 3. Test Evidence

- `LibraryServiceTests.cs`: 100% Passed.
- `FileAnalyzer` magic byte and security boundary tests: Passed.
- Duplicate detection tests: Passed.
- Card badge dynamic rendering: Passed.
