// ChannelRenderer.cpp
#include "pch.h"
#include "ChannelRenderer.h"
#include "VideoManager.h"

// 描述一個頂點的結構 (位置 + 紋理座標)
struct SimpleVertex
{
    float Px, Py, Pz; // Position
    float Tu, Tv;     // Texture Coordinates
};

// 用於繪製一個填滿整個渲染目標的矩形 (Quad) 的四個頂點
const SimpleVertex G_QuadVertices[] =
{
    { -1.0f, -1.0f, 0.0f, 0.0f, 1.0f }, // Bottom-Left
    { -1.0f,  1.0f, 0.0f, 0.0f, 0.0f }, // Top-Left
    {  1.0f, -1.0f, 0.0f, 1.0f, 1.0f }, // Bottom-Right
    {  1.0f,  1.0f, 0.0f, 1.0f, 0.0f }, // Top-Right
};

ChannelRenderer::ChannelRenderer() :
    m_width(0), m_height(0),
    m_pSharedSurfaceD11(nullptr), m_pRenderTargetView(nullptr), m_pSharedSurfaceD9(nullptr),
    m_pYTex(nullptr), m_pUTex(nullptr), m_pVTex(nullptr),
    m_pYSrv(nullptr), m_pUSrv(nullptr), m_pVSrv(nullptr),
    m_pVertexShader(nullptr), m_pPixelShader(nullptr), m_pInputLayout(nullptr),
    m_pVertexBuffer(nullptr), m_pSamplerState(nullptr),
    m_pD2DFactory(nullptr), m_pD2DDevice(nullptr), m_pD2DContext(nullptr), m_pD2DTargetBitmap(nullptr),
    m_pRedBrush(nullptr), m_pGreenBrush(nullptr), m_pBlueBrush(nullptr), m_pWhiteBrush(nullptr), m_pTextBgBrush(nullptr),
    m_pDWriteFactory(nullptr), m_pTextFormat(nullptr)
{
}

ChannelRenderer::~ChannelRenderer()
{
    Cleanup();
}


