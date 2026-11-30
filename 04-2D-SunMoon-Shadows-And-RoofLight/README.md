# 04 - 2D Sun/Moon Dual-Track Shadows & Building Lighting（日月双轨动态长影与建筑受光遮挡）

绕开高开销的 URP `ShadowCaster2D` 逐光源网格重建，实现百棵树木/建筑同屏丝滑长影与 2.5D 立面/屋顶遮挡受光。

## 包含模块
1. **`CelestialShadowState` & `DualTrackShadow2D.cs`**：白昼日轨（`06:00..18:30`）与夜晚月轨（`19:00..05:30`）双轨角度/影长求解，晨昏平缓淡出杜绝影子 180° 瞬移；配合常驻脚底接触阴影（Contact Shadow）保证阴天/夜晚不飘浮。
2. **`FacadeMacroNormal.hlsl`**：将像素砖瓦细节法线旋转对齐到建筑正立面（朝向屏幕 `-Y`）与斜屋顶宏法线基底上。
3. **`HeightMapSunVisibility.hlsl`**：基于 2.5D 建筑高度图的 4-Tap 双线性百分比渐近日光遮挡采样。
