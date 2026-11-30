# 00 - Common Abstractions（通用 2D 网格抽象接口）

提供跨模块复用的最小只读地图接口 `IGrid2D`，彻底隔离你的游戏存档/ECS/模拟层与表现层渲染代码。

## 核心接口
- `SurfaceKind`：基础地表分类（`Grass` / `Dirt` / `Sand` / `Water` / `CliffFace` / `Other`）。
- `IGrid2D`：只需在你的地图管理器上实现 4 个只读方法（`InBounds`、`GetSurface`、`GetElevation`、`GetFloorMaterialId`）即可驱动双网格与地板衔接系统。
- `ArrayGrid2D`：内置的一维数组默认实现，可直接用于原型验证。
