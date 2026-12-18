// Nova.App – Wallpaper Studio Page Code-Behind
// Blueprint: Section 15 – Wallpaper Studio

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.ViewModels;
using System.IO;

namespace Nova.App.Views;

public sealed partial class StudioPage : Page
{
    public StudioViewModel ViewModel { get; }

    public StudioPage()
    {
        ViewModel = App.Services.GetRequiredService<StudioViewModel>();
        this.InitializeComponent();
    }

    private void PreviewWebView_Loaded(object sender, RoutedEventArgs e)
    {
        RefreshPreview();
    }

    private void TemplateListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        if (PreviewWebView == null || ViewModel.SelectedTemplate == null) return;

        try
        {
            var templatePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "packages", "web-runtime", $"{ViewModel.SelectedTemplate.Id}.html");
            if (!File.Exists(templatePath))
            {
                var devPath = Path.Combine(Directory.GetCurrentDirectory(), "packages", "web-runtime", $"{ViewModel.SelectedTemplate.Id}.html");
                if (File.Exists(devPath))
                {
                    templatePath = devPath;
                }
            }

            if (File.Exists(templatePath))
            {
                var uri = new Uri(templatePath).AbsoluteUri;
                PreviewWebView.Source = new Uri(uri);
            }
            else
            {
                var fallbackHtml = $@"<!DOCTYPE html>
<html>
<body style='margin:0;background:#0a0c14;color:#fff;display:flex;align-items:center;justify-content:center;height:100vh;font-family:sans-serif;'>
  <h2>{ViewModel.SelectedTemplate.Name}</h2>
</body>
</html>";
                PreviewWebView.NavigateToString(fallbackHtml);
            }
        }
        catch
        {
            // Fallback gracefully if webview is not ready
        }
    }
}
