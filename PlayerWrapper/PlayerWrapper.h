// PlayerWrapper.h

#pragma once

#include "ManagedVcaReceiver.h"
#include <vector> // 為了 std::vector
#include <msclr/marshal_cppstd.h>
#include "ChannelPlayer.h"
#include "PlaybackPlayer.h"
#include "VcaData.h"


#define IServiceProvider ComIServiceProvider // 解決 COM 與 .NET 的名稱衝突
using namespace System;
using namespace System::Collections::Generic; // 為了使用 List<>
using namespace System::Diagnostics;
using namespace System::Runtime::InteropServices;

// --- 3. C# 可見的 VCA 資料結構 ---
public ref class VcaPointWrapper {
public:
    int X, Y;
};

public ref class VcaBoxWrapper {
public:
    int X, Y, Width, Height;
};

public ref class VcaPolylineWrapper {
public:
    VcaPolylineWrapper() { Points = gcnew List<VcaPointWrapper^>(); }
    List<VcaPointWrapper^>^ Points;
};

public ref class VcaTextWrapper {
public:
    String^ Text;
    VcaPointWrapper^ Position;
    float FontSize;
};

public ref class VcaFrameWrapper {
public:
    VcaFrameWrapper() {
        ObjectContours = gcnew List<VcaPolylineWrapper^>();
        ObjectTrails = gcnew List<VcaPolylineWrapper^>();
        Texts = gcnew List<VcaTextWrapper^>();
    }
    List<VcaPolylineWrapper^>^ ObjectContours;
    List<VcaPolylineWrapper^>^ ObjectTrails;
    List<VcaTextWrapper^>^ Texts;
};

// 宣告我們要從 NativeCore.dll 匯入的【新版】C 語言函式
namespace Native
{
    extern "C" __declspec(dllimport) bool InitializeManager();
    extern "C" __declspec(dllimport) void CleanupManager();
    extern "C" __declspec(dllimport) void* CreateChannelPlayer();
    extern "C" __declspec(dllimport) void DestroyChannelPlayer(void* player);
    extern "C" __declspec(dllimport) int GetVideoWidth(void* player);
    extern "C" __declspec(dllimport) int GetVideoHeight(void* player);
    extern "C" __declspec(dllimport) void FeedData(void* player, const char* buffer, int size);
    
    // PlaybackPlayer Imports
    extern "C" __declspec(dllimport) void* CreatePlaybackPlayer();
    extern "C" __declspec(dllimport) void DestroyPlaybackPlayer(void* player);
    extern "C" __declspec(dllimport) bool PlaybackPlay(void* player, const char* url, double speed);
    extern "C" __declspec(dllimport) void PlaybackClose(void* player);
    extern "C" __declspec(dllimport) void PlaybackSetSpeed(void* player, double speed);
    extern "C" __declspec(dllimport) void* GetPlaybackSharedSurface(void* player);
    extern "C" __declspec(dllimport) int GetPlaybackVideoWidth(void* player);
    extern "C" __declspec(dllimport) int GetPlaybackVideoHeight(void* player);
}


