// ChannelPlayer.cpp
#include "pch.h"
#include "ChannelPlayer.h"
#include "StreamDecoder.h"
#include "ChannelRenderer.h"
#include "VideoManager.h" // 需要 VideoManager 來取得裝置
#include "RtspSource.h"
#include "SocketSource.h" // 引入 SocketSource
// 【新增】引入 FFmpeg 時間工具
extern "C" {
#include <libavutil/time.h>
}
ChannelPlayer::ChannelPlayer() : m_stopFlag(false), m_pSocketSource(nullptr), m_firstPts(AV_NOPTS_VALUE) , m_isSocketMode(false)
{
    // 建構函式，初始化 flag
}

ChannelPlayer::~ChannelPlayer()
{
    Close(); // 確保在物件銷毀時，資源被正確關閉和釋放
}
bool ChannelPlayer::PlaySocket(int videoWidth, int videoHeight, int fps)
{
    std::lock_guard<std::mutex> lock(m_controlMutex); // <-- 【關鍵】鎖定
    Internal_Close(); // <-- 【修改】呼叫私有版本　
    m_stopFlag = false;
    m_isSocketMode = true; // <-- 【新增】設定旗標
    try
    {        
        DebugLog("[ChannelPlayer] Goto PlaySocket\n");
        auto socketSource = std::make_unique<SocketSource>();
        m_pSocketSource = socketSource.get();

        m_pDecoder = std::make_unique<StreamDecoder>();
        if (!m_pDecoder->Initialize(std::move(socketSource), ""))
        {
            m_pDecoder.reset();
            m_pSocketSource = nullptr;
            return false;
        }

        // 【新增】為 Socket 模式初始化時鐘
        // 我們自己定義一個高精度的 time_base
        m_timeBase = AVRational{ 1, 1000 }; // 單位：毫秒
        // 根據 fps 計算每幀的 PTS 增量
        m_frameDurationPts = (fps > 0) ? (1000 / fps) : (1000 / 30);
        m_nextSyntheticPts = 0;
        m_firstPts = AV_NOPTS_VALUE; // 重置 firstPts 旗標
        m_startTime = std::chrono::steady_clock::now();

        // 【關鍵修改】使用從外部傳入的寬和高來建立渲染器
        m_pRenderer = std::make_unique<ChannelRenderer>();
        if (!m_pRenderer->Initialize(videoWidth, videoHeight))
        {
            m_pDecoder.reset();
            m_pRenderer.reset();
            m_pSocketSource = nullptr;
            return false;
        }        
        m_decodeThread = std::thread(&ChannelPlayer::DecodeLoop, this);
    }
    catch (const std::exception& e)
    { 
        DebugLog("[ChannelPlayer] FeedData called with size: %d\n", e.what());
        //std::cerr << "Exception in ChannelPlayer::PlaySocket: " << e.what() << std::endl;
        Internal_Close(); // <-- 【修改】錯誤時也呼叫私有版本　
        return false;
    }

    return true;
}
void ChannelPlayer::FeedData(const char* buffer, int size)
{
    std::lock_guard<std::mutex> lock(m_controlMutex); // <-- 【關鍵】加上鎖
    // 加入日誌    
    //DebugLog("[ChannelPlayer] FeedData called with size: %d\n", size);
    // 如果是 Socket 模式，就將數據餵給 SocketSource
    if (m_pSocketSource)
    {        
        m_pSocketSource->FeedData(buffer, size);
    }
}
bool ChannelPlayer::Play(const std::string& url)
{
    std::lock_guard<std::mutex> lock(m_controlMutex); // <-- 【關鍵】鎖定
    Internal_Close(); // <-- 【修改】呼叫私有版本

    try
    {
        m_stopFlag = false;
        m_isSocketMode = false; // <-- 【新增】設定旗標

        // 1. 【關鍵修改】建立一個 RtspSource 實例
        auto rtspSource = std::make_unique<RtspSource>();
        // 【新增日誌】檢查 rtspSource 在傳遞前是否有效
        DebugLog("[Pointer Check] Before move, rtspSource pointer is: %p\n", rtspSource.get());
        // 2. 【關鍵修改】建立解碼器，並將 rtspSource 的所有權移交給它
        m_pDecoder = std::make_unique<StreamDecoder>();
        if (!m_pDecoder->Initialize(std::move(rtspSource), url))
        {
            m_pDecoder.reset();
            return false;
        }

        // 【新增】為 RTSP 模式初始化時鐘
        m_timeBase = m_pDecoder->GetTimeBase();
        if (m_timeBase.num == 0) // 安全檢查
        {
            DebugLog("[ChannelPlayer] Warning: RTSP source returned invalid time_base.\n");
            m_isSocketMode = true; // 出錯時，退化成模擬時脈 (雖然不應發生)
            m_timeBase = AVRational{ 1, 1000 };
            m_frameDurationPts = 1000 / 30;
            m_nextSyntheticPts = 0;
        }

        m_firstPts = AV_NOPTS_VALUE; // 重置 firstPts 旗標
        m_startTime = std::chrono::steady_clock::now();


        // 3. 根據影片尺寸建立渲染器 (這部分不變)
        int videoWidth = m_pDecoder->GetVideoWidth();
        int videoHeight = m_pDecoder->GetVideoHeight();
        if (videoWidth == 0 || videoHeight == 0) return false;

        m_pRenderer = std::make_unique<ChannelRenderer>();
        if (!m_pRenderer->Initialize(videoWidth, videoHeight))
        {
            m_pDecoder.reset();
            m_pRenderer.reset();
            return false;
        }

        // 4. 啟動背景解碼執行緒 (這部分不變)
        m_decodeThread = std::thread(&ChannelPlayer::DecodeLoop, this);
    }
    catch (const std::exception& e)
    {
        std::cerr << "Exception in ChannelPlayer::Play: " << e.what() << std::endl;
        Internal_Close(); // <-- 【修改】錯誤時也呼叫私有版本
        return false;
    }

    return true;
}

