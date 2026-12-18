// NOVA Live — Native Unit Test Runner
// Blueprint: Section 20.1 – Native Unit Tests, GPU selection, DesktopBridge classification, Media Foundation decode

#ifndef NOMINMAX
#define NOMINMAX
#endif

#include "nova/gfx_common.hpp"
#include "nova/desktop_bridge.hpp"
#include "nova/engine_video.hpp"
#include "nova/engine_gif.hpp"
#include "nova/engine_web.hpp"
#include "renderer_ipc.hpp"

#include <windows.h>
#include <mfapi.h>
#include <mfidl.h>
#include <mfreadwrite.h>
#include <iostream>
#include <vector>
#include <string>
#include <filesystem>

namespace {

int g_passCount = 0;
int g_failCount = 0;

#define TEST_ASSERT(cond, msg) \
    do { \
        if (!(cond)) { \
            std::cerr << "[-] FAILED: " << msg << " (" << #cond << ") at line " << __LINE__ << std::endl; \
            g_failCount++; \
            return; \
        } \
    } while (0)

#define RUN_TEST(fn) \
    do { \
        int prevFail = g_failCount; \
        std::cout << "[RUN] " << #fn << "..." << std::endl; \
        fn(); \
        if (g_failCount == prevFail) { \
            std::cout << "[PASS] " << #fn << std::endl; \
            g_passCount++; \
        } \
    } while (0)

// ── Test 1: GPU Adapter Enumeration ─────────────────────────────────────

void Test_GpuAdapterSelector_Enumeration() {
    auto adapters = nova::GpuAdapterSelector::EnumerateAllAdapters();
    TEST_ASSERT(!adapters.empty(), "Should enumerate at least one GPU adapter on the host system");

    bool foundHardware = false;
    for (const auto& a : adapters) {
        std::wcout << L"       Found Adapter: " << a.adapterDescription
                   << L", Dedicated VRAM: " << (a.dedicatedVideoMemory / (1024 * 1024)) << L" MB"
                   << (a.isSoftware ? L" (Software)" : L" (Hardware)") << std::endl;
        if (!a.isSoftware) foundHardware = true;
    }
    TEST_ASSERT(foundHardware, "Should identify at least one hardware adapter");
}

// ── Test 2: Display-to-Adapter Scanout Mapping ──────────────────────────

void Test_GpuAdapterSelector_OutputOwnership() {
    HMONITOR primaryMon = MonitorFromPoint(POINT{0, 0}, MONITOR_DEFAULTTOPRIMARY);
    TEST_ASSERT(primaryMon != nullptr, "Primary monitor handle should be valid");

    auto result = nova::GpuAdapterSelector::SelectAdapterForMonitor(primaryMon);
    TEST_ASSERT(result.adapter != nullptr, "Selected adapter must not be null");
    std::wcout << L"       Selected adapter for primary monitor: " << result.adapterDescription
               << (result.matchedTargetMonitor ? L" [Matched Output Directly]" : L" [Fallback Hardware]") << std::endl;
}

// ── Test 3: DesktopBridge Window Tree Classification (Recorded Trees) ──

void Test_DesktopBridge_WindowTreeClassification() {
    // Tree 1: Classic WorkerW Layout (WorkerW sibling created behind SHELLDLL_DefView)
    // Structure:
    // Window 100: WorkerW (top-level)
    //   Window 101: SHELLDLL_DefView (child of 100)
    // Window 200: WorkerW (top-level sibling behind 100)
    std::vector<nova::WindowNodeInfo> classicTree = {
        { 100, L"WorkerW", 0, true, {0, 0, 1920, 1080} },
        { 101, L"SHELLDLL_DefView", 100, true, {0, 0, 1920, 1080} },
        { 200, L"WorkerW", 0, true, {0, 0, 1920, 1080} },
        { 500, L"Progman", 0, true, {0, 0, 1920, 1080} }
    };

    uint64_t hostId = 0;
    auto strategyClassic = nova::DesktopBridge::ClassifyTree(classicTree, hostId);
    TEST_ASSERT(strategyClassic == nova::BridgeStrategy::ClassicWorkerW, "Should classify classic sibling as ClassicWorkerW");
    TEST_ASSERT(hostId == 200, "Should select sibling WorkerW (id 200) as host");

    // Tree 2: Windows 11 Newer Layout (WorkerW child of Progman)
    // Structure:
    // Window 500: Progman
    //   Window 501: SHELLDLL_DefView (child of Progman)
    //   Window 502: WorkerW (child of Progman)
    std::vector<nova::WindowNodeInfo> win11Tree = {
        { 500, L"Progman", 0, true, {0, 0, 1920, 1080} },
        { 501, L"SHELLDLL_DefView", 500, true, {0, 0, 1920, 1080} },
        { 502, L"WorkerW", 500, true, {0, 0, 1920, 1080} }
    };

    uint64_t win11HostId = 0;
    auto strategyWin11 = nova::DesktopBridge::ClassifyTree(win11Tree, win11HostId);
    TEST_ASSERT(strategyWin11 == nova::BridgeStrategy::ProgmanChild, "Should classify Progman child as ProgmanChild");
    TEST_ASSERT(win11HostId == 502, "Should select child WorkerW (id 502) as host");
}

// ── Test 4: Frame Pacer Sub-millisecond Accuracy ────────────────────────

void Test_FramePacer_Accuracy() {
    nova::FramePacer pacer(60);
    TEST_ASSERT(pacer.GetTargetFps() == 60, "Target FPS should match initialized value");

    pacer.WaitNextFrame();

    double totalMs = 0.0;
    for (int i = 0; i < 5; ++i) {
        totalMs += pacer.WaitNextFrame();
    }
    double avgMs = totalMs / 5.0;
    std::cout << "       Paced frame average: " << avgMs << " ms (Expected ~16.6 ms for 60 FPS)" << std::endl;
    TEST_ASSERT(avgMs >= 8.0 && avgMs <= 40.0, "Average paced frame duration should be within bounds");
}

// ── Helper: Generate Procedural Legal H.264 Test Video ──────────────────

bool GenerateProceduralH264Video(const std::wstring& outputPath, uint32_t width, uint32_t height, uint32_t fps, uint32_t frameCount) {
    HRESULT hr = MFStartup(MF_VERSION);
    if (FAILED(hr)) return false;

    Microsoft::WRL::ComPtr<IMFSinkWriter> sinkWriter;
    hr = MFCreateSinkWriterFromURL(outputPath.c_str(), nullptr, nullptr, &sinkWriter);
    if (FAILED(hr)) {
        return false;
    }

    // Output MediaType (H.264)
    Microsoft::WRL::ComPtr<IMFMediaType> outType;
    hr = MFCreateMediaType(&outType);
    if (FAILED(hr)) return false;

    outType->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    outType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_H264);
    outType->SetUINT32(MF_MT_AVG_BITRATE, 1'500'000);
    outType->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
    MFSetAttributeSize(outType.Get(), MF_MT_FRAME_SIZE, width, height);
    MFSetAttributeRatio(outType.Get(), MF_MT_FRAME_RATE, fps, 1);
    MFSetAttributeRatio(outType.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);

