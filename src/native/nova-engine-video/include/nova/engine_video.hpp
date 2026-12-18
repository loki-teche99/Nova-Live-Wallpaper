// NOVA Live — Video Wallpaper Engine (Media Foundation & D3D11)
// Blueprint: Section 7.2 – Video engine, Media Foundation hardware decode

#pragma once

#include "nova/engine_sdk.hpp"
#include "nova/gfx_common.hpp"
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <string>

namespace nova {

class VideoEngine final : public IEngine {
public:
    VideoEngine();
    ~VideoEngine() override;

    bool Initialize(HWND hostHwnd, const RECT& bounds) override;
    bool Load(std::wstring_view mediaPath) override;
    void SetBudget(const RenderBudget& budget) override;
    void Pause() override;
    void Resume() override;
    void Stop() override;
    void RenderFrame() override;
    Telemetry GetTelemetry() const override;
    bool IsRunning() const override { return m_running; }

    std::string GetLastFailureStage() const override { return m_failureStage; }
    int64_t GetLastFailureCode() const override { return m_failureCode; }
    std::string GetLastFailureMessage() const override { return m_failureMessage; }

    uint64_t GetFramesDecoded() const { return m_framesDecoded; }
    uint32_t GetVideoWidth() const { return m_videoWidth; }
    uint32_t GetVideoHeight() const { return m_videoHeight; }

private:
    bool CreateSourceReader(const std::wstring& path);
    bool EnsureVideoTexture();
    void ProcessSample(IMFSample* sample);

    HWND m_hwnd{nullptr};
    RECT m_bounds{};
    D3D11Context m_gfx;
    FramePacer m_pacer{60};
    RenderBudget m_budget;
    bool m_running{false};
    bool m_paused{false};
    std::wstring m_currentPath;

    ComPtr<IMFSourceReader> m_reader;
    ComPtr<IMFDXGIDeviceManager> m_dxgiDeviceManager;
    UINT m_dxgiResetToken{0};
    ComPtr<ID3D11Texture2D> m_videoTexture;
    ComPtr<ID3D11ShaderResourceView> m_videoSrv;

    uint32_t m_videoWidth{0};
    uint32_t m_videoHeight{0};
    uint64_t m_framesDecoded{0};
    bool m_deviceLost{false};

    std::string m_failureStage;
    int64_t m_failureCode{0};
    std::string m_failureMessage;
};



} // namespace nova
