// Nova.App ViewModels – Shell ViewModel
// Blueprint: MVVM architecture

using CommunityToolkit.Mvvm.ComponentModel;

namespace Nova.App.ViewModels;

/// <summary>
/// Shell-level ViewModel: unread download count badge, global state.
/// Blueprint: Section 17.3 (screen 6) – InfoBadge on Downloads navigation item.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnreadDownloads))]
    [NotifyPropertyChangedFor(nameof(HasUnreadDownloads_Visibility))]
    public partial int UnreadDownloadsCount { get; set; }

    public bool HasUnreadDownloads => UnreadDownloadsCount > 0;

    // The visibility value for the InfoBadge binding
    public Microsoft.UI.Xaml.Visibility HasUnreadDownloads_Visibility =>
        HasUnreadDownloads
            ? Microsoft.UI.Xaml.Visibility.Visible
            : Microsoft.UI.Xaml.Visibility.Collapsed;
}
