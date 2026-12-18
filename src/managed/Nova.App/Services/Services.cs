// Nova.App Services – Navigation and Theme services

using Microsoft.UI.Xaml;

namespace Nova.App.Services;

/// <summary>Navigation service contract.</summary>
public interface INavigationService
{
    void NavigateTo(string pageTag, object? parameter = null);
    bool CanGoBack { get; }
    void GoBack();
}

/// <summary>Theme service contract.</summary>
public interface IThemeService
{
    ElementTheme CurrentTheme { get; }
    Task SetThemeAsync(ElementTheme theme);
    Task SetThemeFromStringAsync(string theme); // "Dark"|"Light"|"System"
}

/// <summary>Production navigation service connected to ShellPage.</summary>
public sealed class NavigationService : INavigationService
{
    public bool CanGoBack => Views.ShellPage.Current?.CanGoBack ?? false;
    public void GoBack() => Views.ShellPage.Current?.GoBack();
    public void NavigateTo(string pageTag, object? parameter = null) => Views.ShellPage.Current?.Navigate(pageTag, parameter);
}

/// <summary>Theme service implementation using WinUI RequestedTheme.</summary>
public sealed class ThemeService : IThemeService
{
    public ElementTheme CurrentTheme { get; private set; } = ElementTheme.Dark;

    public Task SetThemeAsync(ElementTheme theme)
    {
        CurrentTheme = theme;
        if (App.MainWindow?.Content is FrameworkElement root)
            root.RequestedTheme = theme;
        return Task.CompletedTask;
    }

    public Task SetThemeFromStringAsync(string theme) =>
        SetThemeAsync(theme switch
        {
            "Light"  => ElementTheme.Light,
            "Dark"   => ElementTheme.Dark,
            _        => ElementTheme.Default, // System
        });
}
