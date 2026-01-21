// StreamDecoder.cpp
#include "pch.h"
#include "StreamDecoder.h"

StreamDecoder::StreamDecoder() :
    m_pCodecCtx(nullptr), m_pCodec(nullptr),
    m_pPacket(nullptr), m_pFrame(nullptr)
{
}

StreamDecoder::~StreamDecoder()
{
    Cleanup();
}

bool StreamDecoder::Initialize(std::unique_ptr<IStreamSource> source, const std::string& sourcePath)
{
    // 【新增日誌】檢查傳入的 source 是否有效
    DebugLog("[Pointer Check] On entry, source pointer is: %p\n", source.get());
    // 【關鍵】將傳入的 source 物件的所有權，轉移給成員變數 m_pSource
    m_pSource = std::move(source);
    // 【新增日誌】檢查賦值後的 m_pSource 是否有效
    DebugLog("[Pointer Check] After move, m_pSource pointer is: %p\n", m_pSource.get());
    // 檢查 m_pSource 是否有效，並打開來源
    if (!m_pSource || !m_pSource->Open(sourcePath)) {
        return false;
    }

    // 從 m_pSource 獲取解碼器參數
    AVCodecParameters* pCodecPar = m_pSource->GetCodecParameters();
    if (!pCodecPar) {
        return false;
    }

    // 後續的解碼器初始化邏輯...
    m_pCodec = avcodec_find_decoder(pCodecPar->codec_id);
    if (!m_pCodec) return false;

    m_pCodecCtx = avcodec_alloc_context3(m_pCodec);
    if (!m_pCodecCtx) return false; // 增加檢查

    if (avcodec_parameters_to_context(m_pCodecCtx, pCodecPar) < 0) return false;
    if (avcodec_open2(m_pCodecCtx, m_pCodec, nullptr) < 0) return false;

    m_pPacket = av_packet_alloc();
    m_pFrame = av_frame_alloc();
    return true;
}




bool StreamDecoder::ReadNextFrame()
{
    // 現在是向 IStreamSource 要封包，而不是自己讀取
    if (m_pSource && m_pSource->GetNextPacket(m_pPacket))
    {
        if (avcodec_send_packet(m_pCodecCtx, m_pPacket) < 0) {
            av_packet_unref(m_pPacket);
            return false;
        }
        av_packet_unref(m_pPacket); // send packet 後就可以 unref

        int ret = avcodec_receive_frame(m_pCodecCtx, m_pFrame);
        return ret == 0;
    }
    return false;
}

void StreamDecoder::Cleanup()
{
    if (m_pSource) m_pSource->Close();
    if (m_pCodecCtx) avcodec_free_context(&m_pCodecCtx);
    
    if (m_pPacket) av_packet_free(&m_pPacket);
    if (m_pFrame) av_frame_free(&m_pFrame);    
    
}