#include "pch.h"
#include "PlaybackPlayer.h"
#include "StreamDecoder.h"
#include "ChannelRenderer.h"
#include "RtspSource.h"

#include <stdio.h>
#include <stdarg.h>
#include <iostream>

extern "C" {
#include <libavutil/time.h>
}

PlaybackPlayer::PlaybackPlayer()
    : m_stopFlag(false)
    , m_playbackSpeed(1.0)
    , m_firstPts(AV_NOPTS_VALUE)
    , m_timeBase({ 1, 1000 })
    , m_nextSyntheticPts(0)
    , m_frameDurationPts(33) // Default to ~30fps
{
}

PlaybackPlayer::~PlaybackPlayer()
{
    Close();
}

bool PlaybackPlayer::Play(const std::string& url, double speed)
{
    std::lock_guard<std::mutex> lock(m_controlMutex);
    Internal_Close(); // Stop previous if any

    m_stopFlag = false;
    m_playbackSpeed = speed;

    std::cout << "[PlaybackPlayer] Play called with URL: " << url << ", Speed: " << speed << std::endl;
    DebugLog("[PlaybackPlayer] Play called with URL: %s, Speed: %.2f\n", url.c_str(), speed);

    try
    {
        // 1. 建立 RTSP Source
        auto rtspSource = std::make_unique<RtspSource>();

        // 2. 建立 Decoder
        m_pDecoder = std::make_unique<StreamDecoder>();
        if (!m_pDecoder->Initialize(std::move(rtspSource), url))
        {
            m_pDecoder.reset();
            return false;
        }

        // 3. 獲取 TimeBase
        m_timeBase = m_pDecoder->GetTimeBase();
        if (m_timeBase.num == 0)
        {
            m_timeBase = { 1, 1000 };
        }

        // 4. 建立 Renderer
        int width = m_pDecoder->GetVideoWidth();
        int height = m_pDecoder->GetVideoHeight();
        if (width > 0 && height > 0)
        {
            m_pRenderer = std::make_unique<ChannelRenderer>();
            if (!m_pRenderer->Initialize(width, height))
            {
                m_pDecoder.reset();
                m_pRenderer.reset();
                return false;
            }
        }

        // 5. 啟動執行緒
        // 啟動 Decoder (Producer)
        m_decodeThread = std::thread(&PlaybackPlayer::DecodeLoop, this);
        // 啟動 Renderer (Consumer)
        m_renderThread = std::thread(&PlaybackPlayer::RenderLoop, this);
    }
    catch (...)
    {
        Internal_Close();
        return false;
    }

    return true;
}

void PlaybackPlayer::Close()
{
    std::lock_guard<std::mutex> lock(m_controlMutex);
    Internal_Close();
}

void PlaybackPlayer::Internal_Close()
{
    m_stopFlag = true;
    m_queueCV.notify_all(); // 喚醒所有等待的執行緒

    if (m_decodeThread.joinable())
    {
        m_decodeThread.join();
    }

    if (m_renderThread.joinable())
    {
        m_renderThread.join();
    }

    // 清空 Frame Queue
    {
        std::lock_guard<std::mutex> lock(m_queueMutex);
        for (auto* frame : m_frameQueue)
        {
            av_frame_free(&frame);
        }
        m_frameQueue.clear();
    }

    // 清空 Reverse Buffer
    for (auto* frame : m_reverseBuffer)
    {
        av_frame_free(&frame);
    }
    m_reverseBuffer.clear();

    m_pDecoder.reset();
    m_pRenderer.reset();
}

void PlaybackPlayer::SetSpeed(double speed)
{
    DebugLog("[PlaybackPlayer] SetSpeed called: %.2f\n", speed);
    std::cout << "[PlaybackPlayer] SetSpeed called: " << speed << std::endl;
    m_playbackSpeed = speed;
}

struct IDirect3DSurface9* PlaybackPlayer::GetSharedSurface()
{
    std::lock_guard<std::mutex> lock(m_controlMutex);
    return m_pRenderer ? m_pRenderer->GetSharedSurface() : nullptr;
}

int PlaybackPlayer::GetVideoWidth()
{
    return m_pDecoder ? m_pDecoder->GetVideoWidth() : 0;
}

int PlaybackPlayer::GetVideoHeight()
{
    return m_pDecoder ? m_pDecoder->GetVideoHeight() : 0;
}

