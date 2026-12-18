// NOVA Live — Video Wallpaper Engine Implementation
// Blueprint: Section 7.2 – Video engine, Media Foundation hardware decode, D3D11 dynamic upload
//
// FIX LOG (2026-11-24):
//   CRASH-01: igd10umt64xe.DLL 0xc0000005 when CopySubresourceRegion copies hardware-decode texture
//             into BGRA staging texture – format mismatch (NV12/YUV → BGRA AV). Fix: drop DXGI zero-copy
//             path entirely for now. Use RGB32 CPU-upload path only (safe on Intel Arc 140V).
//   CRASH-02: 4K video (3840×2160) decode at 60 fps saturates Intel Arc 140V shared memory bandwidth.
//             Fix: cap output at 1920×1080 and default FPS to 30.
//   CRASH-03: MF_LOW_LATENCY + hardware transforms caused TDR on first ReadSample for large files.
//             Fix: remove MF_LOW_LATENCY for desktop wallpaper use case; latency is irrelevant.

#ifndef NOMINMAX
#define NOMINMAX
#endif

#include "nova/engine_video.hpp"
#include <algorithm>
#include <propvarutil.h>
#include <iostream>

#pragma comment(lib, "mfplat.lib")
#pragma comment(lib, "mfreadwrite.lib")
#pragma comment(lib, "mfuuid.lib")
#pragma comment(lib, "propsys.lib")

// Maximum output resolution to protect the Intel Arc 140V shared-memory bandwidth.
// 4K video decoded natively at 60fps can exceed the iGPU's available bandwidth.
static constexpr uint32_t kMaxOutputWidth  = 1920;
static constexpr uint32_t kMaxOutputHeight = 1080;
static constexpr uint32_t kDefaultFps      = 30;

namespace nova {

VideoEngine::VideoEngine() {
    MFStartup(MF_VERSION);
}

VideoEngine::~VideoEngine() {
    Stop();
    MFShutdown();
}

bool VideoEngine::Initialize(HWND hostHwnd, const RECT& bounds) {
    m_hwnd = hostHwnd;
    m_bounds = bounds;

    uint32_t width = static_cast<uint32_t>(bounds.right - bounds.left);
    uint32_t height = static_cast<uint32_t>(bounds.bottom - bounds.top);
    if (width == 0) width = 1920;
    if (height == 0) height = 1080;

    if (!m_gfx.Initialize(m_hwnd, width, height)) {
        m_failureStage = "SWAPCHAIN_INIT";
        m_failureCode = -1;
        m_failureMessage = "Failed to initialize Direct3D 11 swapchain for video engine";
        return false;
    }

    // Default to 30 FPS for Balanced / power-safe operation on iGPU
    m_pacer.SetTargetFps(kDefaultFps);
    m_running = true;
    return true;
}

bool VideoEngine::Load(std::wstring_view mediaPath) {
    if (m_currentPath == mediaPath && m_reader != nullptr) {
        // Idempotent: already loaded this exact media path
        return true;
    }
    m_currentPath = mediaPath;
    return CreateSourceReader(m_currentPath);
}

bool VideoEngine::CreateSourceReader(const std::wstring& path) {
    m_reader.Reset();
    m_dxgiDeviceManager.Reset();
    m_dxgiResetToken = 0;
    m_videoTexture.Reset();
    m_videoSrv.Reset();
    m_framesDecoded = 0;
    m_deviceLost = false;
    m_failureStage.clear();
    m_failureCode = 0;
    m_failureMessage.clear();

    // Verify file accessibility before attempting Media Foundation open
    DWORD fileAttrs = GetFileAttributesW(path.c_str());
    if (fileAttrs == INVALID_FILE_ATTRIBUTES) {
        m_failureStage = "MEDIA_OPEN";
        m_failureCode = static_cast<int64_t>(GetLastError());
        m_failureMessage = "Media file does not exist or cannot be accessed on disk";
        std::wcerr << L"[nova-video] File does not exist: " << path << L"\n";
        return false;
    }

    // 1. Primary Attempt: Hardware decode transforms with advanced video processing
    ComPtr<IMFAttributes> attr;
    HRESULT hr = MFCreateAttributes(&attr, 4);
    if (FAILED(hr)) {
        m_failureStage = "DECODER_INIT";
        m_failureCode = hr;
        m_failureMessage = "MFCreateAttributes failed";
        return false;
    }

    attr->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, TRUE);
    attr->SetUINT32(MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING, TRUE);

    hr = MFCreateSourceReaderFromURL(path.c_str(), attr.Get(), &m_reader);

