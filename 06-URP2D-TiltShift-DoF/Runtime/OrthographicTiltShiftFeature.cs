using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Unity2DGems.TiltShiftDoF
{
    /// <summary>
    /// Attach to an Orthographic Camera to enable art-pixel-scaled 2D tilt-shift miniature depth of field.
    /// </summary>
    [DisallowMultipleComponent, RequireComponent(typeof(Camera))]
    public sealed class OrthographicTiltShiftFocus : MonoBehaviour
    {
        [Tooltip("Vertical center of the crisp focal band in [0=bottom .. 1=top].")]
        [Range(0f, 1f)] public float FocusHeight = 0.46f;

        [Tooltip("Half-height of the 100% sharp focal band as a fraction of screen height.")]
        [Range(0f, 0.48f)] public float SharpHalfHeight = 0.19f;

        [Tooltip("Transition distance from sharp band to maximum blur.")]
        [Range(0.02f, 0.5f)] public float Falloff = 0.25f;

        [Tooltip("Maximum blur radius expressed in source art pixels (auto-scales with camera zoom!).")]
        [Range(0f, 4f)] public float ArtPixelRadius = 2.8f;

        [Tooltip("Extra far-corner blur boost weight [0..1] during bright daylight.")]
        [Range(0f, 4f)] public float FarCornerBoostRadius = 1.6f;

        [Range(0f, 1f)] public float FarCornerWeight = 1f;
        public float PixelsPerUnit = 16f;
    }

    /// <summary>
    /// Add this Renderer Feature to your URP 2D Renderer Data asset and assign <c>Hidden/Unity2DGems/OrthographicTiltShift</c>.
    /// </summary>
    public sealed class OrthographicTiltShiftFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader focusShader;
        private Material _material;
        private TiltShiftPass _pass;

        public override void Create()
        {
            _pass?.Release();
            CoreUtils.Destroy(_material);
            Shader s = focusShader != null ? focusShader : Shader.Find("Hidden/Unity2DGems/OrthographicTiltShift");
            _material = s != null ? CoreUtils.CreateEngineMaterial(s) : null;
            _pass = new TiltShiftPass(_material);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            Camera cam = data.cameraData.camera;
            if (_material == null || cam.cameraType != CameraType.Game || !cam.orthographic ||
                !cam.TryGetComponent<OrthographicTiltShiftFocus>(out var focus) ||
                !focus.isActiveAndEnabled || focus.ArtPixelRadius <= 0f)
            {
                return;
            }
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            _pass?.Release();
            CoreUtils.Destroy(_material);
        }

        private sealed class TiltShiftPass : ScriptableRenderPass
        {
            private readonly Material _material;
            private RTHandle _tempColor;

            public TiltShiftPass(Material material)
            {
                _material = material;
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                ConfigureInput(ScriptableRenderPassInput.Color);
            }

            public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData data)
            {
                RenderTextureDescriptor desc = data.cameraData.cameraTargetDescriptor;
                desc.depthBufferBits = 0;
                desc.msaaSamples = 1;
                RenderingUtils.ReAllocateIfNeeded(
                    ref _tempColor, desc, FilterMode.Point, TextureWrapMode.Clamp, name: "_TiltShiftTempColor");
            }

            public override void Execute(ScriptableRenderContext context, ref RenderingData data)
            {
                Camera cam = data.cameraData.camera;
                var focus = cam.GetComponent<OrthographicTiltShiftFocus>();
                RenderTextureDescriptor desc = data.cameraData.cameraTargetDescriptor;

                float ppu = Mathf.Max(1f, focus.PixelsPerUnit);
                float screenPixelsPerArtPixel = desc.height / (2f * cam.orthographicSize * ppu);
                float radiusPx = Mathf.Min(7f, focus.ArtPixelRadius * screenPixelsPerArtPixel);
                float farBoostPx = focus.FarCornerWeight * Mathf.Min(4f, focus.FarCornerBoostRadius * screenPixelsPerArtPixel);
                bool yFlipped = data.cameraData.IsCameraProjectionMatrixFlipped();

                _material.SetVector("_TiltFocusParams", new Vector4(focus.FocusHeight, focus.SharpHalfHeight, focus.Falloff, radiusPx));
                _material.SetFloat("_TiltFarCornerRadius", farBoostPx);
                _material.SetVector("_TiltTexelSize", new Vector4(1f / desc.width, 1f / desc.height, yFlipped ? 1f : 0f, 0f));

                RTHandle cameraColor = data.cameraData.renderer.cameraColorTargetHandle;
                CommandBuffer cmd = CommandBufferPool.Get("Orthographic 2D TiltShift");
                Blitter.BlitCameraTexture(cmd, cameraColor, _tempColor, _material, 0);
                Blitter.BlitCameraTexture(cmd, _tempColor, cameraColor);
                context.ExecuteCommandBuffer(cmd);
                CommandBufferPool.Release(cmd);
            }

            public void Release() => _tempColor?.Release();
        }
    }
}
