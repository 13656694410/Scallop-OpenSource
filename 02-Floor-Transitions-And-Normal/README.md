# 02 - Floor Transitions & Normal Sun Lighting（2D 像素地板自然衔接与法线受光）

解决 2D 俯视角铺砖常见的“剪纸贴片感、大面积麻将块重复、直角底砖从草芽缝隙穿帮、水岸悬空与正午夕阳平涂死光”五大痛点。

## 五层管线拆解
1. **`PhasedVariantTile.cs`**：连续错缝砖锁定 `((-p.y & 3) << 2) | (p.x & 3)` `4×4` 世界相位；独立木板/碎石使用三轴黄金质数异或雪崩哈希打散，不消耗随机数状态。
2. **`HalfGridRemainderLayer.cs`**：双网格草缘层透明像素直接透出底层四季真草皮；同时建立 `0.5×0.5` 半格残片层，调用 `Quarter()` 仅绘制内部被完全覆盖的 `1/4` 象限，掏空边缘透明草芽底下的直角底砖。内置 `BuildReliefNormalMap()` 周期亮度差分自动法线生成器。
3. **`FloorShoreClip.hlsl`**：直接复用双网格水面与岸石轮廓掩码 `clip(0.5 - max(mask.r, mask.b))`，零异形砖逐像素停在岸石内侧，并向干岸 `1~5px` 压暗生成潮湿石唇。
4. **`LogicalFloorConnectionMap.cs` + `FloorConnections.hlsl`**：按脏块外扩 2 格增量更新 `RGBA32` 点采样纹理，片元按世界整数像素撒跨缝浮沙（`FloorSandEdge.hlsl`）与临水高台 `3px` 石阶收口（`FloorCliffEdge.hlsl`）。
5. **`SpriteDirectionalSunLit.shader`**：读取次级纹理 `_NormalMap` 变换至世界空间与全局太阳方向 `_GemsSunDirection` 点乘受光。
