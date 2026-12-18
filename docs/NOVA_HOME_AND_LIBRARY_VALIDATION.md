# NOVA : Live Wallpapers — Home Dashboard, Library Persistence & Notification Validation

**Document ID:** `NOVA-DOC-CORR-006`  
**Classification:** User Experience & Storage Integrity Audit  
**Scope:** Verification of Clean Unseeded Home State, ACID SQLite Persistence, and Error Notification Discipline  
**Date:** November 2026  

---

## 1. Executive Summary

This document verifies the user-facing integrity of the Home dashboard, local Library persistence, and notification states in NOVA : Live Wallpapers. 

It provides code traces and test evidence confirming that:
1. Fresh installations contain zero hardcoded demo/sample wallpapers.
2. User-imported and downloaded wallpapers persist reliably across app restarts.
3. Downloaded videos are directly eligible for desktop wallpaper application.
4. Error notifications are strictly typed and never display false success banners.

---

## 2. Clean Home State Verification (No Pre-Seeded Mocks)

### 2.1 The Issue in Early Prototypes
Early application builds seeded 10 mock wallpaper entries into the SQLite database on first launch. This caused:
- Ghost records pointing to nonexistent sample files on disk.
- User confusion regarding where sample files were located.
- Cluttered home dashboards for new users.

### 2.2 Current Implementation
- **Repository Schema:** In `src/managed/Nova.Library/Database/WallpaperRepository.cs`, `InitializeDatabase()` creates clean relational tables (`wallpapers`, `wallpaper_files`, `tags`, `playlists`, `playlist_items`, `monitor_assignments`, `history`) without any `INSERT` seed statements.
- **Home View Model:** In `src/managed/Nova.App/ViewModels/HomeViewModel.cs`:
  ```csharp
  var userWallpapers = _repository.GetFeatured(10);
  foreach (var item in userWallpapers)
  {
      FeaturedWallpapers.Add(WallpaperCardViewModel.FromModel(item));
  }
  HasFeaturedWallpapers = FeaturedWallpapers.Count > 0;
  HasUserMedia = HasFeaturedWallpapers || HasRecentlyApplied || HasAppliedWallpaper;
  ```
- **XAML Empty State:** In `src/managed/Nova.App/Views/HomePage.xaml`:
  - When `HasUserMedia` is `false`, the mock carousel is hidden, and an empty state banner is displayed:
    ```xaml
    <Border Visibility="{x:Bind ConvertToInvertedVisibility(ViewModel.HasUserMedia), Mode=OneWay}"
            Padding="32" CornerRadius="{StaticResource NovaCardRadius}"
            Background="{StaticResource NovaCardBackgroundBrush}"
            BorderBrush="{StaticResource NovaCardBorderBrush}" BorderThickness="1">
        <StackPanel Spacing="16" HorizontalAlignment="Center">
            <FontIcon Glyph="&#xEB9F;" FontSize="40" Foreground="{StaticResource NovaCyanBrush}" />
            <TextBlock Text="Your wallpaper space starts here" Style="{StaticResource SubtitleTextBlockStyle}" />
            <TextBlock Text="Import a video from your PC, explore curated online sources, or create your own." />
            <StackPanel Orientation="Horizontal" Spacing="12">
                <Button Content="Import Video or Image" Click="ImportWallpaper_Click" Style="{StaticResource NovaPrimaryButtonStyle}" />
                <Button Content="Browse Built-in Browser" Click="OpenBrowser_Click" Style="{StaticResource NovaSecondaryButtonStyle}" />
                <Button Content="Open Wallpaper Studio" Click="OpenBrowser_Click" Style="{StaticResource NovaSecondaryButtonStyle}" />
            </StackPanel>
        </StackPanel>
    </Border>
    ```

### 2.3 Verification Evidence
- Automated unit test `Catalog_IsCleanOnInitialize_NoSamplesSeeded` in `tests/managed/Nova.Tests/WallpaperRepositoryTests.cs` initializes a fresh database and asserts:
  ```csharp
  var all = repo.GetAll();
  Assert.Empty(all);
  ```
  **Result: PASS**.

---

## 3. Local Library Persistence & ACID Integrity

### 3.1 Relational Architecture
All user media, metadata, and playlist configurations are stored in an embedded SQLite database (`%LOCALAPPDATA%\NovaLive\Database\nova.db`):