// 供 RenderLoop 呼叫的輔助函式
void PlaybackPlayer::FlushReverseBuffer()
{
    if (m_reverseBuffer.empty()) return;

    double currentSpeed = m_playbackSpeed.load();
    double absSpeed = (currentSpeed < 0) ? -currentSpeed : (currentSpeed == 0 ? 1.0 : currentSpeed);

    int delayMs = static_cast<int>(33.33 / absSpeed);
    if (delayMs < 1) delayMs = 1;

    // 取得當前外部 Queue 的大小，作為是否開啟 "抽幀加速" 的依據
    size_t initialQSize = 0;
    {
        std::lock_guard<std::mutex> lock(m_queueMutex);
        initialQSize = m_frameQueue.size();
    }

    // [優化策略] Panic Mode 設定
    // 如果外部積壓超過 2000 張，我們進入 "恐慌模式"
    // 在這個模式下，我們只畫 1/2 或 1/3 的畫面，其他直接丟棄，以換取處理速度
    int skipFactor = 0;
    if (initialQSize > 2500) skipFactor = 3; // 極度危險：每 4 張只畫 1 張 (丟 3 張)
    else if (initialQSize > 2000) skipFactor = 1; // 危險：每 2 張只畫 1 張 (丟 1 張)

    int processedCount = 0; // 用來計算目前處理到第幾張

    while (!m_reverseBuffer.empty())
    {
        auto loopStart = std::chrono::steady_clock::now();

        if (m_stopFlag) break;

        AVFrame* frame = m_reverseBuffer.back();
        m_reverseBuffer.pop_back();

        // --- [新增優化] 抽幀邏輯 ---
        bool shouldRender = true;
        if (skipFactor > 0)
        {
            // 如果在恐慌模式，根據 skipFactor 決定這張要不要畫
            // 例如 skipFactor = 1: 0畫, 1丟, 2畫, 3丟...
            if (processedCount % (skipFactor + 1) != 0)
            {
                shouldRender = false;
            }
        }
        processedCount++;

        if (m_pRenderer && shouldRender)
        {
            VcaFrame emptyVca;
            m_pRenderer->RenderFrame(frame, emptyVca);
        }
        // 如果 shouldRender == false，我們就跳過了 RenderFrame，直接 Free
        // 這會節省大量的 GPU/CPU 時間，讓迴圈跑得飛快

        av_frame_free(&frame);

        // --- 睡眠時間計算 ---
        // 如果我們這張沒畫(Skipped)，處理時間極短，幾乎不需要 Sleep (為了趕進度)
        if (!shouldRender)
        {
            // Skip 掉的 Frame 不睡覺，全力衝刺
            continue;
        }

        auto afterRender = std::chrono::steady_clock::now();
        auto processingDuration = std::chrono::duration_cast<std::chrono::milliseconds>(afterRender - loopStart);
        int processingMs = static_cast<int>(processingDuration.count());

        size_t qSize = 0;
        {
            std::lock_guard<std::mutex> lock(m_queueMutex);
            qSize = m_frameQueue.size();
        }

        int actualSleepMs = delayMs - processingMs;

        // 既有的 Flow Control 保留
        if (qSize > 2000) actualSleepMs = 0;
        else if (qSize > 1000) actualSleepMs = static_cast<int>(actualSleepMs * 0.5);
        else if (qSize > 500) actualSleepMs = static_cast<int>(actualSleepMs * 0.9);

        if (actualSleepMs > 0) {
            std::this_thread::sleep_for(std::chrono::milliseconds(actualSleepMs));
        }
    }
    // DebugLog("[PlaybackPlayer] FlushReverseBuffer done.\n");
}

