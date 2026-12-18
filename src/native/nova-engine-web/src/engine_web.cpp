// NOVA Live — Interactive Web/WebGL Wallpaper Engine Implementation
// Blueprint: Section 7.4 – Web engine, Section 15 – Package format, Section 19 – nova-engine-web

#include "nova/engine_web.hpp"

#include <wrl/client.h>
#include <wrl/event.h>
#include <WebView2.h>

#include <shlobj.h>
#include <filesystem>
#include <iostream>
#include <sstream>
#include <string>

using Microsoft::WRL::ComPtr;
using Microsoft::WRL::Callback;

namespace nova {

namespace {

std::wstring GetDefaultUserDataFolder() {
    PWSTR localAppData = nullptr;
    if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &localAppData))) {
        std::wstring path = localAppData;
        CoTaskMemFree(localAppData);
        path += L"\\NovaLive\\WebView2_Wallpaper";
        std::filesystem::create_directories(path);
        return path;
    }
    return L"";
}

} // namespace

struct WebEngine::Impl {
    HWND m_hostHwnd{nullptr};
    RECT m_bounds{0, 0, 1920, 1080};
    ComPtr<ICoreWebView2Environment> m_env;
    ComPtr<ICoreWebView2Controller> m_controller;
    ComPtr<ICoreWebView2> m_webview;
    bool m_initialized{false};
    bool m_isRunning{false};
    bool m_isPaused{false};
    RenderBudget m_budget;
    std::wstring m_currentMediaPath;

    ~Impl() {
        Stop();
    }

    bool Initialize(HWND hostHwnd, const RECT& bounds) {
        m_hostHwnd = hostHwnd;
        m_bounds = bounds;

        std::wstring userDataFolder = GetDefaultUserDataFolder();

        HRESULT hr = CreateCoreWebView2EnvironmentWithOptions(
            nullptr,
            userDataFolder.c_str(),
            nullptr,
            Callback<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler>(
                [this](HRESULT envResult, ICoreWebView2Environment* env) -> HRESULT {
                    if (FAILED(envResult) || !env) return envResult;
                    m_env = env;

                    m_env->CreateCoreWebView2Controller(
                        m_hostHwnd,
                        Callback<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler>(
                            [this](HRESULT ctrlResult, ICoreWebView2Controller* controller) -> HRESULT {
                                if (FAILED(ctrlResult) || !controller) return ctrlResult;
                                m_controller = controller;
                                m_controller->get_CoreWebView2(&m_webview);

                                if (m_controller && m_webview) {
                                    m_controller->put_Bounds(m_bounds);
                                    m_controller->put_IsVisible(TRUE);

                                    ConfigureSandbox();
                                    InjectNovaRuntimeApi();
                                    m_initialized = true;
                                }
                                return S_OK;
                            }).Get());
                    return S_OK;
                }).Get());

        if (FAILED(hr)) return false;

        // Pump message loop until controller is initialized (or timeout 5s)
        DWORD start = GetTickCount();
        MSG msg = {};
        while (!m_initialized && (GetTickCount() - start < 5000)) {
            while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) {
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
            Sleep(10);
        }

        m_isRunning = m_initialized;
        return m_initialized;
    }

