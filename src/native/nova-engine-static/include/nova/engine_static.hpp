// NOVA Live — Static Wallpaper Engine
// Blueprint: Section 6.1 – Static wallpaper, Section 6.5 – Poster-frame invariant

#pragma once

#include "nova/engine_sdk.hpp"
#include "nova/gfx_common.hpp"
#include <wincodec.h>
#include <string>

namespace nova {

class StaticEngine final : public IEngine {
public:
    StaticEngine();
    ~StaticEngine() override;

    bool Initialize(HWND hostHwnd, const RECT& bounds) override;
    bool Load(std::wstring_view mediaPath) override;
    void SetBudget(const RenderBudget& budget) override;
    void Pause() override;
    void Resume() override;
    void Stop() override;
    void RenderFrame() override;
    Telemetry GetTelemetry() const override;
    bool IsRunning() const override { return m_running; }

    /// <summary>
    /// Applies this static image directly to Windows desktop via IDesktopWallpaper.
    /// </summary>
    static bool ApplyDesktopStatic(std::wstring_view imagePath, const wchar_t* monitorPath = nullptr);

private:
    bool LoadTextureFromFile(const std::wstring& path);

    HWND m_hwnd{nullptr};
    RECT m_bounds{};
    D3D11Context m_gfx;
    RenderBudget m_budget;
    bool m_running{false};
    bool m_paused{false};
    std::wstring m_currentPath;

    ComPtr<IWICImagingFactory> m_wicFactory;
    ComPtr<ID3D11ShaderResourceView> m_textureSrv;
};

} // namespace nova
