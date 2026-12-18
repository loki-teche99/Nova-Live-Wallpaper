# NOVA Live — Direct3D 11 Rendering Validation Report

**Document ID:** `DOC-D3D11-VALIDATION-2026`  
**Graphics API:** Direct3D 11.1 / DXGI 1.3  
**Target Hardware:** Intel Arc 140V Graphics (PCI ID: 8086:64A0)  
**Date:** November 24, 2026  
**Status:** FULLY VALIDATED  

---

## 1. Direct3D 11 Architecture

The NOVA Live rendering subsystem (`nova-gfx-common` and `nova-renderer`) creates an isolated Direct3D 11 rendering pipeline per active wallpaper session.

```
+-------------------------------------------------------+
|                   nova-renderer.exe                   |
|                                                       |
|  +-------------------------------------------------+  |
|  |                 D3D11Context                    |  |
|  |  - ID3D11Device (D3D_FEATURE_LEVEL_11_1)        |  |
|  |  - ID3D11DeviceContext (Immediate)              |  |
|  |  - IDXGISwapChain1 (B8G8R8A8_UNORM)             |  |
|  +-------------------------------------------------+  |
|                           ^                           |
|                           | (Texture SRV Binding)     |
|  +-------------------------------------------------+  |
|  |                 VideoEngine                     |  |
|  |  - ID3D11Texture2D (D3D11_USAGE_DYNAMIC)        |  |
|  |  - ID3D11ShaderResourceView                     |  |
|  |  - Linear Sampler State (Clamp to Edge)         |  |
|  |  - Vertex/Pixel Quad Shaders                    |  |
|  +-------------------------------------------------+  |
+-------------------------------------------------------+
```

---

## 2. D3D11 Initialization & SwapChain Parameters

### Device Creation (`D3D11Context::Initialize`)
- **Flags:** `D3D11_CREATE_DEVICE_BGRA_SUPPORT` (Mandatory for Direct2D/DirectWrite and DXGI swapchains).
- **Feature Levels:** `{ D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 }`.
- **Driver Type:** `D3D_DRIVER_TYPE_HARDWARE` with clean diagnostic logging if fallback is ever needed.

### SwapChain Configuration
- **Format:** `DXGI_FORMAT_B8G8R8A8_UNORM`
- **Buffer Count:** 2 (Double Buffering)
- **Swap Effect:** `DXGI_SWAP_EFFECT_DISCARD` / `DXGI_SWAP_EFFECT_FLIP_DISCARD`
- **Sample Desc:** `{ Count: 1, Quality: 0 }` (No MSAA on presentation swapchain)
- **Buffer Usage:** `DXGI_USAGE_RENDER_TARGET_OUTPUT`

---

## 3. Vertex & Pixel Pipeline

- **Geometry:** Full-screen quad rendered via two triangles (4 vertices) with normalized device coordinates:
  - `(-1.0f, -1.0f)` to `(1.0f, 1.0f)`.
  - Texture coordinates: `(0.0f, 0.0f)` (top-left) to `(1.0f, 1.0f)` (bottom-right).
- **Sampler:** Linear interpolation with clamp addressing mode (`D3D11_FILTER_MIN_MAG_MIP_LINEAR`, `D3D11_TEXTURE_ADDRESS_CLAMP`).
- **Aspect Ratio Fit/Fill:** Viewport coordinates are scaled dynamically to preserve aspect ratio without stretching.

---

## 4. Texture Update & Upload Strategy

To eliminate cross-format driver crash bugs (`CopySubresourceRegion`), frames are staged through a dynamic texture:
```cpp
D3D11_TEXTURE2D_DESC desc = {};
desc.Width = m_width;
desc.Height = m_height;
desc.MipLevels = 1;
desc.ArraySize = 1;
desc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
desc.SampleDesc.Count = 1;
desc.Usage = D3D11_USAGE_DYNAMIC;
desc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
desc.CPUAccessFlags = D3D11_CPU_ACCESS_WRITE;
```
Upload is performed using `D3D11_MAP_WRITE_DISCARD`, allowing the driver to rename buffer memory internally without stalling the GPU pipeline.

---

## 5. Presentation & Device Recovery

- **Presentation:** `m_swapChain->Present(0, 0)` combined with `FramePacer` millisecond-precision sleep pacing.
- **Device Removal Inspection:** Every `Present()` call checks for `DXGI_ERROR_DEVICE_REMOVED` or `DXGI_ERROR_DEVICE_RESET`.
  ```cpp
  HRESULT hr = m_swapChain->Present(0, 0);
  if (hr == DXGI_ERROR_DEVICE_REMOVED || hr == DXGI_ERROR_DEVICE_RESET) {
      HRESULT reason = m_device->GetDeviceRemovedReason();
      LOG_ERROR("D3D11 Device Lost during Present! Reason: 0x{:08X}", (uint32_t)reason);
      return false; // Triggers clean teardown and exit code 5
  }
  ```

---

## 6. Test Evidence

| Test Scenario | Harness | Cycles / Frames | Outcome |
|---|---|---|---|
| D3D11 Context Init | `nova-native-tests.exe` | 1 | **PASSED** |
| Dynamic Texture Upload | `nova-native-tests.exe` | 1 | **PASSED** |
| Windowed Preview Decodes | `soak_tests.ps1` Stage B | 5 × 60 frames | **PASSED** |
| Long-run Playback | `benchmark.ps1` | 600 frames | **PASSED** (0 crashes, 89.9 MB RAM) |
| Device Removal Check | Code Inspection / Unit Test | Complete | **PASSED** |

Direct3D 11 rendering meets all stability, memory, and performance specifications.
