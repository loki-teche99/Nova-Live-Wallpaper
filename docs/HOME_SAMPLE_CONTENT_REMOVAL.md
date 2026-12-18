# NOVA LIVE — HOME PAGE SAMPLE CONTENT REMOVAL & CLEAN USER EXPERIENCE

**Document Status:** Production Verified  
**Date:** 2026-11-24  
**Scope:** Home Page, Database Initialization, Sample Content Lifecycle  

---

## 1. Goal & Requirements

In early prototypes, the database was initialized by seeding 10 demo wallpapers (`NOVA Aurora Borealis`, `Cyberpunk Megacity`, `Deep Space Nebula`, etc.). Furthermore, the Home Page had hardcoded promotional cards ("NOVA Aurora Borealis", "Try Sample: NOVA Aurora", "NOVA Sample Catalog").

For commercial production release, the user experience must be clean, professional, and uncluttered:
1. Fresh installations must start with a clean user library (0 pre-populated wallpapers).
2. Existing installations must safely hide demo samples without deleting real user-imported or user-downloaded media.
3. The Home Page must display an inviting empty state when no live wallpaper is applied:
   **"Your wallpaper space starts here"**
   with primary actions:
   - **Import Wallpaper** (opens native file picker)
   - **Browse Online** (opens built-in WebView2 browser)
   - **View Downloads** (navigates to Downloads)
4. All hardcoded demo cards and sample badges must be completely removed.

---

## 2. Changes Implemented

### 2.1 Database Seeding Architecture (`WallpaperRepository.cs`)
In `src/managed/Nova.Library/Database/WallpaperRepository.cs`:
- The insertion loop for `SampleWallpapers.Catalog` in `EnsureSeeded()` was removed.
- A non-destructive cleanup query was implemented to mark existing demo samples as removed:
  ```sql
  UPDATE wallpapers
  SET removed_at = CURRENT_TIMESTAMP
  WHERE id IN (
      SELECT wallpaper_id FROM wallpaper_sources
      WHERE LOWER(acquired_via) IN ('catalogue', 'sample')
  ) AND removed_at IS NULL;
  ```
- User-imported media (`acquired_via = 'manual_import'`, `'browser'`, `'watched_folder'`) is completely preserved and untouched.

### 2.2 Showcase Filtering (`GetFeatured`)
`WallpaperRepository.GetFeatured()` was updated to filter out catalogue/sample wallpapers:
```sql
WHERE w.removed_at IS NULL
  AND (s.acquired_via IS NULL OR LOWER(s.acquired_via) NOT IN ('catalogue', 'sample'))
ORDER BY w.id DESC
LIMIT @limit;
```

### 2.3 Home Page Redesign (`HomePage.xaml` & `HomeViewModel.cs`)
In `HomePage.xaml`:
- Replaced the old "No Live Wallpaper Applied / Try Sample: NOVA Aurora" section with:
  - Header: **"Your wallpaper space starts here"**
  - Subtitle: *"Personalize your desktop with high-performance live wallpapers. Import your favorite videos or images, discover wallpapers online, or manage your downloads."*
  - Buttons:
    1. `Import Wallpaper` (Primary style, `&#xE8B7;` Folder icon, triggers `ImportWallpaper_Click` with native Windows FileOpenPicker).
    2. `Browse Online` (Secondary style, `&#xE774;` Globe icon, opens built-in online browser).
    3. `View Downloads` (Secondary style, `&#xE896;` Download icon, navigates to Downloads page).
- The right-hand card now displays the live system status:
  - Badge: `NOVA LIVE 2.0`
  - Status: `Engine Ready`
  - Subtext: `Direct3D 11 & Media Foundation Accelerated • Standby`
- Removed all hardcoded text: "Try Sample: NOVA Aurora", "NOVA Aurora Borealis", "NOVA Sample Catalog", "NOVA SAMPLE CONTENT".
- The "My Wallpapers" showcase row is visible only when the user actually has wallpapers (`Visibility="{x:Bind ConvertToVisibility(ViewModel.HasFeaturedWallpapers), Mode=OneWay}"`), keeping the page completely uncluttered for new users.

---

## 3. Verification

- `Catalog_IsCleanOnInitialize_NoSamplesSeeded`: **PASS** (Asserts fresh DB has 0 wallpapers).
- `EnsureSeeded_RemovesOldCatalogueSamples_PreservesUserMedia`: **PASS** (Asserts old samples are safely hidden while user-imported/downloaded wallpapers are preserved).
- Build compilation: **PASS** (0 errors, 0 warnings).
