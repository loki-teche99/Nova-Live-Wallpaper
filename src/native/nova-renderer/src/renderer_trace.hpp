// NOVA Live — Native Renderer Trace Logging
#pragma once

#include <windows.h>
#include <string>
#include <fstream>
#include <chrono>
#include <iomanip>
#include <sstream>
#include <mutex>
#include <shlobj.h>

namespace nova {

class RendererTrace {
public:
    static void Log(const std::string& stage, const std::string& details = "", const std::string& cid = "") {
        auto now = std::chrono::system_clock::now();
        auto in_time_t = std::chrono::system_clock::to_time_t(now);
        auto ms = std::chrono::duration_cast<std::chrono::milliseconds>(now.time_since_epoch()) % 1000;
        
        std::tm tm_buf;
        localtime_s(&tm_buf, &in_time_t);

        std::ostringstream ss;
        ss << "[" << std::put_time(&tm_buf, "%Y-%m-%d %H:%M:%S")
           << "." << std::setfill('0') << std::setw(3) << ms.count() << "] "
           << "[CID:" << (cid.empty() ? "--------" : cid) << "] "
           << "[Renderer PID:" << GetCurrentProcessId() << " TID:" << GetCurrentThreadId() << "] "
           << stage;
        if (!details.empty()) {
            ss << " | " << details;
        }
        ss << "\n";

        std::string line = ss.str();

        // 1. OutputDebugString
        OutputDebugStringA(line.c_str());

        // 2. Thread-safe write and immediate flush to trace log files
        static std::mutex s_mutex;
        std::lock_guard<std::mutex> lock(s_mutex);

        auto writeToFolder = [&](const std::wstring& folderPath) {
            if (folderPath.empty()) return;
            CreateDirectoryW(folderPath.c_str(), nullptr);
            
            std::ostringstream nameSs;
            nameSs << "\\nova-renderer-trace-" << std::put_time(&tm_buf, "%Y%m%d") << ".log";
            std::string nameStr = nameSs.str();
            std::wstring fileName(nameStr.begin(), nameStr.end());
            std::wstring fullPath = folderPath + fileName;

            std::ofstream f(fullPath, std::ios::app);
            if (f.is_open()) {
                f << line;
                f.flush();
            }
        };

        PWSTR localAppData = nullptr;
        if (SUCCEEDED(SHGetKnownFolderPath(FOLDERID_LocalAppData, 0, nullptr, &localAppData)) && localAppData) {
            std::wstring base(localAppData);
            CoTaskMemFree(localAppData);

            // Packaged folder
            writeToFolder(base + L"\\Packages\\MadeByLokesh.NOVALiveWallpapers_d4xnygzcj6ts8\\LocalState\\Logs");

            // Unpackaged / test folder
            writeToFolder(base + L"\\NOVA Live\\Logs");
        }
    }
};

} // namespace nova
