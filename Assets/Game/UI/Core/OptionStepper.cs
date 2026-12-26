using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: a − value + control for a number setting. It moves between fixed stops; a value set from
    /// outside that is not a stop is shown as it is and the next tap moves to the nearest stop in that direction.
    /// The stop INFINITE is shown as ∞ (writing time).
    /// </summary>
    public sealed class OptionStepper : MonoBehaviour
    {
        public const int INFINITE = -1;
        private const string INFINITE_TEXT = "∞";
        private const float LOCKED_ALPHA = 0.45f;

        [SerializeField] private Button MinusButton;
        [SerializeField] private Button PlusButton;
        [SerializeField] private TMP_Text ValueLabel;
        [SerializeField] private string Unit = "";

        private readonly List<int> _stops = new();
        private IOptionStepperHandler _handler;
        private int _value;
        private bool _editable = true;
        private bool _locked;

        public int Value => _value;
        public bool IsInfinite => _value == INFINITE;

        public void Initialize(IOptionStepperHandler handler, int[] stops, int value)
        {
            _handler = handler;
            _stops.Clear();
            _stops.AddRange(stops);
            MinusButton.onClick.AddListener(() => Step(-1));
            PlusButton.onClick.AddListener(() => Step(1));
            SetValueWithoutNotify(value);
        }

        #region Value
        public void SetValueWithoutNotify(int value)
        {
            _value = value;
            Refresh();
        }

        public void SetEditable(bool editable)
        {
            _editable = editable;
            Refresh();
        }

        /// <summary>A locked stepper still shows its buttons but cannot change (for example hurry-up time while the
        /// hurry-up timer is off).</summary>
        public void SetLocked(bool locked)
        {
            _locked = locked;
            Refresh();
        }

        private void Step(int direction)
        {
            int next = NextStop(direction);
            if (next == _value) return;

            _value = next;
            Refresh();
            _handler.OnStepperChanged(this);
        }

        private int NextStop(int direction)
        {
            int position = OrderOf(_value);
            if (direction > 0)
            {
                foreach (var stop in _stops)
                    if (OrderOf(stop) > position) return stop;
                return _value;
            }

            for (int i = _stops.Count - 1; i >= 0; i--)
                if (OrderOf(_stops[i]) < position) return _stops[i];
            return _value;
        }

        // Infinite sorts after every number.
        private static int OrderOf(int value)
        {
            return value == INFINITE ? int.MaxValue : value;
        }

        private void Refresh()
        {
            ValueLabel.text = IsInfinite ? INFINITE_TEXT : _value + Unit;
            int position = OrderOf(_value);
            bool canLower = _stops.Count > 0 && OrderOf(_stops[0]) < position;
            bool canRaise = _stops.Count > 0 && OrderOf(_stops[_stops.Count - 1]) > position;
            MinusButton.gameObject.SetActive(_editable);
            PlusButton.gameObject.SetActive(_editable);
            MinusButton.interactable = canLower && !_locked;
            PlusButton.interactable = canRaise && !_locked;
            ValueLabel.alpha = _locked ? LOCKED_ALPHA : 1f;
        }
        #endregion
    }
}
