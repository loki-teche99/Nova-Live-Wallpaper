// NOVA Live — Desktop Bridge
// Blueprint: Section 6 – Windows desktop integration (DesktopBridge)
// Structural window discovery, tree classification, attach, verify, detach

#pragma once

#include <windows.h>
#include <optional>
#include <string>
#include <vector>

namespace nova {

enum class BridgeStrategy {
    ClassicWorkerW,     // WorkerW sibling behind SHELLDLL_DefView
    ProgmanChild,       // WorkerW child of Progman (Windows 11 newer builds)
    DirectProgman       // Direct Progman fallback
};

struct BridgeTarget {
    HWND hostHwnd{nullptr};
    HWND shellDefViewHwnd{nullptr};
    BridgeStrategy strategy{BridgeStrategy::ClassicWorkerW};
};

struct WindowNodeInfo {
    uint64_t id{0};
    std::wstring className;
    uint64_t parentId{0};
    bool isVisible{true};
    RECT rect{};
};

class DesktopBridge {
public:
    /// <summary>
    /// Configures process DPI awareness to Per-Monitor v2.
    /// </summary>
    static void EnablePerMonitorDpi();

    /// <summary>
    /// Binds calling thread to the interactive 'Default' desktop station.
    /// </summary>
    static void EnsureInteractiveDesktop();

    /// <summary>
    /// Sends the 0x052C message to Progman to split WorkerW behind desktop icons.
    /// </summary>
    static bool SendProgmanSpawnMessage();

    /// <summary>
    /// Performs structural window discovery to find the correct WorkerW host.
    /// Never relies on build numbers or cached handles.
    /// </summary>
    static std::optional<BridgeTarget> DiscoverHost();

    /// <summary>
    /// Classifies an enumerated window tree hierarchy into a bridge strategy.
    /// Used for unit testing recorded shell layouts without touching live windows.
    /// </summary>
    static BridgeStrategy ClassifyTree(const std::vector<WindowNodeInfo>& nodes, uint64_t& outHostId);

    /// <summary>
    /// Attaches the renderer window to the host window, stripping borders
    /// and positioning it at the monitor coordinates.
    /// Handles negative virtual-screen coordinates properly.
    /// </summary>
    static bool Attach(HWND rendererHwnd, HWND hostHwnd, const RECT& monitorRect);

    /// <summary>
    /// Verifies parent chain, visibility, and placement.
    /// </summary>
    static bool Verify(HWND rendererHwnd, HWND hostHwnd);

    /// <summary>
    /// Detaches renderer window cleanly and restores standard styles.
    /// </summary>
    static bool Detach(HWND rendererHwnd);
};

} // namespace nova
