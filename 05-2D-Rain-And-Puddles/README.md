# 05 - 2D Rain & Ripples in 2 DrawCalls（零 GC 动态雨幕与双环水波纹）

不使用 `ParticleSystem`，用两个预分配动态 `Mesh` 批处理器绘制全屏首尾渐变斜雨丝与俯视角双环椭圆涟漪，整套天气系统恒定仅占 **2 个 DrawCall** 且每帧 **0 GC Alloc**。

## 快速接入
```csharp
// 初始化（可传入可选回调判断落点是否在水面/水洼上以放大水花半径）
var rain = new TwoDrawCallRainSystem(
    parent: transform,
    isWaterOrPuddleCallback: worldPos => IsWaterAt(worldPos)
);
rain.Intensity = 0.85f;

// 在 Update / LateUpdate 中驱动：
rain.Tick(Camera.main, Time.unscaledDeltaTime);
```
