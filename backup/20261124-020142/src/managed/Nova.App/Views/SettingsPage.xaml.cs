// Nova.App – Settings Page Code-Behind
// Handles theme switching, library management, and diagnostics

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.Services;

namespace Nova.App.Views;

public sealed partial class SettingsPage : Page
{
    private readonly IThemeService _themeService;

    public SettingsPage()
    {
        _themeService = App.Services.GetRequiredService<IThemeService>();
        this.InitializeComponent();
        this.Loaded += SettingsPage_Loaded;
    }

    private void SettingsPage_Loaded(object sender, RoutedEventArgs e)
    {
        var libDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NOVA Live", "Library");
        LibraryPathText.Text = libDir;

        ThemeComboBox.SelectedIndex = _themeService.CurrentTheme switch
        {
            ElementTheme.Light => 1,
            ElementTheme.Default => 2,
            _ => 0
        };
    }

    private async void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ThemeComboBox.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            await _themeService.SetThemeFromStringAsync(tag);
        }
    }

    private void OpenLibraryFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var libDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NOVA Live", "Library");
            Directory.CreateDirectory(libDir);
            Process.Start("explorer.exe", libDir);
        }
        catch { }
    }

    private void OpenLogsFolder_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var logFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NOVA Live", "Logs");
            Directory.CreateDirectory(logFolder);
            Process.Start("explorer.exe", logFolder);
        }
        catch { }
    }
}
