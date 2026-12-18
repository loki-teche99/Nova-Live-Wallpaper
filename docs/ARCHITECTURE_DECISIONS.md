# NOVA Live — Architecture Decision Records

> Last updated: 2026-11-23

These are the active ADRs for NOVA Live. All ADRs from the blueprint are accepted unless noted.

---

## ADR-1: At most two kinds of resident process

**Status:** Accepted  
**Decision:** NOVA.Agent (headless, tray, power policy, supervision) and one nova-renderer.exe per active animated wallpaper session. NOVA.App starts on demand and can be closed while wallpapers keep playing.  
**Why:** No UI memory cost while wallpaper plays. Agent owns tray independently.

---

## ADR-2: One native renderer executable

**Status:** Accepted  
**Decision:** One nova-renderer.exe hosts Video, GIF, Native 3D, and Web engines as in-process modules, selected per session.  
**Why:** One native codebase and one DesktopBridge client. A crash takes down one monitor's wallpaper, never the UI.

---

## ADR-3: Desktop embedding via DesktopBridge

**Status:** Accepted  
**Decision:** Version-aware DesktopBridge with structural window discovery and self-verification. Fallback is poster frame via IDesktopWallpaper.  
**Why:** Animated embedding relies on undocumented shell behavior [U]. Must be isolated.

---

## ADR-4: Media Foundation + D3D11 for video

**Status:** Accepted  
**Decision:** Start with IMFMediaEngine in DXGI frame-server mode (Design 1). Spike S-05 compares with IMFSourceReader (Design 2). Switch only if Design 2 wins by a measurable margin.  
**Why:** Honest efficiency model. No pretending frame-dropping saves decode work.

---

## ADR-5: Pure deterministic PolicyEngine

**Status:** Accepted  
**Decision:** Power policy is a pure deterministic function inside the Agent. Renderers execute RenderBudget messages.  
**Why:** Testable without hardware: feed a table of inputs, assert outputs.

---

## ADR-6: Named pipes with JSON

**Status:** Accepted  
**Decision:** Windows named pipes with length-prefixed JSON messages, versioned envelope, per-user ACL, client-PID verification.  
**Why:** Low-rate control traffic does not justify protobuf or gRPC. Simple and auditable.

---

## ADR-7: SQLite in WAL mode

**Status:** Accepted  
**Decision:** SQLite via Microsoft.Data.Sqlite, hand-written SQL, forward-only migrations.  
**Why:** Zero cost, zero service, safe to share between App and Agent.

---

## ADR-8: MSIX primary distribution

**Status:** Accepted  
**Decision:** Microsoft Store MSIX as primary, portable ZIP as secondary.  
**Why:** Free signing and hosting path.

---

## ADR-9: No Lively Wallpaper code

**Status:** Accepted  
**Decision:** Lively Wallpaper studied as behavioral reference only. No code copied.  
**Why:** Lively is GPL-3. Copying would force NOVA to be GPL.

---

## ADR-10: Windows App SDK 2.x + .NET 10 LTS

**Status:** Accepted  
**Decision:** Windows App SDK 2.x stable line (pinned to 2.7.0 as of 2026-11-23). .NET 10 LTS (EOL 2028-11-14).  
**Why:** 1.x line is in maintenance with EOL 2026-09-09 (already passed). .NET 8 and 9 EOL 2026-11-10.

---

## ADR-11: Windows 11 x64 only for v1

**Status:** Accepted  
**Decision:** Windows 11 x64 only. No Windows 10 or ARM64 in v1.  
**Why:** Smaller test matrix, cleaner Windows App SDK and API surface.

---

## ADR-12: No backend

**Status:** Accepted  
**Decision:** No backend. Optional remote catalogue is a static JSON on a free static host, signed with an ed25519 key.  
**Why:** Zero cost, nothing to operate.

---

## ADR-UI-1: NOVA Aurora design system

**Status:** New (Phase 1)  
**Decision:** Implement NOVA Aurora as a WinUI ResourceDictionary-based design system built on top of WinUI 3 Fluent resources. Use Mica backdrop, system accent color, theme resources instead of hardcoded hex values. Custom NOVA tokens for NOVA-specific semantic colors (e.g., gradient brushes for hero sections, card surfaces).  
**Why:** Blueprint section 17.1 specifies using WinUI theme resources so Fluent behavior (theme switching, high contrast, accent color, focus visuals) comes for free. The master prompt requests a premium, beautiful design. NOVA Aurora is the named design system.

---

## ADR-UI-2: NavigationView layout

**Status:** New (Phase 1)  
**Decision:** Use WinUI 3 NavigationView with PaneDisplayMode Auto (collapses to icons below 640px, expanded above 1008px per blueprint Section 17.1 density spec). Top items: Home, Online, Downloads (InfoBadge), My Library, Favorites. Footer items: Performance Center, Settings.  
**Why:** Blueprint Section 17.2 specifies this exact layout.

---

## Phase 0 Spikes — Status

| Spike | Question | Status |
|---|---|---|
| S-01 | Agent footprint: managed vs NativeAOT | Deferred to Phase 1 completion |
| S-02 | Attach strategy on Windows 11 builds | Phase 2 |
| S-03 | Codec/hardware-decode matrix | Phase 2 |
| S-04 | Apply and first-frame latency | Phase 2 |
| S-05 | MediaEngine vs SourceReader | Phase 2 |
| S-06 | Keyframe stepping at 5fps | Phase 3 |
| S-07 | Efficiency QoS and GPU thread priority | Phase 3 |
| S-08 | Web engine rAF wrapper savings | Phase 6 |
| S-09 | WebP via WIC on clean Win11 | Phase 2 |
| S-10 | WebGL vs native renderer power | Phase 6 |
| S-11 | Download retry after restart | Phase 5 |
| S-12 | Store registration from India | Phase 9 |
| S-13 | Battery power measurement method | Phase 3 |
| S-14 | Per-process GPU engine counters | Phase 3 |
