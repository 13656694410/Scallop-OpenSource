# 06 - URP 2D Orthographic Tilt-Shift DoF（正交 2D 移轴景深后处理）

正交 2D 相机下开箱即用的轻量级微缩移轴散景（Tilt-Shift Depth of Field），核心 `ScriptableRendererFeature` 与 Shader 各不足百行。

## 核心设计
1. **按原画艺术像素密度自动缩放模糊半径**：根据 `screenHeight / (2 * orthoSize * PPU)` 将配置的“原画像素半径”换算为屏幕纹素半径，拉近拉远相机时散景质感始终一致。
2. **抛物线远角早离焦 + 前景轻柔衰减**：模拟真实移轴镜头的焦平面切向弯曲，同时保持前景与中心区域清晰可读。

## 三步挂载
1. 在项目的 **URP 2D Renderer Data** 资产中点击 `Add Renderer Feature -> Orthographic Tilt Shift Feature`，拖入 `OrthographicTiltShiftFocus.shader`。
2. 在主正交相机挂载 `OrthographicTiltShiftFocus` 组件。
3. 调节 `FocusHeight`、`SharpHalfHeight` 与 `ArtPixelRadius` 即可实时预览。
