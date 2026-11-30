# 07 - Subpixel-Accumulated Pixel Camera Pan（2D 像素相机丝滑平移防闪烁）

修复正交 2D 像素游戏在斜向移动或慢速推镜时点采样地面纹理出现的“像素蠕动闪烁（Pixel Crawling）”与“慢速卡死不动”问题。

## 核心原理
- 维护连续浮点位移累加器 `_requestedPan`（保证每帧不足 1 像素的微输入不丢失），输出到 `Camera.transform.position` 时按当前 `orthographicSize` 与 `scaledPixelWidth/Height` 向相机局部 `Right/Up` 像素网格取整。
- 自动检测外部切镜（如剧情传送、读档直接改相机坐标）并即时重置平移锚点。
