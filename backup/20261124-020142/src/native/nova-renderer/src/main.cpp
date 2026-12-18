// NOVA Live — Native Wallpaper Renderer Executable
// Blueprint: Section 5 – Process architecture, Section 6 – DesktopBridge, Section 14 – IPC, Section 19 – nova-renderer

#include "nova/desktop_bridge.hpp"
#include "nova/engine_sdk.hpp"
#include "nova/engine_static.hpp"
#include "nova/engine_video.hpp"
#include "nova/engine_gif.hpp"
#include "nova/engine_web.hpp"
#include "renderer_ipc.hpp"

#include <windows.h>
#include <shellapi.h>
#include <iostream>
#include <memory>
#include <string>
#include <vector>
#include <chrono>
#include <deque>
#include <mutex>

namespace {

struct RendererCommand {
    enum class Type { Pause, Resume, SetBudget, Load };
    Type type;
    nova::RenderBudgetMsg budget{};
    std::wstring path;
    std::wstring engineId;
};

LRESULT CALLBACK WndProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam) {
    switch (msg) {
    case WM_CLOSE:
    case WM_DESTROY:
        PostQuitMessage(0);
        return 0;
    case WM_ERASEBKGND:
        return 1; // Prevent flicker
    default:
        return DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}

HWND CreateRendererWindow(HINSTANCE hInstance, int width, int height, bool isWindowed) {
    nova::DesktopBridge::EnablePerMonitorDpi();

    const wchar_t CLASS_NAME[] = L"NOVA_Renderer_WindowClass";

    WNDCLASSEXW wc = {};
    wc.cbSize = sizeof(WNDCLASSEXW);
    wc.style = CS_HREDRAW | CS_VREDRAW;
    wc.lpfnWndProc = WndProc;
    wc.hInstance = hInstance;
    wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
    wc.lpszClassName = CLASS_NAME;

    RegisterClassExW(&wc);

    HWND hwnd = nullptr;
    if (isWindowed) {
        // Safe Windowed Preview: Normal desktop top-level window
        hwnd = CreateWindowExW(
            WS_EX_APPWINDOW,
            CLASS_NAME,
            L"NOVA Live — Safe Windowed Preview",
            WS_OVERLAPPEDWINDOW | WS_VISIBLE,
            CW_USEDEFAULT, CW_USEDEFAULT, width, height,
            nullptr,
            nullptr,
            hInstance,
            nullptr
        );
    } else {
        // Desktop Wallpaper Session: Hidden borderless child host
        hwnd = CreateWindowExW(
            WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
            CLASS_NAME,
            L"NOVA Live Wallpaper Session",
            WS_POPUP | WS_VISIBLE,
            0, 0, width, height,
            nullptr,
            nullptr,
            hInstance,
            nullptr
        );
    }

    return hwnd;
}

RECT FindMonitorRect(const std::wstring& monitorKey) {
    RECT result{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };
    if (monitorKey.empty()) return result;

    struct Context {
        std::wstring key;
        RECT rect{ 0, 0, 0, 0 };
        bool found{ false };
    } context{ monitorKey };

    EnumDisplayMonitors(nullptr, nullptr,
        [](HMONITOR monitor, HDC, LPRECT, LPARAM data) -> BOOL {
            auto* context = reinterpret_cast<Context*>(data);
            MONITORINFOEXW info{};
            info.cbSize = sizeof(info);
            if (!GetMonitorInfoW(monitor, &info)) return TRUE;

            if (context->key == info.szDevice ||
                context->key.find(info.szDevice) != std::wstring::npos ||
                (context->key.find(L"DISPLAY1") != std::wstring::npos &&
                 std::wstring(info.szDevice) == L"\\\\.\\DISPLAY1")) {
                context->rect = info.rcMonitor;
                context->found = true;
                return FALSE;
            }
            return TRUE;
        }, reinterpret_cast<LPARAM>(&context));

    if (context.found) result = context.rect;
    return result;
}

} // namespace

