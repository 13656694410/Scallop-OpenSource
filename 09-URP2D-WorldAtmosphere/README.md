# 09 - URP 2D World Atmosphere（24 小时电影级大气色温与 4 重 URP Volume 融合）

面向 Unity URP 2D（像素风、俯视角模拟经营、RPG、沙盒建造）的**纯代码驱动、零场景资产污染、零业务逻辑耦合**的 24 小时昼夜氛围管线，彻底告别传统 `Color.Lerp(Night, White, t)` 线性调暗带来的“蒙灰黑纱”假黑夜。

---

## 核心解决痛点与四大设计

1. **上下午双段 10 节点钟表环境光梯度（告别线性发灰）**
   - `MorningAmbient`（`00:00–12:00`）：`04:30 深靛蓝 → 05:30 灰紫 → 06:15 雾粉 → 07:00 淡金 → 08:30 微暖白`
   - `EveningAmbient`（`12:00–24:00`）：`15:30 微暖白 → 17:00 金黄 → 18:15 橙粉 → 19:00 紫罗兰 → 20:00 蓝紫 → 21:00` 通过 Alpha 通道平滑融回基础夜色。
2. **低仰角晚霞暖阳 + 全局三层投影冷暖染色（`_WorldShadowTint`）**
   - 当太阳仰角低于 `35°` 时，通过 `WarmDirectionalSunColor()` 平滑将直射光推向高饱和晚霞橙，并严格排除月光时段（`isMoonlit == true`），绝不污染深夜清冷月色。
   - 按晨/昏权重加权混合全局阴影着色向量 `_WorldShadowTint`（清晨冷靛蓝、黄昏暗紫红）；Shader 引入 `Shaders/AtmosphereShadowTint.hlsl` 后，一行 `ApplyAtmosphereShadowTint()` 即可同步接管地面、建筑与接触阴影。
3. **4 重零资产运行时 URP Global Volume 优先级叠层**
   - 代码按需创建 4 个 `HideFlags.DontSave` 全局 Volume，不向场景写任何 `.asset` 资源文件：
     - **基础层（`priority = 90`）**：`昼 Day` 与 `夜 Night` 负责全天基调；
     - **压顶覆写层（`priority = 100`）**：`晨 Dawn` 与 `昏 Dusk` 在日出/日落时段无缝接管；
   - 全部时段曲线采用四点零切线平顶函数 `Plateau(start, fullFrom, fullTo, end)`，进出丝滑、绝不超调过曝；禁用或退出时 `Suspend()` 精确还原相机原始 `renderPostProcessing` 状态与 Shader 全局变量，零场景残留。
4. **像素画实测避坑调色配方**
   - **清晨防发白**：保持近中性 Split Toning 与极克制的 `Lift.w = 0.004f`（过高会导致像素画整体泛白像蒙牛奶雾），把晨雾粉氛围交给环境光渐变，守住像素锐利对比度。
   - **黄昏电影反差**：暖橙高光 `(0.78, 0.56, 0.40)` + 冷紫暗部 `(0.44, 0.38, 0.64)` + `Saturation +8`。
   - **深夜路灯光晕**：整体 `PostExposure = -0.45f`、`Saturation = -18f`、`Vignette = 0.34f`，同时将 **Bloom 阈值下探至 `0.95f`、`Intensity = 0.45f`**，使大环境静谧深蓝而街边暖灯与水面倒影自然绽放柔和光晕。

---

## 快速接入（两种方式）

### 方式一：零代码开箱即用（挂载 `WorldAtmosphereDriver2D`）
1. 确保项目使用 **URP 2D** 且主相机已开启 **Allow HDR**。
2. 在场景中任意节点挂载 `WorldAtmosphereDriver2D` 组件，拖入 `WorldCamera`（主正交 2D 相机）与 `GlobalAmbientLight`（Global 类型 `Light2D`）。
3. 进入 Play 模式拖动 `HourOfDay`（`0..24`）滑杆或勾选 `AutoAdvanceTime`，即可实时预览 24 小时完整色温与 4 重 Volume 融合。

### 方式二：接入自定义昼夜管线（注意执行顺序！）
```csharp
// 1. 先应用基础昼夜亮度并执行 WorldAtmosphereController（必须排在直射太阳之前！）
_atmosphere.Apply(hourOfDay, worldCamera, globalAmbientLight, baseAmbient, settings, gameObject.scene);

// 2. 再读取已被染色的 globalAmbientLight.color 去计算直射太阳与环境光抵消项
Color warmSun = settings.WarmDirectionalSunColor(rawSunColor, sunElevationDeg, sunStrength, isMoonlit);
// ... 写入你的定向光 Shader 全局变量，确保所有受光 Shader 拿到同一个最终色温
```

### Shader 阴影染色接入（`Shaders/AtmosphereShadowTint.hlsl`）
```hlsl
#include "AtmosphereShadowTint.hlsl"

// Alpha 混合地面/建筑投影：
half4 Frag(Varyings input) : SV_Target
{
    return half4(ApplyAtmosphereShadowTint(input.color.rgb), input.color.a);
}

// 正片叠底接触暗影 (Blend DstColor Zero)：
half4 FragContact(Varyings input) : SV_Target
{
    return ApplyMultiplyContactShadowTint(input.shade);
}
```
