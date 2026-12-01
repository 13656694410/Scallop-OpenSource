# 10 - Procedural 2D World Gen（纯 C# 确定性 2D 程序化世界生成管线）

面向 Unity 2D（像素风种田、模拟经营、沙盒建造、俯视角 RPG）的**零引擎耦合、跨平台比特级一致、100% 四连通可玩**的五步程序化世界生成模块。核心算法不依赖 `UnityEngine`，既可直接拖入 Unity，也可直接跑在独立 .NET 服务端或自动化单元测试中。

---

## 为什么不用传统主流方案？

| 方案 | 核心硬伤 | 本模块解法 |
| :--- | :--- | :--- |
| **柏林噪声硬切阈值** | 同源种子砸出数十个碎孤岛、大面积陆地无法到达；浮点噪声在不同平台/CPU 易飘移 | **无符号整数雪崩哈希 + 最大堆优先队列边界生长**：数学归纳法天生四连通（0 孤岛）、精确配额、跨平台零飘移 |
| **细胞自动机 (CA)** | 只有局部平滑，无地理宏观常识；分不清海/河/湖，缺桥缺路网难建城 | **分层生态雕刻**：低频波海岸线 + 西向东渐宽大河 + 极坐标谐波西南巨湖 + 自动安全桥头木桥 + BFS 淹没残片 |
| **波函数塌缩 (WFC)** | `384×256`（98,304 格）大图极易约束矛盾频繁回溯，耗时不可控且难保全局连通 | **确定性构造 + 落子即验回滚**：高台每次落子实时跑零 GC 全图低地 BFS（连峭壁一起算），截断当场 `elevation=0` 回滚 |

---

## 核心五步管线架构

1. **Step 1 · 整数雪崩哈希 + 最大堆边界生长（`FrontierIslandGenerator.cs`）**
   - `DeterministicHash.IntLatticeNoise` 全程 `uint` 位运算雪崩混合 + 整数插值，彻底告别 `Mathf.PerlinNoise` 跨平台浮点误差。
   - 从中心出生安全方阵出发，用二进制最大堆 `MaxFrontierHeap` 每次弹出得分最高的边界格向外生长至目标陆地数，**时间复杂度 `O(N log N)`，天生 100% 四连通**，并按显式索引平局规则精确切分草地/泥土/花地配额。
2. **Step 2 · 分层地理生态雕刻（`EasternCoastGenerator.cs` / `MirrorLakeGenerator.cs`）**
   - **东海岸模式 (`EasternCoast`)**：`OceanStartX(y)` 低频叠加波海岸线 → 仅海滨生沙（内陆河严格保持草岸）→ 西向东渐宽大河与入海口拓宽 + `0..2` 支流 → 自动扫描两岸架设带 `±2` 格安全登陆桥头的双木桥 → 出生点 BFS 淹没一切残留碎孤岛。
   - **镜湖盆地模式 (`MirrorLake`)**：极坐标谐波 `1 + 0.055·sin(3θ+p1) + 0.035·cos(5θ+p2)` 雕刻西南巨湖 → 沿湖东岸自动贴合出生区与南北干道 → 内陆小池塘强制检查 `±4` 格干地隔离带防断路。
3. **Step 3 · 干道罚分寻优 + 高台防断路回滚（`RoadAndPlateauBuilder.cs`）**
   - 8 格南北主干道全列扫描，避开出生区、起始地块与木桥，以 `water * 4.0 + |center - preferred|` 锁定最省水中心路廊。
   - `PlateauShapes` 提供 6 种由 `2×2` 粗格拼出的高台轮廓（`WideMesa` / `LongRidge` / `Elbow` / `Notched` / `OffsetSteps` / `Rounded`），经种子洗牌防重复，并保证 2 行南向峭壁绝不穿帮。
   - 每落一座高台立刻跑零 GC 全图低地 `IsConnectedLowland()`（把高台本身与南侧峭壁 `IsCliffFace` 一并标为阻挡），**哪怕截断 1 格低地都当场撤销换位**。
4. **Step 4A · 零存档字段分海河湖（`WaterBodyClassifier.cs`）**
   - 存档只需保存单一 `TerrainType.Water` 字节；加载时两趟零 GC 数组队列 BFS 自动切分 **东海 (`Sea`) / 河道 (`River`) / 内陆湖 (`Lake`)**，完美对接 `03-2D-Pixel-Water-Shader` 多水体表现层。