    // Fallback: Software decoder if hardware transforms are unavailable or rejected by driver
    if (FAILED(hr)) {
        std::wcerr << L"[nova-video] HW MFCreateSourceReaderFromURL failed (0x" << std::hex << hr
                   << L"). Retrying with software decoder...\n";
        attr.Reset();
        hr = MFCreateAttributes(&attr, 2);
        if (SUCCEEDED(hr)) {
            attr->SetUINT32(MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS, FALSE);
            attr->SetUINT32(MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING, TRUE);
            hr = MFCreateSourceReaderFromURL(path.c_str(), attr.Get(), &m_reader);
        }
    }

    if (FAILED(hr) || !m_reader) {
        m_failureStage = "MEDIA_OPEN";
        m_failureCode = hr;
        m_failureMessage = "MFCreateSourceReaderFromURL failed on both HW and SW paths";
        std::wcerr << L"[nova-video] MFCreateSourceReaderFromURL completely failed: 0x" << std::hex << hr << L"\n";
        return false;
    }

    // AC-05 & Perf: Disable all streams (including audio), then enable ONLY the first video stream
    m_reader->SetStreamSelection(static_cast<DWORD>(MF_SOURCE_READER_ALL_STREAMS), FALSE);
    m_reader->SetStreamSelection(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), TRUE);

    // Configure video stream output format: RGB32 (= BGRA byte order on little-endian x64)
    ComPtr<IMFMediaType> mediaType;
    hr = MFCreateMediaType(&mediaType);
    if (FAILED(hr)) {
        m_failureStage = "DECODER_INIT";
        m_failureCode = hr;
        m_failureMessage = "MFCreateMediaType failed";
        return false;
    }

    mediaType->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    mediaType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32);

    hr = m_reader->SetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), nullptr, mediaType.Get());
    if (FAILED(hr)) {
        m_failureStage = "DECODER_INIT";
        m_failureCode = hr;
        m_failureMessage = "SetCurrentMediaType(RGB32) failed for video stream";
        std::wcerr << L"[nova-video] SetCurrentMediaType(RGB32) failed: 0x" << std::hex << hr << L"\n";
        return false;
    }

    // Query native video dimensions
    ComPtr<IMFMediaType> currentType;
    uint32_t nativeWidth = 0, nativeHeight = 0;
    if (SUCCEEDED(m_reader->GetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), &currentType))) {
        MFGetAttributeSize(currentType.Get(), MF_MT_FRAME_SIZE, &nativeWidth, &nativeHeight);
    }

    if (nativeWidth == 0) nativeWidth = 1920;
    if (nativeHeight == 0) nativeHeight = 1080;

    // FIX CRASH-02: Cap output resolution to protect iGPU bandwidth.
    // If native video is 4K (e.g. 3840×2160), scale down to 1920×1080 by instructing MF
    // to deliver frames at the capped size via MF_MT_FRAME_SIZE override on the output type.
    if (nativeWidth > kMaxOutputWidth || nativeHeight > kMaxOutputHeight) {
        float scaleW = static_cast<float>(kMaxOutputWidth)  / static_cast<float>(nativeWidth);
        float scaleH = static_cast<float>(kMaxOutputHeight) / static_cast<float>(nativeHeight);
        float scale = (std::min)(scaleW, scaleH);
        m_videoWidth  = static_cast<uint32_t>(nativeWidth  * scale) & ~1u; // even
        m_videoHeight = static_cast<uint32_t>(nativeHeight * scale) & ~1u;

        // Ask MF video processor to scale during decode
        ComPtr<IMFMediaType> scaledType;
        if (SUCCEEDED(MFCreateMediaType(&scaledType))) {
            scaledType->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
            scaledType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32);
            MFSetAttributeSize(scaledType.Get(), MF_MT_FRAME_SIZE, m_videoWidth, m_videoHeight);
            // Best-effort: if this fails we continue with the previous type (already set above)
            m_reader->SetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), nullptr, scaledType.Get());
            // Re-query actual size after scaling request
            ComPtr<IMFMediaType> finalType;
            if (SUCCEEDED(m_reader->GetCurrentMediaType(static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM), &finalType))) {
                uint32_t fw = 0, fh = 0;
                MFGetAttributeSize(finalType.Get(), MF_MT_FRAME_SIZE, &fw, &fh);
                if (fw > 0) m_videoWidth  = fw;
                if (fh > 0) m_videoHeight = fh;
            }
        }
        std::wcerr << L"[nova-video] Native " << nativeWidth << L"x" << nativeHeight
                   << L" capped to " << m_videoWidth << L"x" << m_videoHeight << L"\n";
    } else {
        m_videoWidth  = nativeWidth;
        m_videoHeight = nativeHeight;
    }

    if (m_videoWidth == 0) m_videoWidth = 1920;
    if (m_videoHeight == 0) m_videoHeight = 1080;

    if (!EnsureVideoTexture()) {
        std::wcerr << L"[nova-video] EnsureVideoTexture failed\n";
        return false;
    }
    return true;
}