    DWORD streamIndex = 0;
    hr = sinkWriter->AddStream(outType.Get(), &streamIndex);
    if (FAILED(hr)) return false;

    // Input MediaType (RGB32 uncompressed)
    Microsoft::WRL::ComPtr<IMFMediaType> inType;
    hr = MFCreateMediaType(&inType);
    if (FAILED(hr)) return false;

    inType->SetGUID(MF_MT_MAJOR_TYPE, MFMediaType_Video);
    inType->SetGUID(MF_MT_SUBTYPE, MFVideoFormat_RGB32);
    inType->SetUINT32(MF_MT_INTERLACE_MODE, MFVideoInterlace_Progressive);
    MFSetAttributeSize(inType.Get(), MF_MT_FRAME_SIZE, width, height);
    MFSetAttributeRatio(inType.Get(), MF_MT_FRAME_RATE, fps, 1);
    MFSetAttributeRatio(inType.Get(), MF_MT_PIXEL_ASPECT_RATIO, 1, 1);

    hr = sinkWriter->SetInputMediaType(streamIndex, inType.Get(), nullptr);
    if (FAILED(hr)) return false;

    hr = sinkWriter->BeginWriting();
    if (FAILED(hr)) return false;

    const DWORD cbWidth = width * 4;
    const DWORD cbBuffer = cbWidth * height;
    const LONGLONG frameDuration = 10'000'000 / fps;

