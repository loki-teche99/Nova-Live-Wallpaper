// Nova.App – Settings Page Code-Behind
// Handles theme switching, library management, and diagnostics

using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.Services;
using Nova.Contracts;
using Nova.Core.Settings;

namespace Nova.App.Views;

public sealed partial class SettingsPage : Page
{
    private readonly IThemeService _themeService;
    private readonly ISettingsService _settingsService;
    private readonly IAgentClient _agentClient;

    public SettingsPage()
    {
        _themeService = App.Services.GetRequiredService<IThemeService>();
        _settingsService = App.Services.GetRequiredService<ISettingsService>();
        _agentClient = App.Services.GetRequiredService<IAgentClient>();
        this.InitializeComponent();
        this.Loaded += SettingsPage_Loaded;
    }

    private async void SettingsPage_Loaded(object sender, RoutedEventArgs e)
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

        try
        {
            var settings = await _settingsService.LoadAsync();
            AutoPauseComboBox.SelectedIndex = settings.AutoPauseMode switch
            {
                "WhenMaximizedOrFullscreen" => 1,
                "Never" => 2,
                _ => 0
            };
        }
        catch { }
    }

    private async void AutoPauseComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AutoPauseComboBox.SelectedItem is ComboBoxItem { Tag: string mode })
        {
            try
            {
                var settings = await _settingsService.LoadAsync();
                settings.AutoPauseMode = mode;
                await _settingsService.SaveAsync(settings);
                await _agentClient.SendSetAutoPauseModeAsync(mode);
            }
            catch { }
        }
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