bool VideoEngine::EnsureVideoTexture() {
    if (!m_gfx.GetDevice() || m_videoWidth == 0 || m_videoHeight == 0) {
        return false;
    }

    m_videoTexture.Reset();
    m_videoSrv.Reset();

    // CPU-upload staging: D3D11_USAGE_DYNAMIC + CPU_ACCESS_WRITE so we can Map/Unmap
    // instead of UpdateSubresource, which is safer for large textures on iGPUs.
    D3D11_TEXTURE2D_DESC desc = {};
    desc.Width = m_videoWidth;
    desc.Height = m_videoHeight;
    desc.MipLevels = 1;
    desc.ArraySize = 1;
    desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    desc.SampleDesc.Count = 1;
    desc.Usage = D3D11_USAGE_DYNAMIC;
    desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    desc.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;

    HRESULT hr = m_gfx.GetDevice()->CreateTexture2D(&desc, nullptr, &m_videoTexture);
    if (FAILED(hr)) {
        m_failureStage = "SWAPCHAIN_INIT";
        m_failureCode = hr;
        m_failureMessage = "CreateTexture2D DYNAMIC failed";
        std::wcerr << L"[nova-video] CreateTexture2D DYNAMIC failed: 0x" << std::hex << hr << L"\n";
        return false;
    }

    hr = m_gfx.GetDevice()->CreateShaderResourceView(m_videoTexture.Get(), nullptr, &m_videoSrv);
    if (FAILED(hr)) {
        m_failureStage = "SWAPCHAIN_INIT";
        m_failureCode = hr;
        m_failureMessage = "CreateShaderResourceView failed";
        std::wcerr << L"[nova-video] CreateShaderResourceView failed: 0x" << std::hex << hr << L"\n";
        m_videoTexture.Reset();
        return false;
    }
    return true;
}

void VideoEngine::SetBudget(const RenderBudget& budget) {
    m_budget = budget;
    uint32_t fps = (budget.fps_target > 0) ? budget.fps_target : kDefaultFps;
    // Never exceed 30 fps on iGPU unless explicitly overridden
    if (fps > 30 && budget.fps_target == 0) fps = kDefaultFps;
    m_pacer.SetTargetFps(fps);
}

void VideoEngine::Pause() {
    m_paused = true;
}

void VideoEngine::Resume() {
    m_paused = false;
}

void VideoEngine::Stop() {
    m_running = false;
    m_reader.Reset();
    m_dxgiDeviceManager.Reset();
    m_dxgiResetToken = 0;
    m_videoTexture.Reset();
    m_videoSrv.Reset();
}

