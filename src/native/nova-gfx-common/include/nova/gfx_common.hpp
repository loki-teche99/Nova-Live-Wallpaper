// NOVA Live — Graphics Common (Direct3D 11 & Display-Aware Adapter Selection)
// Blueprint: Section 8.1 – GPU and display pipeline, Section 19 – nova-gfx-common

#pragma once

#include <windows.h>
#include <d3d11.h>
#include <dxgi1_3.h>
#include <wrl/client.h>
#include <cstdint>
#include <chrono>
#include <string>
#include <vector>

namespace nova {

using Microsoft::WRL::ComPtr;

struct AdapterSelectionResult {
    ComPtr<IDXGIAdapter1> adapter;
    ComPtr<IDXGIOutput> output;
    std::wstring adapterDescription;
    uint32_t adapterIndex{0};
    bool matchedTargetMonitor{false};
    bool isSoftware{false};
    uint64_t dedicatedVideoMemory{0};
};

class GpuAdapterSelector {
public:
    /// <summary>
    /// Selects the GPU adapter that physically owns the scanout for the target monitor.
    /// Eliminates expensive cross-adapter blits and presentation latency.
    /// </summary>
    static AdapterSelectionResult SelectAdapterForWindow(HWND hwnd);
    static AdapterSelectionResult SelectAdapterForMonitor(HMONITOR hMonitor);
    static std::vector<AdapterSelectionResult> EnumerateAllAdapters();
};

class D3D11Context {
public:
    D3D11Context() = default;
    ~D3D11Context() = default;

    bool Initialize(HWND hwnd, uint32_t width, uint32_t height);
    void Resize(uint32_t width, uint32_t height);
    void Clear(float r, float g, float b, float a);
    void DrawTexture(ID3D11ShaderResourceView* srv);
    bool Present(uint32_t syncInterval = 1);

    ID3D11Device* GetDevice() const { return m_device.Get(); }
    ID3D11DeviceContext* GetContext() const { return m_context.Get(); }
    IDXGISwapChain1* GetSwapChain() const { return m_swapChain.Get(); }
    ID3D11RenderTargetView* GetRenderTargetView() const { return m_rtv.Get(); }

    uint32_t GetWidth() const { return m_width; }
    uint32_t GetHeight() const { return m_height; }
    const AdapterSelectionResult& GetAdapterInfo() const { return m_adapterInfo; }

private:
    bool CreateDeviceAndFactory(HWND hwnd);
    bool CreateSwapChain(HWND hwnd, uint32_t width, uint32_t height);
    bool CreateRenderTarget();
    bool CreateFullscreenPipeline();

    ComPtr<ID3D11Device> m_device;
    ComPtr<ID3D11DeviceContext> m_context;
    ComPtr<IDXGIFactory2> m_factory;
    ComPtr<IDXGISwapChain1> m_swapChain;
    ComPtr<ID3D11RenderTargetView> m_rtv;
    ComPtr<ID3D11VertexShader> m_fullscreenVs;
    ComPtr<ID3D11PixelShader> m_fullscreenPs;
    ComPtr<ID3D11SamplerState> m_fullscreenSampler;

    AdapterSelectionResult m_adapterInfo;
    uint32_t m_width{0};
    uint32_t m_height{0};
};

class FramePacer {
public:
    explicit FramePacer(uint32_t targetFps = 60);
    ~FramePacer();

    void SetTargetFps(uint32_t targetFps);
    uint32_t GetTargetFps() const { return m_targetFps; }

    /// <summary>
    /// Waits for the next frame time slot. Returns elapsed time since last frame.
    /// </summary>
    double WaitNextFrame();

private:
    uint32_t m_targetFps{60};
    std::chrono::nanoseconds m_frameDuration;
    std::chrono::steady_clock::time_point m_lastFrameTime;
    void* m_waitableTimer{nullptr};
};

} // namespace nova
