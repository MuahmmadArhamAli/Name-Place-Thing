using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: draws a Toggle as an on/off switch (a knob that slides along a coloured track).
    /// The Toggle itself keeps the value; this only shows it.
    /// </summary>
    [RequireComponent(typeof(Toggle))]
    public sealed class SwitchToggle : MonoBehaviour
    {
        private static readonly Color ON_COLOR = new Color32(46, 196, 120, 255);
        private static readonly Color OFF_COLOR = new Color32(196, 204, 214, 255);
        private const float LOCKED_ALPHA = 0.55f;

        [SerializeField] private Image Track;
        [SerializeField] private RectTransform Knob;

        private Toggle _toggle;
        private bool _dimmed;

        public Toggle Toggle => _toggle;

        public void Initialize()
        {
            _toggle = GetComponent<Toggle>();
            _toggle.onValueChanged.AddListener(_ => Refresh());
            Refresh();
        }

        #region Display
        public void SetIsOnWithoutNotify(bool isOn)
        {
            _toggle.SetIsOnWithoutNotify(isOn);
            Refresh();
        }

        /// <summary>dimmed fades the switch to show it is locked by another setting; a switch that is only read-only
        /// (a player who is not the host) keeps its full colour so its value stays easy to read.</summary>
        public void SetInteractable(bool interactable, bool dimmed)
        {
            _toggle.interactable = interactable;
            _dimmed = dimmed;
            Refresh();
        }

        private void Refresh()
        {
            bool isOn = _toggle.isOn;
            Color color = isOn ? ON_COLOR : OFF_COLOR;
            if (_dimmed) color.a = LOCKED_ALPHA;
            Track.color = color;
            float x = isOn ? 1f : 0f;
            Knob.anchorMin = new Vector2(x, 0.5f);
            Knob.anchorMax = new Vector2(x, 0.5f);
            Knob.pivot = new Vector2(x, 0.5f);
            Knob.anchoredPosition = new Vector2(isOn ? -3f : 3f, 0f);
        }
        #endregion
    }
}
