// Shaders.hlsl

// 紋理和採樣器
Texture2D<float> YTex : register(t0);
Texture2D<float> UTex : register(t1);
Texture2D<float> VTex : register(t2);
SamplerState YUVSampler : register(s0);

// 頂點著色器的輸入/輸出結構
struct VS_INPUT
{
    float4 Pos : POSITION;
    float2 Tex : TEXCOORD;
};

struct PS_INPUT
{
    float4 Pos : SV_POSITION;
    float2 Tex : TEXCOORD;
};

// 頂點著色器 (Vertex Shader)
// 職責：將我們繪製的矩形的頂點，轉換到螢幕座標
// 對於 2D 影像，它通常只是簡單地傳遞座標
PS_INPUT VS(VS_INPUT input)
{
    PS_INPUT output = (PS_INPUT)0;
    output.Pos = input.Pos;
    output.Tex = input.Tex;
    return output;
}

// 像素著色器 (Pixel Shader)
// 職責：計算最終輸出畫面上每一個像素的顏色
float4 PS(PS_INPUT input) : SV_Target
{
    // 從 Y, U, V 三張紋理中，根據紋理座標取樣
    float y = YTex.Sample(YUVSampler, input.Tex);
    float u = UTex.Sample(YUVSampler, input.Tex);
    float v = VTex.Sample(YUVSampler, input.Tex);

    // 標準的 YUV -> RGB 轉換數學公式
    // 注意：這裡的 YUV 值是從 [0,1] 範圍的紋理中取出的
    // 實際的 YUV 資料範圍是 Y:[16,235], UV:[16,240]，需要進行偏移和縮放
    y = 1.1643 * (y - 0.0625);
    u = u - 0.5;
    v = v - 0.5;

    float r = y + 1.5958 * v;
    float g = y - 0.39173 * u - 0.81290 * v;
    float b = y + 2.017 * u;

    // 將 r, g, b 的值限制在 [0,1] 範圍內，並設定 Alpha 為 1.0 (不透明)
    return saturate(float4(r, g, b, 1.0));
}