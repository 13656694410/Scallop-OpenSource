using System;
using UnityEngine;

namespace Unity2DGems.PixelCamera
{
    /// <summary>
    /// Eliminates point-sampled pixel-art texture shimmer ("pixel crawling") during orthographic camera pan:
    /// 1) Accumulates continuous fractional input in <c>_requestedPan</c> so slow (<1px/frame) motion never stalls.
    /// 2) Snaps the rendered camera transform onto exact render-target pixel steps along camera Right/Up axes.
    /// 3) Automatically detects external camera teleports (cutscenes, save loads) and re-anchors cleanly.
    /// </summary>
    [Serializable]
    public sealed class SubpixelAccumulatedPanCamera2D
    {
        public bool Enabled = true;
        [Min(0f)] public float MoveSpeed = 10f;
        [Min(0f)] public float ZoomStep = 2f;
        [Min(0.01f)] public float MinOrthoSize = 2f;
        [Min(0.01f)] public float MaxOrthoSize = 30f;

        [Tooltip("Snaps camera translation to exact render-pixel increments while preserving fractional input accumulation.")]
        public bool SnapPanToRenderPixels = true;

        [NonSerialized] private Camera _trackedCamera;
        [NonSerialized] private Vector3 _panOrigin;
        [NonSerialized] private Vector3 _requestedPan;
        [NonSerialized] private Vector3 _lastRenderedPosition;

        public void Step(Camera camera, Vector2 moveInput, float scrollWheelDelta, float unscaledDeltaTime, bool allowZoom = true)
        {
            if (!Enabled || camera == null || !camera.isActiveAndEnabled || !camera.orthographic)
                return;

            Vector2 clampedMove = Vector2.ClampMagnitude(Sanitize(moveInput), 1f);
            float dt = Mathf.Max(0f, FiniteOr(unscaledDeltaTime, 0f));
            Vector3 displacement = new Vector3(clampedMove.x, clampedMove.y, 0f) * (Mathf.Max(0f, MoveSpeed) * dt);

            float min = Mathf.Min(Mathf.Max(0.01f, MinOrthoSize), Mathf.Max(0.01f, MaxOrthoSize));
            float max = Mathf.Max(Mathf.Max(0.01f, MinOrthoSize), Mathf.Max(0.01f, MaxOrthoSize));
            float size = Mathf.Clamp(FiniteOr(camera.orthographicSize, min), min, max);

            if (allowZoom && ! float.IsNaN(scrollWheelDelta) && !float.IsInfinity(scrollWheelDelta))
                size -= scrollWheelDelta * Mathf.Max(0f, ZoomStep);

            camera.orthographicSize = Mathf.Clamp(size, min, max);
            ApplyPixelAlignedPan(camera, displacement);
        }

        private void ApplyPixelAlignedPan(Camera camera, Vector3 displacement)
        {
            Transform tr = camera.transform;
            Vector3 current = tr.position;

            if (!SnapPanToRenderPixels || camera.scaledPixelWidth <= 0 || camera.scaledPixelHeight <= 0 ||
                Mathf.Abs(tr.forward.z) < 0.999999f)
            {
                _trackedCamera = null;
                tr.position = current + displacement;
                return;
            }

            // Re-anchor immediately if gameplay/cutscene code moved the camera externally
            if (_trackedCamera != camera || !_lastRenderedPosition.Equals(current))
            {
                _trackedCamera = camera;
                _panOrigin = current;
                _requestedPan = Vector3.zero;
            }

            _requestedPan += displacement;

            float worldHeight = 2f * camera.orthographicSize;
            float pixelHeight = worldHeight / camera.scaledPixelHeight;
            float pixelWidth = (worldHeight * camera.aspect) / camera.scaledPixelWidth;

            Vector3 right = tr.right;
            Vector3 up = tr.up;
            float snappedX = Mathf.Round(Vector3.Dot(_requestedPan, right) / pixelWidth) * pixelWidth;
            float snappedY = Mathf.Round(Vector3.Dot(_requestedPan, up) / pixelHeight) * pixelHeight;

            Vector3 rendered = _panOrigin + right * snappedX + up * snappedY;
            rendered.z = current.z;
            tr.position = rendered;
            _lastRenderedPosition = tr.position;
        }

        private static float FiniteOr(float v, float fallback) => (!float.IsNaN(v) && !float.IsInfinity(v)) ? v : fallback;

        private static Vector2 Sanitize(Vector2 v) => new Vector2(FiniteOr(v.x, 0f), FiniteOr(v.y, 0f));
    }
}
