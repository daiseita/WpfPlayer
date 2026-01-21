// StreamDecoder.h
#pragma once
#include "IStreamSource.h"

class StreamDecoder
{
public:
    StreamDecoder();
    ~StreamDecoder();

    // Initialize 現在接收一個 IStreamSource
    bool Initialize(std::unique_ptr<IStreamSource> source, const std::string& sourcePath);
    bool OpenStream(const std::string& url);
    bool ReadNextFrame();
    void Cleanup();

    
    int GetVideoWidth() const { return m_pCodecCtx ? m_pCodecCtx->width : 0; }
    int GetVideoHeight() const { return m_pCodecCtx ? m_pCodecCtx->height : 0; }
    AVFrame* GetYuvFrame() const { return m_pFrame; }
    AVRational GetTimeBase() { // <--- 新增
        return m_pSource ? m_pSource->GetTimeBase() : AVRational{ 0, 1 };
    }
private:
    std::unique_ptr<IStreamSource> m_pSource; // 持有資料來源
    AVCodecContext* m_pCodecCtx;
    const AVCodec* m_pCodec;
    AVPacket* m_pPacket;
    AVFrame* m_pFrame;

};