// 【新增】私有方法 (來自舊的 Close())
void ChannelPlayer::Internal_Close()
{
    // ---  critical section start ---
    m_stopFlag = true;

    if (m_decodeThread.joinable())
    {
        DebugLog("[ChannelPlayer] Joining decode thread...\n");
        m_decodeThread.join();
        DebugLog("[ChannelPlayer] Decode thread joined.\n");
    }

    m_pDecoder.reset();
    m_pRenderer.reset();
    m_pSocketSource = nullptr;
    // --- critical section end ---
}

void ChannelPlayer::Close()
{
    // 公開的 Close 函式現在只剩下這兩行：
    std::lock_guard<std::mutex> lock(m_controlMutex); // <-- 取得鎖
    Internal_Close(); // <-- 呼叫不帶鎖的私有版本
}

IDirect3DSurface9* ChannelPlayer::GetSharedSurface()
{
    std::lock_guard<std::mutex> lock(m_controlMutex); // <-- 【關鍵】加上鎖
    // 確保渲染器存在
    if (m_pRenderer)
    {
        return m_pRenderer->GetSharedSurface();
    }
    return nullptr;
}

// 【新增/修改】FeedVcaData 方法
void ChannelPlayer::FeedVcaData(const VcaFrame& vcaData)
{
    // 直接將傳入的 VcaFrame 物件存儲起來，供 DecodeLoop 使用
    std::lock_guard<std::mutex> lock(m_vcaMutex);
    m_latestVcaFrame = vcaData;
}

void ChannelPlayer::DecodeLoop()
{    
    m_firstPts = AV_NOPTS_VALUE;
    m_startTime = std::chrono::steady_clock::now();

    while (!m_stopFlag)
    {

        if (m_pDecoder && m_pRenderer && m_pDecoder->ReadNextFrame())
        {
            AVFrame* pYuvFrame = m_pDecoder->GetYuvFrame();
            if (pYuvFrame)
            {
                int64_t frame_pts;

                // 【修改】使用 m_isSocketMode 旗標判斷，這才是穩定的
                if (m_isSocketMode)
                {
                    // --- Socket 模式：模擬 PTS ---
                    frame_pts = m_nextSyntheticPts;
                    m_nextSyntheticPts += m_frameDurationPts;
                }
                else
                {
                    // --- RTSP 模式：使用影格自帶的 PTS ---
                    frame_pts = pYuvFrame->pts;
                    if (frame_pts == AV_NOPTS_VALUE)
                    {
                        // (RTSP 容錯) 如果 RTSP 影格遺失 PTS，也使用模擬時脈
                        frame_pts = m_nextSyntheticPts;
                        m_nextSyntheticPts += m_frameDurationPts;
                        // (在RTSP模式下, m_frameDurationPts 可能未初始化, 
                        //  更完整的作法是在 Play() 中也計算 m_frameDurationPts)
                        //  為簡潔起見，我們先假設 RTSP 影格的 PTS 都是有效的。
                    }
                }

                // --- 時脈同步邏輯 (與上次相同，但這次是在正確的 PTS 基礎上) ---
                if (m_firstPts == AV_NOPTS_VALUE)
                {
                    m_firstPts = frame_pts;
                    m_startTime = std::chrono::steady_clock::now();
                }

                // 1. 計算此影格的「目標顯示時間點」
                int64_t pts_diff = frame_pts - m_firstPts;
                //    av_rescale_q 會使用 m_timeBase (RTSP 的 {1, 90000} 或 Socket 的 {1, 1000})
                //    並統一轉換為 {1, 1000} (毫秒)
                auto target_time_ms = std::chrono::milliseconds(av_rescale_q(pts_diff, m_timeBase, { 1, 1000 }));

                // 2. 計算「現在的時間點」
                auto elapsed_ms = std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - m_startTime);

                // 3. 如果我們跑得太快了，就 sleep 等待
                auto wait_time = target_time_ms - elapsed_ms;
                if (wait_time > std::chrono::milliseconds(5)) // 保留 5ms 緩衝
                {
                    // 【新增日誌】
                    //DebugLog("[DecodeLoop] Clock Sync: Sleeping for %lld ms\n", wait_time.count());
                    std::this_thread::sleep_for(wait_time);
                }

                // --- 渲染 (邏輯不變) ---
                VcaFrame currentVcaFrame;
                {
                    std::lock_guard<std::mutex> lock(m_vcaMutex);
                    currentVcaFrame = m_latestVcaFrame;
                }
                m_pRenderer->RenderFrame(pYuvFrame, currentVcaFrame);
            }
        }
        else
        {
            // 【新增日誌】
            //DebugLog("[DecodeLoop] No Frame: Sleeping 5ms (Buffering...)\n");
            // 緩衝區沒資料了，休息一下
            std::this_thread::sleep_for(std::chrono::milliseconds(5));
        }
    }
    DebugLog("[DecodeLoop] Loop finished.\n");
}

int ChannelPlayer::GetVideoWidth()
{
    return m_pDecoder ? m_pDecoder->GetVideoWidth() : 0;
}

int ChannelPlayer::GetVideoHeight()
{
    return m_pDecoder ? m_pDecoder->GetVideoHeight() : 0;
}