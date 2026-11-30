using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Unity2DGems.Atmosphere2D
{
    /// <summary>
    /// One authored time-of-day grading profile (Day, Night, Dawn, or Dusk).
    /// Its runtime URP Global Volume weight is evaluated from an hourly curve (X = 0..24h, Y = 0..1).
    /// </summary>
    [Serializable]
    public sealed class AtmosphereLook
    {
        [Tooltip("Volume weight curve. X = hour of day (0..24), Y = weight (0..1).")]
        public AnimationCurve Weight;

        [Header("Shadow Tint")]
        [Tooltip("Color mixed into ground/building/contact shadows via global shader vector.")]
        public Color ShadowColor = Color.black;

        [Header("Color Adjustments")]
        [Range(-2f, 2f)] public float PostExposure;
        [Range(-100f, 100f)] public float Contrast;
        [Range(-100f, 100f)] public float Saturation;

        [Header("Split Toning (Warm Highlights / Cool Shadows)")]
        [Tooltip("Mid-grey (0.5) is neutral.")]
        public Color SplitShadows = Color.grey;
        public Color SplitHighlights = Color.grey;
        [Range(-100f, 100f)] public float SplitBalance;

        [Header("Lift Gamma Gain")]
        [Tooltip("Black-point lift: RGB = tint, W = master offset. Keep W around 0.004~0.02 for crisp pixel art.")]
        public Vector4 Lift = new Vector4(1f, 1f, 1f, 0f);

        [Header("Bloom")]
        [Range(0f, 2f)] public float BloomIntensity;
        [Range(0f, 2f)] public float BloomThreshold = 1f;
        [Range(0f, 1f)] public float BloomScatter = 0.7f;

        [Header("Vignette")]
        [Range(0f, 1f)] public float VignetteIntensity;
        public Color VignetteColor = Color.black;
        [Range(0.01f, 1f)] public float VignetteSmoothness = 0.45f;

        public float WeightAt(double hour)
        {
            return Weight == null ? 0f : Mathf.Clamp01(Weight.Evaluate((float)hour));
        }
    }

    /// <summary>
    /// Complete presentation-only 24-hour atmosphere settings:
    /// two-half 10-key hourly ambient gradients, low-elevation warm sunlight push,
    /// global dawn/dusk shadow tinting, and 4 layered URP Volume looks.
    /// </summary>
    [Serializable]
    public sealed class AtmosphereSettings
    {
        [Tooltip("Master toggle for the 24-hour atmosphere pipeline (presentation-only).")]
        public bool Enabled = true;

        [Range(0f, 1f)] public float AmbientStrength = 1f;
        [Range(0f, 1f)] public float PostProcessStrength = 1f;
        [Range(0f, 1f)] public float ShadowTintStrength = 0.8f;

        [Header("Low-Elevation Warm Sun")]
        [Tooltip("Pushes directional sunlight toward saturated sunset orange when sun elevation drops below threshold. Never tints moonlight.")]
        [Range(0f, 1f)] public float LowSunWarmth = 0.6f;
        [Range(5f, 60f)] public float LowSunThresholdDegrees = 35f;
        public Color LowSunColor = AtmosphereDefaults.LowSunOrange;

        [Header("Hourly Ambient Color Gradients")]
        [Tooltip("00:00-12:00 (X = hour / 12). RGB = ambient color; Alpha = blend weight over base ambient.")]
        public Gradient MorningAmbient = AtmosphereDefaults.MorningAmbient();
        [Tooltip("12:00-24:00 (X = (hour - 12) / 12). Keep 12:00 endpoint consistent with MorningAmbient.")]
        public Gradient EveningAmbient = AtmosphereDefaults.EveningAmbient();

        [Header("4-Volume Post-Processing Profiles")]
        public AtmosphereLook Dawn = AtmosphereDefaults.Dawn();
        public AtmosphereLook Dusk = AtmosphereDefaults.Dusk();
        [Tooltip("Base daytime grade (priority 90). Dawn/Dusk volumes (priority 100) blend on top.")]
        public AtmosphereLook Day = AtmosphereDefaults.Day();
        [Tooltip("Base night grade (priority 90): darker, cooler, low Bloom threshold (0.95) so street lamps glow.")]
        public AtmosphereLook Night = AtmosphereDefaults.Night();

        /// <summary>
        /// Evaluates the hourly ambient key color. RGB = target ambient color,
        /// A = blend weight replacing base day/night ambient (scaled by AmbientStrength).
        /// </summary>
        public Color AmbientKeyAt(double hour)
        {
            if (!Enabled) return Color.clear;
            hour = (hour % 24d + 24d) % 24d;
            Gradient g = hour < 12d ? MorningAmbient : EveningAmbient;
            if (g == null) return Color.clear;
            float t = (float)(hour < 12d ? hour / 12d : (hour - 12d) / 12d);
            Color c = g.Evaluate(t);
            c.a *= Mathf.Clamp01(AmbientStrength);
            return c;
        }

        public float DawnWeightAt(double hour)  => Enabled && Dawn  != null ? Dawn.WeightAt(hour)  : 0f;
        public float DuskWeightAt(double hour)  => Enabled && Dusk  != null ? Dusk.WeightAt(hour)  : 0f;
        public float DayWeightAt(double hour)   => Enabled && Day   != null ? Day.WeightAt(hour)   : 0f;
        public float NightWeightAt(double hour) => Enabled && Night != null ? Night.WeightAt(hour) : 0f;

        /// <summary>
        /// Pushes low-angle sunlight toward warm sunset orange without contaminating moonlight.
        /// </summary>
        public Color WarmDirectionalSunColor(Color rawSunColor, float sunElevationDegrees, float sunStrength, bool isMoonlit = false)
        {
            if (!Enabled || isMoonlit || sunStrength <= 0f || LowSunWarmth <= 0f)
                return rawSunColor;
            float threshold = Mathf.Max(1f, LowSunThresholdDegrees);
            float low = 1f - Mathf.SmoothStep(0f, 1f, sunElevationDegrees / threshold);
            Color c = Color.Lerp(rawSunColor, LowSunColor, low * Mathf.Clamp01(LowSunWarmth));
            c.a = rawSunColor.a;
            return c;
        }
    }

    /// <summary>
    /// Battle-tested pixel-art-friendly 24-hour color palettes and flat-tangent Volume curves.
    /// </summary>
    public static class AtmosphereDefaults
    {
        public static readonly Color DefaultNightAmbient = new Color(0.085f, 0.115f, 0.19f, 1f);
        public static readonly Color LowSunOrange        = new Color(1f, 0.50f, 0.22f, 1f);
        public static readonly Color WarmWhite           = new Color(1f, 0.975f, 0.93f, 1f);

        private static Gradient Make((float h, Color c)[] colors, (float h, float a)[] alphas, float originHour)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[colors.Length];
            for (int i = 0; i < colors.Length; i++)
                ck[i] = new GradientColorKey(colors[i].c, (colors[i].h - originHour) / 12f);
            var ak = new GradientAlphaKey[alphas.Length];
            for (int i = 0; i < alphas.Length; i++)
                ak[i] = new GradientAlphaKey(alphas[i].a, (alphas[i].h - originHour) / 12f);
            g.SetKeys(ck, ak);
            return g;
        }

        /// <summary>
        /// 04:30 Deep Indigo -> 05:30 Dusty Violet -> 06:15 Misty Rose -> 07:00 Pale Gold -> 08:30 Warm White.
        /// Before 04:30 alpha fades to 0 so the base night ambient shows through cleanly.
        /// </summary>
        public static Gradient MorningAmbient()
        {
            return Make(
                new[]
                {
                    (4.5f,  new Color(0.17f, 0.18f, 0.38f)),
                    (5.5f,  new Color(0.48f, 0.46f, 0.62f)),
                    (6.25f, new Color(0.90f, 0.78f, 0.84f)),
                    (7.0f,  new Color(1.00f, 0.93f, 0.80f)),
                    (8.5f,  WarmWhite),
                    (12.0f, WarmWhite),
                },
                new[] { (0f, 0f), (3.75f, 0f), (4.5f, 1f), (12f, 1f) },
                0f);
        }

        /// <summary>
        /// Warm White -> 17:00 Gold -> 18:15 Coral Pink -> 19:00 Violet -> 20:00 Twilight Blue -> 21:00 fades back to night ambient.
        /// </summary>
        public static Gradient EveningAmbient()
        {
            return Make(
                new[]
                {
                    (12.0f, WarmWhite),
                    (15.5f, WarmWhite),
                    (17.0f, new Color(1.00f, 0.89f, 0.70f)),
                    (18.25f, new Color(1.00f, 0.74f, 0.66f)),
                    (19.0f, new Color(0.60f, 0.46f, 0.68f)),
                    (20.0f, new Color(0.18f, 0.17f, 0.33f)),
                },
                new[] { (12f, 1f), (20f, 1f), (21f, 0f), (24f, 0f) },
                12f);
        }

        /// <summary>
        /// 4-key plateau curve with all tangents locked to 0 so weights ease smoothly with zero overshoot or flicker.
        /// </summary>
        public static AnimationCurve Plateau(float start, float fullFrom, float fullTo, float end)
        {
            return new AnimationCurve(
                new Keyframe(start, 0f, 0f, 0f),
                new Keyframe(fullFrom, 1f, 0f, 0f),
                new Keyframe(fullTo, 1f, 0f, 0f),
                new Keyframe(end, 0f, 0f, 0f));
        }

        /// <summary>Day (base priority 90): warm highlights, slightly cooler shadows, subtle desaturation to unify palette.</summary>
        public static AtmosphereLook Day()
        {
            return new AtmosphereLook
            {
                Weight = Plateau(6.5f, 8f, 16.5f, 18f),
                ShadowColor = new Color(0.10f, 0.10f, 0.16f),
                PostExposure = 0f,
                Contrast = 8f,
                Saturation = -14f,
                SplitShadows = new Color(0.46f, 0.48f, 0.54f),
                SplitHighlights = new Color(0.60f, 0.54f, 0.45f),
                SplitBalance = 0f,
                Lift = new Vector4(1f, 1f, 1f, 0f),
                BloomIntensity = 0.05f,
                BloomThreshold = 1.30f,
                VignetteIntensity = 0.16f,
                VignetteColor = new Color(0.14f, 0.09f, 0.05f),
            };
        }

        /// <summary>Night (base priority 90): deeper blue exposure (-0.45) + low Bloom threshold (0.95) so lamps & reflections glow.</summary>
        public static AtmosphereLook Night()
        {
            return new AtmosphereLook
            {
                Weight = new AnimationCurve(
                    new Keyframe(0f, 1f, 0f, 0f),
                    new Keyframe(3.75f, 1f, 0f, 0f),
                    new Keyframe(5f, 0f, 0f, 0f),
                    new Keyframe(19.25f, 0f, 0f, 0f),
                    new Keyframe(20.5f, 1f, 0f, 0f),
                    new Keyframe(24f, 1f, 0f, 0f)),
                ShadowColor = new Color(0.06f, 0.08f, 0.20f),
                PostExposure = -0.45f,
                Contrast = 6f,
                Saturation = -18f,
                SplitShadows = new Color(0.36f, 0.44f, 0.66f),
                SplitHighlights = new Color(0.48f, 0.50f, 0.60f),
                SplitBalance = -15f,
                Lift = new Vector4(0.98f, 1f, 1.04f, 0f),
                BloomIntensity = 0.45f,
                BloomThreshold = 0.95f,
                VignetteIntensity = 0.34f,
                VignetteColor = new Color(0.02f, 0.03f, 0.08f),
            };
        }

        /// <summary>
        /// Dawn (override priority 100): kept near-neutral with tiny Lift (0.004) to preserve pixel-art sharpness
        /// without turning the scene milky; the MorningAmbient gradient carries the misty rose/gold mood.
        /// </summary>
        public static AtmosphereLook Dawn()
        {
            return new AtmosphereLook
            {
                Weight = Plateau(4f, 5.25f, 6.75f, 8.25f),
                ShadowColor = new Color(0.16f, 0.17f, 0.40f),
                PostExposure = 0f,
                Contrast = -5f,
                Saturation = -3f,
                SplitShadows = new Color(0.47f, 0.49f, 0.53f),
                SplitHighlights = new Color(0.56f, 0.54f, 0.51f),
                SplitBalance = -5f,
                Lift = new Vector4(1f, 1f, 1f, 0.004f),
                BloomIntensity = 0.10f,
                BloomThreshold = 1.20f,
                VignetteIntensity = 0.05f,
                VignetteColor = new Color(0.08f, 0.09f, 0.12f),
            };
        }

        /// <summary>Dusk (override priority 100): warm sunset orange highlights over cool violet shadows.</summary>
        public static AtmosphereLook Dusk()
        {
            return new AtmosphereLook
            {
                Weight = Plateau(16f, 17.5f, 19.25f, 20.5f),
                ShadowColor = new Color(0.28f, 0.08f, 0.25f),
                PostExposure = 0f,
                Contrast = -4f,
                Saturation = 8f,
                SplitShadows = new Color(0.44f, 0.38f, 0.64f),
                SplitHighlights = new Color(0.78f, 0.56f, 0.40f),
                SplitBalance = 10f,
                Lift = new Vector4(1.02f, 1f, 1.04f, 0.01f),
                BloomIntensity = 0.30f,
                BloomThreshold = 1.10f,
                VignetteIntensity = 0.26f,
                VignetteColor = new Color(0.16f, 0.05f, 0.12f),
            };
        }
    }

    /// <summary>
    /// Zero-asset runtime atmosphere controller.
    /// Creates four HideFlags.DontSave global URP Volumes on demand (Day/Night at priority 90; Dawn/Dusk at priority 100),
    /// writes the hourly ambient tint and global shadow tint shader vector, and cleanly restores prior camera/shader state on Suspend/Dispose.
    /// </summary>
    public sealed class WorldAtmosphereController : IDisposable
    {
        public const string DefaultShadowTintProperty = "_WorldShadowTint";

        private sealed class LookVolume
        {
            public GameObject Object;
            public Volume Volume;
            public VolumeProfile Profile;
            public ColorAdjustments Color;
            public SplitToning Split;
            public LiftGammaGain Lift;
            public Bloom Bloom;
            public Vignette Vignette;
        }

        private readonly int _shadowTintId;
        private LookVolume _dawn, _dusk, _day, _night;
        private UniversalAdditionalCameraData _camera;
        private bool _cameraOriginalPost;
        private bool _cameraWritten;
        private Vector4 _shadowBefore;
        private Vector4 _shadowApplied;
        private bool _shadowWritten;

        public WorldAtmosphereController(string shadowTintShaderProperty = DefaultShadowTintProperty)
        {
            _shadowTintId = Shader.PropertyToID(string.IsNullOrEmpty(shadowTintShaderProperty)
                ? DefaultShadowTintProperty
                : shadowTintShaderProperty);
        }

        public float LastAmbientWeight { get; private set; }
        public float LastDawnWeight { get; private set; }
        public float LastDuskWeight { get; private set; }
        public float LastDayWeight { get; private set; }
        public float LastNightWeight { get; private set; }

        public Volume DayVolume   => _day   != null ? _day.Volume   : null;
        public Volume NightVolume => _night != null ? _night.Volume : null;
        public Volume DawnVolume  => _dawn  != null ? _dawn.Volume  : null;
        public Volume DuskVolume  => _dusk  != null ? _dusk.Volume  : null;

        /// <summary>Blends the hourly gradient color over a base day/night ambient color.</summary>
        public static Color AmbientAt(AtmosphereSettings settings, double hour, Color baseAmbient, out float weight)
        {
            weight = 0f;
            if (settings == null) return baseAmbient;
            Color key = settings.AmbientKeyAt(hour);
            weight = Mathf.Clamp01(key.a);
            Color c = Color.Lerp(baseAmbient, key, weight);
            c.a = baseAmbient.a;
            return c;
        }

        /// <summary>Computes global shadow tint vector: RGB = dawn/dusk tinted shadow color, A = blend factor (0..1).</summary>
        public static Vector4 ShadowTintAt(AtmosphereSettings settings, double hour)
        {
            if (settings == null) return Vector4.zero;
            float dawn = settings.DawnWeightAt(hour);
            float dusk = settings.DuskWeightAt(hour);
            float sum = dawn + dusk;
            if (sum <= 0f) return Vector4.zero;
            Color c = (settings.Dawn.ShadowColor * dawn + settings.Dusk.ShadowColor * dusk) / sum;
            float alpha = Mathf.Clamp01(Mathf.Max(dawn, dusk)) * Mathf.Clamp01(settings.ShadowTintStrength);
            return new Vector4(c.r, c.g, c.b, alpha);
        }

        /// <summary>
        /// Applies hourly ambient gradient, global shadow tint, and 4 layered URP Volumes.
        /// IMPORTANT: Call this BEFORE computing directional sun ambient-removal terms so every lit shader sees the final ambient color.
        /// </summary>
        public void Apply(
            double hour,
            Camera worldCamera,
            Light2D ambientLight,
            Color baseAmbientColor,
            AtmosphereSettings settings,
            Scene scene,
            Action<double, float> onDaylightWeight = null)
        {
            if (ambientLight == null)
            {
                Suspend();
                return;
            }

            hour = (hour % 24d + 24d) % 24d;
            ambientLight.color = AmbientAt(settings, hour, baseAmbientColor, out float ambWeight);
            LastAmbientWeight = ambWeight;

            ApplyShadowTint(ShadowTintAt(settings, hour));
            ApplyPost(settings, hour, worldCamera, scene, onDaylightWeight);
        }

        private void ApplyShadowTint(Vector4 tint)
        {
            if (!_shadowWritten)
            {
                _shadowBefore = Shader.GetGlobalVector(_shadowTintId);
                _shadowWritten = true;
            }
            _shadowApplied = tint;
            Shader.SetGlobalVector(_shadowTintId, tint);
        }

        private void ApplyPost(
            AtmosphereSettings settings,
            double hour,
            Camera worldCamera,
            Scene scene,
            Action<double, float> onDaylightWeight)
        {
            float strength = settings != null ? Mathf.Clamp01(settings.PostProcessStrength) : 0f;
            float dawn  = settings != null ? settings.DawnWeightAt(hour)  * strength : 0f;
            float dusk  = settings != null ? settings.DuskWeightAt(hour)  * strength : 0f;
            float day   = settings != null ? settings.DayWeightAt(hour)   * strength : 0f;
            float night = settings != null ? settings.NightWeightAt(hour) * strength : 0f;

            LastDawnWeight = dawn;
            LastDuskWeight = dusk;
            LastDayWeight = day;
            LastNightWeight = night;

            var camData = worldCamera != null ? worldCamera.GetComponent<UniversalAdditionalCameraData>() : null;
            if (_cameraWritten && _camera != camData) RestoreCamera();

            if (Mathf.Max(Mathf.Max(dawn, dusk), Mathf.Max(day, night)) <= 0.001f || camData == null || camData.volumeLayerMask.value == 0)
            {
                if (_dawn  != null) _dawn.Volume.weight  = 0f;
                if (_dusk  != null) _dusk.Volume.weight  = 0f;
                if (_day   != null) _day.Volume.weight   = 0f;
                if (_night != null) _night.Volume.weight = 0f;
                onDaylightWeight?.Invoke(hour, 0f);
                RestoreCamera();
                return;
            }

            int mask = camData.volumeLayerMask.value;
            // Day / Night form the base grade (priority 90); Dawn / Dusk smoothly override on top (priority 100).
            if (_day   == null) _day   = CreateVolume("Atmosphere Volume Day (Runtime)",   scene, mask, 90f);
            if (_night == null) _night = CreateVolume("Atmosphere Volume Night (Runtime)", scene, mask, 90f);
            if (_dawn  == null) _dawn  = CreateVolume("Atmosphere Volume Dawn (Runtime)",  scene, mask, 100f);
            if (_dusk  == null) _dusk  = CreateVolume("Atmosphere Volume Dusk (Runtime)",  scene, mask, 100f);

            Write(_day,   settings.Day,   day);
            Write(_night, settings.Night, night);
            Write(_dawn,  settings.Dawn,  dawn);
            Write(_dusk,  settings.Dusk,  dusk);

            if (!_cameraWritten)
            {
                _camera = camData;
                _cameraOriginalPost = camData.renderPostProcessing;
                _cameraWritten = true;
            }

            onDaylightWeight?.Invoke(hour, day);
            camData.renderPostProcessing = true;
        }

        private static void Write(LookVolume v, AtmosphereLook look, float weight)
        {
            v.Color.postExposure.value = look.PostExposure;
            v.Color.contrast.value = look.Contrast;
            v.Color.saturation.value = look.Saturation;

            v.Split.shadows.value = look.SplitShadows;
            v.Split.highlights.value = look.SplitHighlights;
            v.Split.balance.value = look.SplitBalance;

            v.Lift.lift.value = look.Lift;

            v.Bloom.intensity.value = look.BloomIntensity;
            v.Bloom.threshold.value = look.BloomThreshold;
            v.Bloom.scatter.value = look.BloomScatter;

            v.Vignette.intensity.value = look.VignetteIntensity;
            v.Vignette.color.value = look.VignetteColor;
            v.Vignette.smoothness.value = look.VignetteSmoothness;

            v.Volume.weight = weight;
        }

        private static LookVolume CreateVolume(string name, Scene scene, int layerMask, float priority)
        {
            var v = new LookVolume();
            v.Profile = ScriptableObject.CreateInstance<VolumeProfile>();
            v.Profile.hideFlags = HideFlags.HideAndDontSave;

            v.Color = v.Profile.Add<ColorAdjustments>(false);
            v.Color.postExposure.overrideState = true;
            v.Color.contrast.overrideState = true;
            v.Color.saturation.overrideState = true;

            v.Split = v.Profile.Add<SplitToning>(false);
            v.Split.shadows.overrideState = true;
            v.Split.highlights.overrideState = true;
            v.Split.balance.overrideState = true;

            v.Lift = v.Profile.Add<LiftGammaGain>(false);
            v.Lift.lift.overrideState = true;

            v.Bloom = v.Profile.Add<Bloom>(false);
            v.Bloom.intensity.overrideState = true;
            v.Bloom.threshold.overrideState = true;
            v.Bloom.scatter.overrideState = true;

            v.Vignette = v.Profile.Add<Vignette>(false);
            v.Vignette.intensity.overrideState = true;
            v.Vignette.color.overrideState = true;
            v.Vignette.smoothness.overrideState = true;

            foreach (var comp in v.Profile.components)
                comp.hideFlags = HideFlags.HideAndDontSave;

            v.Object = new GameObject(name);
            int layer = 0;
            while (layer < 31 && (layerMask & (1 << layer)) == 0) layer++;
            v.Object.layer = layer;
            if (scene.IsValid() && scene.isLoaded)
                SceneManager.MoveGameObjectToScene(v.Object, scene);
            v.Object.hideFlags = HideFlags.DontSave;

            v.Volume = v.Object.AddComponent<Volume>();
            v.Volume.isGlobal = true;
            v.Volume.priority = priority;
            v.Volume.weight = 0f;
            v.Volume.sharedProfile = v.Profile;
            return v;
        }

        private void RestoreCamera()
        {
            if (_cameraWritten && _camera != null)
                _camera.renderPostProcessing = _cameraOriginalPost;
            _cameraWritten = false;
            _camera = null;
        }

        private static void Release(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        private static void Release(LookVolume v)
        {
            if (v == null) return;
            Release(v.Object);
            if (v.Profile != null)
            {
                foreach (var comp in v.Profile.components) Release(comp);
                Release(v.Profile);
            }
        }

        public void Suspend()
        {
            RestoreCamera();
            if (_shadowWritten && Shader.GetGlobalVector(_shadowTintId) == _shadowApplied)
                Shader.SetGlobalVector(_shadowTintId, _shadowBefore);
            _shadowWritten = false;

            Release(_dawn);
            Release(_dusk);
            Release(_day);
            Release(_night);
            _dawn = _dusk = _day = _night = null;
            LastAmbientWeight = LastDawnWeight = LastDuskWeight = LastDayWeight = LastNightWeight = 0f;
        }

        public void Dispose()
        {
            Suspend();
        }
    }
}
