// SocketSource.h
#pragma once
#include "IStreamSource.h"
#include <vector>
#include <mutex>
#include <queue> // <--- 1. 引入 queue
// 定義一個結構來管理接收到的原始資料塊
struct RawDataBlock {
    std::vector<uint8_t> data;
    size_t offset = 0; // 記錄這塊資料讀到哪裡了
};
class SocketSource : public IStreamSource
{
public:
    SocketSource();
    virtual ~SocketSource() override;
    AVRational GetTimeBase() override; // <--- 新增

    // IStreamSource 介面實作
    bool Open(const std::string& sourcePath) override;
    void Close() override;
    bool GetNextPacket(AVPacket* packet) override;
    AVCodecParameters* GetCodecParameters() override;

    // 供外部餵入數據的公開方法
    void FeedData(const char* buffer, int size);

private:
    AVCodecParameters* m_pCodecPar;
    //std::vector<uint8_t> m_buffer; // 內部緩衝區，儲存收到的數據
    std::mutex m_mutex; // 用於保護緩衝區的互斥鎖
    // 新的: 使用 Queue 來管理，避免記憶體搬移
    std::queue<RawDataBlock> m_inputQueue;
    // 新增 FFmpeg Parser 相關成員 ---
    AVCodecContext* m_pParserCodecCtx; // Parser 需要的 Context
    AVCodecParserContext* m_pParser;   // Parser 本體
};