5. **Step 4B · 五项铁血出厂验收与 64 位指纹（`WorldMapValidator.cs`）**
   - 维度配额、合法地形、出生安全方阵、高台绝不压水/路/桥、以及 `FloodCount(spawn) == WalkableCount` 五项强制门禁缺一不放行，并输出 64 位 FNV-1a 确定性指纹 `ComputeFingerprint()`。

---

## 快速上手

### 方式一：纯 C# 一行生成（支持后台线程 / 独立服务端）
```csharp
using Unity2DGems.ProceduralWorldGen;

// 1. 生成 384x256 (98,304 格) 东海岸完整大世界（含大河、双木桥、8格干道、高台与海/河/湖分类）
var settings = WorldGenSettings.EasternCoastPreset(seed: 20261201);
WorldGenerationReport report = ProceduralWorldPipeline.GenerateWithReport(settings);

ProceduralWorldMap map = report.Map;
// 验收保证：report.Validation.IsValid == true 且 ReachableCount == WalkableCount
// 跨平台 64 位指纹：report.Fingerprint
TerrainType cell = map.At(x, y);
WaterBodyKind waterKind = map.WaterKindAt(x, y); // Sea / River / Lake / None
bool isCliff = map.IsCliffFace(x, y);
```

也可一键切换另外两种预设：
```csharp
var lakeMap   = ProceduralWorldPipeline.Generate(WorldGenSettings.MirrorLakePreset(seed: 20261201));
var islandMap = ProceduralWorldPipeline.Generate(WorldGenSettings.FrontierPreset(seed: 20261201, width: 192, height: 128));
```

### 方式二：Unity 场景零代码可视预览
在任意空物体挂载 `WorldMapPreview2D` 组件（自动添加 `SpriteRenderer`），在 Inspector 中切换 `Region`、`Seed`、`ShowWaterBodyClassification`，进入 Play 模式或右键点击组件标题栏 `Regenerate Preview Now` 即可实时生成像素总览图并查看耗时与 64 位指纹。

---

## 实测验收与性能基线（.NET 8 Release，10 颗随机种子 × 3 种预设 = 30 张世界）

| 预设模式 | 网格规模 | 平均生成 + 五项验收耗时 | 连通率 (`Reachable / Walkable`) | 跨次确定性指纹 |
| :--- | :--- | :--- | :--- | :--- |
| `FrontierIsland` | `192×128`（24,576 格） | `9.27 ms` | `100%`（0 孤岛，精确配额） | 64 位 FNV-1a 比特级一致 |
| `EasternCoast` | `384×256`（98,304 格） | `38.17 ms` | `100%`（含双木桥、干道、高台回滚） | 64 位 FNV-1a 比特级一致 |
| `MirrorLake` | `384×256`（98,304 格） | `16.45 ms` | `100%`（含极坐标巨湖、`±4` 隔离池塘、高台回滚） | 64 位 FNV-1a 比特级一致 |

---

## 文件清单
- `Runtime/WorldTerrain.cs`：地形枚举、预设配置与无符号整数雪崩哈希/噪声工具
- `Runtime/ProceduralWorldMap.cs`：不可变地图数据容器、统一可行走判定与 FNV-1a 64 位指纹
- `Runtime/FrontierIslandGenerator.cs`：Step 1 最大堆优先队列边界生长器
- `Runtime/EasternCoastGenerator.cs`：Step 2A 东海岸渐宽大河、海滨沙滩、安全双木桥与 BFS 孤岛清零
- `Runtime/MirrorLakeGenerator.cs`：Step 2B 极坐标镜湖、贴岸出生与 `±4` 格隔离池塘
- `Runtime/RoadAndPlateauBuilder.cs`：Step 3 8 格干道寻优、6 种 `2×2` 高台牌库与落子 BFS 回滚
- `Runtime/WaterBodyClassifier.cs`：Step 4A 两趟零 GC 队列免存档分海/河/湖
- `Runtime/WorldMapValidator.cs`：Step 4B 五项铁血出厂验收器
- `Runtime/ProceduralWorldPipeline.cs`：统一调用入口与性能报告封装
- `Runtime/WorldMapPreview2D.cs`：可选 Unity 像素总览预览组件（`#if UNITY_5_3_OR_NEWER`）