// Producer: 只負責讀取解碼後的 Frame 並放入 Queue
void PlaybackPlayer::DecodeLoop()
{
    DebugLog("[PlaybackPlayer] DecodeLoop (Producer) started.\n");
    int64_t lastInputPts = AV_NOPTS_VALUE;

    while (!m_stopFlag)
    {
        bool readSuccess = false;
        if (m_pDecoder) {
            readSuccess = m_pDecoder->ReadNextFrame();
        }

        if (m_pDecoder && readSuccess)
        {
            AVFrame* decodedFrame = m_pDecoder->GetYuvFrame();
            if (!decodedFrame) continue;

            // Deep Copy 是一定要的，因為要放入 Queue
            AVFrame* pMyFrame = av_frame_alloc();
            if (!pMyFrame) continue;

            pMyFrame->format = decodedFrame->format;
            pMyFrame->width = decodedFrame->width;
            pMyFrame->height = decodedFrame->height;
            pMyFrame->pts = decodedFrame->pts;
            pMyFrame->pkt_dts = decodedFrame->pkt_dts;
            pMyFrame->pict_type = decodedFrame->pict_type;

            if (av_frame_get_buffer(pMyFrame, 32) < 0) {
                av_frame_free(&pMyFrame);
                continue;
            }
            if (av_frame_copy(pMyFrame, decodedFrame) < 0) {
                av_frame_free(&pMyFrame);
                continue;
            }

            // --- Input Gap Detection ---
            // 檢查是否從來源就已經有斷層
            if (lastInputPts != AV_NOPTS_VALUE && pMyFrame->pts != AV_NOPTS_VALUE)
            {
                int64_t diff = pMyFrame->pts - lastInputPts;
                // 取絕對值因為不確定是正播還是逆播的 PTS 趨勢 (雖然 Bosch 通常遞增)
                if (diff < 0) diff = -diff;

                int64_t diffMs = av_rescale_q(diff, m_timeBase, { 1, 1000 });
                if (diffMs > 1000) // 超過 1 秒的斷層
                {
                    size_t currentQSize = 0;
                    {
                        std::lock_guard<std::mutex> lock(m_queueMutex);
                        currentQSize = m_frameQueue.size();
                    }
                    DebugLog("[PlaybackPlayer] INPUT GAP DETECTED: %lld ms. Queue Size: %d\n", diffMs, currentQSize);
                    std::cout << "[PlaybackPlayer] INPUT GAP DETECTED: " << diffMs << " ms. Queue Size: " << currentQSize << std::endl;
                }
            }
            lastInputPts = pMyFrame->pts;

            // Push to Queue
            {
                std::unique_lock<std::mutex> lock(m_queueMutex);
                // Flow Control: 如果 Queue 滿了，等待消費者消化
                if (m_frameQueue.size() >= MAX_QUEUE_SIZE)
                {
                    // DebugLog("[PlaybackPlayer] Queue Full (%d), Waiting...\n", m_frameQueue.size());
                    m_queueCV.wait(lock, [this] { return m_stopFlag || m_frameQueue.size() < MAX_QUEUE_SIZE; });
                }

                if (m_stopFlag) {
                    av_frame_free(&pMyFrame);
                    break;
                }

                m_frameQueue.push_back(pMyFrame);
            }
            m_queueCV.notify_one(); // 通知 Consumer
        }
        else
        {
            static int noDataCount = 0;
            noDataCount++;
            if (noDataCount % 100 == 0) {
                DebugLog("[PlaybackPlayer] No data / Read failed.\n");
            }
            // 不要睡太久，RTSP 需要持續讀取
            std::this_thread::sleep_for(std::chrono::milliseconds(5));
        }
    }
    DebugLog("[PlaybackPlayer] DecodeLoop finished.\n");
}

