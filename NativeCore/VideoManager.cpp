// VideoManager.cpp
#include "pch.h"
#include "VideoManager.h"
// 【新增】 引入 FFmpeg 函式庫
extern "C" {
#include <libavformat/avformat.h>
}
VideoManager& VideoManager::GetInstance()
{
    static VideoManager instance; // C++11保證靜態局部變數的執行緒安全初始化
    return instance;
}

VideoManager::VideoManager() :
    m_pDevice(nullptr), m_pContext(nullptr),
    m_pD3D9(nullptr), m_pD3D9Device(nullptr)
{
}

VideoManager::~VideoManager()
{
    Cleanup();
}

void VideoManager::Cleanup()
{
    if (m_pD3D9Device) { m_pD3D9Device->Release(); m_pD3D9Device = nullptr; }
    if (m_pD3D9) { m_pD3D9->Release(); m_pD3D9 = nullptr; }
    if (m_pContext) { m_pContext->Release(); m_pContext = nullptr; }
    if (m_pDevice) { m_pDevice->Release(); m_pDevice = nullptr; }

    avformat_network_deinit(); // <-- 【新增】 在此處全域清理

    std::cout << "VideoManager cleaned up." << std::endl;
}

bool VideoManager::Initialize()
{
    // 如果已經初始化過，直接返回成功
    if (m_pDevice) {
        return true;
    }
    avformat_network_init(); // <-- 【新增】 在此處全域初始化

    std::cout << "Initializing VideoManager..." << std::endl;

    HRESULT hr = S_OK;

    IDXGIFactory* pFactory = nullptr;
    hr = CreateDXGIFactory(__uuidof(IDXGIFactory), (void**)&pFactory);
    if (FAILED(hr)) return false;

    IDXGIAdapter* pAdapter = nullptr;
    IDXGIAdapter* pBestAdapter = nullptr;
    DXGI_ADAPTER_DESC bestAdapterDesc;
    size_t maxVram = 0;
    UINT bestAdapterIndex = 0;

    for (UINT i = 0; pFactory->EnumAdapters(i, &pAdapter) != DXGI_ERROR_NOT_FOUND; ++i)
    {
        DXGI_ADAPTER_DESC desc;
        pAdapter->GetDesc(&desc);
        bool isNvidia = wcsstr(desc.Description, L"NVIDIA") != nullptr;
        bool isAmd = wcsstr(desc.Description, L"AMD") != nullptr;
        if (isNvidia || isAmd || desc.DedicatedVideoMemory > maxVram) {
            if (pBestAdapter) pBestAdapter->Release();
            pBestAdapter = pAdapter;
            pBestAdapter->AddRef();
            maxVram = desc.DedicatedVideoMemory;
            bestAdapterDesc = desc;
            bestAdapterIndex = i;
        }
        pAdapter->Release();
    }
    pFactory->Release();

    if (!pBestAdapter) return false;
    std::wcout << L"VideoManager using adapter: " << bestAdapterDesc.Description << std::endl;

    UINT createDeviceFlags = D3D11_CREATE_DEVICE_BGRA_SUPPORT | D3D11_CREATE_DEVICE_VIDEO_SUPPORT;
#ifdef _DEBUG
    createDeviceFlags |= D3D11_CREATE_DEVICE_DEBUG;
#endif

    hr = D3D11CreateDevice(
        pBestAdapter, D3D_DRIVER_TYPE_UNKNOWN, nullptr,
        createDeviceFlags, nullptr, 0, D3D11_SDK_VERSION,
        &m_pDevice, nullptr, &m_pContext);
    pBestAdapter->Release();
    if (FAILED(hr)) return false;

    ID3D10Multithread* pMultithread = nullptr;
    hr = m_pDevice->QueryInterface(__uuidof(ID3D10Multithread), (void**)&pMultithread);
    if (SUCCEEDED(hr)) {
        pMultithread->SetMultithreadProtected(TRUE);
        pMultithread->Release();
        std::cout << "D3D11 multithread protection enabled." << std::endl;
    }

    hr = Direct3DCreate9Ex(D3D_SDK_VERSION, &m_pD3D9);
    if (FAILED(hr)) return false;

    D3DPRESENT_PARAMETERS d3dpp = {};
    d3dpp.Windowed = TRUE;
    d3dpp.SwapEffect = D3DSWAPEFFECT_DISCARD;
    d3dpp.hDeviceWindow = GetDesktopWindow();

    hr = m_pD3D9->CreateDeviceEx(bestAdapterIndex, D3DDEVTYPE_HAL,
        d3dpp.hDeviceWindow, D3DCREATE_HARDWARE_VERTEXPROCESSING | D3DCREATE_MULTITHREADED,
        &d3dpp, nullptr, &m_pD3D9Device);
    if (FAILED(hr)) return false;

    std::cout << "VideoManager initialized successfully." << std::endl;
    return true;
}