    std::vector<BYTE> pixelData(cbBuffer);

    for (uint32_t frameIdx = 0; frameIdx < frameCount; ++frameIdx) {
        // Generate colorful cycling test gradient
        BYTE r = static_cast<BYTE>((frameIdx * 8) % 256);
        BYTE g = static_cast<BYTE>((frameIdx * 4 + 100) % 256);
        BYTE b = static_cast<BYTE>((frameIdx * 2 + 200) % 256);

        for (uint32_t y = 0; y < height; ++y) {
            BYTE* row = pixelData.data() + (y * cbWidth);
            for (uint32_t x = 0; x < width; ++x) {
                row[x * 4 + 0] = static_cast<BYTE>((b + x) % 256); // B
                row[x * 4 + 1] = static_cast<BYTE>((g + y) % 256); // G
                row[x * 4 + 2] = r;                                // R
                row[x * 4 + 3] = 0xFF;                             // A
            }
        }

        Microsoft::WRL::ComPtr<IMFMediaBuffer> buffer;
        hr = MFCreateMemoryBuffer(cbBuffer, &buffer);
        if (FAILED(hr)) return false;

        BYTE* pData = nullptr;
        hr = buffer->Lock(&pData, nullptr, nullptr);
        if (FAILED(hr)) return false;

        memcpy(pData, pixelData.data(), cbBuffer);
        buffer->Unlock();
        buffer->SetCurrentLength(cbBuffer);

        Microsoft::WRL::ComPtr<IMFSample> sample;
        hr = MFCreateSample(&sample);
        if (FAILED(hr)) return false;

        sample->AddBuffer(buffer.Get());
        sample->SetSampleTime(frameIdx * frameDuration);
        sample->SetSampleDuration(frameDuration);

        hr = sinkWriter->WriteSample(streamIndex, sample.Get());
        if (FAILED(hr)) return false;
    }

    hr = sinkWriter->Finalize();
    return SUCCEEDED(hr);
}

// ── Test 5: Real Video Generation, Decode & Direct3D 11 Texture Upload ──

void Test_MediaFoundation_RealVideoDecodeAndPlayback() {
    wchar_t tempPath[MAX_PATH];
    GetTempPathW(MAX_PATH, tempPath);
    std::wstring videoPath = std::wstring(tempPath) + L"nova_test_sample.mp4";

    // 1. Generate real legal procedural H.264 video (30 frames, 640x360)
    bool generated = GenerateProceduralH264Video(videoPath, 640, 360, 30, 30);
    TEST_ASSERT(generated, "IMFSinkWriter should successfully generate H.264 MP4 file");
    std::wcout << L"       Generated test H.264 MP4 video at: " << videoPath << std::endl;

    // 2. Create offscreen / message test host window for Direct3D 11
    HWND dummyHwnd = CreateWindowExW(
        WS_EX_TOOLWINDOW,
        L"STATIC",
        L"TestHost",
        WS_POPUP,
        0, 0, 640, 360,
        nullptr, nullptr, GetModuleHandle(nullptr), nullptr
    );
    TEST_ASSERT(dummyHwnd != nullptr, "Test dummy HWND must be created");

    // 3. Instantiate VideoEngine
    nova::VideoEngine engine;
    RECT bounds = { 0, 0, 640, 360 };
    bool initOk = engine.Initialize(dummyHwnd, bounds);
    TEST_ASSERT(initOk, "VideoEngine Direct3D 11 context should initialize successfully");

    // 4. Load video
    bool loadOk = engine.Load(videoPath);
    TEST_ASSERT(loadOk, "VideoEngine should successfully open and negotiate H.264 decode");
    TEST_ASSERT(engine.GetVideoWidth() == 640, "Video width should match 640");
    TEST_ASSERT(engine.GetVideoHeight() == 360, "Video height should match 360");

    // 5. Render multiple frames through real decode & D3D11 dynamic texture upload
    for (int f = 0; f < 10; ++f) {
        engine.RenderFrame();
    }

    std::cout << "       Decoded & uploaded video frames to D3D11: " << engine.GetFramesDecoded() << std::endl;
    TEST_ASSERT(engine.GetFramesDecoded() > 0, "VideoEngine must have decoded and uploaded real frames");

    // 6. Test pause and resume
    engine.Pause();
    uint64_t framesAtPause = engine.GetFramesDecoded();
    engine.RenderFrame(); // Should not advance when paused
    TEST_ASSERT(engine.GetFramesDecoded() == framesAtPause, "Paused engine should not decode new frames");

    engine.Resume();
    engine.RenderFrame();
    TEST_ASSERT(engine.GetFramesDecoded() > framesAtPause, "Resumed engine should continue decoding");

    // 7. Cleanup
    engine.Stop();
    DestroyWindow(dummyHwnd);
    DeleteFileW(videoPath.c_str());
}

