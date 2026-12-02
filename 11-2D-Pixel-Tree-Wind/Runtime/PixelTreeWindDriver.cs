using UnityEngine;

namespace Unity2DGems.PixelTreeWind
{
    /// <summary>
    /// Single-instance scene driver that advances PixelTreeWindGlobal smoothly each frame
    /// and links breeze, gust lean, and clock speed to weather/rain intensity [0..1].
    /// </summary>
    [ExecuteAlways]
    public sealed class PixelTreeWindDriver : MonoBehaviour
    {
        [Range(0f, 1f)]
        [Tooltip("0 = calm clear breeze (1.00x); 1 = full rain gust (breeze 2.30, gust 1.40, clock 1.35x).")]
        public float RainIntensity = 0f;

        [Min(0f)]
        [Tooltip("Global time scale multiplier for wind animation.")]
        public float TimeScale = 1f;

        [Tooltip("When false, resets wind to rest pose in EditMode so scene editing stays crisp and deterministic.")]
        public bool AnimateInEditMode = false;

        float _windTime;

        void Update()
        {
            if (!Application.isPlaying && !AnimateInEditMode)
            {
                if (PixelTreeWindGlobal.IsActive) PixelTreeWindGlobal.Reset();
                return;
            }

            float dt = Application.isPlaying ? Mathf.Min(0.1f, Time.unscaledDeltaTime) : (1f / 60f);
            _windTime = PixelTreeWindGlobal.AdvanceWindTime(_windTime, dt * TimeScale, RainIntensity);
            PixelTreeWindGlobal.Apply(_windTime, RainIntensity);
        }

        void OnDisable()
        {
            PixelTreeWindGlobal.Reset();
        }
    }
}
