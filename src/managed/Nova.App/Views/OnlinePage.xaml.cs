// Nova.App – Online WebView2 Browser & Download Interception Page
// Blueprint: Section 12 – Embedded browser and download manager, T-11 to T-14

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Web.WebView2.Core;
using Nova.Library.Services;
using Windows.System;

namespace Nova.App.Views;

public sealed partial class OnlinePage : Page
{
    private readonly IDownloadManager _downloadManager;
    private bool _isCoreWebView2Initialized;
    private string? _pendingUrl;

    public OnlinePage()
    {
        _downloadManager = App.Services.GetRequiredService<IDownloadManager>();
        this.InitializeComponent();
        this.Loaded += OnlinePage_Loaded;
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string targetUrl && !string.IsNullOrWhiteSpace(targetUrl))
        {
            if (_isCoreWebView2Initialized && Browser.CoreWebView2 != null)
            {
                Browser.CoreWebView2.Navigate(targetUrl);
            }
            else
            {
                _pendingUrl = targetUrl;
            }
        }
    }

    private async void OnlinePage_Loaded(object sender, RoutedEventArgs e)
    {
        if (_isCoreWebView2Initialized)
        {
            if (!string.IsNullOrEmpty(_pendingUrl) && Browser.CoreWebView2 != null)
            {
                Browser.CoreWebView2.Navigate(_pendingUrl);
                _pendingUrl = null;
            }
            return;
        }

        try
        {
            await Browser.EnsureCoreWebView2Async();
            _isCoreWebView2Initialized = true;

            Browser.CoreWebView2.DownloadStarting += CoreWebView2_DownloadStarting;
            Browser.CoreWebView2.SourceChanged += CoreWebView2_SourceChanged;
            Browser.CoreWebView2.NewWindowRequested += CoreWebView2_NewWindowRequested;
            Browser.CoreWebView2.ProcessFailed += CoreWebView2_ProcessFailed;

            // Navigate to requested starting directory or default to Pexels
            var startUrl = _pendingUrl ?? "https://www.pexels.com";
            _pendingUrl = null;
            Browser.CoreWebView2.Navigate(startUrl);
        }
        catch (Exception ex)
        {
            DownloadNotification.Severity = InfoBarSeverity.Error;
            DownloadNotification.Title = "Browser Initialization";
            DownloadNotification.Message = $"WebView2 runtime error: {ex.Message}";
            DownloadNotification.IsOpen = true;
        }
    }

    private void CoreWebView2_NewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs args)
    {
        // Keep popup and target=_blank navigation inside NOVA's built-in browser
        args.Handled = true;
        if (!string.IsNullOrEmpty(args.Uri))
        {
            Browser.CoreWebView2?.Navigate(args.Uri);
        }
    }

    private void CoreWebView2_SourceChanged(object? sender, object e)
    {
        if (Browser.Source != null)
        {
            UrlBox.Text = Browser.Source.ToString();
        }
    }

    private void CoreWebView2_ProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs args)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            DownloadNotification.Severity = InfoBarSeverity.Warning;
            DownloadNotification.Title = "Browser Notice";
            DownloadNotification.Message = $"WebView2 process event: {args.ProcessFailedKind}. Recovering...";
            DownloadNotification.IsOpen = true;

            try
            {
                Browser.CoreWebView2?.Reload();
            }
            catch { }
        });
    }

    private void CoreWebView2_DownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs args)
    {
        try
        {
            // Suppress default Edge download flyout
            args.Handled = true;

            var op = args.DownloadOperation;
            var uri = op.Uri;
            var fileName = Path.GetFileName(args.ResultFilePath);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                fileName = $"download_{DateTime.Now:yyyyMMdd_HHmmss}.tmp";
            }

            var stagingDir = (_downloadManager as DownloadManager)?.GetStagingDirectory()
                             ?? Path.Combine(Path.GetTempPath(), "NOVA_Downloads");
            Directory.CreateDirectory(stagingDir);

            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            var stagingPath = Path.Combine(stagingDir, fileName);
            var counter = 1;

            // Atomic filename reservation: create 0-byte placeholder with CreateNew to eliminate TOCTOU race
            while (true)
            {
                try
                {
                    using (var fs = new FileStream(stagingPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite))
                    {
                        // Successfully reserved exclusively
                    }
                    break;
                }
                catch (IOException)
                {
                    fileName = $"{baseName}_{counter++}{ext}";
                    stagingPath = Path.Combine(stagingDir, fileName);
                }
            }
            args.ResultFilePath = stagingPath;

            var downloadItem = _downloadManager.RegisterDownload(
                url: uri,
                pageUrl: Browser.Source?.ToString(),
                fileName: fileName,
                stagingPath: stagingPath,
                totalBytes: op.TotalBytesToReceive > 0 ? op.TotalBytesToReceive : null
            );

            DispatcherQueue.TryEnqueue(() =>
            {
                DownloadNotification.Severity = InfoBarSeverity.Informational;
                DownloadNotification.Title = "Download Started";
                DownloadNotification.Message = $"Capturing \"{fileName}\" into Downloads...";
                DownloadNotification.IsOpen = true;
            });

            var lastUpdate = DateTimeOffset.UtcNow;
            long lastBytes = 0;
            double smoothedSpeed = 0;

            op.BytesReceivedChanged += (s, e) =>
            {
                var now = DateTimeOffset.UtcNow;
                var elapsedMs = (now - lastUpdate).TotalMilliseconds;
                if (elapsedMs >= 180) // 180ms throttling to keep UI smooth and prevent XAML thrashing
                {
                    var dt = elapsedMs / 1000.0;
                    var instantSpeed = (op.BytesReceived - lastBytes) / dt;
                    smoothedSpeed = smoothedSpeed <= 0 ? instantSpeed : (0.65 * smoothedSpeed + 0.35 * instantSpeed);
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
            };

            op.EstimatedEndTimeChanged += (s, e) =>
            {
                try
                {
                    if (op.EstimatedEndTime != null && DateTimeOffset.TryParse(op.EstimatedEndTime, out var finishTime))
                    {
                        var remaining = finishTime - DateTimeOffset.UtcNow;
                        if (remaining.TotalSeconds > 0)
                        {
                            _downloadManager.UpdateProgress(downloadItem.Uid, op.BytesReceived, op.TotalBytesToReceive, smoothedSpeed, remaining);
                        }
                    }
                }
                catch { }
            };

            op.StateChanged += async (s, e) =>
            {
                if (op.State == CoreWebView2DownloadState.Completed)
                {
                    var importRes = await _downloadManager.CompleteDownloadAsync(downloadItem.Uid, autoImport: true);
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        DownloadNotification.Severity = InfoBarSeverity.Success;
                        DownloadNotification.Title = "Download Complete";
                        DownloadNotification.Message = importRes.IsSuccess
                            ? $"\"{fileName}\" downloaded and added to your Library!"
                            : $"\"{fileName}\" downloaded successfully.";
                        DownloadNotification.IsOpen = true;
                    });
                }
                else if (op.State == CoreWebView2DownloadState.Interrupted)
                {
                    _downloadManager.FailDownload(downloadItem.Uid, $"Download interrupted: {op.InterruptReason}");
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        DownloadNotification.Severity = InfoBarSeverity.Error;
                        DownloadNotification.Title = "Download Interrupted";
                        DownloadNotification.Message = $"Download of \"{fileName}\" failed: {op.InterruptReason}";
                        DownloadNotification.IsOpen = true;
                    });
                }
            };
        }
        catch (Exception ex)
        {
            DownloadNotification.Severity = InfoBarSeverity.Warning;
            DownloadNotification.Title = "Download Capture";
            DownloadNotification.Message = $"Could not capture download: {ex.Message}";
            DownloadNotification.IsOpen = true;
        }
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CanGoBack) Browser.GoBack();
    }

    private void ForwardButton_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.CanGoForward) Browser.GoForward();
    }

    private void ReloadButton_Click(object sender, RoutedEventArgs e)
    {
        Browser.Reload();
    }

    private void HomeNavButton_Click(object sender, RoutedEventArgs e)
    {
        Browser.CoreWebView2?.Navigate("https://www.pexels.com");
    }

    private void UrlBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var input = args.QueryText?.Trim();
        if (string.IsNullOrWhiteSpace(input)) return;

        if (input.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            input.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            Browser.CoreWebView2?.Navigate(input);
        }
        else if (input.Contains('.') && !input.Contains(' '))
        {
            Browser.CoreWebView2?.Navigate("https://" + input);
        }
        else
        {
            // Search query on Pexels
            var searchUrl = "https://www.pexels.com/search/" + Uri.EscapeDataString(input);
            Browser.CoreWebView2?.Navigate(searchUrl);
        }
    }

    private void QuickSite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string url })
        {
            Browser.CoreWebView2?.Navigate(url);
        }
    }

    private async void OpenExternal_Click(object sender, RoutedEventArgs e)
    {
        if (Browser.Source != null)
        {
            await Launcher.LaunchUriAsync(Browser.Source);
        }
    }
}
