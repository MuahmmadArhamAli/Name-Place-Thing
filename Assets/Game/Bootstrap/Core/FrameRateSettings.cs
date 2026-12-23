using UnityEngine;

namespace NamePlaceThing.Bootstrap
{
    [CreateAssetMenu(menuName = "Scriptable Objects/Bootstrap/Frame Rate Settings", fileName = "FrameRateSettings")]
    public sealed class FrameRateSettings : ScriptableObject
    {
        private const int MINIMUM_REFRESH_RATE = 1;

        [SerializeField, Range(0, 4)]
        [Tooltip("VSync intervals per frame. 0 = off, which is required on mobile for the target frame rate to apply.")]
        private int VSyncCount = 0;

        [SerializeField]
        [Tooltip("Use the screen's refresh rate (for example 90 or 120 Hz) as the target frame rate.")]
        private bool MatchDisplayRefreshRate = true;

        [SerializeField, Min(-1)]
        [Tooltip("Used when not matching the display or its refresh rate cannot be read. -1 = platform default.")]
        private int TargetFrameRate = 60;

        #region Applying
        public void Apply()
        {
            QualitySettings.vSyncCount = VSyncCount;
            var target = ResolveTargetFrameRate();
            Application.targetFrameRate = target;
        }

        private int ResolveTargetFrameRate()
        {
            if (!MatchDisplayRefreshRate) return TargetFrameRate;
            var refreshRatio = Screen.currentResolution.refreshRateRatio;
            var refreshValue = refreshRatio.value;
            var refreshRate = Mathf.RoundToInt((float)refreshValue);
            if (refreshRate < MINIMUM_REFRESH_RATE) return TargetFrameRate;
            return refreshRate;
        }
        #endregion
    }
}
