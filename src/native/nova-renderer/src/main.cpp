// NOVA Live — Native Wallpaper Renderer Executable
// Blueprint: Section 5 – Process architecture, Section 6 – DesktopBridge, Section 14 – IPC, Section 19 – nova-renderer

#include "nova/desktop_bridge.hpp"
#include "nova/engine_sdk.hpp"
#include "nova/engine_static.hpp"
#include "nova/engine_video.hpp"
#include "nova/engine_gif.hpp"
#include "nova/engine_web.hpp"
#include "renderer_ipc.hpp"
#include "renderer_trace.hpp"

#include <windows.h>
#include <shellapi.h>
#include <mfapi.h>
#include <objbase.h>
#include <iostream>
#include <memory>
#include <string>
#include <vector>
#include <chrono>
#include <deque>
#include <mutex>
#include <algorithm>

namespace {

std::string ToUtf8(const std::wstring& wstr) {
    if (wstr.empty()) return {};
    int size = WideCharToMultiByte(CP_UTF8, 0, wstr.data(), static_cast<int>(wstr.size()), nullptr, 0, nullptr, nullptr);
    std::string out(size, 0);
    WideCharToMultiByte(CP_UTF8, 0, wstr.data(), static_cast<int>(wstr.size()), out.data(), size, nullptr, nullptr);
    return out;
}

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
    RECT primaryRect{ 0, 0, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN) };

    struct Context {
        std::wstring key;
        RECT matchedRect{ 0, 0, 0, 0 };
        RECT primaryRect{ 0, 0, 0, 0 };
        bool found{ false };
        int currentIndex{ 0 };
        int targetIndex{ -1 };
    } context;

    context.key = monitorKey;
    context.primaryRect = primaryRect;

    // Check if key is a numeric index (e.g. "0", "1")
    if (!monitorKey.empty() && std::all_of(monitorKey.begin(), monitorKey.end(), ::iswdigit)) {
        try {
            context.targetIndex = std::stoi(monitorKey);
        } catch (...) {
            context.targetIndex = -1;
        }
    }

    EnumDisplayMonitors(nullptr, nullptr,
        [](HMONITOR monitor, HDC, LPRECT, LPARAM data) -> BOOL {
            auto* ctx = reinterpret_cast<Context*>(data);
            MONITORINFOEXW info{};
            info.cbSize = sizeof(info);
            if (!GetMonitorInfoW(monitor, &info)) return TRUE;

            if (info.dwFlags & MONITORINFOF_PRIMARY) {
                ctx->primaryRect = info.rcMonitor;
            }

            bool isMatch = false;
            std::wstring devName = info.szDevice;

            if (ctx->targetIndex >= 0) {
                if (ctx->currentIndex == ctx->targetIndex) {
                    isMatch = true;
                }
            } else if (!ctx->key.empty()) {
                if (ctx->key == L"primary" && (info.dwFlags & MONITORINFOF_PRIMARY)) {
                    isMatch = true;
                } else if (ctx->key == L"secondary" && !(info.dwFlags & MONITORINFOF_PRIMARY)) {
                    isMatch = true;
                } else if (devName == ctx->key ||
                           devName.find(ctx->key) != std::wstring::npos ||
                           ctx->key.find(devName) != std::wstring::npos) {
                    isMatch = true;
                }
            }

            if (isMatch) {
                ctx->matchedRect = info.rcMonitor;
                ctx->found = true;
                return FALSE; // Found match, stop enumeration
            }

            ctx->currentIndex++;
            return TRUE;
        }, reinterpret_cast<LPARAM>(&context));

    if (context.found) {
        return context.matchedRect;
    }

    // Graceful fallback to primary monitor if requested monitor was disconnected or not found
    return context.primaryRect;
}

} // namespace

