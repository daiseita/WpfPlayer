// IStreamSource.h
#pragma once

#include <string>

// 前向聲明
struct AVPacket;

// 串流來源的抽象基底類別 (介面)
class IStreamSource
{
public:
    virtual ~IStreamSource() = default;

    // 開啟來源 (例如連線到 RTSP 或準備接收 Socket)
    virtual bool Open(const std::string& sourcePath) = 0;

    // 關閉來源
    virtual void Close() = 0;

    // 取得下一個解碼前的資料包
    virtual bool GetNextPacket(AVPacket* packet) = 0;

    // 取得 Codec 參數，供解碼器初始化
    virtual AVCodecParameters* GetCodecParameters() = 0;
    
    virtual AVRational GetTimeBase() = 0; // <--- 新增
};