# 08 - Chunked Dirty-Rect Tracker（大地图分块多游标增量刷新器）

将大尺寸 2D 网格地图（如 `256×256` / `512×512`）的每帧全图扫描刷新从数十毫秒降至亚毫秒级。

## 核心设计
- **`ChunkVersionTracker`**：按 `16×16` 分块维护 5 组独立通道（地形/覆盖层/光照/水体/寻路）的 `long` 版本号，写入单格时自动向周围 `haloRadius` 跨块扩脏。
- **多消费者独立游标**：Tilemap、连通图纹理、小地图、寻路网格各自持有一个 `long cursor` 调用 `CollectDirtyChunks(ref cursor, ...)`，暂停表现层或跨帧跳帧也绝不漏更、零事件队列 GC。
- **`TrackedGridArray<T>`**：包在普通一维数组外层的零开销索引器封装，赋值自动触发分块标脏。
