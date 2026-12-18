# NOVA LIVE — REAL-TIME DOWNLOAD PROGRESS & PIPELINE VALIDATION

**Document Status:** Production Verified  
**Date:** 2026-11-24  
**Scope:** Embedded WebView2 Browser, DownloadManager, Throttle Buffers, UI Bindings  

---

## 1. Overview & Problem Statement

Historically, wallpaper downloads relied on a 1-second `DispatcherTimer` polling loop that queried the database repeatedly. This resulted in:
- Coarse, jerky progress updates (1-second increments).
- High SQLite lock contention during active multi-megabyte streams.
- Lack of live download speed (MB/s) and estimated time remaining (ETA).
- Progress bar freezes when content length was unknown (`Content-Length: chunked`).

---

## 2. Architecture & Improvements

### 2.1 Event-Driven WebView2 Integration
The polling loop was replaced with direct COM event handlers in `src/managed/Nova.App/Views/OnlinePage.xaml.cs`:
- `op.BytesReceivedChanged`: Fires in real time as network packets are received.
- `op.EstimatedEndTimeChanged`: Provides browser-calculated completion timestamp.
- `op.StateChanged`: Fires upon state transitions (`Completed`, `Interrupted`).

### 2.2 Adaptive Rate Throttling (180ms)
Directly dispatching XAML layout updates on every packet (which can fire hundreds of times per second on high-speed internet) would freeze the UI thread.
`OnlinePage.xaml.cs` implements an adaptive 180ms throttle window:

```csharp
var now = DateTimeOffset.UtcNow;
var elapsedMs = (now - lastUpdate).TotalMilliseconds;
if (elapsedMs >= 180)
{
    var dt = elapsedMs / 1000.0;
    var instantSpeed = (op.BytesReceived - lastBytes) / dt;
    smoothedSpeed = (0.65 * smoothedSpeed + 0.35 * instantSpeed);
    lastUpdate = now;
    lastBytes = op.BytesReceived;

    TimeSpan? eta = null;
    if (op.TotalBytesToReceive > op.BytesReceived && smoothedSpeed > 100)
    {
        var remainingSec = (op.TotalBytesToReceive - op.BytesReceived) / smoothedSpeed;
        eta = TimeSpan.FromSeconds(Math.Min(86400, remainingSec));
    }

    _downloadManager.UpdateProgress(downloadItem.Uid, op.BytesReceived, op.TotalBytesToReceive, smoothedSpeed, eta);
}
```

Database persistence is further throttled to once every 1,000ms per download, completely eliminating SQLite contention.

### 2.3 DownloadItem Model & INotifyPropertyChanged
`DownloadItem` (`src/managed/Nova.Library/Services/DownloadManager.cs`) was upgraded with properties:
- `SpeedBytesPerSec`: Raw speed in bytes/second.
- `EstimatedTimeRemaining`: Estimated time remaining.
- `IsIndeterminate`: `true` when `TotalBytes <= 0` or missing.
- `SpeedDisplay`: Formatted speed (e.g. `5.2 MB/s`, `850 KB/s`).
- `EtaDisplay`: Formatted countdown (e.g. `12s left`, `1m 30s left`).
- `ProgressDisplay`: Combined informative string:
  - Known length: `45.0 MB / 120.0 MB (38%) • 5.2 MB/s • 15s left`
  - Unknown length: `45.0 MB received • 5.2 MB/s`
  - Completed: `120.0 MB • Completed`

### 2.4 State Machine Lifecycle
Downloads progress through distinct stages:

```
[Queued] ──> [Starting] ──> [Downloading] ──> [Finalizing] ──> [Validating] ──> [Importing] ──> [Ready / Completed]
                                 │
                                 └──> [Interrupted / Failed / Cancelled]
```

### 2.5 UI Presentation
In `DownloadsPage.xaml`:
- `ProgressBar.IsIndeterminate` is bound to `{x:Bind IsIndeterminate, Mode=OneWay}`.
- `TextBlock` binds to `{x:Bind ProgressDisplay, Mode=OneWay}`.
- Reactive `DownloadProgressUpdated` and `DownloadStateChanged` events refresh UI collections instantly without any timer polling.

---

## 3. Automated Verification

- `DownloadItem_CalculatesSpeed_Eta_And_IndeterminateCorrectly`: **PASS**
- `DownloadItem_IndeterminateStream_ShowsReceivedMbAndSpeed`: **PASS**
- `DownloadManager_TransitionsThroughStateSequenceCleanly`: **PASS**
- `AutoPause_DoesNotInterrupt_OrPause_BackgroundDownloads`: **PASS**
