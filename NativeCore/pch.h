// pch.h: 此為先行編譯的標頭檔。
// 以下所列檔案只會編譯一次，可改善之後組建的組建效能。
// 這也會影響 IntelliSense 效能，包括程式碼完成以及許多程式碼瀏覽功能。
// 但此處所列的檔案，如果其中任一在組建之間進行了更新，即會重新編譯所有檔案。
// 請勿於此處新增會經常更新的檔案，如此將會對於效能優勢產生負面的影響。

// pch.h

#ifndef PCH_H
#define PCH_H
// 引入 Windows.h 以使用 OutputDebugStringA
#include <Windows.h>
#include <string>
#include <cstdarg> // 為了處理可變參數 ...
// 【新增】我們的偵錯日誌幫助函式
inline void DebugLog(const char* format, ...)
{
    char buffer[1024]; // 建立一個緩衝區來格式化字串
    va_list args;
    va_start(args, format);
    // 使用 vsnprintf 安全地格式化字串
    vsnprintf(buffer, sizeof(buffer), format, args);
    va_end(args);

    // 透過 Windows API 將格式化後的字串送到偵錯輸出
    OutputDebugStringA(buffer);
}

// C++ 標準函式庫
#include <memory>
#include <iostream>
#include <thread>
#include <atomic>
#include <vector> // 建議加入，方便未來使用

// DirectX 相關標頭檔與函式庫
#include <d3d11.h>
#include <d3d9.h>
#include <dxgi.h>
#include <d2d1_1.h> // <--- 新增 Direct2D 標頭檔
#include <dwrite.h> // <--- 新增 DirectWrite 標頭檔
#include <d3dcompiler.h>
#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "d3d9.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d2d1.lib") // <--- 新增 Direct2D 函式庫
#pragma comment(lib, "dwrite.lib") // <--- 新增 DirectWrite 函式庫
#pragma comment(lib, "d3dcompiler.lib")

// FFmpeg 相關標頭檔
extern "C" {
#include <libavformat/avformat.h>
#include <libavcodec/avcodec.h>
#include <libswscale/swscale.h>
#include <libavutil/imgutils.h>
#include <libavutil/hwcontext_d3d11va.h>
}

#endif //PCH_H