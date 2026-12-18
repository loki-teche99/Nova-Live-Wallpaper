// NOVA Live — Animated GIF Engine (WIC & Direct3D 11)
// Blueprint: Section 7.3 – Animated GIF engine

#pragma once

#include "nova/engine_sdk.hpp"
#include "nova/gfx_common.hpp"
#include <wincodec.h>
#include <string>
#include <vector>
#include <chrono>

namespace nova {

struct GifFrame {
    std::vector<BYTE> pixels;
    uint32_t width{0};
    uint32_t height{0};
    uint32_t delayMs{100};
};

class GifEngine final : public IEngine {
public:
    GifEngine();
    ~GifEngine() override;

    bool Initialize(HWND hostHwnd, const RECT& bounds) override;
    bool Load(std::wstring_view mediaPath) override;
    void SetBudget(const RenderBudget& budget) override;
    void Pause() override;
    void Resume() override;
    void Stop() override;
    void RenderFrame() override;
    Telemetry GetTelemetry() const override;
    bool IsRunning() const override { return m_running; }

    size_t GetFrameCount() const { return m_frames.size(); }
    uint32_t GetCurrentFrameIndex() const { return m_currentFrameIndex; }

private:
    bool DecodeAllFrames(const std::wstring& path);
    bool EnsureDynamicTexture(uint32_t width, uint32_t height);
    void UploadFrameToGpu(const GifFrame& frame);

    HWND m_hwnd{nullptr};
    RECT m_bounds{};
    D3D11Context m_gfx;
    FramePacer m_pacer{60};
    RenderBudget m_budget;
    bool m_running{false};
    bool m_paused{false};
    std::wstring m_currentPath;

    ComPtr<IWICImagingFactory> m_wicFactory;
    ComPtr<ID3D11Texture2D> m_gpuTexture;
    ComPtr<ID3D11ShaderResourceView> m_gpuSrv;

    std::vector<GifFrame> m_frames;
    uint32_t m_currentFrameIndex{0};
    std::chrono::steady_clock::time_point m_lastFrameTime;
    uint64_t m_totalPresents{0};
};

} // namespace nova
