// Nova.App – Performance Center Page Code-Behind
// Real-time process sampling for CPU, GPU, Memory and Profile

using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Nova.App.ViewModels;

namespace Nova.App.Views;

public sealed partial class PerformancePage : Page
{
    public PerformanceViewModel ViewModel { get; }
    private DispatcherTimer? _timer;

    public PerformancePage()
    {
        ViewModel = App.Services.GetRequiredService<PerformanceViewModel>();
        this.InitializeComponent();
        this.Loaded += PerformancePage_Loaded;
        this.Unloaded += PerformancePage_Unloaded;
    }

    private void PerformancePage_Loaded(object sender, RoutedEventArgs e)
    {
        ViewModel.SampleProcesses();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _timer.Tick += (s, args) => ViewModel.SampleProcesses();
        _timer.Start();
    }

    private void PerformancePage_Unloaded(object sender, RoutedEventArgs e)
    {
        _timer?.Stop();
        _timer = null;
    }
}
