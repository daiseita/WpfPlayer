// ChannelRenderer.h
#pragma once
#include "VcaData.h" // <--- 引入 VCA 資料結構
// pch.h 中已經包含了所有必要的 DirectX 和 FFmpeg 標頭檔
// 前向聲明
struct AVFrame;
struct ID3D11Device;
struct ID3D11DeviceContext;
struct ID3D11Texture2D;
struct ID3D11ShaderResourceView;
struct ID3D11RenderTargetView;
struct ID3D11VertexShader;
struct ID3D11PixelShader;
struct ID3D11InputLayout;
struct ID3D11Buffer;
struct ID3D11SamplerState;
struct IDirect3DSurface9;
struct ID2D1Factory1;
struct ID2D1Device;
struct ID2D1DeviceContext;
struct ID2D1Bitmap1;
struct ID2D1SolidColorBrush;
struct IDWriteFactory;
struct IDWriteTextFormat;

class ChannelRenderer
{
public:
    ChannelRenderer();
    ~ChannelRenderer();

    // Initialize 現在負責建立完整的 D3D11 渲染管線
    bool Initialize(int width, int height);
    void Cleanup();

    // 方法名稱改變，現在接收 YUV 幀並在 GPU 上進行渲染 Render 方法現在接收視訊幀和 VCA 數據
    void RenderFrame(AVFrame* pYuvFrame, const VcaFrame& vcaData);

    // 取得 D3D9 表面指標的方法 (給 WPF)
    IDirect3DSurface9* GetSharedSurface() const { return m_pSharedSurfaceD9; }

private:
    // 渲染尺寸
    int m_width;
    int m_height;

    // D3D11 最終輸出/共享資源
    ID3D11Texture2D* m_pSharedSurfaceD11;
    ID3D11RenderTargetView* m_pRenderTargetView; // 渲染目標視圖

    // D3D9 共享資源
    IDirect3DSurface9* m_pSharedSurfaceD9;

    // YUV 紋理資源
    ID3D11Texture2D* m_pYTex;
    ID3D11Texture2D* m_pUTex;
    ID3D11Texture2D* m_pVTex;
    ID3D11ShaderResourceView* m_pYSrv;
    ID3D11ShaderResourceView* m_pUSrv;
    ID3D11ShaderResourceView* m_pVSrv;

    // 渲染管線物件
    ID3D11VertexShader* m_pVertexShader;
    ID3D11PixelShader* m_pPixelShader;
    ID3D11InputLayout* m_pInputLayout;
    ID3D11Buffer* m_pVertexBuffer;
    ID3D11SamplerState* m_pSamplerState;

    // --- 新增 Direct2D 相關成員 ---
    ID2D1Factory1* m_pD2DFactory;
    ID2D1Device* m_pD2DDevice;
    ID2D1DeviceContext* m_pD2DContext;
    ID2D1Bitmap1* m_pD2DTargetBitmap; // D2D 的繪圖目標
    
    ID2D1SolidColorBrush* m_pRedBrush;
    ID2D1SolidColorBrush* m_pGreenBrush; // 用於畫軌跡
    ID2D1SolidColorBrush* m_pWhiteBrush; // 用於寫文字
    ID2D1SolidColorBrush* m_pBlueBrush; // 用於寫文字

    // 【新增】半透明背景畫筆
    ID2D1SolidColorBrush* m_pTextBgBrush;

    // --- 新增 DirectWrite 相關成員 ---
    IDWriteFactory* m_pDWriteFactory;
    IDWriteTextFormat* m_pTextFormat;
};