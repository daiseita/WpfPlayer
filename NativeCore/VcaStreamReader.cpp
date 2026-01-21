// VcaStreamReader.cpp
#include "pch.h"
#include "VcaStreamReader.h"

VcaStreamReader::VcaStreamReader(VCA_DATA_CALLBACK callback, void* user_data)
    : m_callback(callback), m_userData(user_data), m_stopFlag(false)
{
}

VcaStreamReader::~VcaStreamReader()
{
    Stop();
}

void VcaStreamReader::Start(const std::string& url)
{
    m_url = url;
    m_stopFlag = false;
    m_thread = std::thread(&VcaStreamReader::Run, this);
}

void VcaStreamReader::Stop()
{
    m_stopFlag = true;
    if (m_thread.joinable())
    {
        m_thread.join();
    }
}

void VcaStreamReader::Run()
{
    DebugLog("[VcaStreamReader] Thread started for URL: %s\n", m_url.c_str());

    AVFormatContext* pFormatCtx = nullptr;
    AVDictionary* opts = nullptr;
    av_dict_set(&opts, "rtsp_transport", "tcp", 0);
    av_dict_set(&opts, "stimeout", "5000000", 0);

    if (avformat_open_input(&pFormatCtx, m_url.c_str(), nullptr, &opts) != 0) {
        DebugLog("[VcaStreamReader] ERROR: Could not open VCA stream.\n");
        av_dict_free(&opts);
        return;
    }
    av_dict_free(&opts);

    if (avformat_find_stream_info(pFormatCtx, nullptr) < 0) {
        DebugLog("[VcaStreamReader] ERROR: Could not find stream info.\n");
        avformat_close_input(&pFormatCtx);
        return;
    }

    int vca_stream_index = -1;
    for (unsigned int i = 0; i < pFormatCtx->nb_streams; i++) {
        // 尋找 metadata 串流 (stream index 1, 且類型為 data)
        if (i == 1 && pFormatCtx->streams[i]->codecpar->codec_type == AVMEDIA_TYPE_DATA) {
            vca_stream_index = i;
            break;
        }
    }

    if (vca_stream_index == -1) {
        DebugLog("[VcaStreamReader] ERROR: VCA data stream (index 1) not found.\n");
        avformat_close_input(&pFormatCtx);
        return;
    }

    DebugLog("[VcaStreamReader] VCA stream found. Start reading packets...\n");

    AVPacket* packet = av_packet_alloc();
    while (!m_stopFlag && av_read_frame(pFormatCtx, packet) >= 0)
    {
        if (packet->stream_index == vca_stream_index)
        {
            // 讀到 VCA 數據，透過回呼函式傳出去
            if (m_callback)
            {
                m_callback(packet->data, packet->size, m_userData);
            }
        }
        av_packet_unref(packet);
    }

    av_packet_free(&packet);
    avformat_close_input(&pFormatCtx);
    DebugLog("[VcaStreamReader] Thread finished.\n");
}