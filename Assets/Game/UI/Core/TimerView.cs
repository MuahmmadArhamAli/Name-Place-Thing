using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: every timer in the game (request 16 B: drawn with the stopwatch art). A small clock face whose sweep shows the share of time left, a hand
    /// that turns with it, and the seconds next to it. Infinite time shows ∞; a wait before the clock starts shows ….
    /// Group D hooks: SecondsLeft / IsUrgent / IsHurryUp for the beeps, Clock and Hand for the clock animation.
    /// </summary>
    public sealed class TimerView : MonoBehaviour
    {
        public const int URGENT_SECONDS = 10;
        private const string INFINITE_TEXT = "∞";
        private const string WAITING_TEXT = "…";
        private static readonly Color URGENT_COLOR = new Color32(240, 70, 70, 255);
        // Request 16 B: the sweep lies over the stopwatch art's dial, so it stays see-through enough to show the ticks.
        private static readonly Color HURRY_SWEEP_COLOR = new Color32(255, 96, 70, 120);

        [SerializeField] private RectTransform ClockFace;
        [SerializeField] private Image Sweep;
        [SerializeField] private RectTransform ClockHand;
        [SerializeField] private TMP_Text Number;
        [SerializeField] private TMP_Text Caption;

        private Color _numberColor;
        private Color _captionColor;
        private Color _sweepColor;

        /// <summary>Whole seconds left while a countdown runs, otherwise -1.</summary>
        public int SecondsLeft { get; private set; } = -1;
        public bool IsUrgent => SecondsLeft >= 0 && SecondsLeft <= URGENT_SECONDS;
        public bool IsHurryUp { get; private set; }
        public RectTransform Clock => ClockFace;
        public RectTransform Hand => ClockHand;

        public void Initialize()
        {
            _numberColor = Number.color;
            _captionColor = Caption == null ? Color.white : Caption.color;
            _sweepColor = Sweep.color;
            Sweep.type = Image.Type.Filled;
            Sweep.fillMethod = Image.FillMethod.Radial360;
            Sweep.fillOrigin = (int)Image.Origin360.Top;
            Sweep.fillClockwise = false;
            ShowWaiting();
        }

        #region States
        /// <summary>A running countdown. total is the length of the whole countdown, for the sweep.</summary>
        public void ShowCountdown(int secondsLeft, double totalSeconds, bool hurryUp)
        {
            SecondsLeft = Mathf.Max(0, secondsLeft);
            IsHurryUp = hurryUp;
            float share = totalSeconds > 0 ? Mathf.Clamp01((float)(SecondsLeft / totalSeconds)) : 0f;
            Number.text = SecondsLeft.ToString();
            Number.color = IsUrgent ? URGENT_COLOR : _numberColor;
            Sweep.color = hurryUp ? HURRY_SWEEP_COLOR : _sweepColor;
            if (Caption != null) Caption.color = hurryUp ? URGENT_COLOR : _captionColor;
            SetShare(share);
        }

        public void ShowInfinite()
        {
            Show(INFINITE_TEXT, 1f);
        }

        public void ShowWaiting()
        {
            Show(WAITING_TEXT, 1f);
        }

        /// <summary>Time is up (or the phase ended): an empty clock at zero.</summary>
        public void ShowStopped()
        {
            Show("0", 0f);
        }

        /// <summary>Optional words beside the clock, such as "Next round" or "Hurry up!". Null hides them.</summary>
        public void SetCaption(string caption)
        {
            if (Caption == null) return;

            Caption.text = caption ?? string.Empty;
            Caption.gameObject.SetActive(!string.IsNullOrEmpty(caption));
        }

        private void Show(string text, float share)
        {
            SecondsLeft = -1;
            IsHurryUp = false;
            Number.text = text;
            Number.color = _numberColor;
            Sweep.color = _sweepColor;
            if (Caption != null) Caption.color = _captionColor;
            SetShare(share);
        }

        private void SetShare(float share)
        {
            Sweep.fillAmount = share;
            // The hand points at the edge of the sweep, turning clockwise as time runs out.
            float angle = -(1f - share) * 360f;
            ClockHand.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
        #endregion
    }
}