bool ChannelRenderer::Initialize(int width, int height)
{
    Cleanup(); // 先清理舊資源

    // 儲存渲染尺寸
    m_width = width;
    m_height = height;

    // 從 VideoManager 單例獲取共享的 D3D 裝置
    auto& manager = VideoManager::GetInstance();

    // 【新增】在此處鎖定，保護接下來所有的資源建立過程
    // 這會防止在建立 D2D Context 時，干擾到其他執行緒正在進行的 RenderFrame
    std::lock_guard<std::mutex> lock(manager.GetContextMutex());

    ID3D11Device* pDevice = manager.GetDevice();
    if (!pDevice)
    {
        DebugLog("[ChannelRenderer] ERROR: Failed to get D3D11 Device from manager.\n");
        return false;
    }

    HRESULT hr;

    // --- 1. 建立 YUV 三張紋理和它們的 Shader Resource Views (SRV) ---
    D3D11_TEXTURE2D_DESC texDesc = {};
    texDesc.MipLevels = 1;
    texDesc.ArraySize = 1;
    texDesc.SampleDesc.Count = 1;
    texDesc.Usage = D3D11_USAGE_DEFAULT;
    texDesc.BindFlags = D3D11_BIND_SHADER_RESOURCE;
    texDesc.Format = DXGI_FORMAT_R8_UNORM; // Y, U, V 都是單通道 8-bit

    // Y 紋理 (全尺寸)
    texDesc.Width = m_width;
    texDesc.Height = m_height;
    hr = pDevice->CreateTexture2D(&texDesc, nullptr, &m_pYTex);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create Y texture.\n"); return false; }
    hr = pDevice->CreateShaderResourceView(m_pYTex, nullptr, &m_pYSrv);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create Y SRV.\n"); return false; }

    // U, V 紋理 (YUV420p 格式中，UV 平面的尺寸是 Y 平面的 1/4)
    texDesc.Width = m_width / 2;
    texDesc.Height = m_height / 2;
    hr = pDevice->CreateTexture2D(&texDesc, nullptr, &m_pUTex);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create U texture.\n"); return false; }
    hr = pDevice->CreateShaderResourceView(m_pUTex, nullptr, &m_pUSrv);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create U SRV.\n"); return false; }
    hr = pDevice->CreateTexture2D(&texDesc, nullptr, &m_pVTex);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create V texture.\n"); return false; }
    hr = pDevice->CreateShaderResourceView(m_pVTex, nullptr, &m_pVSrv);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create V SRV.\n"); return false; }

    // --- 2. 編譯並建立 Vertex Shader 和 Pixel Shader ---
    ID3DBlob* pVSBlob = nullptr;
    ID3DBlob* pPSBlob = nullptr;
    ID3DBlob* pErrorBlob = nullptr;

    hr = D3DCompileFromFile(L"Shaders.hlsl", nullptr, D3D_COMPILE_STANDARD_FILE_INCLUDE, "VS", "vs_5_0", 0, 0, &pVSBlob, &pErrorBlob);
    if (FAILED(hr)) {
        if (pErrorBlob) DebugLog("[ChannelRenderer] ERROR: VS compilation failed: %s\n", (char*)pErrorBlob->GetBufferPointer());
        if (pErrorBlob) pErrorBlob->Release();
        return false;
    }
    hr = pDevice->CreateVertexShader(pVSBlob->GetBufferPointer(), pVSBlob->GetBufferSize(), nullptr, &m_pVertexShader);
    if (FAILED(hr)) { pVSBlob->Release(); DebugLog("[ChannelRenderer] ERROR: Failed to create Vertex Shader.\n"); return false; }

    hr = D3DCompileFromFile(L"Shaders.hlsl", nullptr, D3D_COMPILE_STANDARD_FILE_INCLUDE, "PS", "ps_5_0", 0, 0, &pPSBlob, &pErrorBlob);
    if (FAILED(hr)) {
        if (pErrorBlob) DebugLog("[ChannelRenderer] ERROR: PS compilation failed: %s\n", (char*)pErrorBlob->GetBufferPointer());
        if (pErrorBlob) pErrorBlob->Release();
        pVSBlob->Release();
        return false;
    }
    hr = pDevice->CreatePixelShader(pPSBlob->GetBufferPointer(), pPSBlob->GetBufferSize(), nullptr, &m_pPixelShader);
    if (FAILED(hr)) { pVSBlob->Release(); pPSBlob->Release(); DebugLog("[ChannelRenderer] ERROR: Failed to create Pixel Shader.\n"); return false; }

    // --- 3. 建立 Input Layout 和 Vertex Buffer ---
    D3D11_INPUT_ELEMENT_DESC layout[] = {
        { "POSITION", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0, D3D11_INPUT_PER_VERTEX_DATA, 0 },
        { "TEXCOORD", 0, DXGI_FORMAT_R32G32_FLOAT, 0, 12, D3D11_INPUT_PER_VERTEX_DATA, 0 },
    };
    hr = pDevice->CreateInputLayout(layout, ARRAYSIZE(layout), pVSBlob->GetBufferPointer(), pVSBlob->GetBufferSize(), &m_pInputLayout);
    pVSBlob->Release();
    pPSBlob->Release();
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create Input Layout.\n"); return false; }

    D3D11_BUFFER_DESC bd = {};
    bd.Usage = D3D11_USAGE_DEFAULT;
    bd.ByteWidth = sizeof(G_QuadVertices);
    bd.BindFlags = D3D11_BIND_VERTEX_BUFFER;
    D3D11_SUBRESOURCE_DATA InitData = {};
    InitData.pSysMem = G_QuadVertices;
    hr = pDevice->CreateBuffer(&bd, &InitData, &m_pVertexBuffer);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create Vertex Buffer.\n"); return false; }

    // --- 4. 建立紋理採樣器 ---
    D3D11_SAMPLER_DESC sampDesc = {};
    sampDesc.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR; // 使用明確的名稱避免編譯問題
    sampDesc.AddressU = D3D11_TEXTURE_ADDRESS_CLAMP;
    sampDesc.AddressV = D3D11_TEXTURE_ADDRESS_CLAMP;
    sampDesc.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
    sampDesc.ComparisonFunc = D3D11_COMPARISON_NEVER;
    sampDesc.MinLOD = 0;
    sampDesc.MaxLOD = D3D11_FLOAT32_MAX;
    hr = pDevice->CreateSamplerState(&sampDesc, &m_pSamplerState);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create Sampler State.\n"); return false; }

    // --- 5. 建立最終輸出的 BGRA 共享紋理和 D3D9 表面 ---
    IDirect3DDevice9Ex* pD3D9Device = manager.GetDeviceD9();
    if (!pD3D9Device) { DebugLog("[ChannelRenderer] ERROR: Failed to get D3D9 Device from manager.\n"); return false; }

    D3D11_TEXTURE2D_DESC sharedTexDesc = {};
    sharedTexDesc.Width = m_width;
    sharedTexDesc.Height = m_height;
    sharedTexDesc.MipLevels = 1;
    sharedTexDesc.ArraySize = 1;
    sharedTexDesc.Format = DXGI_FORMAT_B8G8R8A8_UNORM;
    sharedTexDesc.SampleDesc.Count = 1;
    sharedTexDesc.Usage = D3D11_USAGE_DEFAULT;
    sharedTexDesc.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
    sharedTexDesc.MiscFlags = D3D11_RESOURCE_MISC_SHARED;

    hr = pDevice->CreateTexture2D(&sharedTexDesc, nullptr, &m_pSharedSurfaceD11);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D3D11 shared texture.\n"); return false; }

    IDXGIResource* pDXGIResource = nullptr;
    hr = m_pSharedSurfaceD11->QueryInterface(__uuidof(IDXGIResource), (void**)&pDXGIResource);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to query IDXGIResource.\n"); return false; }

    HANDLE sharedHandle = nullptr;
    hr = pDXGIResource->GetSharedHandle(&sharedHandle);
    pDXGIResource->Release();
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to get shared handle.\n"); return false; }

    hr = pD3D9Device->CreateRenderTargetEx(m_width, m_height, D3DFMT_A8R8G8B8, D3DMULTISAMPLE_NONE, 0,
        D3DPOOL_DEFAULT, &m_pSharedSurfaceD9, &sharedHandle, 0);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D3D9 shared surface.\n"); return false; }

    // --- 6. 建立渲染目標視圖 (RTV)，以便 D3D11 可以畫到共享紋理上 ---
    hr = pDevice->CreateRenderTargetView(m_pSharedSurfaceD11, nullptr, &m_pRenderTargetView);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create Render Target View.\n"); return false; }

    // --- 7. 初始化 Direct2D ---
    D2D1_FACTORY_OPTIONS options = {};
#ifdef _DEBUG
    options.debugLevel = D2D1_DEBUG_LEVEL_INFORMATION;
#endif
    hr = D2D1CreateFactory(D2D1_FACTORY_TYPE_SINGLE_THREADED, __uuidof(ID2D1Factory1), &options, (void**)&m_pD2DFactory);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D2D Factory.\n"); return false; }

    IDXGIDevice* pDxgiDevice = nullptr;
    hr = pDevice->QueryInterface(__uuidof(IDXGIDevice), (void**)&pDxgiDevice);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to query DXGI Device for D2D.\n"); return false; }

    hr = m_pD2DFactory->CreateDevice(pDxgiDevice, &m_pD2DDevice);
    pDxgiDevice->Release();
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D2D Device.\n"); return false; }

    hr = m_pD2DDevice->CreateDeviceContext(D2D1_DEVICE_CONTEXT_OPTIONS_NONE, &m_pD2DContext);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D2D Device Context.\n"); return false; }

    IDXGISurface* pDxgiSurface = nullptr;
    hr = m_pSharedSurfaceD11->QueryInterface(__uuidof(IDXGISurface), (void**)&pDxgiSurface);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to query DXGI Surface for D2D.\n"); return false; }

    D2D1_BITMAP_PROPERTIES1 bitmapProperties = D2D1::BitmapProperties1(
        D2D1_BITMAP_OPTIONS_TARGET | D2D1_BITMAP_OPTIONS_CANNOT_DRAW,
        D2D1::PixelFormat(DXGI_FORMAT_B8G8R8A8_UNORM, D2D1_ALPHA_MODE_PREMULTIPLIED)
    );
    hr = m_pD2DContext->CreateBitmapFromDxgiSurface(pDxgiSurface, &bitmapProperties, &m_pD2DTargetBitmap);
    pDxgiSurface->Release();
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D2D Bitmap from DXGI Surface.\n"); return false; }

    m_pD2DContext->SetTarget(m_pD2DTargetBitmap);

    hr = m_pD2DContext->CreateSolidColorBrush(D2D1::ColorF(D2D1::ColorF::Red, 1.0f), &m_pRedBrush);
    if (FAILED(hr)) { DebugLog("[ChannelRenderer] ERROR: Failed to create D2D Brush.\n"); return false; }

    // 【新增】為物體輪廓建立一個新的畫筆，例如藍色
    hr = m_pD2DContext->CreateSolidColorBrush(D2D1::ColorF(D2D1::ColorF::CornflowerBlue), &m_pBlueBrush);

    // 在 ... CreateSolidColorBrush(..., &m_pRedBrush) 成功之後，加入以下程式碼：
    hr = m_pD2DContext->CreateSolidColorBrush(D2D1::ColorF(D2D1::ColorF::LimeGreen), &m_pGreenBrush);
    if (FAILED(hr)) return false;
    hr = m_pD2DContext->CreateSolidColorBrush(D2D1::ColorF(D2D1::ColorF::White), &m_pWhiteBrush);
    if (FAILED(hr)) return false;

    // 【新增】建立半透明黑色背景畫筆 (R, G, B, Alpha)
    hr = m_pD2DContext->CreateSolidColorBrush(D2D1::ColorF(0.0f, 0.0f, 0.0f, 0.5f), &m_pTextBgBrush);
    if (FAILED(hr)) {
        DebugLog("[ChannelRenderer] Failed to create TextBgBrush.\n");
        return false;
    }

    // 建立 DirectWrite Factory
    hr = DWriteCreateFactory(DWRITE_FACTORY_TYPE_SHARED, __uuidof(IDWriteFactory), (IUnknown**)&m_pDWriteFactory);
    if (FAILED(hr)) return false;

    // 建立文字格式
    hr = m_pDWriteFactory->CreateTextFormat(
        L"Arial", // 字體名稱
        NULL,
        DWRITE_FONT_WEIGHT_NORMAL,
        DWRITE_FONT_STYLE_NORMAL,
        DWRITE_FONT_STRETCH_NORMAL,
        14.0f, // 字體大小
        L"en-us",
        &m_pTextFormat
    );
    if (FAILED(hr)) return false;

    DebugLog("[ChannelRenderer] Initialized successfully for %dx%d.\n", m_width, m_height);
    return true;
}
// 【修改】將 RenderYuvFrame 升級為 RenderFrame
void ChannelRenderer::RenderFrame(AVFrame* pYuvFrame, const VcaFrame& vcaData)
{
    // 獲取來自 VideoManager 的共享資源
    auto& manager = VideoManager::GetInstance();
    ID3D11DeviceContext* pContext = manager.GetContext();
    IDirect3DDevice9Ex* pD3D9Device = manager.GetDeviceD9();
    if (!pContext || !pD3D9Device) return;

    // 使用互斥鎖確保對共享的 DeviceContext 的存取是執行緒安全的
    std::lock_guard<std::mutex> lock(manager.GetContextMutex());

    // --- 階段 1: 渲染視訊背景 (YUV -> BGRA) ---
    if (pYuvFrame)
    {
        // 1.1 上傳 Y, U, V 三個平面的資料到各自的紋理
        pContext->UpdateSubresource(m_pYTex, 0, nullptr, pYuvFrame->data[0], pYuvFrame->linesize[0], 0);
        pContext->UpdateSubresource(m_pUTex, 0, nullptr, pYuvFrame->data[1], pYuvFrame->linesize[1], 0);
        pContext->UpdateSubresource(m_pVTex, 0, nullptr, pYuvFrame->data[2], pYuvFrame->linesize[2], 0);

        // 1.2 設定 D3D11 渲染管線狀態
        pContext->OMSetRenderTargets(1, &m_pRenderTargetView, nullptr);
        D3D11_VIEWPORT vp = { 0.0f, 0.0f, (float)m_width, (float)m_height, 0.0f, 1.0f };
        pContext->RSSetViewports(1, &vp);

        pContext->IASetInputLayout(m_pInputLayout);
        UINT stride = sizeof(SimpleVertex);
        UINT offset = 0;
        pContext->IASetVertexBuffers(0, 1, &m_pVertexBuffer, &stride, &offset);
        pContext->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);

        pContext->VSSetShader(m_pVertexShader, nullptr, 0);
        pContext->PSSetShader(m_pPixelShader, nullptr, 0);

        ID3D11ShaderResourceView* srvs[] = { m_pYSrv, m_pUSrv, m_pVSrv };
        pContext->PSSetShaderResources(0, 3, srvs);
        pContext->PSSetSamplers(0, 1, &m_pSamplerState);

        // 1.3 繪製矩形，觸發 Pixel Shader 執行顏色轉換
        pContext->Draw(4, 0);

        // 清除 Pixel Shader 的資源綁定，避免影響後續的 Direct2D
        ID3D11ShaderResourceView* nullSrvs[] = { nullptr, nullptr, nullptr };
        pContext->PSSetShaderResources(0, 3, nullSrvs);
    }

    // --- 階段 2: 使用 Direct2D 繪製 VCA 疊加層 ---
    m_pD2DContext->BeginDraw();

    // 繪製物體輪廓 (Contours)
    for (const auto& contour : vcaData.ObjectContours) {
        if (contour.Points.size() >= 2) {
            ID2D1PathGeometry* pPathGeometry = nullptr;
            m_pD2DFactory->CreatePathGeometry(&pPathGeometry);
            if (pPathGeometry) {
                ID2D1GeometrySink* pSink = nullptr;
                pPathGeometry->Open(&pSink);
                if (pSink) {
                    pSink->BeginFigure(D2D1::Point2F((float)contour.Points[0].X, (float)contour.Points[0].Y), D2D1_FIGURE_BEGIN_FILLED);
                    for (size_t i = 1; i < contour.Points.size(); ++i) {
                        pSink->AddLine(D2D1::Point2F((float)contour.Points[i].X, (float)contour.Points[i].Y));
                    }
                    pSink->EndFigure(D2D1_FIGURE_END_CLOSED);
                    pSink->Close();
                    m_pD2DContext->DrawGeometry(pPathGeometry, m_pBlueBrush, 2.0f);
                    pSink->Release();
                }
                pPathGeometry->Release();
            }
        }
    }

    // 繪製移動軌跡 (Trails)
    for (const auto& trail : vcaData.ObjectTrails) {
        if (trail.Points.size() >= 2) {
            ID2D1PathGeometry* pPathGeometry = nullptr;
            m_pD2DFactory->CreatePathGeometry(&pPathGeometry);
            if (pPathGeometry) {
                ID2D1GeometrySink* pSink = nullptr;
                pPathGeometry->Open(&pSink);
                if (pSink) {
                    pSink->BeginFigure(D2D1::Point2F((float)trail.Points[0].X, (float)trail.Points[0].Y), D2D1_FIGURE_BEGIN_HOLLOW);
                    for (size_t i = 1; i < trail.Points.size(); ++i) {
                        pSink->AddLine(D2D1::Point2F((float)trail.Points[i].X, (float)trail.Points[i].Y));
                    }
                    pSink->EndFigure(D2D1_FIGURE_END_OPEN);
                    pSink->Close();
                    m_pD2DContext->DrawGeometry(pPathGeometry, m_pGreenBrush, 1.5f);
                    pSink->Release();
                }
                pPathGeometry->Release();
            }
        }
    }

    //// 繪製文字 (Texts)
    //for (const auto& text : vcaData.Texts) {
    //    D2D1_RECT_F layoutRect = D2D1::RectF((float)text.Position.X, (float)text.Position.Y, (float)m_width, (float)m_height);
    //    m_pD2DContext->DrawTextW(text.Text.c_str(), (UINT32)text.Text.length(), m_pTextFormat, &layoutRect, m_pWhiteBrush);
    //}
    // 【修改】繪製文字 (Texts) - 包含半透明背景優化
    for (const auto& text : vcaData.Texts) {
        if (text.Text.empty()) continue;

        // 1. 建立 TextLayout 以便測量文字尺寸
        IDWriteTextLayout* pTextLayout = nullptr;
        HRESULT hr = m_pDWriteFactory->CreateTextLayout(
            text.Text.c_str(),
            (UINT32)text.Text.length(),
            m_pTextFormat,
            (float)m_width,  // 最大寬度 (設為畫面寬度)
            (float)m_height, // 最大高度
            &pTextLayout
        );

        if (SUCCEEDED(hr) && pTextLayout) {
            // 2. 獲取文字的實際測量值 (Metrics)
            DWRITE_TEXT_METRICS metrics;
            pTextLayout->GetMetrics(&metrics);

            // 3. 計算背景框的矩形 (加入 padding 讓視覺更舒適)
            float paddingX = 4.0f; // 左右留白
            float paddingY = 2.0f; // 上下留白

            D2D1_RECT_F bgRect = D2D1::RectF(
                (float)text.Position.X - paddingX,
                (float)text.Position.Y - paddingY,
                (float)text.Position.X + metrics.width + paddingX,
                (float)text.Position.Y + metrics.height + paddingY
            );

            // 4. 繪製半透明背景 (使用圓角矩形會更美觀)
            // 如果想要直角矩形，改用 m_pD2DContext->FillRectangle(bgRect, m_pTextBgBrush);
            D2D1_ROUNDED_RECT roundedRect = D2D1::RoundedRect(bgRect, 3.0f, 3.0f); // 半徑 3.0
            m_pD2DContext->FillRoundedRectangle(roundedRect, m_pTextBgBrush);

            // 5. 繪製文字
            // 由於我們已經有了 Layout，直接畫 Layout 比畫字串更有效率且位置更準
            m_pD2DContext->DrawTextLayout(
                D2D1::Point2F((float)text.Position.X, (float)text.Position.Y),
                pTextLayout,
                m_pWhiteBrush
            );

            // 記得釋放 Layout
            pTextLayout->Release();
        }
    }

    // 結束 D2D 繪圖
    HRESULT hr = m_pD2DContext->EndDraw();
    if (FAILED(hr)) {
        DebugLog("[ChannelRenderer] ERROR: D2D EndDraw failed: 0x%X\n", hr);
    }

    // --- 階段 3: 同步 D3D11 和 D3D9 ---
    pContext->Flush();
    pD3D9Device->BeginScene();
    pD3D9Device->EndScene();
}



