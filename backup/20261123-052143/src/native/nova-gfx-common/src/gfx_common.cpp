// NOVA Live — Graphics Common Implementation
// Blueprint: Section 8.1 – GPU and display pipeline, display-to-adapter mapping, FLIP_DISCARD

#include "nova/gfx_common.hpp"
#include <thread>
#include <vector>

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")

namespace nova {

// ── GPU Adapter Selector ────────────────────────────────────────────────

std::vector<AdapterSelectionResult> GpuAdapterSelector::EnumerateAllAdapters() {
    std::vector<AdapterSelectionResult> results;
    ComPtr<IDXGIFactory1> factory;
    if (FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory)))) {
        return results;
    }

    ComPtr<IDXGIAdapter1> adapter;
    for (UINT i = 0; factory->EnumAdapters1(i, &adapter) != DXGI_ERROR_NOT_FOUND; ++i) {
        DXGI_ADAPTER_DESC1 desc = {};
        adapter->GetDesc1(&desc);
        AdapterSelectionResult res;
        res.adapter = adapter;
        res.adapterIndex = i;
        res.adapterDescription = desc.Description;
        res.isSoftware = (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0;
        res.dedicatedVideoMemory = desc.DedicatedVideoMemory;
        results.push_back(res);
        adapter.Reset();
    }
    return results;
}

AdapterSelectionResult GpuAdapterSelector::SelectAdapterForMonitor(HMONITOR targetMonitor) {
    ComPtr<IDXGIFactory1> factory;
    if (FAILED(CreateDXGIFactory1(IID_PPV_ARGS(&factory)))) {
        return {};
    }

    AdapterSelectionResult fallbackResult;
    bool hasFallback = false;

    ComPtr<IDXGIAdapter1> adapter;
    for (UINT i = 0; factory->EnumAdapters1(i, &adapter) != DXGI_ERROR_NOT_FOUND; ++i) {
        DXGI_ADAPTER_DESC1 desc = {};
        adapter->GetDesc1(&desc);

        // Skip software / WARP adapters during primary search
        if (desc.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) {
            adapter.Reset();
            continue;
        }

        if (!hasFallback) {
            fallbackResult.adapter = adapter;
            fallbackResult.adapterIndex = i;
            fallbackResult.adapterDescription = desc.Description;
            fallbackResult.dedicatedVideoMemory = desc.DedicatedVideoMemory;
            hasFallback = true;
        }

        if (targetMonitor != nullptr) {
            ComPtr<IDXGIOutput> output;
            for (UINT j = 0; adapter->EnumOutputs(j, &output) != DXGI_ERROR_NOT_FOUND; ++j) {
                DXGI_OUTPUT_DESC outDesc = {};
                output->GetDesc(&outDesc);
                if (outDesc.Monitor == targetMonitor) {
                    // Physical match: This adapter directly drives scanout on the target display
                    AdapterSelectionResult match;
                    match.adapter = adapter;
                    match.output = output;
                    match.adapterIndex = i;
                    match.adapterDescription = desc.Description;
                    match.matchedTargetMonitor = true;
                    match.dedicatedVideoMemory = desc.DedicatedVideoMemory;
                    return match;
                }
                output.Reset();
            }
        }

        adapter.Reset();
    }

    return fallbackResult;
}

AdapterSelectionResult GpuAdapterSelector::SelectAdapterForWindow(HWND hwnd) {
    HMONITOR hMon = (hwnd != nullptr)
        ? MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)
        : MonitorFromPoint(POINT{0, 0}, MONITOR_DEFAULTTOPRIMARY);
    return SelectAdapterForMonitor(hMon);
}

// ── Direct3D 11 Context ────────────────────────────────────────────────

bool D3D11Context::Initialize(HWND hwnd, uint32_t width, uint32_t height) {
    if (hwnd == nullptr || width == 0 || height == 0) {
        return false;
    }

    m_width = width;
    m_height = height;

    if (!CreateDeviceAndFactory(hwnd)) {
        return false;
    }

    if (!CreateSwapChain(hwnd, width, height)) {
        return false;
    }

    if (!CreateRenderTarget()) {
        return false;
    }

    return true;
}