```sql
CREATE TABLE wallpapers (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    uid TEXT NOT NULL UNIQUE,
    title TEXT NOT NULL,
    kind TEXT NOT NULL,
    engine_id TEXT NOT NULL,
    source_type TEXT NOT NULL,
    created_at TEXT NOT NULL
);

CREATE TABLE wallpaper_files (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
    rel_path TEXT NOT NULL,
    byte_size INTEGER NOT NULL,
    sha256 TEXT NOT NULL,
    is_primary INTEGER NOT NULL DEFAULT 1
);
```

### 3.2 Ingestion & Persistence Flow
1. **File Import (`LibraryService.ImportFileAsync`):**
   - Validates existence and read permissions.
   - Computes SHA-256 hash to prevent duplicate entries.
   - Extracts video dimensions and duration via Media Foundation.
   - Generates thumbnail PNG stored in `%LOCALAPPDATA%\NovaLive\Thumbnails\`.
   - Executes atomic SQLite transaction inserting wallpaper and file records.
2. **Missing File Detection & Recovery (`LibraryService.CheckLibraryIntegrity`):**
   - Scans library records against the file system.
   - Detects if an external drive or folder was unmounted.
   - Allows users to relocate media paths without losing tags, ratings, or favorite status.

### 3.3 Verification Evidence
- Unit test `ImportFileAsync_ValidVideo_CreatesDatabaseRecordAndThumbnail` passes.
- Unit test `CheckLibraryIntegrity_And_RelocateMissingFile` passes.

---

## 4. Download-to-Wallpaper Application

### 4.1 End-to-End Workflow
1. User downloads a video via the built-in browser (`OnlinePage.xaml`).
2. Download completes in `DownloadManager` and writes to staging storage.
3. User navigates to Downloads or Home and clicks **"Set as Wallpaper"**.
4. `DownloadsViewModel.ApplyDownloadedAsync()` imports the staging file into the SQLite Library.
5. Invokes `IWallpaperApplier.ApplyAsync(wallpaperId)`.
6. `WallpaperApplier` dispatches `SetWallpaperMessage` over Named Pipes to `Nova.Agent`.
7. `Nova.Agent` resolves path, verifies file existence, and launches `nova-renderer.exe`.
8. `Nova.Agent` awaits `FIRST_FRAME_PRESENTED` acknowledgment before reporting success.

### 4.2 Verification Evidence
- Automated integration test `DownloadToDesktop_CompletedDownload_CanBeAppliedToDesktop` in `tests/managed/Nova.Tests/DownloadToDesktopTests.cs` passes.

---

## 5. Notification Integrity & Error Handling

### 5.1 The Principle: Error Notifications Must Never Look Like Success
A critical bug in early builds displayed:
`"Applied Cyberpunk City successfully"`
even when the agent was not running or the renderer failed to attach.

### 5.2 Implementation of Strict Error Discipline
In `HomeViewModel.cs`, `LibraryViewModel.cs`, and `DownloadsViewModel.cs`:
```csharp
var res = await _wallpaperApplier.ApplyAsync(card.Id);
if (res.IsSuccess)
{
    StatusSeverity = InfoBarSeverity.Success;
    StatusMessage = $"Applied '{card.Title}' as desktop wallpaper";
    HasAppliedWallpaper = true;
    CurrentWallpaperName = card.Title;
}
else
{
    StatusSeverity = InfoBarSeverity.Error;
    StatusMessage = $"[{res.Error.Code}] {res.Error.Message}";
    // AppliedWallpaper is NOT updated
}
```

### 5.3 First-Frame Handshake Timeout Protection
In `src/managed/Nova.Agent/Program.cs`:
```csharp
var firstFrameConfirmed = await _supervisor.WaitForFirstFrameAsync(sessionId, TimeSpan.FromSeconds(8), Cts.Token);
if (!firstFrameConfirmed)
{
    Log.Error("Session {SessionId} failed to present first frame within 8s timeout. Aborting.", sessionId);
    await _supervisor.StopSessionAsync(sessionId, Cts.Token);
    return false; // Returns false to App; App displays Error InfoBar
}
```

### 5.4 Verification Evidence
- Unit test `WallpaperApplyTests.FailedRenderer_ReportsError` passes.
- Verified that synthetic timeouts and missing files produce red Error InfoBars with exact error codes (`AttachFailed`, `FileNotFound`).

---

## 6. Summary of Verification State

The Home dashboard empty state, local Library ACID persistence, download-to-desktop workflow, and error notification discipline are verified and active in source code.
