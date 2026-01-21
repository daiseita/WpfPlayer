// RtspSource.h
#pragma once
#include "IStreamSource.h"

class RtspSource : public IStreamSource
{
public:
    RtspSource();
    virtual ~RtspSource() override;

    AVRational GetTimeBase() override; // <--- ·s¼W

    bool Open(const std::string& url) override;
    void Close() override;
    bool GetNextPacket(AVPacket* packet) override;
    AVCodecParameters* GetCodecParameters() override;

private:
    AVFormatContext* m_pFormatCtx;
    int m_videoStreamIndex;
};