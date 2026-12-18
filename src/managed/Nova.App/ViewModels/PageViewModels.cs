// Nova.App ViewModels – Page ViewModels
// Blueprint: MVVM architecture, WinRT / AOT compatible partial properties
// Blueprint: Section 17.3, AC-09 – Performance Center honest metrics

using CommunityToolkit.Mvvm.ComponentModel;
using System.Diagnostics;

namespace Nova.App.ViewModels;

public sealed partial class OnlineViewModel : ObservableObject
{
    [ObservableProperty] public partial string CurrentUrl { get; set; } = string.Empty;
}

public sealed partial class PerformanceViewModel : ObservableObject
{
    // All metrics default to null / Unavailable until measured
    [ObservableProperty] public partial double? CpuPct { get; set; }
    [ObservableProperty] public partial double? Gpu3dPct { get; set; }
    [ObservableProperty] public partial double? GpuDecodePct { get; set; }
    [ObservableProperty] public partial double? MemoryMb { get; set; }
    [ObservableProperty] public partial double? Fps { get; set; }
    [ObservableProperty] public partial string ActiveProfile { get; set; } = "Balanced";
    [ObservableProperty] public partial string EngineState { get; set; } = "Idle";

    [ObservableProperty] public partial string CpuDisplay { get; set; } = "Unavailable";
    [ObservableProperty] public partial string MemoryDisplay { get; set; } = "Unavailable";
    [ObservableProperty] public partial string FpsDisplay { get; set; } = "Unavailable";
    [ObservableProperty] public partial string GpuDisplay { get; set; } = "Unavailable";

    public void SampleProcesses()
    {
        try
        {
            var renderers = Process.GetProcessesByName("nova-renderer");
            var agents = Process.GetProcessesByName("Nova.Agent");

            long totalBytes = 0;
            foreach (var p in renderers.Concat(agents))
            {
                try { totalBytes += p.WorkingSet64; } catch { }
            }

            if (renderers.Length > 0 || agents.Length > 0)
            {
                var mb = Math.Round(totalBytes / (1024.0 * 1024.0), 1);
                MemoryMb = mb;
                MemoryDisplay = $"{mb} MB";
                EngineState = renderers.Length > 0 ? "Rendering Active" : "Supervisor Resident";
            }
            else
            {
                MemoryDisplay = "Unavailable";
                EngineState = "No active session";
            }
        }
        catch
        {
            MemoryDisplay = "Unavailable";
        }
    }
}

public sealed partial class SettingsViewModel : ObservableObject
{
    [ObservableProperty] public partial string Theme { get; set; } = "Dark";
    [ObservableProperty] public partial double AnimationIntensity { get; set; } = 1.0;
    [ObservableProperty] public partial bool StartWithWindows { get; set; }
    [ObservableProperty] public partial bool MinimizeToTrayOnClose { get; set; } = true;
    [ObservableProperty] public partial string AutoPauseMode { get; set; } = "WhenAppActive";
    [ObservableProperty] public partial bool PauseOnFullscreen { get; set; } = true;
    [ObservableProperty] public partial string LibraryPath { get; set; } = string.Empty;
    [ObservableProperty] public partial int PauseBelow { get; set; } = 15;
    [ObservableProperty] public partial int EcoBelow { get; set; } = 25;
    [ObservableProperty] public partial int ReduceBelow { get; set; } = 50;
}