void ChannelRenderer::Cleanup()
{
    // 【新增】獲取 VideoManager 實例與鎖
    // 確保釋放資源的動作與其他執行緒的渲染動作互斥
    auto& manager = VideoManager::GetInstance();
    std::lock_guard<std::mutex> lock(manager.GetContextMutex());

    // 依序釋放所有 D3D 物件
    if (m_pTextFormat) { m_pTextFormat->Release(); m_pTextFormat = nullptr; }
    if (m_pDWriteFactory) { m_pDWriteFactory->Release(); m_pDWriteFactory = nullptr; }
    if (m_pWhiteBrush) { m_pWhiteBrush->Release(); m_pWhiteBrush = nullptr; }
    if (m_pBlueBrush) { m_pBlueBrush->Release(); m_pBlueBrush = nullptr; }
    if (m_pGreenBrush) { m_pGreenBrush->Release(); m_pGreenBrush = nullptr; }
    if (m_pRedBrush) { m_pRedBrush->Release(); m_pRedBrush = nullptr; }
    if (m_pTextBgBrush) { m_pTextBgBrush->Release(); m_pTextBgBrush = nullptr; }

    if (m_pD2DTargetBitmap) { m_pD2DTargetBitmap->Release(); m_pD2DTargetBitmap = nullptr; }
    if (m_pD2DContext) { m_pD2DContext->Release(); m_pD2DContext = nullptr; }
    if (m_pD2DDevice) { m_pD2DDevice->Release(); m_pD2DDevice = nullptr; }
    if (m_pD2DFactory) { m_pD2DFactory->Release(); m_pD2DFactory = nullptr; }
    if (m_pSamplerState) { m_pSamplerState->Release(); m_pSamplerState = nullptr; }
    if (m_pVertexBuffer) { m_pVertexBuffer->Release(); m_pVertexBuffer = nullptr; }
    if (m_pInputLayout) { m_pInputLayout->Release(); m_pInputLayout = nullptr; }
    if (m_pPixelShader) { m_pPixelShader->Release(); m_pPixelShader = nullptr; }
    if (m_pVertexShader) { m_pVertexShader->Release(); m_pVertexShader = nullptr; }
    if (m_pVSrv) { m_pVSrv->Release(); m_pVSrv = nullptr; }
    if (m_pUSrv) { m_pUSrv->Release(); m_pUSrv = nullptr; }
    if (m_pYSrv) { m_pYSrv->Release(); m_pYSrv = nullptr; }
    if (m_pVTex) { m_pVTex->Release(); m_pVTex = nullptr; }
    if (m_pUTex) { m_pUTex->Release(); m_pUTex = nullptr; }
    if (m_pYTex) { m_pYTex->Release(); m_pYTex = nullptr; }
    if (m_pRenderTargetView) { m_pRenderTargetView->Release(); m_pRenderTargetView = nullptr; }
    if (m_pSharedSurfaceD9) { m_pSharedSurfaceD9->Release(); m_pSharedSurfaceD9 = nullptr; }
    if (m_pSharedSurfaceD11) { m_pSharedSurfaceD11->Release(); m_pSharedSurfaceD11 = nullptr; }
}