bool D3D11Context::CreateDeviceAndFactory(HWND hwnd) {
    UINT creationFlags = D3D11_CREATE_DEVICE_BGRA_SUPPORT;

    D3D_FEATURE_LEVEL featureLevels[] = {
        D3D_FEATURE_LEVEL_11_1,
        D3D_FEATURE_LEVEL_11_0,
        D3D_FEATURE_LEVEL_10_1,
        D3D_FEATURE_LEVEL_10_0
    };

    // 1. Select adapter owning the target output
    m_adapterInfo = GpuAdapterSelector::SelectAdapterForWindow(hwnd);

    D3D_DRIVER_TYPE driverType = D3D_DRIVER_TYPE_HARDWARE;
    IDXGIAdapter* pAdapter = nullptr;
    if (m_adapterInfo.adapter) {
        pAdapter = m_adapterInfo.adapter.Get();
        driverType = D3D_DRIVER_TYPE_UNKNOWN; // Required when passing explicit adapter pointer
    }

    D3D_FEATURE_LEVEL featureLevel;
    HRESULT hr = D3D11CreateDevice(
        pAdapter,
        driverType,
        nullptr,
        creationFlags,
        featureLevels,
        ARRAYSIZE(featureLevels),
        D3D11_SDK_VERSION,
        &m_device,
        &featureLevel,
        &m_context
    );

    if (FAILED(hr)) {
        // Fallback to WARP if hardware adapter fails
        hr = D3D11CreateDevice(
            nullptr,
            D3D_DRIVER_TYPE_WARP,
            nullptr,
            creationFlags,
            featureLevels,
            ARRAYSIZE(featureLevels),
            D3D11_SDK_VERSION,
            &m_device,
            &featureLevel,
            &m_context
        );
        if (FAILED(hr)) {
            return false;
        }
    }

    // Retrieve IDXGIFactory2 from device
    ComPtr<IDXGIDevice> dxgiDevice;
    if (FAILED(m_device.As(&dxgiDevice))) {
        return false;
    }

    ComPtr<IDXGIAdapter> adapter;
    if (FAILED(dxgiDevice->GetAdapter(&adapter))) {
        return false;
    }

    if (FAILED(adapter->GetParent(IID_PPV_ARGS(&m_factory)))) {
        return false;
    }

    return true;
}

bool D3D11Context::CreateSwapChain(HWND hwnd, uint32_t width, uint32_t height) {
    DXGI_SWAP_CHAIN_DESC1 desc = {};
    desc.Width = width;
    desc.Height = height;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.Stereo = FALSE;
    desc.SampleDesc.Count = 1;
    desc.SampleDesc.Quality = 0;
    desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
    desc.BufferCount = 2; // Double buffering for minimum memory & FLIP_DISCARD
    desc.Scaling = DXGI_SCALING_STRETCH;
    desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_DISCARD;
    desc.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
    desc.Flags = 0;

    HRESULT hr = m_factory->CreateSwapChainForHwnd(
        m_device.Get(),
        hwnd,
        &desc,
        nullptr,
        nullptr,
        &m_swapChain
    );

    return SUCCEEDED(hr);
}

bool D3D11Context::CreateRenderTarget() {
    ComPtr<ID3D11Texture2D> backBuffer;
    HRESULT hr = m_swapChain->GetBuffer(0, IID_PPV_ARGS(&backBuffer));
    if (FAILED(hr)) {
        return false;
    }

    hr = m_device->CreateRenderTargetView(backBuffer.Get(), nullptr, &m_rtv);
    return SUCCEEDED(hr);
}

void D3D11Context::Resize(uint32_t width, uint32_t height) {
    if (width == 0 || height == 0 || (width == m_width && height == m_height)) {
        return;
    }

    m_width = width;
    m_height = height;

    m_rtv.Reset();
    if (m_swapChain) {
        m_swapChain->ResizeBuffers(0, width, height, DXGI_FORMAT_UNKNOWN, 0);
        CreateRenderTarget();
    }
}

void D3D11Context::Clear(float r, float g, float b, float a) {
    if (m_context && m_rtv) {
        const float color[4] = { r, g, b, a };
        m_context->ClearRenderTargetView(m_rtv.Get(), color);
    }
}

bool D3D11Context::Present(uint32_t syncInterval) {
    if (!m_swapChain) return false;
    HRESULT hr = m_swapChain->Present(syncInterval, 0);
    return SUCCEEDED(hr);
}

// ── Frame Pacer ─────────────────────────────────────────────────────────

FramePacer::FramePacer(uint32_t targetFps) {
    SetTargetFps(targetFps);
    m_lastFrameTime = std::chrono::steady_clock::now();
}

void FramePacer::SetTargetFps(uint32_t targetFps) {
    m_targetFps = (targetFps > 0) ? targetFps : 60;
    m_frameDuration = std::chrono::nanoseconds(1'000'000'000 / m_targetFps);
}

double FramePacer::WaitNextFrame() {
    auto now = std::chrono::steady_clock::now();
    auto elapsed = now - m_lastFrameTime;

    if (elapsed < m_frameDuration) {
        auto sleepTime = m_frameDuration - elapsed;
        if (sleepTime > std::chrono::milliseconds(2)) {
            std::this_thread::sleep_for(sleepTime - std::chrono::milliseconds(1));
        }
        while (std::chrono::steady_clock::now() - m_lastFrameTime < m_frameDuration) {
            // Spin-wait for sub-millisecond precision
        }
    }

    auto postWait = std::chrono::steady_clock::now();
    double frameDurationMs = std::chrono::duration<double, std::milli>(postWait - m_lastFrameTime).count();
    m_lastFrameTime = postWait;
    return frameDurationMs;
}

} // namespace nova
