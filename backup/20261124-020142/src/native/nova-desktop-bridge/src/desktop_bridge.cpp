// NOVA Live — Desktop Bridge Implementation
// Blueprint: Section 6.2 & 6.3 – Attach algorithm, structural tree classification, negative coordinates

#include "nova/desktop_bridge.hpp"
#include <vector>

namespace nova {

namespace {

struct EnumContext {
    HWND shellDefView{nullptr};
    HWND workerW{nullptr};
    HWND progman{nullptr};
    BridgeStrategy strategy{BridgeStrategy::ClassicWorkerW};
};

BOOL CALLBACK EnumWindowsProc(HWND hwnd, LPARAM lParam) {
    auto* ctx = reinterpret_cast<EnumContext*>(lParam);

    // Look for SHELLDLL_DefView inside the current top-level window
    HWND defView = FindWindowExW(hwnd, nullptr, L"SHELLDLL_DefView", nullptr);
    if (defView != nullptr) {
        ctx->shellDefView = defView;

        // Strategy A: WorkerW sibling created immediately behind it
        HWND siblingWorkerW = FindWindowExW(nullptr, hwnd, L"WorkerW", nullptr);
        if (siblingWorkerW != nullptr) {
            ctx->workerW = siblingWorkerW;
            ctx->strategy = BridgeStrategy::ClassicWorkerW;
            return FALSE; // Found
        }

        // Strategy B: WorkerW child of Progman
        if (ctx->progman != nullptr) {
            HWND childWorkerW = FindWindowExW(ctx->progman, nullptr, L"WorkerW", nullptr);
            if (childWorkerW != nullptr) {
                ctx->workerW = childWorkerW;
                ctx->strategy = BridgeStrategy::ProgmanChild;
                return FALSE; // Found
            }
        }
    }

    return TRUE; // Continue enumeration
}

} // namespace

void DesktopBridge::EnablePerMonitorDpi() {
    SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);
}

void DesktopBridge::EnsureInteractiveDesktop() {
    HDESK hDesk = OpenDesktopW(L"Default", 0, FALSE, DESKTOP_READOBJECTS | DESKTOP_WRITEOBJECTS | GENERIC_ALL);
    if (hDesk != nullptr) {
        SetThreadDesktop(hDesk);
        CloseDesktop(hDesk);
    }
}

bool DesktopBridge::SendProgmanSpawnMessage() {
    EnsureInteractiveDesktop();
    HWND progman = FindWindowW(L"Progman", nullptr);
    if (progman == nullptr) {
        return false;
    }

    DWORD_PTR result = 0;
    // Canonical 0x052C combinations to trigger WorkerW spawn behind icons
    // Standard Progman spawn message sequence (Lively / Wallpaper Engine)
    SendMessageTimeoutW(progman, 0x052C, 0, 0, SMTO_NORMAL, 1000, &result);
    SendMessageTimeoutW(progman, 0x052C, 0x0000000D, 0, SMTO_NORMAL, 1000, &result);
    SendMessageTimeoutW(progman, 0x052C, 0x0000000D, 1, SMTO_NORMAL, 1000, &result);

    return true;
}

std::optional<BridgeTarget> DesktopBridge::DiscoverHost() {
    EnsureInteractiveDesktop();
    SendProgmanSpawnMessage();

    HWND progman = FindWindowW(L"Progman", nullptr);
    if (progman == nullptr) {
        return std::nullopt;
    }

    // Strategy 1 (Primary - Canonical): Look for the WorkerW sibling created immediately
    // behind the window hosting SHELLDLL_DefView (desktop icons).
    // This is the verified Lively Wallpaper / Wallpaper Engine approach on Windows 10 & 11.
    EnumContext ctx;
    ctx.progman = progman;
    EnumWindows(EnumWindowsProc, reinterpret_cast<LPARAM>(&ctx));

    if (ctx.workerW != nullptr) {
        return BridgeTarget{
            ctx.workerW,
            ctx.shellDefView,
            ctx.strategy
        };
    }

    // Strategy 2 (Fallback): Check if Progman has a direct WorkerW child
    HWND defView = FindWindowExW(progman, nullptr, L"SHELLDLL_DefView", nullptr);
    HWND childWorkerW = FindWindowExW(progman, nullptr, L"WorkerW", nullptr);
    if (childWorkerW != nullptr && IsWindowVisible(childWorkerW)) {
        return BridgeTarget{
            childWorkerW,
            defView,
            BridgeStrategy::ProgmanChild
        };
    }

    // Strategy 3 (Ultimate Fallback): Fallback directly to Progman
    return BridgeTarget{
        progman,
        defView,
        BridgeStrategy::DirectProgman
    };
}

