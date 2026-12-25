using UnityEngine;
using UnityEngine.EventSystems;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Moves the page content up while a phone keyboard is open, so the focused text field stays above it
    /// (request 15, group B). Works for any GameInputField inside the lifted content.
    /// </summary>
    public sealed class KeyboardLift : MonoBehaviour
    {
        private const float FIELD_MARGIN = 12f;
        private const float LIFT_SMOOTH_SECONDS = 0.08f;

        [Tooltip("Editor only: the share of the screen height treated as an open keyboard while a field is focused. 0 turns it off.")]
        [Range(0f, 0.6f)]
        [SerializeField] private float EditorKeyboardShare;

        private readonly SoftKeyboardArea _keyboard = new();
        private readonly Vector3[] _corners = new Vector3[4];
        private RectTransform _content;
        private Canvas _canvas;
        private float _lift;
        private float _liftSpeed;

        public void Initialize(RectTransform content)
        {
            _content = content;
            _canvas = content.GetComponentInParent<Canvas>().rootCanvas;
        }

        /// <summary>Editor testing: simulates a keyboard covering this share of the screen.</summary>
        public void SimulateKeyboard(float screenShare)
        {
            EditorKeyboardShare = Mathf.Clamp(screenShare, 0f, 0.6f);
        }

        public float CurrentLift => _lift;

        private void OnDisable()
        {
            _lift = 0f;
            _liftSpeed = 0f;
            ApplyLift();
        }

        #region Lift
        private void LateUpdate()
        {
            if (_content == null) return;

            var field = FocusedField();
            float keyboardHeight = _keyboard.ReadHeight(field != null, EditorKeyboardShare);
            float target = TargetLift(field, keyboardHeight);
            _lift = Mathf.SmoothDamp(_lift, target, ref _liftSpeed, LIFT_SMOOTH_SECONDS, Mathf.Infinity, Time.unscaledDeltaTime);
            if (Mathf.Abs(_lift - target) < 0.5f) _lift = target;
            ApplyLift();
        }

        private GameInputField FocusedField()
        {
            var events = EventSystem.current;
            if (events == null) return null;

            var selected = events.currentSelectedGameObject;
            if (selected == null) return null;
            if (!selected.TryGetComponent<GameInputField>(out var field)) return null;
            if (!field.isFocused) return null;
            if (!field.transform.IsChildOf(_content)) return null;

            return field;
        }

        // Canvas units the content must move up so the field's bottom edge sits just above the keyboard.
        private float TargetLift(GameInputField field, float keyboardHeight)
        {
            if (field == null || keyboardHeight <= 0f) return 0f;

            float scale = _canvas.scaleFactor;
            ((RectTransform)field.transform).GetWorldCorners(_corners);
            // Overlay canvas: world positions are screen pixels. Remove the lift already applied to compare at rest.
            float restingBottom = _corners[0].y - _lift * scale;
            float restingTop = _corners[1].y - _lift * scale;
            float keyboardTop = keyboardHeight + FIELD_MARGIN * scale;
            float needed = (keyboardTop - restingBottom) / scale;
            // A field taller than the space above the keyboard keeps its top on screen.
            float roomAbove = (Screen.height - restingTop) / scale - FIELD_MARGIN;
            float lift = Mathf.Min(needed, Mathf.Max(0f, roomAbove));
            return Mathf.Max(0f, lift);
        }

        private void ApplyLift()
        {
            if (_content == null) return;

            var position = _content.anchoredPosition;
            position.y = _lift;
            _content.anchoredPosition = position;
        }
        #endregion
    }
}
