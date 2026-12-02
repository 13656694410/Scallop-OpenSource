# 11 · 2D Pixel Tree Wind & Normal-Mapped Windblown Leaves

面向 Unity 2D / URP 2D 像素风游戏的**零撕裂、零切边、零每帧 `Update` 循环**的像素树木随风摇摆与法线落叶方案。  
核心 HLSL 不到 100 行，覆盖 **树冠连续弯曲 + `±4px` 顶点扩边 + 挂果同频摆动 + GPU 阻尼采摘震动 + 动态法线飘叶** 五大能力。

---

## 一、为什么 2D 像素树风场极易翻车？（三代演进复盘）

| 版本 | 视觉现象 | 技术根因 / 解法 |
| :--- | :--- | :--- |
| **V0 无风纸片** | 湖水与光影在动，树木纹丝不动 | 缺乏风场驱动，整片树林毫无呼吸感 |
| **V1 第一版翻车** | 树冠撕成 5 条横带、抽搐跳跃、树顶上下蹦 | ① `floor(normH * 5.0)` 分带异相抖动导致相邻像素反向撕裂<br>② `round(rawPx)` 强行整像素取整引发跨阈值瞬移<br>③ 横移 `>= 2px` 硬叠 `1px` 纵向跳变 |
| **V2 第二版重构（本模块）** | 树根钉死、树冠顺阵风丝滑弯曲、绝不切边 | ① 底部 `25%` 锁零 + `h²` 二次递增弯曲<br>② 世界坐标点积行进阵风 + `0.32 * h` 梢端滞后<br>③ 顶点左右外扩 `±4` 源像素并按精确 `du/dx` 外推 UV<br>④ 挂果/采摘复用同源函数 + GPU 阻尼波 |

### Unity 6 固定机位 6 秒 96 帧实测对比（`540×210` 帧间变化像素数）

| 天气风力档位 | 旧版 V1 中位数 | 新版 V2 中位数 | 旧版 V1 峰值 | 新版 V2 峰值 | 峰值降幅 |
| :--- | ---: | ---: | ---: | ---: | ---: |
| **晴天微风 (`breeze=1.00, gust=0.45`)** | 409 px | **118 px** | 2,139 px | **187 px** | **-91.3%** |
| **满雨强风 (`breeze=2.30, gust=1.40, 1.35x`)** | 1,723 px | **425 px** | 4,602 px | **569 px** | **-87.6%** |
| **底部 32 排树根像素** | 0 px | **0 px** | 0 px | **0 px** | **全程锁死** |

---

## 二、文件结构与职责

| 文件 | 职责 |
| :--- | :--- |
| `Shaders/PixelTreeWind.hlsl` | 核心 ~95 行通用头文件：`EvaluatePixelTreeWind`、`TreeWindExpandCanopyVertex`、`TreeWindOffsetAttachmentWorld`、`TreeWindSampleUv` |
| `Shaders/PixelTreeWindLit2D.shader` | 开箱即用 URP 2D 三通道着色器（`Universal2D` + `NormalsRendering` + `UniversalForward` 共用风场头文件，原生支持 OpenGL `_NormalMap` 与宏法线旋转） |
| `Runtime/PixelTreeWindGlobal.cs` | 全局风场控制器（晴→雨风力与 `1.35x` 时钟加速）+ 图集安全单像素 UV 斜率与 `flipX` 符号计算 + 1:1 CPU 镜像求解器 |
| `Runtime/PixelTreeWindCanopy.cs` | 挂在树木精灵上的零 `Update` 组件：自动上传 `MaterialPropertyBlock`、同步挂果子精灵、提供一键 GPU 阻尼震动 `TriggerShake(2.2f)` |
| `Runtime/PixelTreeWindDriver.cs` | 单场景轻量化驱动脚本，可在 Inspector 中调节 `RainIntensity` 实时预览晴雨联动 |
| `Runtime/WindblownLeaves2D.cs` | 零 GC 对象池飘叶系统：复用同一行进阵风波在迎风树冠释放落叶，并在翻飞时实时偏转 `_MacroBaseNormal` 与 `_NormalXSign` 实现法线受光闪烁 |
| `Editor/PixelLeafNormalGenerator.cs` | 编辑器工具：一键为选中像素落叶生成精确欧氏距离场（EDT）OpenGL 凸面法线图并绑定 `_NormalMap` 辅助贴图槽 |

---

## 三、3 分钟快速接入

1. **拷贝或 UPM 引入**本文件夹至 Unity URP 2D 工程。
2. **创建材质**：新建材质并选用 `Unity2DGems/2D/Pixel Tree Wind Lit`（若你有自定义 URP 2D 建筑/植被 Shader，只需在 `Universal2D`、`NormalsRendering`、`UniversalForward` 三个 Pass 中 `#include "PixelTreeWind.hlsl"`，顶点调用 `TreeWindExpandCanopyVertex` + `TreeWindOffsetAttachmentWorld`，片元调用 `TreeWindSampleUv`）。
3. **挂接场景驱动**：在场景空物体挂载 `PixelTreeWindDriver`，运行后拖动 `RainIntensity (0~1)` 即可观察晴雨平滑切换。
4. **挂接树木与挂果**：
   - 将树干根部 Pivot 对齐到贴地位置，为树木挂载 `PixelTreeWindCanopy`；
   - 若为果树，把枝头果簇子物体的 `SpriteRenderer` 拖入 `AttachedClusters`，采摘或受击时调用一次：
     ```csharp
     treeCanopy.TriggerShake(2.2f); // 仅写一次 MaterialPropertyBlock，GPU 自动按 sin(dt*34)*exp(-dt*7.5) 衰减归零
     ```
5. **接入法线飘叶（可选）**：
   - 在 Project 窗口选中单叶 PNG 精灵，点击菜单 `Tools -> Unity2DGems -> Pixel Tree Wind -> Generate & Bind OpenGL Leaf Normal Maps`；
   - 在场景挂接 `WindblownLeaves2D` 并填入 `DefaultLeafSprites`，阵风掠过树冠时会自动飘出带真实 2D 法线受光的落叶。

> ⚠️ **SpriteAtlas 提示**：若你的落叶或树木打包在 `SpriteAtlas` 中，首次绑定 `_NormalMap` 后请重新执行一次 `SpriteAtlasUtility.PackAllAtlases`（或点击 Atlas 的 Pack Preview），确保生成 `?_NormalMap` 辅助图集页。
