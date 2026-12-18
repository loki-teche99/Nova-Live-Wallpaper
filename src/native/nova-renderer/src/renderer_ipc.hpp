// NOVA Live — Native Renderer IPC Client
// Blueprint: Section 14 – IPC contract specification, Section 19 – nova-renderer

#pragma once

#include <windows.h>
#include <string>
#include <vector>
#include <functional>
#include <atomic>
#include <thread>
#include <mutex>
#include <cstdint>

namespace nova {

struct RenderBudgetMsg {
    int epoch{0};
    uint32_t fpsCap{60};
    double scale{1.0};
    bool audio{false};
    bool paused{false};
    std::vector<std::string> reasons;
};

class RendererIpc {
public:
    RendererIpc();
    ~RendererIpc();

    // Callbacks invoked when supervisor commands arrive
    std::function<void(const std::wstring& filePath, const std::wstring& engineId, const RenderBudgetMsg& budget)> OnLoad;
    std::function<void(const RenderBudgetMsg& budget)> OnSetBudget;
    std::function<void()> OnPause;
    std::function<void()> OnResume;
    std::function<void()> OnShutdown;
    std::function<void()> OnDisconnected;

    bool Connect(const std::wstring& pipeName, uint32_t timeoutMs = 3000);
    void Disconnect();

    bool SendHello(int minVersion = 1, int maxVersion = 1, const std::vector<std::string>& capabilities = {"video", "static"});
    bool SendShellAttachResult(bool success, const std::string& failureReason = "");
    bool SendFirstFrame(const std::wstring& sessionId, uint32_t width = 0, uint32_t height = 0, uint64_t timestamp = 0);
    bool SendErrorMessage(const std::string& stage, int64_t errorCode, const std::string& message, const std::wstring& sessionId = L"");
    bool SendHeartbeat(const std::wstring& sessionId);
    bool SendTelemetry(const std::wstring& sessionId, double cpuMs, double gpuMs, double fpsAvg, double frameTimeP95Ms);

    bool IsConnected() const { return m_connected.load(); }

    // Helpers exposed for unit testing
    static std::string BuildEnvelopeJson(const std::string& type, const std::string& bodyJson, const std::string& replyTo = "");
    static bool ParseMessage(const std::string& json, std::string& outType, std::string& outBodyJson);
    static bool ExtractJsonString(const std::string& json, const std::string& key, std::string& outValue);
    static bool ExtractJsonInt(const std::string& json, const std::string& key, int& outValue);
    static bool ExtractJsonDouble(const std::string& json, const std::string& key, double& outValue);
    static bool ExtractJsonBool(const std::string& json, const std::string& key, bool& outValue);
    static bool ExtractJsonObject(const std::string& json, const std::string& key, std::string& outValue);

private:
    void WorkerLoop();
    bool SendRawJson(const std::string& json);
    bool ReadExact(void* buffer, DWORD bytesToRead);

    HANDLE m_pipe{INVALID_HANDLE_VALUE};
    std::wstring m_pipeName;
    std::atomic<bool> m_running{false};
    std::atomic<bool> m_connected{false};
    std::thread m_workerThread;
    std::mutex m_sendMutex;
};

} // namespace nova
