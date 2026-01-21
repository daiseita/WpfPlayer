// SocketSource.cpp
#include "pch.h"
#include "SocketSource.h"

// 輔助函式：在緩衝區中尋找 H264/H265 的起始碼
const uint8_t* find_start_code(const uint8_t* p, const uint8_t* end) {
    while (p < end - 3) {
        if (p[0] == 0 && p[1] == 0 && (p[2] == 1 || (p[2] == 0 && p[3] == 1))) {
            return p;
        }
        p++;
    }
    return end;
}

SocketSource::SocketSource() : m_pCodecPar(avcodec_parameters_alloc())
{
    // 預先設定 Codec 參數，因為裸流沒有這些資訊
    // 這裡我們假設是 H264，如果需要支援 H265，需要傳入參數來決定
    m_pCodecPar->codec_type = AVMEDIA_TYPE_VIDEO;
    m_pCodecPar->codec_id = AV_CODEC_ID_H264;

    // 【新增】初始化 Parser
    // 這裡分配一個空的 CodecContext 只是為了給 Parser 用
    m_pParserCodecCtx = avcodec_alloc_context3(NULL);
    m_pParser = av_parser_init(AV_CODEC_ID_H264);
    if (!m_pParser) {
        DebugLog("[SocketSource] Error: Failed to init AVCodecParserContext.\n");
    }
}

SocketSource::~SocketSource()
{
    Close();
    // 【新增】釋放 Parser 資源
    if (m_pParser) av_parser_close(m_pParser);
    if (m_pParserCodecCtx) avcodec_free_context(&m_pParserCodecCtx);

    avcodec_parameters_free(&m_pCodecPar);
}

bool SocketSource::Open(const std::string& sourcePath) { return true; } // 不需要做任何事
void SocketSource::Close() {}

AVRational SocketSource::GetTimeBase()
{
    // Socket 裸流沒有 time_base，我們回傳一個預設值，表示我們需要手動計算
    return AVRational{ 0, 1 };
}

void SocketSource::FeedData(const char* buffer, int size)
{
    std::lock_guard<std::mutex> lock(m_mutex);
    if (size <= 0) return;

    // 建立一個新的資料塊並放入佇列
    // 這比 vector::insert 快，因為不需要搬移舊資料
    RawDataBlock block;
    block.data.assign(buffer, buffer + size); // 複製這次收到的資料
    block.offset = 0;

    m_inputQueue.push(std::move(block));
}

AVCodecParameters* SocketSource::GetCodecParameters()
{
    return m_pCodecPar;
}

bool SocketSource::GetNextPacket(AVPacket* packet)
{
    std::lock_guard<std::mutex> lock(m_mutex);

    if (!m_pParser || !m_pParserCodecCtx) return false;

    uint8_t* parsed_out_data = nullptr;
    int parsed_out_size = 0;
    int len = 0;

    // 迴圈嘗試解析，直到 Queue 空了或者 Parser 吐出一個完整的封包
    while (true)
    {
        // 1. 準備要餵給 Parser 的資料
        uint8_t* in_data = nullptr;
        int in_size = 0;

        if (!m_inputQueue.empty()) {
            RawDataBlock& currentBlock = m_inputQueue.front();
            in_data = currentBlock.data.data() + currentBlock.offset;
            in_size = (int)(currentBlock.data.size() - currentBlock.offset);
        }
        else {
            // 如果 Queue 空了，我們就回傳 false，等待下次 FeedData
            // 注意：如果 Parser 內部還有緩存，我們還是應該繼續 parse (in_size=0)，
            // 但為了簡化邏輯，且這不是檔案結尾，我們先暫停。
            return false;
        }

        // 2. 呼叫 FFmpeg Parser
        // 參數說明: (Parser, Context, [輸出指標], [輸出大小], [輸入資料], [輸入大小], PTS...)
        // 回傳值 len 是 Parser 「吃掉」了多少輸入資料
        len = av_parser_parse2(m_pParser, m_pParserCodecCtx,
            &parsed_out_data, &parsed_out_size,
            in_data, in_size,
            AV_NOPTS_VALUE, AV_NOPTS_VALUE, 0);

        // 3. 更新 Queue 的讀取進度
        if (!m_inputQueue.empty()) {
            RawDataBlock& currentBlock = m_inputQueue.front();
            currentBlock.offset += len;

            // 如果這塊資料已經全部被 Parser 吃完了，就從 Queue 移除
            if (currentBlock.offset >= currentBlock.data.size()) {
                m_inputQueue.pop();
            }
        }

        // 4. 檢查 Parser 是否吐出了完整的封包
        if (parsed_out_size > 0) {
            // 成功！Parser 已經把破碎的 NAL Unit 拼湊好了
            // 分配 AVPacket 並複製資料
            if (av_new_packet(packet, parsed_out_size) < 0) {
                return false;
            }
            memcpy(packet->data, parsed_out_data, parsed_out_size);

            // 這裡不需要手動搬移 vector，效能大幅提升！
            return true;
        }

        // 如果 parsed_out_size == 0，代表資料還不夠拼成一個 Frame，
        // 迴圈會繼續跑，拿 Queue 裡的下一個 Block 繼續餵。
    }
}