    void ConfigureSandbox() {
        if (!m_webview) return;

        ComPtr<ICoreWebView2Settings> settings;
        if (SUCCEEDED(m_webview->get_Settings(&settings)) && settings) {
            settings->put_AreDevToolsEnabled(FALSE);
            settings->put_AreDefaultContextMenusEnabled(FALSE);
            settings->put_IsStatusBarEnabled(FALSE);
            settings->put_IsZoomControlEnabled(FALSE);
            settings->put_AreDefaultScriptDialogsEnabled(FALSE);

            ComPtr<ICoreWebView2Settings3> settings3;
            if (SUCCEEDED(settings.As(&settings3)) && settings3) {
                settings3->put_AreBrowserAcceleratorKeysEnabled(FALSE);
            }
        }

        // Cancel popups
        m_webview->add_NewWindowRequested(
            Callback<ICoreWebView2NewWindowRequestedEventHandler>(
                [](ICoreWebView2*, ICoreWebView2NewWindowRequestedEventArgs* args) -> HRESULT {
                    args->put_Handled(TRUE);
                    return S_OK;
                }).Get(), nullptr);

        // Deny all browser permission prompts (camera, microphone, geolocation, notifications)
        m_webview->add_PermissionRequested(
            Callback<ICoreWebView2PermissionRequestedEventHandler>(
                [](ICoreWebView2*, ICoreWebView2PermissionRequestedEventArgs* args) -> HRESULT {
                    args->put_State(COREWEBVIEW2_PERMISSION_STATE_DENY);
                    return S_OK;
                }).Get(), nullptr);

        // Restrict navigation: allow only local mapped host or about:blank
        m_webview->add_NavigationStarting(
            Callback<ICoreWebView2NavigationStartingEventHandler>(
                [](ICoreWebView2*, ICoreWebView2NavigationStartingEventArgs* args) -> HRESULT {
                    PWSTR uri = nullptr;
                    if (SUCCEEDED(args->get_Uri(&uri)) && uri) {
                        std::wstring uriStr = uri;
                        CoTaskMemFree(uri);
                        if (uriStr != L"about:blank" &&
                            uriStr.find(L"https://nova.local") != 0 &&
                            uriStr.find(L"http://localhost") != 0) {
                            // Cancel navigation outside authorized origins
                            args->put_Cancel(TRUE);
                        }
                    }
                    return S_OK;
                }).Get(), nullptr);
    }

    void InjectNovaRuntimeApi() {
        if (!m_webview) return;

        const wchar_t* novaScript = LR"JS(
            window.nova = {
                version: 2,
                profile: "balanced",
                fpsCap: 60,
                scale: 1.0,
                isPaused: false,
                audioAllowed: false,
                spectrum: [],
                pointer: { x: 0, y: 0 },
                properties: {},
                nowPlaying: null,
                system: {
                    onBattery: false,
                    batteryPct: 100,
                    theme: "dark"
                },
                _listeners: [],
                _propListeners: [],
                _audioListeners: [],
                _trackListeners: [],
                onProfileChange: function(fn) {
                    if (typeof fn === 'function') this._listeners.push(fn);
                },
                onPropertyChange: function(fn) {
                    if (typeof fn === 'function') this._propListeners.push(fn);
                },
                onAudioData: function(fn) {
                    if (typeof fn === 'function') this._audioListeners.push(fn);
                },
                onNowPlaying: function(fn) {
                    if (typeof fn === 'function') this._trackListeners.push(fn);
                },
                _setBudget: function(profile, fps, scale, audio) {
                    this.profile = profile;
                    this.fpsCap = fps;
                    this.scale = scale;
                    this.audioAllowed = audio;
                    for (var i = 0; i < this._listeners.length; ++i) {
                        try { this._listeners[i](profile, { fpsCap: fps, scale: scale, audio: audio }); } catch(e){}
                    }
                },
                _dispatchProperty: function(name, val) {
                    this.properties[name] = val;
                    for (var i = 0; i < this._propListeners.length; ++i) {
                        try { this._propListeners[i](name, val); } catch(e){}
                    }
                    if (typeof window.livelyPropertyListener === 'function') {
                        try { window.livelyPropertyListener(name, val); } catch(e){}
                    }
                },
                _dispatchAudio: function(audioArray) {
                    this.spectrum = audioArray;
                    for (var i = 0; i < this._audioListeners.length; ++i) {
                        try { this._audioListeners[i](audioArray); } catch(e){}
                    }
                    if (typeof window.livelyAudioListener === 'function') {
                        try { window.livelyAudioListener(audioArray); } catch(e){}
                    }
                },
                _dispatchNowPlaying: function(trackJson) {
                    this.nowPlaying = trackJson;
                    for (var i = 0; i < this._trackListeners.length; ++i) {
                        try { this._trackListeners[i](trackJson); } catch(e){}
                    }
                    if (typeof window.livelyCurrentTrack === 'function') {
                        var arg = (typeof trackJson === 'string') ? trackJson : JSON.stringify(trackJson);
                        try { window.livelyCurrentTrack(arg); } catch(e){}
                    }
                }
            };

            // Cooperative requestAnimationFrame frame throttle
            (function() {
                var _origRaf = window.requestAnimationFrame;
                var _lastTime = 0;
                window.requestAnimationFrame = function(callback) {
                    return _origRaf(function(now) {
                        if (window.nova && window.nova.isPaused) return;
                        var cap = (window.nova && window.nova.fpsCap) ? window.nova.fpsCap : 60;
                        var interval = 1000.0 / cap;
                        if (now - _lastTime < (interval - 2.0)) {
                            window.requestAnimationFrame(callback);
                            return;
                        }
                        _lastTime = now;
                        callback(now);
                    });
                };

                window.addEventListener('mousemove', function(e) {
                    if (window.nova) {
                        window.nova.pointer.x = e.clientX;
                        window.nova.pointer.y = e.clientY;
                    }
                });
            })();
        )JS";

