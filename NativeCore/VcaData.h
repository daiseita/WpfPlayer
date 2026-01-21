// VcaData.h
#pragma once
#include <vector>
#include <string>

// C++ 端的繪圖指令結構
struct VcaBox { int X; int Y; int Width; int Height; }; 
struct VcaPoint { int X; int Y; };
// 用於繪製軌跡線
struct VcaPolyline {
    std::vector<VcaPoint> Points;
};

// 用於繪製文字
struct VcaText {
    std::wstring Text;
    VcaPoint Position;
    float FontSize = 14.0f;
};
// 為了第一步測試，我們先定義一個簡單的結構
// 未來可以擴充為包含 VcaPolyline, VcaText 等的 VcaFrame
struct VcaFrame {    
    std::vector<VcaBox> Boxes;
    std::vector<VcaPolyline> ObjectContours; // 用於儲存物體的輪廓多邊形
    std::vector<VcaPolyline> ObjectTrails;   // 用於儲存物體的移動軌跡
    std::vector<VcaText> Texts;
};