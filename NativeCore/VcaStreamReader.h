// VcaStreamReader.h
#pragma once

#include <string>
#include <thread>
#include <atomic>

// C-Style 的回呼函式指標定義
// 當 C++ 讀到數據時，會呼叫這個函式指標，將數據傳回 C++/CLI 層
// __stdcall 是確保呼叫約定 (Calling Convention) 正確的關鍵字
typedef void(__stdcall* VCA_DATA_CALLBACK)(const uint8_t* data, int size, void* user_data);

class VcaStreamReader
{
public:
    VcaStreamReader(VCA_DATA_CALLBACK callback, void* user_data);
    ~VcaStreamReader();

    void Start(const std::string& url);
    void Stop();

private:
    void Run(); // 執行緒進入點

    std::thread m_thread;
    std::atomic<bool> m_stopFlag;

    VCA_DATA_CALLBACK m_callback;
    void* m_userData; // 用於傳遞 C# 物件的指標
    std::string m_url;
};