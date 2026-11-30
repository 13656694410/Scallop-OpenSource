# 01 - Dual-Grid Tilemap（双网格地形拼接系统）

用 **15 张四角掩码瓦片** 替代传统 Blob Autotile 的 **47 张瓦片**，天然消除死板直角并提供圆润的跨格过渡。

## 核心原理
1. 显示层 `Tilemap` 相对逻辑层在世界基向量上整体偏移 `(-0.5, -0.5)` 格，使每张显示瓦片中心恰好骑在 4 个逻辑格的交点上。
2. 对交点四周 `SW=1, SE=2, NW=4, NE=8` 求 4 位掩码（`0` 留空，`1..15` 查表取砖）。
3. 内置脏角去重队列与 `_lastWritten` 缓存，仅向真正发生变化的角点调用 `Tilemap.SetTile`。

## 快速接入
```csharp
var grid = new ArrayGrid2D(128, 128);
var sync = new DualGridTilemapSync();
sync.Initialize(grid, referenceLogicalTilemap, dualGridPalette);

// 局部地形修改后仅刷新对应矩形：
sync.MarkLogicalRectDirty(editX, editY, editX + 1, editY + 1);
sync.FlushDirtyCorners();
```