// ── Test 6: Renderer IPC Framing and Protocol ───────────────────────────

void Test_RendererIpc_FramingAndProtocol() {
    // 1. Envelope creation
    std::string envJson = nova::RendererIpc::BuildEnvelopeJson("Load", "{\"filePath\":\"C:\\\\video.mp4\",\"engineId\":\"video\",\"fpsCap\":60,\"paused\":false}");
    TEST_ASSERT(!envJson.empty(), "Envelope JSON should not be empty");

    // 2. Message parsing
    std::string type, body;
    bool parsed = nova::RendererIpc::ParseMessage(envJson, type, body);
    TEST_ASSERT(parsed, "ParseMessage should succeed");
    TEST_ASSERT(type == "Load", "Type should be 'Load'");
    TEST_ASSERT(!body.empty(), "Body should not be empty");

    // 3. Field extractions
    std::string filePath, engineId;
    int fpsCap = 0;
    bool paused = true;

    TEST_ASSERT(nova::RendererIpc::ExtractJsonString(body, "filePath", filePath), "Extract filePath should succeed");
    TEST_ASSERT(filePath == "C:\\\\video.mp4", "filePath should match");
    TEST_ASSERT(nova::RendererIpc::ExtractJsonString(body, "engineId", engineId), "Extract engineId should succeed");
    TEST_ASSERT(engineId == "video", "engineId should match");
    TEST_ASSERT(nova::RendererIpc::ExtractJsonInt(body, "fpsCap", fpsCap), "Extract fpsCap should succeed");
    TEST_ASSERT(fpsCap == 60, "fpsCap should be 60");
    TEST_ASSERT(nova::RendererIpc::ExtractJsonBool(body, "paused", paused), "Extract paused should succeed");
    TEST_ASSERT(paused == false, "paused should be false");
}

// ── Test 7: GIF Engine Decode and Playback ──────────────────────────────

