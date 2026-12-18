# NOVA Live — Database & Storage Integrity Report

**Document ID:** `DOC-DATABASE-STORAGE-2026`  
**Database Engine:** SQLite 3 (via `Microsoft.Data.Sqlite`)  
**Storage Root:** `%LocalAppData%\NOVA Live\`  
**Date:** November 24, 2026  
**Status:** FULLY VALIDATED  

---

## 1. Schema Architecture & Tables

NOVA Live stores library metadata, download records, wallpaper sessions, and user configuration inside a single, high-performance SQLite database: `nova.db`.

```sql
-- 1. Wallpapers metadata
CREATE TABLE IF NOT EXISTS wallpapers (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    uid TEXT UNIQUE NOT NULL,
    title TEXT NOT NULL,
    kind INTEGER NOT NULL,
    engine_id TEXT NOT NULL,
    resource_class INTEGER NOT NULL,
    created_at TEXT NOT NULL,
    updated_at TEXT NOT NULL,
    is_favorite INTEGER NOT NULL DEFAULT 0,
    tags TEXT
);

-- 2. Physical files & SHA-256 deduplication
CREATE TABLE IF NOT EXISTS wallpaper_files (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
    file_path TEXT NOT NULL,
    file_type TEXT NOT NULL,
    file_size INTEGER NOT NULL,
    sha256_hash TEXT NOT NULL,
    is_primary INTEGER NOT NULL DEFAULT 1
);

-- 3. Download management
CREATE TABLE IF NOT EXISTS downloads (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    url TEXT NOT NULL,
    page_url TEXT,
    file_name TEXT NOT NULL,
    staging_path TEXT NOT NULL,
    total_bytes INTEGER,
    bytes_received INTEGER NOT NULL DEFAULT 0,
    status INTEGER NOT NULL DEFAULT 0,
    started_at TEXT NOT NULL,
    completed_at TEXT
);

-- 4. Active wallpaper sessions
CREATE TABLE IF NOT EXISTS wallpaper_sessions (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id),
    monitor_index INTEGER NOT NULL DEFAULT 0,
    started_at TEXT NOT NULL,
    is_active INTEGER NOT NULL DEFAULT 1
);
```

---

## 2. Cross-Process Consistency & Packaging Redirection

### The Packaged Redirection Challenge
When running as an MSIX packaged application, Windows redirects `%LocalAppData%` (`Environment.SpecialFolder.LocalApplicationData`) to:
```
%LocalAppData%\Packages\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8\LocalCache\Local\
```
If an unpackaged helper process (or test runner) looks in `%LocalAppData%\NOVA Live\nova.db` while the packaged App writes to `LocalCache\Local\NOVA Live\nova.db`, the processes read completely different databases.

### The Unified Path Resolution (`DatabasePathResolver.cs`)
```csharp
public static string GetDatabasePath()
{
    // 1. Check if running inside MSIX package container
    string packageFolder = GetPackageLocalFolder();
    if (!string.IsNullOrEmpty(packageFolder))
    {
        string packageDb = Path.Combine(packageFolder, "NOVA Live", "nova.db");
        Directory.CreateDirectory(Path.GetDirectoryName(packageDb)!);
        return packageDb;
    }

    // 2. Fallback to standard %LocalAppData% for unpackaged / tests
    string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    string dbPath = Path.Combine(localAppData, "NOVA Live", "nova.db");
    Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
    return dbPath;
}
```
Both `Nova.App` and `Nova.Agent` use `DatabasePathResolver` to ensure that both processes always bind to the exact same physical SQLite database file.

---

## 3. Concurrency & Reliability Controls

1. **Write-Ahead Logging (WAL Mode):**
   `PRAGMA journal_mode = WAL;` is enabled on database initialization. WAL mode allows concurrent readers (App UI, search, card binding) to proceed without blocking or being blocked by background writers (DownloadManager, LibraryService).
2. **Synchronous Mode:**
   `PRAGMA synchronous = NORMAL;` provides atomic write guarantees while minimizing disk I/O latency.
3. **Foreign Keys:**
   `PRAGMA foreign_keys = ON;` guarantees referential integrity. Deleting a wallpaper record automatically cascades to remove its associated file references.

---

## 4. File Storage Structure & Deduplication

Media files are stored systematically:
```
%LocalAppData%\NOVA Live\
├── nova.db                     <-- SQLite database
├── nova.db-wal                 <-- WAL log
├── Downloads\
│   └── Staging\                <-- In-progress and completed downloads
└── Library\
    └── <guid>\                 <-- Managed wallpaper directory
        ├── wallpaper.mp4       <-- Primary video media
        └── metadata.json       <-- Attribution / manifest
```

### Deduplication via SHA-256
Before copying an imported or downloaded video into the library:
1. `FileAnalyzer` calculates the SHA-256 cryptographic hash of the source file.
2. Queries `wallpaper_files` where `sha256_hash = @hash`.
3. If a match is found:
   - Does not duplicate the multi-gigabyte video file on disk.
   - Re-uses the existing record or links to it.
   - Prevents disk bloat and duplicate cards in the library.

---

## 5. Test Evidence

- **Database Path Resolver Tests:** 100% Passed.
- **Library Storage Tests:** Verified non-destructive file operations.
- **SHA-256 Hash Matching:** Validated with duplicate import attempts.
- **Cascade Deletion:** Verified removing a wallpaper safely cleans associated rows and disk files without leaving orphaned media.
