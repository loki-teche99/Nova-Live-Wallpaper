// NOVA Live — Static Wallpaper Engine Implementation
// Blueprint: Section 6.1 – Static wallpaper, Section 6.5 – Poster-frame invariant

#include "nova/engine_static.hpp"
#include <shobjidl.h>
#include <wincodec.h>
#include <iostream>

#pragma comment(lib, "windowscodecs.lib")
#pragma comment(lib, "ole32.lib")

namespace nova {

StaticEngine::StaticEngine() {
    CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    CoCreateInstance(
        CLSID_WICImagingFactory,
        nullptr,
        CLSCTX_INPROC_SERVER,
        IID_PPV_ARGS(&m_wicFactory)
    );
}

StaticEngine::~StaticEngine() {
    Stop();
}

bool StaticEngine::Initialize(HWND hostHwnd, const RECT& bounds) {
    m_hwnd = hostHwnd;
    m_bounds = bounds;

    uint32_t width = static_cast<uint32_t>(bounds.right - bounds.left);
    uint32_t height = static_cast<uint32_t>(bounds.bottom - bounds.top);
    if (width == 0) width = 1920;
    if (height == 0) height = 1080;

    if (!m_gfx.Initialize(m_hwnd, width, height)) {
        return false;
    }

    m_running = true;
    return true;
}

bool StaticEngine::Load(std::wstring_view mediaPath) {
    m_currentPath = mediaPath;
    return LoadTextureFromFile(m_currentPath);
}

bool StaticEngine::LoadTextureFromFile(const std::wstring& path) {
    if (!m_wicFactory || !m_gfx.GetDevice()) {
        return false;
    }

    ComPtr<IWICBitmapDecoder> decoder;
    HRESULT hr = m_wicFactory->CreateDecoderFromFilename(
        path.c_str(),
        nullptr,
        GENERIC_READ,
        WICDecodeMetadataCacheOnDemand,
        &decoder
    );
    if (FAILED(hr)) {
        return false;
    }

    ComPtr<IWICBitmapFrameDecode> frame;
    hr = decoder->GetFrame(0, &frame);
    if (FAILED(hr)) {
        return false;
    }

    ComPtr<IWICFormatConverter> converter;
    hr = m_wicFactory->CreateFormatConverter(&converter);
    if (FAILED(hr)) {
        return false;
    }

    hr = converter->Initialize(
        frame.Get(),
        GUID_WICPixelFormat32bppBGRA,
        WICBitmapDitherTypeNone,
        nullptr,
        0.0f,
        WICBitmapPaletteTypeCustom
    );
    if (FAILED(hr)) {
        return false;
    }

    UINT width = 0, height = 0;
    converter->GetSize(&width, &height);
    if (width == 0 || height == 0) {
        return false;
    }

    std::vector<BYTE> pixelData(width * height * 4);
    hr = converter->CopyPixels(
        nullptr,
        width * 4,
        static_cast<UINT>(pixelData.size()),
        pixelData.data()
    );
    if (FAILED(hr)) {
        return false;
    }

    // Create D3D11 Texture2D
    D3D11_TEXTURE2D_DESC texDesc = {};
    texDesc.Width = width;
    texDesc.Height = height;
    texDesc.MipLevels = 1;
    texDesc.ArraySize = 1;
    texDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    texDesc.SampleDesc.Count = 1;
    texDesc.Usage = D3D11_USAGE_IMMUTABLE;
    texDesc.BindFlags = D3D11_BIND_SHADER_RESOURCE;

    D3D11_SUBRESOURCE_DATA subData = {};
    subData.pSysMem = pixelData.data();
    subData.SysMemPitch = width * 4;

    ComPtr<ID3D11Texture2D> texture;
    hr = m_gfx.GetDevice()->CreateTexture2D(&texDesc, &subData, &texture);
    if (FAILED(hr)) {
        return false;
    }

    hr = m_gfx.GetDevice()->CreateShaderResourceView(texture.Get(), nullptr, &m_textureSrv);
    return SUCCEEDED(hr);
}

void StaticEngine::SetBudget(const RenderBudget& budget) {
    m_budget = budget;
}

void StaticEngine::Pause() {
    m_paused = true;
}

void StaticEngine::Resume() {
    m_paused = false;
}

void StaticEngine::Stop() {
    m_running = false;
    m_textureSrv.Reset();
}

void StaticEngine::RenderFrame() {
    if (!m_running || m_paused) {
        return;
    }

    // Static wallpaper presents at minimal rate or on update
    m_gfx.Clear(0.04f, 0.06f, 0.12f, 1.0f);
    m_gfx.DrawTexture(m_textureSrv.Get());
    m_gfx.Present(1);
}

Telemetry StaticEngine::GetTelemetry() const {
    Telemetry t;
    t.cpu_pct = 0.0;
    t.gpu_3d_pct = 0.1;
    t.gpu_decode_pct = 0.0;
    t.memory_mb = 24.0;
    t.fps_actual = 1.0;
    t.frame_time_p95_ms = 1.0;
    return t;
}

bool StaticEngine::ApplyDesktopStatic(std::wstring_view imagePath, const wchar_t* monitorPath) {
    ComPtr<IDesktopWallpaper> wallpaper;
    HRESULT hr = CoCreateInstance(
        CLSID_DesktopWallpaper,
        nullptr,
        CLSCTX_ALL,
        IID_PPV_ARGS(&wallpaper)
    );
    if (FAILED(hr)) {
        return false;
    }

    hr = wallpaper->SetWallpaper(monitorPath, imagePath.data());
    return SUCCEEDED(hr);
}

} // namespace nova
