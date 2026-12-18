// Nova.Library – SQLite Database Migrations & Initial Schema
// Blueprint: Section 13.3 – SQLite schema, Section 13.4 – Forward-only migrations

namespace Nova.Library.Database;

public static class SchemaMigrations
{
    public const int CurrentVersion = 1;

    public static readonly string InitialSchema_V1 = """
        PRAGMA foreign_keys = ON;
        PRAGMA journal_mode = WAL;
        PRAGMA busy_timeout = 5000;

        CREATE TABLE IF NOT EXISTS library_roots (
          id INTEGER PRIMARY KEY,
          path TEXT NOT NULL,
          library_guid TEXT NOT NULL UNIQUE,
          is_active INTEGER NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS engines (
          id TEXT PRIMARY KEY,
          display_name TEXT NOT NULL,
          min_contract_version INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS wallpapers (
          id INTEGER PRIMARY KEY,
          uid TEXT NOT NULL UNIQUE,
          title TEXT NOT NULL,
          kind TEXT NOT NULL CHECK (kind IN ('image','video','animated','interactive','model')),
          engine_id TEXT NOT NULL REFERENCES engines(id),
          resource_class TEXT CHECK (resource_class IN ('low','medium','high')),
          resource_class_source TEXT CHECK (resource_class_source IN ('provisional','measured')),
          imported_at TEXT NOT NULL,
          last_applied_at TEXT,
          removed_at TEXT
        );
        CREATE INDEX IF NOT EXISTS ix_wallpapers_kind ON wallpapers(kind) WHERE removed_at IS NULL;
        CREATE INDEX IF NOT EXISTS ix_wallpapers_applied ON wallpapers(last_applied_at DESC);

        CREATE TABLE IF NOT EXISTS wallpaper_files (
          id INTEGER PRIMARY KEY,
          wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
          role TEXT NOT NULL CHECK (role IN ('original','variant','depth_map','poster','thumbnail','package')),
          variant_of INTEGER REFERENCES wallpaper_files(id) ON DELETE CASCADE,
          rel_path TEXT NOT NULL,
          sha256 TEXT NOT NULL,
          size_bytes INTEGER NOT NULL,
          mtime_utc TEXT,
          mime TEXT, width INTEGER, height INTEGER,
          fps_num INTEGER, fps_den INTEGER, duration_ms INTEGER,
          codec TEXT, has_audio INTEGER, bitrate INTEGER,
          analysis_json TEXT,
          status TEXT NOT NULL DEFAULT 'present' CHECK (status IN ('present','missing','changed','quarantined'))
        );
        CREATE UNIQUE INDEX IF NOT EXISTS ux_files_original_hash ON wallpaper_files(sha256) WHERE role = 'original';
        CREATE INDEX IF NOT EXISTS ix_files_wallpaper ON wallpaper_files(wallpaper_id);
        CREATE INDEX IF NOT EXISTS ix_files_status ON wallpaper_files(status) WHERE status <> 'present';

        CREATE TABLE IF NOT EXISTS wallpaper_sources (
          wallpaper_id INTEGER PRIMARY KEY REFERENCES wallpapers(id) ON DELETE CASCADE,
          acquired_via TEXT NOT NULL CHECK (acquired_via IN ('browser','manual_import','watched_folder','catalogue','package')),
          file_url TEXT, page_url TEXT, site_domain TEXT,
          creator TEXT, creator_url TEXT,
          licence_name TEXT, licence_url TEXT, attribution_text TEXT,
          licence_status TEXT NOT NULL DEFAULT 'unknown' CHECK (licence_status IN ('unknown','site_hint','user_entered','verified_package'))
        );

        CREATE TABLE IF NOT EXISTS websites (
          id INTEGER PRIMARY KEY,
          name TEXT NOT NULL,
          url TEXT NOT NULL UNIQUE,
          favicon_path TEXT,
          licence_hint_url TEXT,
          sort_order INTEGER NOT NULL DEFAULT 0,
          is_builtin INTEGER NOT NULL DEFAULT 0,
          hidden INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE IF NOT EXISTS browser_history (
          id INTEGER PRIMARY KEY,
          url TEXT NOT NULL, title TEXT,
          visited_at TEXT NOT NULL,
          website_id INTEGER REFERENCES websites(id) ON DELETE SET NULL
        );
        CREATE INDEX IF NOT EXISTS ix_history_time ON browser_history(visited_at DESC);

        CREATE TABLE IF NOT EXISTS downloads (
          id INTEGER PRIMARY KEY,
          uid TEXT NOT NULL UNIQUE,
          url TEXT NOT NULL, page_url TEXT, file_name TEXT NOT NULL,
          staging_path TEXT,
          state TEXT NOT NULL CHECK (state IN ('detected','downloading','paused','interrupted','verifying','quarantined','finalizing','completed','failed','cancelled','rejected')),
          bytes_received INTEGER NOT NULL DEFAULT 0,
          total_bytes INTEGER,
          mime TEXT, sha256 TEXT,
          interrupt_reason TEXT, error_code TEXT,
          started_at TEXT NOT NULL, completed_at TEXT,
          is_unread INTEGER NOT NULL DEFAULT 0,
          website_id INTEGER REFERENCES websites(id) ON DELETE SET NULL,
          wallpaper_id INTEGER REFERENCES wallpapers(id) ON DELETE SET NULL
        );
        CREATE INDEX IF NOT EXISTS ix_downloads_state ON downloads(state);
        CREATE INDEX IF NOT EXISTS ix_downloads_unread ON downloads(is_unread) WHERE is_unread = 1;

        CREATE TABLE IF NOT EXISTS favorites (
          wallpaper_id INTEGER PRIMARY KEY REFERENCES wallpapers(id) ON DELETE CASCADE,
          added_at TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS collections (
          id INTEGER PRIMARY KEY,
          name TEXT NOT NULL UNIQUE,
          kind TEXT NOT NULL DEFAULT 'manual' CHECK (kind IN ('manual','playlist')),
          created_at TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS collection_items (
          collection_id INTEGER NOT NULL REFERENCES collections(id) ON DELETE CASCADE,
          wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
          position INTEGER NOT NULL,
          PRIMARY KEY (collection_id, wallpaper_id)
        );

        CREATE TABLE IF NOT EXISTS power_profiles (
          id TEXT PRIMARY KEY,
          fps_target INTEGER NOT NULL,
          resolution_scale REAL NOT NULL,
          audio_allowed INTEGER NOT NULL,
          is_builtin INTEGER NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS monitor_profiles (
          monitor_key TEXT PRIMARY KEY,
          friendly_name TEXT,
          last_seen_at TEXT,
          ceiling_profile TEXT REFERENCES power_profiles(id),
          fps_limit INTEGER,
          pause_on_fullscreen INTEGER NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS monitor_assignments (
          monitor_key TEXT PRIMARY KEY REFERENCES monitor_profiles(monitor_key) ON DELETE CASCADE,
          wallpaper_id INTEGER REFERENCES wallpapers(id) ON DELETE SET NULL,
          mode TEXT NOT NULL DEFAULT 'single' CHECK (mode IN ('single','duplicate','span')),
          original_wallpaper_path TEXT,
          applied_at TEXT
        );

        CREATE TABLE IF NOT EXISTS wallpaper_settings (
          wallpaper_id INTEGER NOT NULL REFERENCES wallpapers(id) ON DELETE CASCADE,
          scope TEXT NOT NULL,
          key TEXT NOT NULL,
          value_json TEXT NOT NULL,
          PRIMARY KEY (wallpaper_id, scope, key)
        );

        CREATE TABLE IF NOT EXISTS performance_observations (
          id INTEGER PRIMARY KEY,
          wallpaper_id INTEGER REFERENCES wallpapers(id) ON DELETE CASCADE,
          monitor_key TEXT, engine_id TEXT, profile_id TEXT,
          observed_at TEXT NOT NULL, duration_s INTEGER NOT NULL,
          power_source TEXT CHECK (power_source IN ('ac','battery','unknown')),
          cpu_pct_avg REAL, gpu3d_pct_avg REAL, gpu_decode_pct_avg REAL,
          working_set_mb REAL, private_mb REAL,
          fps_avg REAL, frame_time_p95_ms REAL
        );
        CREATE INDEX IF NOT EXISTS ix_perf_wallpaper_time ON performance_observations(wallpaper_id, observed_at DESC);

        CREATE TABLE IF NOT EXISTS user_preferences (
          key TEXT PRIMARY KEY,
          value_json TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS pending_ops (
          id INTEGER PRIMARY KEY,
          kind TEXT NOT NULL,
          payload_json TEXT NOT NULL,
          created_at TEXT NOT NULL
        );

        -- Seed initial engine entries
        INSERT OR IGNORE INTO engines (id, display_name, min_contract_version) VALUES
          ('static', 'Static Image Engine', 1),
          ('video', 'Media Foundation Video Engine', 1),
          ('gif', 'WIC Animated GIF Engine', 1),
          ('web', 'WebView2 Interactive Engine', 1),
          ('native3d', 'Direct3D 11 glTF Engine', 1);

        -- Seed built-in power profiles
        INSERT OR IGNORE INTO power_profiles (id, fps_target, resolution_scale, audio_allowed, is_builtin) VALUES
          ('performance', 60, 1.0, 1, 1),
          ('balanced', 30, 1.0, 0, 1),
          ('balanced_lite', 30, 0.75, 0, 1),
          ('eco', 15, 0.75, 0, 1),
          ('ultra_eco', 5, 0.5, 0, 1),
          ('suspended', 0, 0.0, 0, 1);

        -- Seed default website directory tiles (blueprint Section 12.1)
        INSERT OR IGNORE INTO websites (id, name, url, licence_hint_url, sort_order, is_builtin) VALUES
          (1, 'Pexels', 'https://www.pexels.com', 'https://www.pexels.com/license/', 1, 1),
          (2, 'Pixabay', 'https://pixabay.com', 'https://pixabay.com/service/license-summary/', 2, 1),
          (3, 'Wikimedia Commons', 'https://commons.wikimedia.org', 'https://commons.wikimedia.org/wiki/Commons:Reusing_content_outside_Wikimedia', 3, 1),
          (4, 'Openverse', 'https://openverse.org', 'https://openverse.org/about', 4, 1),
          (5, 'Poly Haven', 'https://polyhaven.com', 'https://polyhaven.com/license', 5, 1);
        """;
}
