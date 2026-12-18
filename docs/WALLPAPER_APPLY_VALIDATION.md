# Wallpaper Apply Validation

- Static and dynamic wallpaper application paths are wired through `WallpaperApplier`.
- Stop responses now distinguish confirmed stop from failure.
- Native renderer attachment failure returns a process failure.
- Release package contains `Nova.Agent.exe` and `nova-renderer.exe`.

The current acknowledgement remains process/IPC based; a full first-frame-presented acknowledgement and rollback of a previous live session require further integration work.