        m_webview->AddScriptToExecuteOnDocumentCreated(
            novaScript,
            Callback<ICoreWebView2AddScriptToExecuteOnDocumentCreatedCompletedHandler>(
                [](HRESULT, PCWSTR) -> HRESULT { return S_OK; }).Get());
    }

    bool Load(std::wstring_view mediaPath) {
        if (!m_webview) return false;

        m_currentMediaPath = mediaPath;
        std::filesystem::path p(mediaPath);

        std::filesystem::path folderPath;
        std::wstring entryFile = L"index.html";

        if (std::filesystem::is_directory(p)) {
            folderPath = p;
        } else if (p.extension() == L".html" || p.extension() == L".htm") {
            folderPath = p.parent_path();
            entryFile = p.filename().wstring();
        } else {
            folderPath = p.parent_path();
        }

        // Virtual host name mapping to folder
        ComPtr<ICoreWebView2_3> webview3;
        if (SUCCEEDED(m_webview.As(&webview3)) && webview3) {
            std::wstring folderStr = folderPath.wstring();
            webview3->SetVirtualHostNameToFolderMapping(
                L"nova.local",
                folderStr.c_str(),
                COREWEBVIEW2_HOST_RESOURCE_ACCESS_KIND_ALLOW);

            std::wstring targetUri = L"https://nova.local/" + entryFile;
            m_webview->Navigate(targetUri.c_str());
            return true;
        }

        // Fallback: direct navigation
        if (mediaPath.find(L"http") == 0) {
            m_webview->Navigate(std::wstring(mediaPath).c_str());
            return true;
        }

        return false;
    }

    void SetBudget(const RenderBudget& budget) {
        m_budget = budget;
        if (!m_webview) return;

        std::wstringstream ss;
        ss << L"if (window.nova && window.nova._setBudget) { window.nova._setBudget('dynamic', "
           << budget.fps_target << L", "
           << budget.resolution_scale << L", "
           << (budget.audio_allowed ? L"true" : L"false") << L"); }";

        m_webview->ExecuteScript(
            ss.str().c_str(),
            Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
                [](HRESULT, PCWSTR) -> HRESULT { return S_OK; }).Get());

        // Try setting rasterization scale if controller supports ICoreWebView2Controller3
        ComPtr<ICoreWebView2Controller3> ctrl3;
        if (m_controller && SUCCEEDED(m_controller.As(&ctrl3)) && ctrl3) {
            ctrl3->put_RasterizationScale(budget.resolution_scale);
        }
    }

    void Pause() {
        m_isPaused = true;
        if (m_webview) {
            m_webview->ExecuteScript(
                L"if (window.nova) { window.nova.isPaused = true; }",
                Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
                    [](HRESULT, PCWSTR) -> HRESULT { return S_OK; }).Get());
        }
        if (m_controller) {
            m_controller->put_IsVisible(FALSE);
        }
    }

    void Resume() {
        m_isPaused = false;
        if (m_controller) {
            m_controller->put_IsVisible(TRUE);
        }
        if (m_webview) {
            m_webview->ExecuteScript(
                L"if (window.nova) { window.nova.isPaused = false; }",
                Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
                    [](HRESULT, PCWSTR) -> HRESULT { return S_OK; }).Get());
        }
    }

    void Stop() {
        m_isRunning = false;
        if (m_controller) {
            m_controller->Close();
            m_controller.Reset();
        }
        if (m_webview) {
            m_webview.Reset();
        }
        if (m_env) {
            m_env.Reset();
        }
    }

    void RenderFrame() {
        MSG msg = {};
        while (PeekMessageW(&msg, nullptr, 0, 0, PM_REMOVE)) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }

    Telemetry GetTelemetry() const {
        Telemetry t;
        t.fps_actual = m_isPaused ? 0.0 : static_cast<double>(m_budget.fps_target);
        return t;
    }

    void ExecuteScript(std::wstring_view script) {
        if (m_webview) {
            m_webview->ExecuteScript(
                std::wstring(script).c_str(),
                Callback<ICoreWebView2ExecuteScriptCompletedHandler>(
                    [](HRESULT, PCWSTR) -> HRESULT { return S_OK; }).Get());
        }
    }

    void SetProperty(std::wstring_view name, std::wstring_view jsonValue) {
        if (!m_webview) return;
        std::wstringstream ss;
        ss << L"if (window.nova && window.nova._dispatchProperty) { window.nova._dispatchProperty('"
           << name << L"', " << jsonValue << L"); }";
        ExecuteScript(ss.str());
    }

    void SendAudioSpectrum(const float* bands, size_t count) {
        if (!m_webview || !bands || count == 0) return;
        std::wstringstream ss;
        ss << L"if (window.nova && window.nova._dispatchAudio) { window.nova._dispatchAudio([";
        for (size_t i = 0; i < count; ++i) {
            if (i > 0) ss << L",";
            ss << bands[i];
        }
        ss << L"]); }";
        ExecuteScript(ss.str());
    }

    void SendNowPlaying(std::wstring_view trackJson) {
        if (!m_webview) return;
        std::wstringstream ss;
        ss << L"if (window.nova && window.nova._dispatchNowPlaying) { window.nova._dispatchNowPlaying("
           << trackJson << L"); }";
        ExecuteScript(ss.str());
    }
};