// --- 5. ManagedPlayer 類別 ---
public ref class ManagedPlayer : public IDisposable
{
public:
    static bool InitializeManager() {
        Debug::WriteLine("[PlayerWrapper] Initializing Native Manager...");
        return Native::InitializeManager();
    }
    static void CleanupManager() {
        Debug::WriteLine("[PlayerWrapper] Cleaning up Native Manager...");
        Native::CleanupManager();
    }

    ManagedPlayer() {
        m_pNativeEngine = Native::CreateChannelPlayer();
        Debug::WriteLine(String::Format("[PlayerWrapper] ChannelPlayer created. Pointer: {0:X}", IntPtr(m_pNativeEngine).ToInt64()));
        if (m_pNativeEngine == nullptr) {
            throw gcnew Exception("Failed to create native channel player.");
        }
    }

    ~ManagedPlayer() { Cleanup(); }
    !ManagedPlayer() { Cleanup(); }

    bool Play(String^ url) {
        if (m_pNativeEngine == nullptr) return false;
        msclr::interop::marshal_context context;
        std::string standardUrl = context.marshal_as<std::string>(url);
        Debug::WriteLine(String::Format("[PlayerWrapper] Calling Play with URL: {0}", url));
        return static_cast<ChannelPlayer*>(m_pNativeEngine)->Play(standardUrl);
    }

    bool PlaySocket(int videoWidth, int videoHeight, int fps) {
        if (m_pNativeEngine == nullptr) return false;
        return static_cast<ChannelPlayer*>(m_pNativeEngine)->PlaySocket(videoWidth, videoHeight, fps);
    }

    void Close() {
        if (m_pNativeEngine == nullptr) return;
        Debug::WriteLine("[PlayerWrapper] Calling Close...");
        static_cast<ChannelPlayer*>(m_pNativeEngine)->Close();
    }

    // 將 C# 的 VCA 物件封送到 C++
    void FeedVcaFrame(VcaFrameWrapper^ frame)
    {
        if (m_pNativeEngine == nullptr) return;

        // 建立一個 C++ 原生的 VcaFrame 物件
        VcaFrame nativeFrame;
        msclr::interop::marshal_context context;

        if (frame != nullptr) {
            // 轉換 Contours
            for each (VcaPolylineWrapper ^ managedContour in frame->ObjectContours) {
                VcaPolyline nativeContour;
                for each (VcaPointWrapper ^ managedPoint in managedContour->Points)
                    nativeContour.Points.push_back({ managedPoint->X, managedPoint->Y });
                nativeFrame.ObjectContours.push_back(nativeContour);
            }
            // 轉換 Trails
            for each (VcaPolylineWrapper ^ managedTrail in frame->ObjectTrails) {
                VcaPolyline nativeTrail;
                for each (VcaPointWrapper ^ managedPoint in managedTrail->Points)
                    nativeTrail.Points.push_back({ managedPoint->X, managedPoint->Y });
                nativeFrame.ObjectTrails.push_back(nativeTrail);
            }
            // 轉換 Texts
            for each (VcaTextWrapper ^ managedText in frame->Texts) {
                nativeFrame.Texts.push_back({
                    context.marshal_as<std::wstring>(managedText->Text),
                    { managedText->Position->X, managedText->Position->Y },
                    managedText->FontSize
                    });
            }
        }

        // 直接呼叫 C++ 類別的成員方法來傳遞 VCA 數據
        static_cast<ChannelPlayer*>(m_pNativeEngine)->FeedVcaData(nativeFrame);
    }

    IntPtr GetSharedSurface() {
        if (m_pNativeEngine == nullptr) return IntPtr::Zero;
        return IntPtr(static_cast<ChannelPlayer*>(m_pNativeEngine)->GetSharedSurface());
    }

    System::ValueTuple<int, int> GetVideoResolution()
    {
        if (m_pNativeEngine == nullptr)
        {
            // 如果引擎不存在，回傳一個 0x0 的元組
            return System::ValueTuple<int, int>(0, 0);
        }

        // 呼叫 C++ 核心的函式
        int width = Native::GetVideoWidth(m_pNativeEngine);
        int height = Native::GetVideoHeight(m_pNativeEngine);

        // 建立並回傳一個 ValueTuple
        return System::ValueTuple<int, int>(width, height);
    }

    // 【新增】C# 呼叫的 FeedData 方法
    void FeedData(array<Byte>^ buffer)
    {
        if (m_pNativeEngine == nullptr) return;

        // 將 .NET byte[] 釘選 (pin) 在記憶體中，以取得其原始指標
        pin_ptr<Byte> pPinnedData = &buffer[0];

        // 呼叫 C++ 核心函式
        Native::FeedData(m_pNativeEngine, (const char*)pPinnedData, buffer->Length);
    }

private:
    void Cleanup() {
        if (m_pNativeEngine != nullptr) {
            Debug::WriteLine(String::Format("[PlayerWrapper] Destroying ChannelPlayer. Pointer: {0:X}", IntPtr(m_pNativeEngine).ToInt64()));
            Native::DestroyChannelPlayer(m_pNativeEngine);
            m_pNativeEngine = nullptr;
        }
    }
    void* m_pNativeEngine;
};

// --- 6. ManagedPlaybackPlayer 類別 ---
public ref class ManagedPlaybackPlayer : public IDisposable
{
public:
    ManagedPlaybackPlayer()
    {
        m_pNativeEngine = Native::CreatePlaybackPlayer();
        if (m_pNativeEngine == nullptr)
        {
            throw gcnew Exception("Failed to create native playback player.");
        }
    }

    ~ManagedPlaybackPlayer() { Cleanup(); }
    !ManagedPlaybackPlayer() { Cleanup(); }

    bool Play(String^ url, double speed)
    {
        if (m_pNativeEngine == nullptr) return false;
        msclr::interop::marshal_context context;
        std::string standardUrl = context.marshal_as<std::string>(url);
        
        // 直接呼叫 C-export 或是 cast 都可以，這裡跟隨 ManagedPlayer 模式，嘗試用 cast (若失敗則改 C-export)
        // 但為了保險，且 dll_exports 已經定義了 PlaybackPlay，我們優先用 C-export 介面，
        // 這樣就不依賴 PlaybackPlayer 是否完整 export class
        return Native::PlaybackPlay(m_pNativeEngine, standardUrl.c_str(), speed);
    }
    
    void SetSpeed(double speed)
    {
        if (m_pNativeEngine == nullptr) return;
        Native::PlaybackSetSpeed(m_pNativeEngine, speed);
    }

    void Close()
    {
        if (m_pNativeEngine == nullptr) return;
        Native::PlaybackClose(m_pNativeEngine);
    }

    IntPtr GetSharedSurface()
    {
        if (m_pNativeEngine == nullptr) return IntPtr::Zero;
        return IntPtr(Native::GetPlaybackSharedSurface(m_pNativeEngine));
    }

    System::ValueTuple<int, int> GetVideoResolution()
    {
        if (m_pNativeEngine == nullptr) return System::ValueTuple<int, int>(0, 0);
        int w = Native::GetPlaybackVideoWidth(m_pNativeEngine);
        int h = Native::GetPlaybackVideoHeight(m_pNativeEngine);
        return System::ValueTuple<int, int>(w, h);
    }

private:
    void Cleanup()
    {
        if (m_pNativeEngine != nullptr)
        {
             Native::DestroyPlaybackPlayer(m_pNativeEngine);
             m_pNativeEngine = nullptr;
        }
    }
    void* m_pNativeEngine;
};