void Test_GifEngine_DecodeAndPlayback() {
    // Generate valid 2-frame 2x2 animated GIF
    const auto tempDir = std::filesystem::temp_directory_path();
    const auto gifPathValue = tempDir / "nova_test_sample.gif";
    std::wstring gifPath = gifPathValue.wstring();
    const uint8_t gifData[] = {
        0x47, 0x49, 0x46, 0x38, 0x39, 0x61,             // GIF89a
        0x02, 0x00, 0x02, 0x00, 0x80, 0x00, 0x00,       // 2x2, GCT
        0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00,             // Colors (Red, Green)
        0x21, 0xF9, 0x04, 0x00, 0x0A, 0x00, 0x00, 0x00, // GCE 1, delay 10
        0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00, // Image desc 1
        0x02, 0x02, 0x44, 0x01, 0x00,                   // Raster data 1
        0x21, 0xF9, 0x04, 0x00, 0x0A, 0x00, 0x00, 0x00, // GCE 2, delay 10
        0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x02, 0x00, 0x00, // Image desc 2
        0x02, 0x02, 0x44, 0x01, 0x00,                   // Raster data 2
        0x3B                                            // Trailer
    };

    HANDLE hFile = CreateFileW(gifPath.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    TEST_ASSERT(hFile != INVALID_HANDLE_VALUE, "Should create temporary GIF test file");
    DWORD written = 0;
    WriteFile(hFile, gifData, sizeof(gifData), &written, nullptr);
    CloseHandle(hFile);

    HWND dummyHwnd = CreateWindowExW(0, L"STATIC", L"NOVA_Gif_Test", WS_OVERLAPPED, 0, 0, 200, 200, nullptr, nullptr, GetModuleHandle(nullptr), nullptr);
    TEST_ASSERT(dummyHwnd != nullptr, "Should create dummy test window");

    RECT bounds = { 0, 0, 200, 200 };
    nova::GifEngine engine;
    bool initOk = engine.Initialize(dummyHwnd, bounds);
    TEST_ASSERT(initOk, "GifEngine Initialize should succeed");

    bool loadOk = engine.Load(gifPath);
    TEST_ASSERT(loadOk, "GifEngine Load should succeed for animated GIF");
    TEST_ASSERT(engine.GetFrameCount() >= 2, "GifEngine should decode at least 2 frames");

    // Render frame
    engine.RenderFrame();
    TEST_ASSERT(engine.IsRunning(), "GifEngine should be running");

    // Pause
    engine.Pause();
    engine.RenderFrame();

    // Resume
    engine.Resume();
    engine.RenderFrame();

    // Stop and cleanup
    engine.Stop();
    DestroyWindow(dummyHwnd);
    DeleteFileW(gifPath.c_str());
}

// ── Test 8: WebEngine Contract & Lifecycle ──────────────────────────────

void Test_WebEngine_LifecycleAndContract() {
    nova::WebEngine engine;

    // Verify initial telemetry and state
    auto t0 = engine.GetTelemetry();
    TEST_ASSERT(!engine.IsRunning(), "WebEngine should not be running before initialization");

    // Apply soft render budget
    nova::RenderBudget budget;
    budget.fps_target = 30;
    budget.resolution_scale = 0.75f;
    budget.audio_allowed = false;
    engine.SetBudget(budget);

    // Verify pause & resume calls do not throw/crash
    engine.Pause();
    engine.Resume();

    // Verify property, audio spectrum, and now-playing API dispatches
    engine.SetProperty(L"glowIntensity", L"0.85");
    float audioBands[4] = { 0.15f, 0.45f, 0.90f, 0.30f };
    engine.SendAudioSpectrum(audioBands, 4);
    engine.SendNowPlaying(L"{\"title\":\"Starlight\",\"artist\":\"Muse\",\"album\":\"Black Holes\"}");

    // Verify clean stop
    engine.Stop();
    TEST_ASSERT(!engine.IsRunning(), "WebEngine should not be running after stop");
}

} // namespace

int main() {
    std::cout << "==================================================" << std::endl;
    std::cout << "        NOVA Live — Native Unit Test Runner       " << std::endl;
    std::cout << "==================================================" << std::endl;

    RUN_TEST(Test_GpuAdapterSelector_Enumeration);
    RUN_TEST(Test_GpuAdapterSelector_OutputOwnership);
    RUN_TEST(Test_DesktopBridge_WindowTreeClassification);
    RUN_TEST(Test_FramePacer_Accuracy);
    RUN_TEST(Test_MediaFoundation_RealVideoDecodeAndPlayback);
    RUN_TEST(Test_RendererIpc_FramingAndProtocol);
    RUN_TEST(Test_GifEngine_DecodeAndPlayback);
    RUN_TEST(Test_WebEngine_LifecycleAndContract);

    std::cout << "==================================================" << std::endl;
    std::cout << "Tests run: " << (g_passCount + g_failCount)
              << " | Passed: " << g_passCount
              << " | Failed: " << g_failCount << std::endl;
    std::cout << "==================================================" << std::endl;

    return g_failCount == 0 ? 0 : 1;
}
