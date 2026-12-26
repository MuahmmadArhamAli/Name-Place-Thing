using UnityEngine;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Fits the UI content to the phone's safe area (notch, status bar, rounded corners, gesture bar), so nothing at the
    /// top or bottom is drawn where the phone hides it. Request 16 B: the editor can fake a safe area for testing.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class PortraitSafeArea : MonoBehaviour
    {
        [Tooltip("Editor only: a pretend safe area, as shares of the screen cut from each side (x left, y top, z right, w bottom). Zero uses Screen.safeArea.")]
        [SerializeField] private Vector4 EditorInsets;

        private RectTransform _rect;
        private Vector2Int _viewport;
        private Rect _safeArea;

        public void Initialize()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            Screen.orientation = ScreenOrientation.Portrait;
#endif
            _rect = (RectTransform)transform;
            ApplyScreenInsets();
        }

        /// <summary>Editor testing: pretends the phone hides these shares of the screen (x left, y top, z right, w bottom).</summary>
        public void SimulateInsets(Vector4 shares)
        {
            EditorInsets = shares;
            if (_rect != null) ApplyScreenInsets();
        }

        public Rect CurrentSafeArea => _safeArea;

        #region Screen Insets
        private void LateUpdate()
        {
            if (_rect != null) ApplyScreenInsets();
        }

        private void ApplyScreenInsets()
        {
            var viewport = new Vector2Int(Screen.width, Screen.height);
            var area = ReadSafeArea(viewport);
            if (viewport.x <= 0 || viewport.y <= 0 || area.width <= 0f || area.height <= 0f)
                return;
            if (_viewport == viewport && _safeArea == area)
                return;

            _viewport = viewport;
            _safeArea = area;
            _rect.anchorMin = new Vector2(Mathf.Clamp01(area.xMin / viewport.x), Mathf.Clamp01(area.yMin / viewport.y));
            _rect.anchorMax = new Vector2(Mathf.Clamp01(area.xMax / viewport.x), Mathf.Clamp01(area.yMax / viewport.y));
            _rect.offsetMin = _rect.offsetMax = Vector2.zero;
        }

        private Rect ReadSafeArea(Vector2Int viewport)
        {
#if UNITY_EDITOR
            if (EditorInsets != Vector4.zero)
            {
                float left = viewport.x * EditorInsets.x;
                float top = viewport.y * EditorInsets.y;
                float right = viewport.x * EditorInsets.z;
                float bottom = viewport.y * EditorInsets.w;
                return new Rect(left, bottom, viewport.x - left - right, viewport.y - top - bottom);
            }
#endif
            return Screen.safeArea;
        }
        #endregion
    }
}
