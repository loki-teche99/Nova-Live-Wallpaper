// NOVA Live — Native Engine SDK
// Blueprint: Section 19 – Component inventory: nova-engine-sdk

#pragma once

#include <string>
#include <string_view>
#include <cstdint>
#include <memory>
#include <windows.h>

namespace nova {

enum class WallpaperKind {
    Image,
    Video,
    Animated,
    Interactive,
    Model
};

enum class ResourceClass {
    Low,
    Medium,
    High
};

struct RenderBudget {
    uint32_t fps_target{60};
    float resolution_scale{1.0f};
    bool audio_allowed{false};
};

struct Telemetry {
    double cpu_pct{0.0};
    double gpu_3d_pct{0.0};
    double gpu_decode_pct{0.0};
    double memory_mb{0.0};
    double fps_actual{0.0};
    double frame_time_p95_ms{0.0};
};

class IEngine {
public:
    virtual ~IEngine() = default;

    virtual bool Initialize(HWND hostHwnd, const RECT& bounds) = 0;
    virtual bool Load(std::wstring_view mediaPath) = 0;
    virtual void SetBudget(const RenderBudget& budget) = 0;
    virtual void Pause() = 0;
    virtual void Resume() = 0;
    virtual void Stop() = 0;
    virtual void RenderFrame() = 0;
    virtual Telemetry GetTelemetry() const = 0;
    virtual bool IsRunning() const = 0;

    virtual std::string GetLastFailureStage() const { return ""; }
    virtual int64_t GetLastFailureCode() const { return 0; }
    virtual std::string GetLastFailureMessage() const { return ""; }
};

} // namespace nova