// Consumer: 負責邏輯判斷 (逆播/正播) 與 渲染
void PlaybackPlayer::RenderLoop()
{
    DebugLog("[PlaybackPlayer] RenderLoop (Consumer) started.\n");

    m_firstPts = AV_NOPTS_VALUE;
    m_startTime = std::chrono::steady_clock::now();
    int64_t lastFramePts = AV_NOPTS_VALUE;

    while (!m_stopFlag)
    {
        AVFrame* pMyFrame = nullptr;

        // Pop from Queue
        {
            std::unique_lock<std::mutex> lock(m_queueMutex);
            m_queueCV.wait(lock, [this] { return m_stopFlag || !m_frameQueue.empty(); });

            if (m_stopFlag && m_frameQueue.empty()) break;

            if (!m_frameQueue.empty()) {
                pMyFrame = m_frameQueue.front();
                m_frameQueue.pop_front();
            }
        }
        // Notify Producer (flow control)
        m_queueCV.notify_one();

        if (!pMyFrame) continue;

        // --- Frame Dropping Logic (Modified for Reverse Playback Issue) ---
        // 修正說明：
        // 在 "倒放" 時，FlushReverseBuffer 會阻塞 Consumer 導致 Queue 堆積。
        // 如果此時觸發 Frame Dropping，會導致大量歷史畫面被刪除，造成 "時間跳躍"。
        // 因此我們加入 currentSpeed 判斷，只有正向播放時才允許丟幀。

        static bool droppingFrames = false;
        size_t currentQSize = 0;
        {
            std::lock_guard<std::mutex> lock(m_queueMutex);
            currentQSize = m_frameQueue.size();
        }

        double currentSpeed = m_playbackSpeed.load();

        // [Fix Start] -----------------------------------------------------
        // 1. 只有在 "正播 (speed >= 0)" 且水位過高時，才啟用掉幀模式
        if (currentSpeed >= 0 && currentQSize > 2000) droppingFrames = true;

        // 2. 如果水位恢復正常，或者切換成 "逆播 (speed < 0)"，則停止掉幀
        //    (逆播時每一幀都很珍貴，必須保留)
        if (currentQSize < 1500 || currentSpeed < 0) droppingFrames = false;
        // [Fix End] -------------------------------------------------------

        if (droppingFrames)
        {
            av_frame_free(&pMyFrame);
            // 不 Sleep，全速消耗
            continue;
        }

        // --- 處理邏輯開始 ---
        // 注意：這裡重新取得一次 speed，雖然差異不大，但保持一致性
        double speed = currentSpeed;

        // 檢查 Renderer 存在
        if (!m_pRenderer) {
            av_frame_free(&pMyFrame);
            continue;
        }

        // --- 倒放邏輯 (Reverse) ---
        bool useLifoReverseBuffer = true;

        if (speed < 0 && useLifoReverseBuffer)
        {
            // I-Frame Detection
            bool isNewGop = (pMyFrame->pict_type == AV_PICTURE_TYPE_I);

            if (isNewGop && !m_reverseBuffer.empty())
            {
                DebugLog("[PlaybackPlayer] I-Frame detected: Flushing chunk.\n");
                FlushReverseBuffer();
                m_startTime = std::chrono::steady_clock::now();
            }
            else if (m_reverseBuffer.size() >= REVERSE_BUFFER_MAX_SIZE)
            {
                DebugLog("[PlaybackPlayer] Flushing due to Full Buffer.\n");
                FlushReverseBuffer();
                m_startTime = std::chrono::steady_clock::now();
            }

            m_reverseBuffer.push_back(pMyFrame);

            if (isNewGop)
                DebugLog("[PlaybackPlayer] Pushing I-Frame PTS: %lld\n", pMyFrame->pts);

            lastFramePts = pMyFrame->pts;
        }
        // --- 正向播放邏輯 (Forward) ---
        else
        {
            if (!m_reverseBuffer.empty())
            {
                for (auto* f : m_reverseBuffer) av_frame_free(&f);
                m_reverseBuffer.clear();
            }

            int64_t framePts = pMyFrame->pts;
            if (m_firstPts == AV_NOPTS_VALUE) {
                m_firstPts = framePts;
                m_startTime = std::chrono::steady_clock::now();
                DebugLog("[PlaybackPlayer] Forward Start PTS: %lld\n", m_firstPts);
            }

            int64_t ptsDiff = framePts - m_firstPts;
            int64_t ptsDiffMs = av_rescale_q(ptsDiff, m_timeBase, { 1, 1000 });
            double effectiveSpeed = (speed < 0) ? -speed : (speed == 0 ? 1.0 : speed);
            int64_t targetTimeMs = static_cast<int64_t>(ptsDiffMs / effectiveSpeed);

            auto elapsedMs = std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now() - m_startTime).count();
            int64_t waitTime = targetTimeMs - elapsedMs;

            if (waitTime > 2000) {
                DebugLog("[PlaybackPlayer] PTS jump detected. Resetting sync.\n");
                m_firstPts = framePts;
                m_startTime = std::chrono::steady_clock::now();
                waitTime = 0;
            }
            else if (waitTime > 5) {
                // Adaptive Flow Control: If Queue is building up, sleep less!
                size_t qSize = 0;
                {
                    std::lock_guard<std::mutex> lock(m_queueMutex);
                    qSize = m_frameQueue.size();
                }

                if (qSize > 500) {
                    // Queue dangerously full, don't sleep (Catch up mode)
                }
                else if (qSize > 100) {
                    // Queue growing, reduce sleep
                    std::this_thread::sleep_for(std::chrono::milliseconds(waitTime / 2));
                }
                else {
                    std::this_thread::sleep_for(std::chrono::milliseconds(waitTime));
                }
            }

            VcaFrame emptyVca;
            m_pRenderer->RenderFrame(pMyFrame, emptyVca);
            av_frame_free(&pMyFrame);

            lastFramePts = framePts;
        }
    }
    DebugLog("[PlaybackPlayer] RenderLoop finished.\n");
}