WebEngine::WebEngine() : m_impl(std::make_unique<Impl>()) {}
WebEngine::~WebEngine() = default;

bool WebEngine::Initialize(HWND hostHwnd, const RECT& bounds) {
    return m_impl->Initialize(hostHwnd, bounds);
}

bool WebEngine::Load(std::wstring_view mediaPath) {
    return m_impl->Load(mediaPath);
}

void WebEngine::SetBudget(const RenderBudget& budget) {
    m_impl->SetBudget(budget);
}

void WebEngine::Pause() {
    m_impl->Pause();
}

void WebEngine::Resume() {
    m_impl->Resume();
}

void WebEngine::Stop() {
    m_impl->Stop();
}

void WebEngine::RenderFrame() {
    m_impl->RenderFrame();
}

Telemetry WebEngine::GetTelemetry() const {
    return m_impl->GetTelemetry();
}

bool WebEngine::IsRunning() const {
    return m_impl->m_isRunning;
}

void WebEngine::ExecuteScript(std::wstring_view script) {
    m_impl->ExecuteScript(script);
}

void WebEngine::SetProperty(std::wstring_view name, std::wstring_view jsonValue) {
    m_impl->SetProperty(name, jsonValue);
}

void WebEngine::SendAudioSpectrum(const float* bands, size_t count) {
    m_impl->SendAudioSpectrum(bands, count);
}

void WebEngine::SendNowPlaying(std::wstring_view trackJson) {
    m_impl->SendNowPlaying(trackJson);
}

} // namespace nova
