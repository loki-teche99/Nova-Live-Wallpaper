// Nova.App – Downloads Page Code-Behind
// Blueprint: Section 12 – Embedded browser and download manager

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.ViewModels;
using Nova.Library.Services;

namespace Nova.App.Views;

public sealed partial class DownloadsPage : Page
{
    public DownloadsViewModel ViewModel { get; }

    public DownloadsPage()
    {
        ViewModel = App.Services.GetRequiredService<DownloadsViewModel>();
        this.InitializeComponent();

        this.Loaded += (s, e) =>
        {
            ViewModel.LoadDownloads();
        };
    }

    public Visibility ConvertToVisibility(bool value) =>
        value ? Visibility.Visible : Visibility.Collapsed;

    public bool HasStatus(string? msg) =>
        !string.IsNullOrWhiteSpace(msg);

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.LoadDownloads();
    }

    private void FilterButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string state })
        {
            ViewModel.Filter(state);
        }
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DownloadItem item })
        {
            ViewModel.DeleteDownload(item);
        }
    }

    private async void ImportDownload_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DownloadItem item })
        {
            await ViewModel.ImportToLibraryAsync(item);
        }
    }

    private async void ApplyDownload_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DownloadItem item })
        {
            await ViewModel.ApplyDownloadedAsync(item);
        }
    }
}