BridgeStrategy DesktopBridge::ClassifyTree(const std::vector<WindowNodeInfo>& nodes, uint64_t& outHostId) {
    uint64_t defViewId = 0;
    uint64_t defViewParentId = 0;
    uint64_t progmanId = 0;

    for (const auto& node : nodes) {
        if (node.className == L"Progman") {
            progmanId = node.id;
        } else if (node.className == L"SHELLDLL_DefView") {
            defViewId = node.id;
            defViewParentId = node.parentId;
        }
    }

    if (defViewId != 0) {
        // Strategy A: Check for a WorkerW sibling
        for (const auto& node : nodes) {
            if (node.className == L"WorkerW" && node.parentId == 0 && node.id != defViewParentId) {
                outHostId = node.id;
                return BridgeStrategy::ClassicWorkerW;
            }
        }

        // Strategy B: Check for a WorkerW child of Progman
        if (progmanId != 0) {
            for (const auto& node : nodes) {
                if (node.className == L"WorkerW" && node.parentId == progmanId) {
                    outHostId = node.id;
                    return BridgeStrategy::ProgmanChild;
                }
            }
        }
    }

    // Direct Progman fallback
    outHostId = progmanId;
    return BridgeStrategy::DirectProgman;
}

bool DesktopBridge::Attach(HWND rendererHwnd, HWND hostHwnd, const RECT& monitorRect) {
    if (rendererHwnd == nullptr || hostHwnd == nullptr) {
        return false;
    }

    // 1. Strip top-level borders and captions, make it a child window
    LONG_PTR style = GetWindowLongPtrW(rendererHwnd, GWL_STYLE);
    style &= ~(WS_POPUP | WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU);
    style |= WS_CHILD;
    SetWindowLongPtrW(rendererHwnd, GWL_STYLE, style);

    // 2. Ensure ToolWindow + NoActivate to stay out of Alt+Tab and prevent stealing focus
    LONG_PTR exStyle = GetWindowLongPtrW(rendererHwnd, GWL_EXSTYLE);
    exStyle |= (WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    exStyle &= ~WS_EX_APPWINDOW;
    SetWindowLongPtrW(rendererHwnd, GWL_EXSTYLE, exStyle);

    // 3. Reparent to the discovered WorkerW host
    SetParent(rendererHwnd, hostHwnd);

    // 4. Convert virtual-screen monitor coordinates to host client coordinates
    POINT pt{ monitorRect.left, monitorRect.top };
    ScreenToClient(hostHwnd, &pt);

    int width = monitorRect.right - monitorRect.left;
    int height = monitorRect.bottom - monitorRect.top;

    // Safety: If monitor bounds are zero or invalid, query host client rect
    if (width <= 0 || height <= 0) {
        RECT hostRect = {};
        GetClientRect(hostHwnd, &hostRect);
        width = hostRect.right - hostRect.left;
        height = hostRect.bottom - hostRect.top;
        pt.x = 0;
        pt.y = 0;
    }

    // 5. Position and show window behind desktop icons
    SetWindowPos(
        rendererHwnd,
        HWND_BOTTOM,
        pt.x,
        pt.y,
        width,
        height,
        SWP_NOACTIVATE | SWP_SHOWWINDOW
    );

    return Verify(rendererHwnd, hostHwnd);
}

bool DesktopBridge::Verify(HWND rendererHwnd, HWND hostHwnd) {
    if (rendererHwnd == nullptr || hostHwnd == nullptr) {
        return false;
    }

    HWND parent = GetParent(rendererHwnd);
    if (parent != hostHwnd) {
        return false;
    }

    if (!IsWindowVisible(rendererHwnd)) {
        return false;
    }

    return true;
}

bool DesktopBridge::Detach(HWND rendererHwnd) {
    if (rendererHwnd == nullptr) {
        return false;
    }

    // Reparent back to desktop root
    SetParent(rendererHwnd, nullptr);

    // Restore popup style
    LONG_PTR style = GetWindowLongPtrW(rendererHwnd, GWL_STYLE);
    style &= ~WS_CHILD;
    style |= WS_POPUP;
    SetWindowLongPtrW(rendererHwnd, GWL_STYLE, style);

    ShowWindow(rendererHwnd, SW_HIDE);
    return true;
}

} // namespace nova