int WINAPI wWinMain(HINSTANCE hInstance, HINSTANCE, PWSTR, int) {
    nova::RendererTrace::Log("WinMain start", "Starting nova-renderer");

    // 0. Initialize COM in multithreaded apartment and Media Foundation
    HRESULT hrCom = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    HRESULT hrMf = MFStartup(MF_VERSION);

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

    {
        std::string details = "kind=" + ToUtf8(kind) +
                              " windowed=" + (isWindowed ? "true" : "false") +
                              " pipe=" + ToUtf8(pipeName);
        nova::RendererTrace::Log("args parsed", details);
    }

    HWND rendererHwnd = nullptr;
    std::unique_ptr<nova::IEngine> engine;
    bool isPaused = false;
    nova::RendererIpc ipc;
    std::mutex commandMutex;
    std::deque<RendererCommand> commands;
    auto enqueue = [&](RendererCommand command) {
        std::lock_guard<std::mutex> lock(commandMutex);
        commands.push_back(std::move(command));
    };

    // 1. Connect IPC FIRST if pipe name specified so all subsequent stages report errors over IPC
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
            if (rendererHwnd) PostMessageW(rendererHwnd, WM_CLOSE, 0, 0);
        };

        ipc.OnDisconnected = [&]() {
            // Orphan protection: Supervisor exited or disconnected, shut down cleanly
            if (rendererHwnd) PostMessageW(rendererHwnd, WM_CLOSE, 0, 0);
        };

        nova::RendererTrace::Log("pipe connect start", ToUtf8(pipeName));
        if (ipc.Connect(pipeName, 5000)) {
            nova::RendererTrace::Log("pipe connected", ToUtf8(pipeName));
            ipc.SendHello(1, 1, {"video", "static", "gif", "web", "3d", "parallax"});
            nova::RendererTrace::Log("hello sent", "Contract: 1.1");
        } else {
            nova::RendererTrace::Log("pipe connect failed", ToUtf8(pipeName));
        }
    }

    if (!isWindowed) {
        monitorRect = FindMonitorRect(monitorKey);
    }

    int width = monitorRect.right - monitorRect.left;
    int height = monitorRect.bottom - monitorRect.top;

    // 2. Create render host window (windowed preview or desktop background)
    rendererHwnd = CreateRendererWindow(hInstance, width, height, isWindowed);
    if (!rendererHwnd) {
        nova::RendererTrace::Log("window create failed", "GetLastError=" + std::to_string(GetLastError()));
        if (ipc.IsConnected()) {
            ipc.SendErrorMessage("SWAPCHAIN_INIT", static_cast<int64_t>(GetLastError()), "Failed to create renderer host window", sessionId);
            std::this_thread::sleep_for(std::chrono::milliseconds(50));
        }
        if (SUCCEEDED(hrMf)) MFShutdown();
        if (SUCCEEDED(hrCom)) CoUninitialize();
        return 1;
    }

    {
        std::ostringstream ss;
        ss << "HWND=" << rendererHwnd << " Bounds=" << width << "x" << height;
        nova::RendererTrace::Log("window created", ss.str());
    }

    // 3. Discover WorkerW desktop host and attach ONLY if not in safe windowed mode
    if (!isWindowed) {
        nova::RendererTrace::Log("discover host start");
        auto target = nova::DesktopBridge::DiscoverHost();
        if (!target.has_value() ||
            !nova::DesktopBridge::Attach(rendererHwnd, target->hostHwnd, monitorRect)) {
            nova::RendererTrace::Log("WorkerW attach failed", "TargetFound=" + std::to_string(target.has_value() ? 1 : 0));
            if (ipc.IsConnected()) {
                ipc.SendErrorMessage("SHELL_ATTACH", static_cast<int64_t>(GetLastError()), "Failed to attach renderer to desktop WorkerW host", sessionId);
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
            }
            DestroyWindow(rendererHwnd);
            if (SUCCEEDED(hrMf)) MFShutdown();
            if (SUCCEEDED(hrCom)) CoUninitialize();
            return 3;
        }
        nova::RendererTrace::Log("WorkerW found/attached", "HostHWND=" + std::to_string((uintptr_t)target->hostHwnd));
        if (ipc.IsConnected()) {
            ipc.SendShellAttachResult(true);
        }
    } else {
        if (ipc.IsConnected()) {
            ipc.SendShellAttachResult(true);
        }
    }

    // 4. Instantiate and initialize requested engine
    if (kind == L"image" || kind == L"static") {
        engine = std::make_unique<nova::StaticEngine>();
    } else if (kind == L"gif" || kind == L"animated") {
        engine = std::make_unique<nova::GifEngine>();
    } else if (kind == L"web" || kind == L"interactive" || kind == L"3d" || kind == L"model" || kind == L"parallax" || kind == L"audio") {
        engine = std::make_unique<nova::WebEngine>();
    } else {
        engine = std::make_unique<nova::VideoEngine>();
    }

    if (!engine->Initialize(rendererHwnd, monitorRect)) {
        nova::RendererTrace::Log("D3D device / engine init failed", engine->GetLastFailureMessage());
        if (ipc.IsConnected()) {
            std::string stage = engine->GetLastFailureStage().empty() ? "SWAPCHAIN_INIT" : engine->GetLastFailureStage();
            int64_t code = engine->GetLastFailureCode() != 0 ? engine->GetLastFailureCode() : -1;
            std::string msg = engine->GetLastFailureMessage().empty() ? "Failed to initialize engine graphics swapchain" : engine->GetLastFailureMessage();
            ipc.SendErrorMessage(stage, code, msg, sessionId);
            std::this_thread::sleep_for(std::chrono::milliseconds(50));
        }
        if (!isWindowed) nova::DesktopBridge::Detach(rendererHwnd);
        DestroyWindow(rendererHwnd);
        if (SUCCEEDED(hrMf)) MFShutdown();
        if (SUCCEEDED(hrCom)) CoUninitialize();
        return 2;
    }
    nova::RendererTrace::Log("D3D device created / swapchain created");

    if (!wallpaperPath.empty()) {
        if (!engine->Load(wallpaperPath)) {
            nova::RendererTrace::Log("MF source open failed", engine->GetLastFailureMessage());
            std::wcerr << L"[nova-renderer] Failed to load wallpaper: " << wallpaperPath << L"\n";
            if (ipc.IsConnected()) {
                std::string stage = engine->GetLastFailureStage().empty() ? "MEDIA_OPEN" : engine->GetLastFailureStage();
                int64_t code = engine->GetLastFailureCode() != 0 ? engine->GetLastFailureCode() : -1;
                std::string msg = engine->GetLastFailureMessage().empty() ? "Failed to load media file" : engine->GetLastFailureMessage();
                ipc.SendErrorMessage(stage, code, msg, sessionId);
                std::this_thread::sleep_for(std::chrono::milliseconds(50));
            }
            if (!isWindowed) nova::DesktopBridge::Detach(rendererHwnd);
            DestroyWindow(rendererHwnd);
            if (SUCCEEDED(hrMf)) MFShutdown();
            if (SUCCEEDED(hrCom)) CoUninitialize();
            return 4;
        }
        nova::RendererTrace::Log("MF source opened", "Media loaded successfully");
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
                    isPaused = true;
                    if (firstFrameSent) {
                        engine->Pause();
                    }
                } else if (command.type == RendererCommand::Type::Resume) {
                    isPaused = false;
                    engine->Resume();
                } else {
                    nova::RenderBudget budget;
                    budget.fps_target = command.budget.fpsCap;
                    budget.resolution_scale = static_cast<float>(command.budget.scale);
                    budget.audio_allowed = command.budget.audio;
                    engine->SetBudget(budget);
                    if (command.type == RendererCommand::Type::Load) {
                        if (command.path != wallpaperPath) {
                            if (!engine->Load(command.path)) {
                                if (ipc.IsConnected()) {
                                    std::string stage = engine->GetLastFailureStage().empty() ? "MEDIA_OPEN" : engine->GetLastFailureStage();
                                    int64_t code = engine->GetLastFailureCode() != 0 ? engine->GetLastFailureCode() : -1;
                                    std::string failMsg = engine->GetLastFailureMessage().empty() ? "Failed to reload media file" : engine->GetLastFailureMessage();
                                    ipc.SendErrorMessage(stage, code, failMsg, sessionId);
                                }
                                PostMessageW(rendererHwnd, WM_CLOSE, 0, 0);
                                continue;
                            }
                            wallpaperPath = command.path;
                            firstFrameSent = false;
                            framesRendered = 0;
                        }
                    }
                    if (command.budget.paused) {
                        isPaused = true;
                        if (firstFrameSent) {
                            engine->Pause();
                        }
                    } else {
                        isPaused = false;
                        engine->Resume();
                    }
                }
            }
        }

        // Poster Frame Invariant: Always render and present AT LEAST one frame
        // so the wallpaper is visible and the FirstFrame ACK can be sent,
        // even if the session was immediately told to pause by power policy.
        if (isPaused && firstFrameSent) {
            // When paused (after first frame has been presented), wait for messages or up to 50ms instead of burning CPU in a busy loop
            MsgWaitForMultipleObjectsEx(0, nullptr, 50, QS_ALLINPUT, MWMO_ALERTABLE);
        } else {
            engine->RenderFrame();
            framesRendered++;
        }

        if (!firstFrameSent && ipc.IsConnected()) {
            if (framesRendered > 0) {
                uint64_t ts = static_cast<uint64_t>(std::chrono::duration_cast<std::chrono::milliseconds>(
                    std::chrono::steady_clock::now().time_since_epoch()).count());
                nova::RendererTrace::Log("first sample decoded / first Present done");
                ipc.SendFirstFrame(sessionId.empty() ? L"session-0" : sessionId, width, height, ts);
                nova::RendererTrace::Log("FirstFrame message sent", "Session=" + ToUtf8(sessionId));
                firstFrameSent = true;
                if (isPaused) {
                    engine->Pause();
                }
            }
        }

        auto now = std::chrono::steady_clock::now();
        if (ipc.IsConnected() && std::chrono::duration_cast<std::chrono::seconds>(now - lastHeartbeat).count() >= 2) {
            ipc.SendHeartbeat(sessionId.empty() ? L"session-0" : sessionId);
            lastHeartbeat = now;
        }

        if (maxFrames > 0 && framesRendered >= maxFrames) {
            running = false;
        }
    }

    // 6. Clean teardown
    nova::RendererTrace::Log("exit code", "0");
    ipc.Disconnect();
    if (engine) engine->Stop();
    if (!isWindowed && rendererHwnd) nova::DesktopBridge::Detach(rendererHwnd);
    if (rendererHwnd) DestroyWindow(rendererHwnd);

    if (SUCCEEDED(hrMf)) MFShutdown();
    if (SUCCEEDED(hrCom)) CoUninitialize();

    return 0;
}
