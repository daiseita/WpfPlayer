#pragma once

#include <string>
#include <thread>
#include <mutex>
#include <atomic>
#include <condition_variable>
#include <memory>
#include <deque>
#include <vector>

// Forward declarations
class StreamDecoder;
class ChannelRenderer;
class SocketSource;
struct AVFrame;  // Forward declaration for FFmpeg AVFrame
struct VcaFrame; // Assuming VcaFrame is defined globally or in VcaData.h

#include "VcaData.h" 

extern "C" {
#include <libavutil/rational.h> // For AVRational
#include <libavutil/avutil.h>   // For AV_NOPTS_VALUE
}

class PlaybackPlayer
{
public:
    PlaybackPlayer();
    ~PlaybackPlayer();

    // 初始化與播放控制
    bool Play(const std::string& url, double speed);
    void Close();
    
    // 速度控制
    void SetSpeed(double speed);
    
    // 渲染介面
    struct IDirect3DSurface9* GetSharedSurface();
    int GetVideoWidth();
    int GetVideoHeight();

private:
    void Internal_Close();
    void DecodeLoop();
    void RenderLoop(); // 渲染執行緒 (Consumer)
    void FlushReverseBuffer(); // 倒放時，將 Buffer 內容倒序渲染

    // 核心元件
    std::unique_ptr<StreamDecoder> m_pDecoder;
    std::unique_ptr<ChannelRenderer> m_pRenderer;

    // 執行緒與同步
    // 執行緒與同步
    std::thread m_decodeThread;
    std::thread m_renderThread; // 新增 Render Thread
    std::atomic<bool> m_stopFlag;
    std::mutex m_controlMutex; // 控制 Play/Close 互斥
    std::mutex m_vcaMutex;     // VCA 資料互斥

    // Frame Queue (Producer-Consumer between Decode and Render)
    std::deque<AVFrame*> m_frameQueue;
    std::mutex m_queueMutex;
    std::condition_variable m_queueCV;
    const size_t MAX_QUEUE_SIZE = 3000; // 增加到 3000 幀 (約 90 秒) 以緩解長時間的 Flush 阻塞

    // 播放參數
    std::atomic<double> m_playbackSpeed; // 播放速度 (正=前進, 負=倒退)
    std::chrono::time_point<std::chrono::steady_clock> m_startTime;
    int64_t m_firstPts;
    
    // 時間基準
    AVRational m_timeBase;

    // 倒放緩衝區 (Reverse Buffer)
    // 存放解碼出來的 YUV Frames，等到收集完一個 GOP (或一定數量) 後再一次倒著畫出來
    std::deque<AVFrame*> m_reverseBuffer;
    const size_t REVERSE_BUFFER_MAX_SIZE = 300; // 增加到 300 幀 (約 10 秒)，避免 GOP 過大導致鋸齒

    // 模擬時脈 (當 RTSP PTS 不可用時)
    int64_t m_nextSyntheticPts;
    int64_t m_frameDurationPts;
};
