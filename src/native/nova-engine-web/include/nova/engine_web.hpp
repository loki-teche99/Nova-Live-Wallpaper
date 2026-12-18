// NOVA Live — Interactive Web/WebGL Wallpaper Engine
// Blueprint: Section 7.4 – Web engine, Section 15 – Package format, Section 19 – nova-engine-web

#pragma once

#include "nova/engine_sdk.hpp"
#include <string>
#include <string_view>
#include <memory>
#include <windows.h>

namespace nova {

class WebEngine : public IEngine {
public:
    WebEngine();
    ~WebEngine() override;

    bool Initialize(HWND hostHwnd, const RECT& bounds) override;
    bool Load(std::wstring_view mediaPath) override;
    void SetBudget(const RenderBudget& budget) override;
    void Pause() override;
    void Resume() override;
    void Stop() override;
    void RenderFrame() override;
    Telemetry GetTelemetry() const override;
    bool IsRunning() const override;

    // Direct HTML/JS execution for tests or custom events
    void ExecuteScript(std::wstring_view script);

    // Advanced Web Wallpaper Studio & Community API support
    void SetProperty(std::wstring_view name, std::wstring_view jsonValue);
    void SendAudioSpectrum(const float* bands, size_t count);
    void SendNowPlaying(std::wstring_view trackJson);

private:
    struct Impl;
    std::unique_ptr<Impl> m_impl;
};

} // namespace nova
