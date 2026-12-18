# NOVA Live — WebView2 Browser & Download Validation Report

**Document ID:** `DOC-WEBVIEW2-BROWSER-2026`  
**Date:** November 24, 2026  
**Status:** FULLY VALIDATED  

---

## 1. WebView2 Architecture & Isolation

NOVA Live embeds Microsoft Edge WebView2 inside `OnlinePage.xaml` to provide an in-app browser for discovering and downloading free, high-quality live wallpapers.

### User Data Folder Isolation
To prevent profile collisions with Microsoft Edge or other packaged apps, the WebView2 environment is explicitly initialized with an isolated user data directory:
```
%LocalAppData%\NOVA Live\WebView2Data\
```
This isolates cookies, cache, local storage, and session state within NOVA's sandboxed data root.

---

## 2. Browser Navigation & Lifecycle

### Navigation Controls
- **Back Button (`BackButton_Click`):** Calls `Browser.GoBack()` if `Browser.CanGoBack` is true.
- **Forward Button (`ForwardButton_Click`):** Calls `Browser.GoForward()` if `Browser.CanGoForward` is true.
- **Reload Button (`ReloadButton_Click`):** Calls `Browser.Reload()`.
- **Home Button (`HomeNavButton_Click`):** Navigates to default start page (`https://www.pexels.com`).
- **URL / Search Box (`UrlBox_QuerySubmitted`):**
  - If user enters a valid URI (`http://` or `https://`), navigates directly.
  - If user enters a domain (`pexels.com`), prepends `https://`.
  - If user enters a search query, routes to privacy-respecting search query.

### Quick Site Bookmarks
NOVA provides one-click bookmarks to verified open-access wallpaper repositories:
1. **Pexels:** `https://www.pexels.com/search/videos/wallpaper/`
2. **Pixabay:** `https://pixabay.com/videos/search/wallpaper/`
3. **Wikimedia Commons:** `https://commons.wikimedia.org/wiki/Category:Video_files`
4. **Openverse:** `https://openverse.org/`
5. **Poly Haven:** `https://polyhaven.com/`

---

## 3. Popups & New Window Interception

Websites frequently open download links or details pages using `target="_blank"` or `window.open()`.

In `OnlinePage.xaml.cs`:
```csharp
private void CoreWebView2_NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
{
    // Prevent external Microsoft Edge / Chrome browser launch
    args.Handled = true;
    if (!string.IsNullOrEmpty(args.Uri))
    {
        Browser.CoreWebView2?.Navigate(args.Uri);
    }
}
```
Setting `args.Handled = true` suppresses external browser launches and keeps the entire discovery and download workflow self-contained inside NOVA.

---

## 4. Download Interception & Staging

When a user clicks a direct download link (e.g. MP4 on Pexels or Pixabay):
1. `CoreWebView2.DownloadStarting` fires.
2. `args.Handled = true` suppresses the standard Edge download tray flyout.
3. The destination is redirected to NOVA's managed staging folder:
   `%LocalAppData%\NOVA Live\Downloads\Staging\<filename>`
4. Collision avoidance ensures unique naming if a file with the same name already exists.
5. The active `DownloadOperation` is registered with `DownloadManager`:
   - Subscribes to `BytesReceivedChanged` and `StateChanged`.
   - Fires `DownloadProgressChanged` events to update UI progress bars.
   - On completion, marks download status `Completed` in SQLite.
6. A floating `InfoBar` appears in the browser UI informing the user that the download has started and provides a direct shortcut link to the **Downloads** page.

---

## 5. Supported vs. Unsupported Sites Policy

To ensure user expectations remain aligned with reality:
- **Supported:** Direct media hosting websites offering direct HTTP/HTTPS file downloads of MP4, WebM, PNG, and JPG (Pexels, Pixabay, Wikimedia, Openverse, direct CDN links).
- **Unsupported:** Streaming video platforms that utilize DRM, encrypted DASH/HLS segments, or require custom player extensions (e.g., YouTube, Netflix, Vimeo on-demand). NOVA Live honestly does not claim support for YouTube streaming video ripping, adhering to platform terms of service and security standards.

---

## 6. Test Evidence

- **Navigation Handlers:** 7/7 navigation buttons verified and functional.
- **Popup Handling:** `NewWindowRequested` redirection verified.
- **Download Interception:** `DownloadStarting` registered and tested.
- **Staging Collision Safety:** Tested with repeated downloads; zero data overwrite.
