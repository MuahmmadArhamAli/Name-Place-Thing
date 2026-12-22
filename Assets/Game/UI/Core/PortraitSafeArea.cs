using UnityEngine;

namespace NamePlaceThing.UI
{
    [RequireComponent(typeof(RectTransform))]
    public sealed class PortraitSafeArea : MonoBehaviour
    {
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

        #region Screen Insets
        private void LateUpdate()
        {
            if (_rect != null) ApplyScreenInsets();
        }

        private void ApplyScreenInsets()
        {
            var viewport = new Vector2Int(Screen.width, Screen.height);
            var area = Screen.safeArea;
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
        #endregion
    }
}