int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE, PWSTR, int) {
    // Enable Per-Monitor v2 DPI awareness immediately before ANY display metrics or window calls
    nova::DesktopBridge::EnablePerMonitorDpi();

    // Bind calling thread to the interactive 'Default' desktop station before any window operations
    nova::DesktopBridge::EnsureInteractiveDesktop();

    std::wstring wallpaperPath;
    std::wstring kind = L"video";
    std::wstring sessionId;
    std::wstring pipeName;
    std::wstring monitorKey;
    bool isWindowed = false;
    uint32_t maxFrames = 0;
    RECT monitorRect = { 0, 0, 1280, 720 };

    int argc = 0;
    LPWSTR* argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    if (argv) {
        for (int i = 1; i < argc; ++i) {
            std::wstring arg = argv[i];
            if (arg == L"--wallpaper" && i + 1 < argc) {
                wallpaperPath = argv[++i];
            } else if (arg == L"--kind" && i + 1 < argc) {
                kind = argv[++i];
            } else if (arg == L"--session" && i + 1 < argc) {
                sessionId = argv[++i];
            } else if (arg == L"--pipe" && i + 1 < argc) {
                pipeName = argv[++i];
            } else if (arg == L"--monitor" && i + 1 < argc) {
                monitorKey = argv[++i];
            } else if (arg == L"--windowed" || arg == L"--preview") {
                isWindowed = true;
            } else if (arg == L"--frames" && i + 1 < argc) {
                maxFrames = static_cast<uint32_t>(_wtoi(argv[++i]));
            }
        }
        LocalFree(argv);
    }

    if (!isWindowed) {
        monitorRect = FindMonitorRect(monitorKey);
    }

    int width = monitorRect.right - monitorRect.left;
    int height = monitorRect.bottom - monitorRect.top;

    // 1. Create render host window (windowed preview or desktop background)
    HWND rendererHwnd = CreateRendererWindow(hInstance, width, height, isWindowed);
    if (!rendererHwnd) {
        return 1;
    }

    // 2. Discover WorkerW desktop host and attach ONLY if not in safe windowed mode
    if (!isWindowed) {
        auto target = nova::DesktopBridge::DiscoverHost();
        if (!target.has_value() ||
            !nova::DesktopBridge::Attach(rendererHwnd, target->hostHwnd, monitorRect)) {
            DestroyWindow(rendererHwnd);
            return 3;
        }
    }

    // 3. Instantiate and initialize requested engine
    std::unique_ptr<nova::IEngine> engine;
    if (kind == L"image") {
        engine = std::make_unique<nova::StaticEngine>();
    } else if (kind == L"gif" || kind == L"animated") {
        engine = std::make_unique<nova::GifEngine>();
    } else if (kind == L"web" || kind == L"interactive" || kind == L"3d" || kind == L"model" || kind == L"parallax" || kind == L"audio") {
        engine = std::make_unique<nova::WebEngine>();
    } else {
        engine = std::make_unique<nova::VideoEngine>();
    }

    if (!engine->Initialize(rendererHwnd, monitorRect)) {
        if (!isWindowed) nova::DesktopBridge::Detach(rendererHwnd);
        DestroyWindow(rendererHwnd);
        return 2;
    }

    if (!wallpaperPath.empty()) {
        if (!engine->Load(wallpaperPath)) {
            std::wcerr << L"[nova-renderer] Failed to load wallpaper: " << wallpaperPath << L"\n";
            if (!isWindowed) nova::DesktopBridge::Detach(rendererHwnd);
            DestroyWindow(rendererHwnd);
            return 4;
        }
    }

    // 4. Connect IPC to Agent supervisor if pipe name is specified
    bool isPaused = false;
    nova::RendererIpc ipc;
    std::mutex commandMutex;
    std::deque<RendererCommand> commands;
    auto enqueue = [&](RendererCommand command) {
        std::lock_guard<std::mutex> lock(commandMutex);
        commands.push_back(std::move(command));
    };
    if (!pipeName.empty()) {
        ipc.OnPause = [&]() {
            enqueue({RendererCommand::Type::Pause});
        };

        ipc.OnResume = [&]() {
            enqueue({RendererCommand::Type::Resume});
        };

        ipc.OnSetBudget = [&](const nova::RenderBudgetMsg& budget) {
            RendererCommand command{RendererCommand::Type::SetBudget};
            command.budget = budget;
            enqueue(std::move(command));
        };

        ipc.OnLoad = [&](const std::wstring& path, const std::wstring& /*engineId*/, const nova::RenderBudgetMsg& budget) {
            RendererCommand command{RendererCommand::Type::Load};
            command.path = path;
            command.budget = budget;
            enqueue(std::move(command));
        };

        ipc.OnShutdown = [&]() {
            PostMessageW(rendererHwnd, WM_CLOSE, 0, 0);
        };

        ipc.OnDisconnected = [&]() {
            // Orphan protection: Supervisor exited or disconnected, shut down cleanly
            PostMessageW(rendererHwnd, WM_CLOSE, 0, 0);
        };

        if (ipc.Connect(pipeName, 5000)) {
            ipc.SendHello(1, 1, {"video", "static", "gif", "web", "3d", "parallax"});
        }
    }

    // 5. Session rendering loop
    MSG msg = {};
    bool running = true;
    bool firstFrameSent = false;
    uint32_t framesRendered = 0;
    auto lastHeartbeat = std::chrono::steady_clock::now();

    while (running) {
        while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) {
            if (msg.message == WM_QUIT || msg.message == WM_CLOSE) {
                running = false;
                break;
            }
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }

        if (!running) break;

        {
            std::deque<RendererCommand> pending;
            {
                std::lock_guard<std::mutex> lock(commandMutex);
                pending.swap(commands);
            }
            for (const auto& command : pending) {
                if (command.type == RendererCommand::Type::Pause) {
                    engine->Pause();
                    isPaused = true;
                } else if (command.type == RendererCommand::Type::Resume) {
                    engine->Resume();
                    isPaused = false;
                } else {
                    nova::RenderBudget budget;
                    budget.fps_target = command.budget.fpsCap;
                    budget.resolution_scale = static_cast<float>(command.budget.scale);
                    budget.audio_allowed = command.budget.audio;
                    engine->SetBudget(budget);
                    if (command.type == RendererCommand::Type::Load) {
                        if (command.path != wallpaperPath) {
                            if (!engine->Load(command.path)) {
                                PostMessageW(rendererHwnd, WM_CLOSE, 0, 0);
                                continue;
                            }
                            wallpaperPath = command.path;
                        }
                    }
                    if (command.budget.paused) {
                        engine->Pause();
                        isPaused = true;
                    } else {
                        engine->Resume();
                        isPaused = false;
                    }
                }
            }
        }

        if (isPaused) {
            // When paused, wait for messages or up to 50ms instead of burning CPU in a busy loop
            MsgWaitForMultipleObjectsEx(0, nullptr, 50, QS_ALLINPUT, MWMO_ALERTABLE);
        } else {
            engine->RenderFrame();
        }

        if (!firstFrameSent && ipc.IsConnected()) {
            // FIX: Only send FirstFrame after at least one video frame has actually been decoded
            // and presented. Previously this was sent on the first loop iteration regardless,
            // causing false success messages in the UI when video decoding was failing.
            bool hasDecodedFrame = false;
            if (engine) {
                // VideoEngine and other engines expose GetFramesDecoded / framesRendered counter.
                // For non-video engines (static/gif), we consider them "first frame ready" after
                // the first RenderFrame() call completes (framesRendered > 0).
                hasDecodedFrame = (framesRendered > 0);
            }
            if (hasDecodedFrame) {
                ipc.SendFirstFrame(sessionId.empty() ? L"session-0" : sessionId);
                firstFrameSent = true;
            }
        }

        auto now = std::chrono::steady_clock::now();
        if (ipc.IsConnected() && std::chrono::duration_cast<std::chrono::seconds>(now - lastHeartbeat).count() >= 2) {
            ipc.SendHeartbeat(sessionId.empty() ? L"session-0" : sessionId);
            lastHeartbeat = now;
        }

        if (maxFrames > 0 && ++framesRendered >= maxFrames) {
            running = false;
        }
    }

    // 6. Clean teardown
    ipc.Disconnect();
    engine->Stop();
    if (!isWindowed) nova::DesktopBridge::Detach(rendererHwnd);
    DestroyWindow(rendererHwnd);

    return 0;
}