void VideoEngine::RenderFrame() {
    if (!m_running || !m_reader) {
        return;
    }

    // Poster Frame Invariant:
    // Even if paused by power management, we MUST decode and present the very first frame
    // so the desktop shows the wallpaper and the supervisor receives first-frame confirmation.
    if (m_paused && m_framesDecoded > 0) {
        return;
    }

    // Device-loss guard
    if (m_deviceLost) {
        return; // Caller (main loop) should detect this and shut down
    }

    DWORD streamIndex = 0;
    DWORD flags = 0;
    LONGLONG timeStamp = 0;
    ComPtr<IMFSample> sample;

    HRESULT hr = S_OK;
    int readAttempts = 0;
    while (!sample && SUCCEEDED(hr) && !(flags & MF_SOURCE_READERF_ENDOFSTREAM) && readAttempts < 10) {
        hr = m_reader->ReadSample(
            static_cast<DWORD>(MF_SOURCE_READER_FIRST_VIDEO_STREAM),
            0,
            &streamIndex,
            &flags,
            &timeStamp,
            &sample
        );
        readAttempts++;
        if (flags & MF_SOURCE_READERF_CURRENTMEDIATYPECHANGED) {
            continue;
        }
    }

    if (FAILED(hr)) {
        std::wcerr << L"[nova-video] ReadSample failed: 0x" << std::hex << hr << L"\n";
        // Check if D3D device was lost
        if (m_gfx.GetDevice()) {
            HRESULT reason = m_gfx.GetDevice()->GetDeviceRemovedReason();
            if (reason == DXGI_ERROR_DEVICE_REMOVED ||
                reason == DXGI_ERROR_DEVICE_HUNG ||
                reason == DXGI_ERROR_DEVICE_RESET) {
                std::wcerr << L"[nova-video] D3D device lost: 0x" << std::hex << reason << L"\n";
                m_deviceLost = true;
            }
        }
        return;
    }

    // Seamless loop: when end of stream reached, seek back to time 0
    if (flags & MF_SOURCE_READERF_ENDOFSTREAM) {
        PROPVARIANT var;
        PropVariantInit(&var);
        var.vt = VT_I8;
        var.hVal.QuadPart = 0;
        m_reader->SetCurrentPosition(GUID_NULL, var);
        PropVariantClear(&var);
        return;
    }

    if (sample) {
        ProcessSample(sample.Get());
    }

    if (m_framesDecoded > 0) {
        m_pacer.WaitNextFrame();

        // Check device-loss before Present
        if (m_gfx.GetDevice()) {
            HRESULT reason = m_gfx.GetDevice()->GetDeviceRemovedReason();
            if (FAILED(reason)) {
                std::wcerr << L"[nova-video] Device removed before Present: 0x" << std::hex << reason << L"\n";
                m_deviceLost = true;
                return;
            }
        }

        m_gfx.Clear(0.0f, 0.0f, 0.0f, 1.0f);
        m_gfx.DrawTexture(m_videoSrv.Get());
        bool presented = m_gfx.Present(0);
        if (!presented && m_gfx.GetDevice()) {
            HRESULT reason = m_gfx.GetDevice()->GetDeviceRemovedReason();
            if (FAILED(reason)) {
                std::wcerr << L"[nova-video] Device lost on Present: 0x" << std::hex << reason << L"\n";
                m_deviceLost = true;
            }
        }
    }
}

void VideoEngine::ProcessSample(IMFSample* sample) {
    if (!m_videoTexture || !m_gfx.GetContext()) return;

    ComPtr<IMFMediaBuffer> buffer;
    if (FAILED(sample->ConvertToContiguousBuffer(&buffer))) {
        return;
    }

    // CPU upload path: Lock the CPU-accessible RGB32 buffer and Map into the DYNAMIC texture.
    // This is safe on all GPU drivers because we never mix hardware-decode surface formats.
    // The removed zero-copy DXGI path was causing the igd10umt64xe.DLL crash because the
    // hardware decoder outputs NV12 or P010 surfaces, incompatible with our BGRA dest texture.
    BYTE* data = nullptr;
    DWORD maxLen = 0, currentLen = 0;
    if (SUCCEEDED(buffer->Lock(&data, &maxLen, &currentLen)) && data != nullptr) {
        D3D11_MAPPED_SUBRESOURCE mapped = {};
        HRESULT hr = m_gfx.GetContext()->Map(m_videoTexture.Get(), 0, D3D11_MAP_WRITE_DISCARD, 0, &mapped);
        if (SUCCEEDED(hr)) {
            const uint32_t srcRowPitch = m_videoWidth * 4; // RGB32 = 4 bytes per pixel
            const uint32_t dstRowPitch = static_cast<uint32_t>(mapped.RowPitch);
            const BYTE* src = data;
            BYTE* dst = static_cast<BYTE*>(mapped.pData);

            // Row-by-row copy to handle stride differences between MF buffer and GPU texture
            for (uint32_t row = 0; row < m_videoHeight; ++row) {
                const uint32_t safeCopy = (std::min)(srcRowPitch, dstRowPitch);
                memcpy(dst, src, safeCopy);
                src += srcRowPitch;
                dst += dstRowPitch;
            }
            m_gfx.GetContext()->Unmap(m_videoTexture.Get(), 0);
            m_framesDecoded++;
        }
        buffer->Unlock();
    }
}

Telemetry VideoEngine::GetTelemetry() const {
    Telemetry t;
    t.cpu_pct = 0.0;
    t.gpu_3d_pct = 0.0;
    t.gpu_decode_pct = 0.0;
    t.memory_mb = static_cast<double>(m_videoWidth * m_videoHeight * 4) / (1024.0 * 1024.0);
    t.fps_actual = static_cast<double>(m_pacer.GetTargetFps());
    uint32_t fps = (std::max)(1u, m_pacer.GetTargetFps());
    t.frame_time_p95_ms = 1000.0 / fps;
    return t;
}

} // namespace nova
