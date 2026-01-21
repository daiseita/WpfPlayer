// dll_exports.cpp
#include "pch.h"
#include "VideoManager.h"
#include "ChannelPlayer.h"
#include "PlaybackPlayer.h"
#include "VcaStreamReader.h"
#define EXPORT extern "C" __declspec(dllexport)
#include "VcaData.h" // 確保引入 VcaBox 的定義
// --- Manager 生命週期 ---
EXPORT bool InitializeManager()
{
    return VideoManager::GetInstance().Initialize();
}

EXPORT void CleanupManager()
{
    VideoManager::GetInstance().Cleanup();
}

// --- ChannelPlayer 生命週期與控制 ---
EXPORT void* CreateChannelPlayer()
{
    try {
        return new ChannelPlayer();
    }
    catch (const std::bad_alloc&) {
        return nullptr;
    }
}

EXPORT void DestroyChannelPlayer(void* player)
{
    if (!player) return;
    delete static_cast<ChannelPlayer*>(player);
}

EXPORT bool Play(void* player, const char* url)
{
    if (!player || !url) return false;
    return static_cast<ChannelPlayer*>(player)->Play(url);
}

EXPORT void Close(void* player)
{
    if (!player) return;
    static_cast<ChannelPlayer*>(player)->Close();
}

EXPORT void* GetSharedSurface(void* player)
{
    if (!player) return nullptr;
    return static_cast<ChannelPlayer*>(player)->GetSharedSurface();
}

EXPORT bool PlaySocket(void* player, int videoWidth, int videoHeight, int fps)
{
    if (!player) return false;
    return static_cast<ChannelPlayer*>(player)->PlaySocket(videoWidth, videoHeight, fps);
}

EXPORT void FeedData(void* player, const char* buffer, int size)
{
    if (!player) return;
    static_cast<ChannelPlayer*>(player)->FeedData(buffer, size);
}

// --- PlaybackPlayer 生命週期與控制 ---
EXPORT void* CreatePlaybackPlayer()
{
    try {
        return new PlaybackPlayer();
    }
    catch (const std::bad_alloc&) {
        return nullptr;
    }
}

EXPORT void DestroyPlaybackPlayer(void* player)
{
    if (!player) return;
    delete static_cast<PlaybackPlayer*>(player);
}

EXPORT bool PlaybackPlay(void* player, const char* url, double speed)
{
    if (!player || !url) return false;
    return static_cast<PlaybackPlayer*>(player)->Play(url, speed);
}

EXPORT void PlaybackClose(void* player)
{
    if (!player) return;
    static_cast<PlaybackPlayer*>(player)->Close();
}

EXPORT void PlaybackSetSpeed(void* player, double speed)
{
    if (!player) return;
    static_cast<PlaybackPlayer*>(player)->SetSpeed(speed);
}

EXPORT void* GetPlaybackSharedSurface(void* player)
{
    if (!player) return nullptr;
    return static_cast<PlaybackPlayer*>(player)->GetSharedSurface();
}

EXPORT int GetPlaybackVideoWidth(void* player)
{
    if (!player) return 0;
    return static_cast<PlaybackPlayer*>(player)->GetVideoWidth();
}

EXPORT int GetPlaybackVideoHeight(void* player)
{
    if (!player) return 0;
    return static_cast<PlaybackPlayer*>(player)->GetVideoHeight();
}


// --- VCA Reader 生命週期 ---
EXPORT void* CreateVcaReader(VCA_DATA_CALLBACK callback, void* user_data)
{
    return new VcaStreamReader(callback, user_data);
}

EXPORT void DestroyVcaReader(void* reader)
{
    if (reader) delete static_cast<VcaStreamReader*>(reader);
}

EXPORT void StartVcaReader(void* reader, const char* url)
{
    if (reader) static_cast<VcaStreamReader*>(reader)->Start(url);
}

EXPORT void StopVcaReader(void* reader)
{
    if (reader) static_cast<VcaStreamReader*>(reader)->Stop();
}
// 解析度
EXPORT int GetVideoWidth(void* player)
{
    if (!player) return 0;
    return static_cast<ChannelPlayer*>(player)->GetVideoWidth();
}

EXPORT int GetVideoHeight(void* player)
{
    if (!player) return 0;
    return static_cast<ChannelPlayer*>(player)->GetVideoHeight();
}