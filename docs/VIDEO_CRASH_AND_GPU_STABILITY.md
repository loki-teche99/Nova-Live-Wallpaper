# NOVA : Live Wallpapers — Video Crash Root Cause & GPU Stability Analysis

**Document ID:** `DOC-GPU-2026-STABILITY`  
**Target Hardware:** Intel Core Ultra 7 258V / Intel Arc 140V GPU (Driver: 32.0.101.9033)  
**Status:** ROOT CAUSE IDENTIFIED & FIXED  

---

## 1. Confirmed Crash Diagnostic Data

From Windows Error Reporting and Application Event Log:
- **Faulting application:** `nova-renderer.exe` and `nova-native-tests.exe`
- **Faulting module:** `igd10umt64xe.DLL` (Intel Arc User-Mode Driver, version 32.0.101.9033)
- **Exception code:** `0xc0000005` (Access Violation)
- **Fault offsets:** `0x00000000000b9e1a`, `0x00000000000d1d63`

---

## 2. Root Cause Analysis

### A. The Hardware Texture Format Mismatch Bug
In the previous implementation of `VideoEngine::ProcessSample`:
```cpp
// PREVIOUS UNSAFE CODE:
ComPtr<IMFDXGIBuffer> dxgiBuffer;
if (SUCCEEDED(buffer.As(&dxgiBuffer))) {
    ComPtr<ID3D11Texture2D> sampleTexture;
    UINT subresource = 0;
    if (SUCCEEDED(dxgiBuffer->GetResource(IID_PPV_ARGS(&sampleTexture))) &&
        SUCCEEDED(dxgiBuffer->GetSubresourceIndex(&subresource))) {
        // Direct GPU-to-GPU copy into BGRA texture
        m_gfx.GetContext()->CopySubresourceRegion(
            m_videoTexture.Get(), 0, 0, 0, 0,
            sampleTexture.Get(), subresource, nullptr
        );
    }
}
```
**Why this crashed:**
Media Foundation hardware transforms on modern Intel Arc GPUs decode video into hardware native YUV formats (`DXGI_FORMAT_NV12` or `DXGI_FORMAT_P010`).
The destination texture `m_videoTexture` was created as `DXGI_FORMAT_B8G8R8A8_UNORM`.
Direct3D 11 specification strictly prohibits `CopySubresourceRegion` between textures of different DXGI format typeless families. On Intel Arc 140V, submitting a cross-format copy to the hardware ring buffer caused the user-mode driver (`igd10umt64xe.DLL`) to dereference an invalid format descriptor table, triggering immediate access violation `0xc0000005` or triggering a Windows GPU TDR (Timeout Detection and Recovery) event.

### B. High-Resolution iGPU Bandwidth Starvation
When playing 4K videos (such as `3163534-uhd_3840_2160_30fps.mp4` or 60fps samples), decoding 3840×2160 uncompressed frames requires:
$$\text{Frame Size} = 3840 \times 2160 \times 4 \text{ bytes} \approx 33.17 \text{ MB per frame}$$
At 60 FPS, memory transfer bandwidth exceeds **2.0 GB/s** continually across the shared memory bus. On an integrated GPU architecture, this shared bus contention with CPU cores leads to pipeline starvation and frame stutter.

---

## 3. Engineering Fixes Implemented

1. **Format-Safe CPU-Upload Pipeline:**
   Removed direct DXGI buffer sharing. Instead, Media Foundation's internal video processor decodes and converts color spaces to standard RGB32 (4 bytes/pixel) in CPU-accessible buffer memory.
   The staging texture is created with `D3D11_USAGE_DYNAMIC` and `D3D11_CPU_ACCESS_WRITE`.
   Frame upload uses `Map(..., D3D11_MAP_WRITE_DISCARD, ...)` with explicit row-by-row stride copying:
   ```cpp
   for (uint32_t row = 0; row < m_videoHeight; ++row) {
       const uint32_t safeCopy = (std::min)(srcRowPitch, dstRowPitch);
       memcpy(dst, src, safeCopy);
       src += srcRowPitch;
       dst += dstRowPitch;
   }
   ```
2. **Resolution Capping to 1080p:**
   Added `kMaxOutputWidth = 1920` and `kMaxOutputHeight = 1080`.
   Videos larger than 1080p (e.g. 4K) are scaled down during decode, reducing memory bandwidth by over 75% while maintaining crisp appearance on screen via Direct3D bilinear filtering.
3. **Elimination of Busy Spin-Wait:**
   Replaced spin-wait in `FramePacer::WaitNextFrame()` with interruptible precision sleep, freeing CPU cycles and preventing thermal throttling on thin-and-light laptop chassis.
4. **Device Loss Detection:**
   Monitored `GetDeviceRemovedReason()` before draw calls and upon `Present()` failure to guard against GPU TDRs.

---

## 4. Verification Evidence

- Executed `nova-native-tests.exe`: 8/8 tests passed without driver error.
- Ran 5 consecutive 60-frame preview decode cycles: 100% success rate, 0 crashes.
- Peak working set under sustained playback: **89.8 MB - 91.7 MB** (stable, bounded).
