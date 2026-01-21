// ChannelPlayer.h
#pragma once
#include "NativeCore_API.h" // <--- 1. 引入 API 宏
// 【新增】引入 AVRational 的定義
extern "C" {
#include <libavutil/rational.h>
}
#include <string>
#include <memory>
#include <thread>
#include <atomic>
#include <chrono> // 引入 chrono 函式庫
#include "VcaData.h" // 引入 VCA 資料結構
#include <mutex>
struct IDirect3DSurface9;
// 前向聲明
class StreamDecoder;
class ChannelRenderer;
class SocketSource;
class NATIVE_CORE_API ChannelPlayer
{
public:
    ChannelPlayer();
    ~ChannelPlayer();

    // 禁止複製和賦值
    ChannelPlayer(const ChannelPlayer&) = delete;
    ChannelPlayer& operator=(const ChannelPlayer&) = delete;

    // 公開的控制介面
    bool Play(const std::string& url);
    bool PlaySocket(int videoWidth, int videoHeight, int fps);
    void FeedData(const char* buffer, int size); // 新增 FeedData
    void Close();

    IDirect3DSurface9* GetSharedSurface();
    
    // 修改方法簽名，接收 C-Style 陣列
    void FeedVcaData(const VcaFrame& vcaData);
    int GetVideoWidth();
    int GetVideoHeight();
private:
    // 背景解碼執行緒的進入點函式
    void DecodeLoop();
    void Internal_Close(); // <-- 【新增】私有的 Close 實作

    // 將 m_pDecoder 的型別改為基底類別指標，以便儲存 RtspSource 或 SocketSource
    std::unique_ptr<StreamDecoder> m_pDecoder;    
    // 為 SocketSource 保留一個指標，以便呼叫 FeedData
    SocketSource* m_pSocketSource;
    std::unique_ptr<ChannelRenderer> m_pRenderer;

    // 背景執行緒相關成員
    std::thread m_decodeThread;
    std::atomic<bool> m_stopFlag; // 用於安全地停止執行緒
    bool m_isSocketMode; // <-- 【新增】用於標記模式

    // --- 修改計時相關成員 ---
    std::chrono::steady_clock::time_point m_startTime;
    int64_t m_firstPts; // 用於儲存第一幀的 PTS
    AVRational m_timeBase; // 儲存來自來源的 time_base

    // 以下兩個僅用於 Socket 模式
    int64_t m_nextSyntheticPts; // 下一個模擬的 PTS
    int64_t m_frameDurationPts; // 每幀的 PTS 增量

    // --- 新增/修改成員 ---
    VcaFrame m_latestVcaFrame; // 用於儲存最新的 VCA 數據
    std::mutex m_vcaMutex;     // 保護 m_latestVcaFrame 的互斥鎖

    // --- 【新增】用於保護 Close() 方法的互斥鎖 ---
    std::mutex m_controlMutex;
};