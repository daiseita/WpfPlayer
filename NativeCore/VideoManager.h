// VideoManager.h
#pragma once
#include <mutex> // <--- 引入 mutex 標頭檔
class VideoManager
{
public:
    // 獲取單例實例的靜態方法
    static VideoManager& GetInstance();

    // 初始化所有 D3D 資源
    bool Initialize();
    // 清理所有 D3D 資源
    void Cleanup();

    // Getters for shared devices
    ID3D11Device* GetDevice() const { return m_pDevice; }
    ID3D11DeviceContext* GetContext() const { return m_pContext; }
    IDirect3DDevice9Ex* GetDeviceD9() const { return m_pD3D9Device; }
    // 新增一個 Getter 來取得 mutex 的引用
    std::mutex& GetContextMutex() { return m_contextMutex; }
private:
    // 私有建構/解構函式，確保是單例
    VideoManager();
    ~VideoManager();

    // 禁止複製和賦值
    VideoManager(const VideoManager&) = delete;
    VideoManager& operator=(const VideoManager&) = delete;

    // D3D11 成員
    ID3D11Device* m_pDevice;
    ID3D11DeviceContext* m_pContext;

    // D3D9 成員
    IDirect3D9Ex* m_pD3D9;
    IDirect3DDevice9Ex* m_pD3D9Device;

    // 一個用於保護 m_pContext 的互斥鎖
    std::mutex m_contextMutex;
};