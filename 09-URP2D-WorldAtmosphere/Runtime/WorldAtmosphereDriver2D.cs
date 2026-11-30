using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Unity2DGems.Atmosphere2D
{
    /// <summary>
    /// Drop-in MonoBehaviour driver for WorldAtmosphereController.
    /// Attach to any GameObject, assign your main 2D Camera and Global Light2D,
    /// then scrub HourOfDay (0..24) or enable AutoAdvanceTime to preview the full 24-hour cycle.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WorldAtmosphereDriver2D : MonoBehaviour
    {
        [Header("Scene References")]
        public Camera WorldCamera;
        public Light2D GlobalAmbientLight;

        [Header("Clock")]
        [Range(0f, 24f)] public float HourOfDay = 18.25f;
        public bool AutoAdvanceTime;
        [Tooltip("Simulated in-game hours per real-time second when AutoAdvanceTime is enabled.")]
        [Min(0f)] public float HoursPerSecond = 0.5f;

        [Header("Base Day / Night Ambient (Fallback Before Atmosphere Gradient)")]
        public Color NightAmbientColor = AtmosphereDefaults.DefaultNightAmbient;
        public Color DayAmbientColor = Color.white;
        [Range(0f, 12f)] public float DawnStartHour = 5.0f;
        [Range(0f, 12f)] public float DawnEndHour = 7.5f;
        [Range(12f, 24f)] public float DuskStartHour = 17.5f;
        [Range(12f, 24f)] public float DuskEndHour = 20.0f;

        [Header("Shader Global Property")]
        public string ShadowTintProperty = WorldAtmosphereController.DefaultShadowTintProperty;

        [Header("24-Hour Atmosphere Settings")]
        public AtmosphereSettings Settings = new AtmosphereSettings();

        /// <summary>
        /// Invoked immediately after the hourly ambient gradient and 4 URP Volumes are applied.
        /// Subscribe your directional sun/moon lighting system here so it reads the final tinted ambient color.
        /// </summary>
        public event Action<double, Color> OnAfterAtmosphereApplied;

        private WorldAtmosphereController _controller;

        public WorldAtmosphereController Controller => _controller;

        private void OnEnable()
        {
            if (WorldCamera == null) WorldCamera = Camera.main;
            _controller = new WorldAtmosphereController(ShadowTintProperty);
            ApplyNow();
        }

        private void LateUpdate()
        {
            if (AutoAdvanceTime && Application.isPlaying)
                HourOfDay = (HourOfDay + Time.deltaTime * HoursPerSecond) % 24f;
            ApplyNow();
        }

        private void OnDisable()
        {
            _controller?.Suspend();
        }

        private void OnDestroy()
        {
            _controller?.Dispose();
            _controller = null;
        }

        /// <summary>Evaluates the base linear day factor (0 = full night, 1 = full day).</summary>
        public float EvaluateBaseDayFactor(double hour)
        {
            hour = (hour % 24d + 24d) % 24d;
            if (hour < DawnStartHour || hour >= DuskEndHour) return 0f;
            if (hour < DawnEndHour)
                return Mathf.InverseLerp(DawnStartHour, DawnEndHour, (float)hour);
            if (hour < DuskStartHour)
                return 1f;
            return 1f - Mathf.InverseLerp(DuskStartHour, DuskEndHour, (float)hour);
        }

        /// <summary>Applies the current HourOfDay to GlobalAmbientLight, 4 runtime URP Volumes, and shadow tint global.</summary>
        public void ApplyNow()
        {
            if (_controller == null || GlobalAmbientLight == null) return;
            double h = (HourOfDay % 24d + 24d) % 24d;
            float dayFactor = EvaluateBaseDayFactor(h);
            Color baseAmbient = Color.Lerp(NightAmbientColor, DayAmbientColor, dayFactor);
            GlobalAmbientLight.intensity = 1f;

            _controller.Apply(h, WorldCamera, GlobalAmbientLight, baseAmbient, Settings, gameObject.scene);
            OnAfterAtmosphereApplied?.Invoke(h, GlobalAmbientLight.color);
        }
    }
}
