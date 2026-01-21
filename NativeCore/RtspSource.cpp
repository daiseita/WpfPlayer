// RtspSource.cpp
#include "pch.h"
#include "RtspSource.h"

// Timeout logic
static int64_t lastReadTime = 0;
static int interrupt_cb(void* ctx)
{
    // check timeout... (simplified for now, just return 0 to continue)
    // To truly use interrupt_cb, we need to update lastReadTime during reads and check it here vs current time.
    // For now, reliance on stimeout is safer if interrupt logic is complex.
    // But av_read_frame might need it.
    // Let's stick to stimeout which is already present.
    // However, the user says it stalls.
    // Let's focus on the SLEEP in DecodeLoop first.
    return 0;
}

RtspSource::RtspSource() : m_pFormatCtx(nullptr), m_videoStreamIndex(-1) {}
RtspSource::~RtspSource() { Close(); }

bool RtspSource::Open(const std::string& url)
{    

    AVDictionary* opts = nullptr;
    // --- 【關鍵修改】設定低延遲參數 ---
    // 1. 設定 RTSP 傳輸協議為 TCP (通常比 UDP 更穩定，在某些網路上延遲更低)
    av_dict_set(&opts, "rtsp_transport", "tcp", 0);
    // 2. 設定超時時間 (例如 2 秒)，避免程式卡在連線階段
    av_dict_set(&opts, "stimeout", "2000000", 0);
    // 3. 設定最大延遲 (單位：微秒)，強制 avformat 不要緩衝過多數據
    av_dict_set(&opts, "max_delay", "500000", 0);
    // 4. 設定 `fflags` 為 nobuffer，進一步減少輸入緩衝
    av_dict_set(&opts, "fflags", "nobuffer", 0);
    // --- 設定結束 ---

    // 在 avformat_open_input 中傳入我們設定好的參數
    if (avformat_open_input(&m_pFormatCtx, url.c_str(), nullptr, &opts) != 0) {
        av_dict_free(&opts); // 即使失敗也要釋放
        return false;
    }
    av_dict_free(&opts); // 成功後也要釋放

    if (avformat_find_stream_info(m_pFormatCtx, nullptr) < 0) return false;

    for (unsigned int i = 0; i < m_pFormatCtx->nb_streams; i++) {
        if (m_pFormatCtx->streams[i]->codecpar->codec_type == AVMEDIA_TYPE_VIDEO) {
            m_videoStreamIndex = i;
            break;
        }
    }
    return m_videoStreamIndex != -1;
}

void RtspSource::Close()
{
    if (m_pFormatCtx) {
        avformat_close_input(&m_pFormatCtx);
        m_pFormatCtx = nullptr;
    }
    
}

bool RtspSource::GetNextPacket(AVPacket* packet)
{
    if (!m_pFormatCtx) return false;

    // 不斷讀取，直到找到屬於視訊流的封包
    while (av_read_frame(m_pFormatCtx, packet) >= 0) {
        if (packet->stream_index == m_videoStreamIndex) {
            return true;
        }
        av_packet_unref(packet); // 如果不是視訊包，就丟棄
    }
    return false;
}

AVCodecParameters* RtspSource::GetCodecParameters()
{
    if (m_pFormatCtx && m_videoStreamIndex != -1) {
        return m_pFormatCtx->streams[m_videoStreamIndex]->codecpar;
    }
    return nullptr;
}

AVRational RtspSource::GetTimeBase()
{
    if (m_pFormatCtx && m_videoStreamIndex != -1) {
        return m_pFormatCtx->streams[m_videoStreamIndex]->time_base;
    }
    return AVRational{ 0, 1 }; // 回傳無效的 time_base
}