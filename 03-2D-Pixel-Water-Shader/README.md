# 03 - 2D Pixel Water & Reflection Shaders（海河湖共用像素水面与折光倒影）

无需生成任何额外水面网格，在统一地表 Pass 中按世界像素坐标（`floor(grid * 16)`）同时渲染内陆静湖、河流、浅滩海浪与雨后地面水洼。

## 核心亮点
- **海/河/湖自动分流（`PixelWaterSurfaceCommon.hlsl`）**：根据 `_SurfaceField.a` 水体类型自动开关 Voronoi 焦散网、双周期推进浪花白沫与浅水河床颗粒透底，内陆湖泊保持平静柔光。
- **雨天静止盆地积水（`SurfacePuddle`）**：双频噪声构建固定低洼盆地，随降雨湿度平滑漫水并叠加亮边。
- **像素级正弦折光倒影（`PixelWaterReflection.shader`）**：对横向 UV 偏移做 `round(...) * _MainTex_TexelSize.x` 整纹素量化，保持纯正像素锯齿感不发糊，同时在开阔水面与雨天水洼中自动显影。
