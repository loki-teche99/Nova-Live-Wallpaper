// NOVA Live — Native Renderer IPC Client Implementation
// Blueprint: Section 14 – IPC contract specification, Section 19 – nova-renderer

#include "renderer_ipc.hpp"
#include <iostream>
#include <sstream>
#include <chrono>
#include <iomanip>
#include <cstdlib>

namespace nova {

namespace {

std::string GetCurrentTimestampIso8601() {
    auto now = std::chrono::system_clock::now();
    auto itt = std::chrono::system_clock::to_time_t(now);
    std::tm tm;
    gmtime_s(&tm, &itt);
    std::ostringstream ss;
    ss << std::put_time(&tm, "%Y-%m-%dT%H:%M:%SZ");
    return ss.str();
}

std::wstring Utf8ToUtf16(const std::string& str) {
    if (str.empty()) return std::wstring();
    int size = MultiByteToWideChar(CP_UTF8, 0, str.data(), static_cast<int>(str.size()), nullptr, 0);
    std::wstring out(size, 0);
    MultiByteToWideChar(CP_UTF8, 0, str.data(), static_cast<int>(str.size()), out.data(), size);
    return out;
}

std::string Utf16ToUtf8(const std::wstring& wstr) {
    if (wstr.empty()) return std::string();
    int size = WideCharToMultiByte(CP_UTF8, 0, wstr.data(), static_cast<int>(wstr.size()), nullptr, 0, nullptr, nullptr);
    std::string out(size, 0);
    WideCharToMultiByte(CP_UTF8, 0, wstr.data(), static_cast<int>(wstr.size()), out.data(), size, nullptr, nullptr);
    return out;
}

} // namespace

RendererIpc::RendererIpc() = default;

RendererIpc::~RendererIpc() {
    Disconnect();
}

bool RendererIpc::Connect(const std::wstring& pipeName, uint32_t timeoutMs) {
    Disconnect();

    m_pipeName = pipeName;
    std::wstring fullPipePath = L"\\\\.\\pipe\\" + pipeName;

    auto startTime = std::chrono::steady_clock::now();
    while (true) {
        m_pipe = CreateFileW(
            fullPipePath.c_str(),
            GENERIC_READ | GENERIC_WRITE,
            0,
            nullptr,
            OPEN_EXISTING,
            FILE_FLAG_OVERLAPPED,
            nullptr
        );

        if (m_pipe != INVALID_HANDLE_VALUE) {
            break;
        }

        if (GetLastError() != ERROR_PIPE_BUSY && GetLastError() != ERROR_FILE_NOT_FOUND) {
            return false;
        }

        auto elapsed = std::chrono::duration_cast<std::chrono::milliseconds>(
            std::chrono::steady_clock::now() - startTime).count();
        if (elapsed >= timeoutMs) {
            return false;
        }

        WaitNamedPipeW(fullPipePath.c_str(), 100);
    }

    m_running.store(true);
    m_connected.store(true);
    m_workerThread = std::thread(&RendererIpc::WorkerLoop, this);
    return true;
}

void RendererIpc::Disconnect() {
    m_running.store(false);
    m_connected.store(false);

    if (m_pipe != INVALID_HANDLE_VALUE) {
        CancelIoEx(m_pipe, nullptr);
        CloseHandle(m_pipe);
        m_pipe = INVALID_HANDLE_VALUE;
    }

    if (m_workerThread.joinable()) {
        m_workerThread.join();
    }
}

bool RendererIpc::ReadExact(void* buffer, DWORD bytesToRead) {
    BYTE* ptr = static_cast<BYTE*>(buffer);
    DWORD totalRead = 0;
    while (totalRead < bytesToRead && m_running.load()) {
        OVERLAPPED ov{};
        ov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (ov.hEvent == nullptr) return false;

        DWORD read = 0;
        BOOL ok = ReadFile(m_pipe, ptr + totalRead, bytesToRead - totalRead, &read, &ov);
        if (!ok) {
            DWORD err = GetLastError();
            if (err == ERROR_IO_PENDING) {
                while (m_running.load()) {
                    DWORD waitRes = WaitForSingleObject(ov.hEvent, 100);
                    if (waitRes == WAIT_OBJECT_0) {
                        GetOverlappedResult(m_pipe, &ov, &read, FALSE);
                        break;
                    }
                }
            } else {
                CloseHandle(ov.hEvent);
                return false;
            }
        }
        CloseHandle(ov.hEvent);
        if (!m_running.load() || read == 0) return false;
        totalRead += read;
    }
    return totalRead == bytesToRead;
}

bool RendererIpc::SendRawJson(const std::string& json) {
    if (m_pipe == INVALID_HANDLE_VALUE) return false;

    uint32_t length = static_cast<uint32_t>(json.size());
    std::lock_guard<std::mutex> lock(m_sendMutex);

    auto writeOverlapped = [&](const void* data, DWORD bytes) -> bool {
        OVERLAPPED ov{};
        ov.hEvent = CreateEventW(nullptr, TRUE, FALSE, nullptr);
        if (ov.hEvent == nullptr) return false;

        DWORD written = 0;
        BOOL ok = WriteFile(m_pipe, data, bytes, &written, &ov);
        if (!ok) {
            DWORD err = GetLastError();
            if (err == ERROR_IO_PENDING) {
                DWORD waitRes = WaitForSingleObject(ov.hEvent, 5000);
                if (waitRes == WAIT_OBJECT_0) {
                    GetOverlappedResult(m_pipe, &ov, &written, FALSE);
                } else {
                    CancelIoEx(m_pipe, &ov);
                    CloseHandle(ov.hEvent);
                    return false;
                }
            } else {
                CloseHandle(ov.hEvent);
                return false;
            }
        }
        CloseHandle(ov.hEvent);
        return written == bytes;
    };

    if (!writeOverlapped(&length, sizeof(length))) return false;
    if (!writeOverlapped(json.data(), length)) return false;

    return true;
}

std::string RendererIpc::BuildEnvelopeJson(const std::string& type, const std::string& bodyJson, const std::string& replyTo) {
    std::ostringstream ss;
    ss << "{\"version\":1,\"id\":\"" << (rand() % 900000 + 100000)
       << "\",\"replyTo\":" << (replyTo.empty() ? "null" : ("\"" + replyTo + "\""))
       << ",\"type\":\"" << type
       << "\",\"timestamp\":\"" << GetCurrentTimestampIso8601()
       << "\",\"body\":" << (bodyJson.empty() ? "{}" : bodyJson)
       << "}";
    return ss.str();
}

bool RendererIpc::SendHello(int minVersion, int maxVersion, const std::vector<std::string>& capabilities) {
    std::ostringstream body;
    body << "{\"minContractVersion\":" << minVersion
         << ",\"maxContractVersion\":" << maxVersion
         << ",\"capabilities\":[";
    for (size_t i = 0; i < capabilities.size(); ++i) {
        body << "\"" << capabilities[i] << "\"";
        if (i + 1 < capabilities.size()) body << ",";
    }
    body << "]}";

    return SendRawJson(BuildEnvelopeJson("Hello", body.str()));
}

bool RendererIpc::SendShellAttachResult(bool success, const std::string& failureReason) {
    std::ostringstream body;
    body << "{\"success\":" << (success ? "true" : "false");
    if (!failureReason.empty()) {
        body << ",\"failureReason\":\"" << failureReason << "\"";
    } else {
        body << ",\"failureReason\":null";
    }
    body << "}";

    return SendRawJson(BuildEnvelopeJson("ShellAttachResult", body.str()));
}

bool RendererIpc::SendFirstFrame(const std::wstring& sessionId, uint32_t width, uint32_t height, uint64_t timestamp) {
    std::ostringstream body;
    body << "{\"sessionId\":\"" << Utf16ToUtf8(sessionId) << "\""
         << ",\"width\":" << width
         << ",\"height\":" << height
         << ",\"timestamp\":" << timestamp << "}";
    return SendRawJson(BuildEnvelopeJson("FirstFrame", body.str()));
}

bool RendererIpc::SendErrorMessage(const std::string& stage, int64_t errorCode, const std::string& message, const std::wstring& sessionId) {
    std::ostringstream body;
    body << "{\"stage\":\"" << stage << "\""
         << ",\"errorCode\":" << errorCode
         << ",\"message\":\"" << message << "\"";
    if (!sessionId.empty()) {
        body << ",\"sessionId\":\"" << Utf16ToUtf8(sessionId) << "\"";
    }
    body << "}";
    return SendRawJson(BuildEnvelopeJson("RendererError", body.str()));
}

bool RendererIpc::SendHeartbeat(const std::wstring& sessionId) {
    std::ostringstream body;
    body << "{\"sessionId\":\"" << Utf16ToUtf8(sessionId)
         << "\",\"timestamp\":\"" << GetCurrentTimestampIso8601() << "\"}";
    return SendRawJson(BuildEnvelopeJson("Heartbeat", body.str()));
}

bool RendererIpc::SendTelemetry(const std::wstring& sessionId, double cpuMs, double gpuMs, double fpsAvg, double frameTimeP95Ms) {
    std::ostringstream body;
    body << "{\"sessionId\":\"" << Utf16ToUtf8(sessionId)
         << "\",\"cpuMs\":" << cpuMs
         << ",\"gpuMs\":" << gpuMs
         << ",\"fpsAvg\":" << fpsAvg
         << ",\"frameTimeP95Ms\":" << frameTimeP95Ms
         << "}";
    return SendRawJson(BuildEnvelopeJson("Telemetry", body.str()));
}

bool RendererIpc::ExtractJsonString(const std::string& json, const std::string& key, std::string& outValue) {
    std::string search = "\"" + key + "\"";
    size_t pos = json.find(search);
    if (pos == std::string::npos) return false;

    size_t colon = json.find(':', pos + search.size());
    if (colon == std::string::npos) return false;

    size_t quoteStart = json.find('\"', colon + 1);
    if (quoteStart == std::string::npos) return false;

    size_t quoteEnd = quoteStart + 1;
    while (quoteEnd < json.size()) {
        if (json[quoteEnd] == '\"' && json[quoteEnd - 1] != '\\') {
            break;
        }
        quoteEnd++;
    }
    if (quoteEnd >= json.size()) return false;

    outValue = json.substr(quoteStart + 1, quoteEnd - quoteStart - 1);
    return true;
}

bool RendererIpc::ExtractJsonInt(const std::string& json, const std::string& key, int& outValue) {
    std::string search = "\"" + key + "\"";
    size_t pos = json.find(search);
    if (pos == std::string::npos) return false;

    size_t colon = json.find(':', pos + search.size());
    if (colon == std::string::npos) return false;

    size_t numStart = json.find_first_of("0123456789-", colon + 1);
    if (numStart == std::string::npos) return false;

    size_t numEnd = json.find_first_not_of("0123456789", numStart + (json[numStart] == '-' ? 1 : 0));
    std::string valStr = json.substr(numStart, numEnd - numStart);
    outValue = std::stoi(valStr);
    return true;
}

bool RendererIpc::ExtractJsonBool(const std::string& json, const std::string& key, bool& outValue) {
    std::string search = "\"" + key + "\"";
    size_t pos = json.find(search);
    if (pos == std::string::npos) return false;

    size_t colon = json.find(':', pos + search.size());
    if (colon == std::string::npos) return false;

    size_t t = json.find("true", colon + 1);
    size_t f = json.find("false", colon + 1);

    if (t != std::string::npos && (f == std::string::npos || t < f)) {
        outValue = true;
        return true;
    } else if (f != std::string::npos) {
        outValue = false;
        return true;
    }
    return false;
}

bool RendererIpc::ExtractJsonDouble(const std::string& json, const std::string& key, double& outValue) {
        std::string value;
        if (!ExtractJsonString(json, key, value)) {
            const std::string needle = "\"" + key + "\":";
            const auto pos = json.find(needle);
            if (pos == std::string::npos) return false;
            const auto start = pos + needle.size();
            const auto end = json.find_first_of(",}", start);
            if (end == std::string::npos) return false;
            value = json.substr(start, end - start);
        }

        char* end = nullptr;
        const double parsed = std::strtod(value.c_str(), &end);
        if (end == value.c_str()) return false;
        outValue = parsed;
        return true;
    }

bool RendererIpc::ExtractJsonObject(const std::string& json, const std::string& key, std::string& outValue) {
        const std::string needle = "\"" + key + "\":";
        const auto keyPos = json.find(needle);
        if (keyPos == std::string::npos) return false;

        const auto start = json.find('{', keyPos + needle.size());
        if (start == std::string::npos) return false;

        int depth = 0;
        bool escaped = false;
        bool inString = false;
        for (size_t i = start; i < json.size(); ++i) {
            const char c = json[i];
            if (inString) {
                if (escaped) {
                    escaped = false;
                } else if (c == '\\') {
                    escaped = true;
                } else if (c == '"') {
                    inString = false;
                }
                continue;
            }
            if (c == '"') {
                inString = true;
            } else if (c == '{') {
                ++depth;
            } else if (c == '}' && --depth == 0) {
                outValue = json.substr(start, i - start + 1);
                return true;
            }
        }
        return false;
    }

bool RendererIpc::ParseMessage(const std::string& json, std::string& outType, std::string& outBodyJson) {
    if (!ExtractJsonString(json, "type", outType)) {
        return false;
    }

    std::string key = "\"body\"";
    size_t pos = json.find(key);
    if (pos != std::string::npos) {
        size_t colon = json.find(':', pos + key.size());
        if (colon != std::string::npos) {
            size_t start = json.find_first_not_of(" \t\r\n", colon + 1);
            if (start != std::string::npos) {
                if (json[start] == '{') {
                    // Match nested braces
                    int depth = 0;
                    size_t end = start;
                    for (; end < json.size(); ++end) {
                        if (json[end] == '{') depth++;
                        else if (json[end] == '}') {
                            depth--;
                            if (depth == 0) break;
                        }
                    }
                    if (depth == 0 && end < json.size()) {
                        outBodyJson = json.substr(start, end - start + 1);
                    }
                }
            }
        }
    }
    return true;
}

void RendererIpc::WorkerLoop() {
    while (m_running.load()) {
        uint32_t length = 0;
        if (!ReadExact(&length, sizeof(length))) {
            break; // Pipe disconnected
        }

        if (length == 0 || length > 1024 * 1024) {
            break; // Invalid frame
        }

        std::string json(length, 0);
        if (!ReadExact(json.data(), length)) {
            break;
        }

        std::string type, body;
        if (ParseMessage(json, type, body)) {
            if (type == "Load") {
                std::string filePathStr, engineIdStr;
                ExtractJsonString(body, "filePath", filePathStr);
                ExtractJsonString(body, "engineId", engineIdStr);
                RenderBudgetMsg budget;
                std::string budgetJson;
                if (!ExtractJsonObject(body, "budget", budgetJson)) budgetJson = body;
                int fpsCap = static_cast<int>(budget.fpsCap);
                ExtractJsonInt(budgetJson, "fpsCap", fpsCap);
                budget.fpsCap = static_cast<uint32_t>(fpsCap);
                ExtractJsonDouble(budgetJson, "scale", budget.scale);
                ExtractJsonBool(budgetJson, "audio", budget.audio);
                ExtractJsonBool(budgetJson, "paused", budget.paused);

                if (OnLoad) {
                    OnLoad(Utf8ToUtf16(filePathStr), Utf8ToUtf16(engineIdStr), budget);
                }
            } else if (type == "SetBudget") {
                RenderBudgetMsg budget;
                std::string budgetJson;
                if (!ExtractJsonObject(body, "budget", budgetJson)) budgetJson = body;
                ExtractJsonInt(budgetJson, "epoch", budget.epoch);
                int fpsCap = static_cast<int>(budget.fpsCap);
                ExtractJsonInt(budgetJson, "fpsCap", fpsCap);
                budget.fpsCap = static_cast<uint32_t>(fpsCap);
                ExtractJsonDouble(budgetJson, "scale", budget.scale);
                ExtractJsonBool(budgetJson, "audio", budget.audio);
                ExtractJsonBool(budgetJson, "paused", budget.paused);

                if (OnSetBudget) {
                    OnSetBudget(budget);
                }
            } else if (type == "Pause") {
                if (OnPause) OnPause();
            } else if (type == "Resume") {
                if (OnResume) OnResume();
            } else if (type == "Shutdown") {
                if (OnShutdown) OnShutdown();
                break;
            }
        }
    }

    m_connected.store(false);
    if (m_running.load() && OnDisconnected) {
        OnDisconnected();
    }
}

} // namespace nova
