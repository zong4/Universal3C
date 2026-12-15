// WorldGrid 两个管线共用的网格计算。包含前先声明 _BaseColor、_LineColor、_MajorSize、_MinorSize、_MajorWidth、_MinorWidth、_MinorStrength
#ifndef WORLD_GRID_COMMON_INCLUDED
#define WORLD_GRID_COMMON_INCLUDED

// 一个平面上的网格线覆盖度（0 = 没有线，1 = 在线上）。
// 到最近线的距离按米算，用 fwidth 做抗锯齿，远处不会闪
float GridLines(float2 p, float cell, float width)
{
    float2 dist = abs(frac(p / cell + 0.5) - 0.5) * cell;
    float2 aa = max(fwidth(p), 1e-5);
    float2 cover = saturate((width * 0.5 - dist) / aa + 0.5);
    return max(cover.x, cover.y);
}

float GridPlane(float2 p)
{
    float minor = GridLines(p, _MinorSize, _MinorWidth) * _MinorStrength;
    float major = GridLines(p, _MajorSize, _MajorWidth);
    return max(minor, major);
}

// 三向投影：按法线方向混合 YZ / XZ / XY 三个平面的网格，返回底色和线条混合后的颜色
half3 WorldGridAlbedo(float3 positionWS, float3 n)
{
    float3 w = pow(abs(n), 4.0);
    w /= (w.x + w.y + w.z);
    float grid = GridPlane(positionWS.yz) * w.x
               + GridPlane(positionWS.xz) * w.y
               + GridPlane(positionWS.xy) * w.z;
    return lerp(_BaseColor.rgb, _LineColor.rgb, grid);
}

#endif
