using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group D: when the hurry-up countdown starts, a big copy of the writing clock pops into the middle of
    /// the screen, shakes while its hand spins, then shrinks into the header clock. It never blocks touches, so players
    /// keep typing. Plays once per round, and only for a hurry-up that started a moment ago (a late or returning player
    /// does not see an old one).
    /// </summary>
    internal sealed class HurryUpAlertMotion
    {
        public const double LATE_SECONDS = 2.0;
        private const float DIM_ALPHA = 0.45f;
        private const float DIM_SECONDS = 0.15f;
        private const float POP_SECONDS = 0.35f;
        private const float BIG_CLOCK_SIZE = 200f;
        private const float SHAKE_START = 0.2f;
        private const float SHAKE_SECONDS = 0.7f;
        private const float SHAKE_DEGREES = 14f;
        private const float SHAKE_VIBRATO = 42f;
        private const float SPIN_SECONDS = 0.9f;
        private const float TITLE_START = 0.12f;
        private const float TITLE_SECONDS = 0.3f;
        private const float TITLE_GAP = 40f;
        // The canvas is 360 units wide, so the title fits inside the screen frame.
        private const float TITLE_FONT_SIZE = 44f;
        private const float TITLE_MIN_FONT_SIZE = 24f;
        private const float TITLE_WIDTH = 300f;
        private const float TITLE_HEIGHT = 60f;
        private const float SHRINK_START = 1.05f;
        private const float SHRINK_SECONDS = 0.5f;
        private const float FADE_OUT_SECONDS = 0.3f;
        private static readonly Color DIM_COLOR = new Color32(4, 18, 32, 255);
        private static readonly Color TITLE_COLOR = new Color32(255, 96, 70, 255);

        private TweenRegistry _tweens;
        private TimerView _timer;
        private RectTransform _overlay;
        private CanvasGroup _overlayGroup;
        private Image _dim;
        private RectTransform _clock;
        private RectTransform _hand;
        private RectTransform _title;
        private TMP_Text _titleLabel;
        private CanvasGroup _headerClockGroup;
        private float _bigScale;
        private int _seenRound;

        public bool IsPlaying => _overlayGroup != null && _tweens.IsPlaying(_overlayGroup, MotionChannel.Fade);

        public void Initialize(Transform overlayParent, Transform loadingOverlay, TimerView timer, TMP_Text titleStyle,
            TweenRegistry tweens)
        {
            _tweens = tweens;
            _timer = timer;
            if (_timer == null || _timer.Clock == null) return;

            _headerClockGroup = _timer.Clock.GetComponent<CanvasGroup>();
            if (_headerClockGroup == null) _headerClockGroup = _timer.Clock.gameObject.AddComponent<CanvasGroup>();
            CreateOverlay(overlayParent, loadingOverlay, titleStyle);
        }

        #region Playback
        /// <summary>
        /// Call on every render of the writing screen. secondsSinceStart is how long ago the hurry-up began.
        /// onGamePage false still shows the alert, but it fades where it is instead of flying to a clock off screen.
        /// </summary>
        public void Present(int round, double secondsSinceStart, bool onGamePage)
        {
            if (_overlay == null || round == _seenRound) return;

            _seenRound = round;
            if (secondsSinceStart > LATE_SECONDS) return;

            Play(onGamePage);
        }

        /// <summary>Jumps to the end: no overlay, header clock showing.</summary>
        public void Complete()
        {
            if (_overlayGroup != null) _tweens.Stop(_overlayGroup, MotionChannel.Fade);
        }

        /// <summary>Completes and forgets which round was shown.</summary>
        public void Reset()
        {
            Complete();
            _seenRound = 0;
        }

        private void Play(bool flyToHeader)
        {
            Complete();
            _overlay.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();
            PrepareClock();

            var alert = DOTween.Sequence();
            alert.Insert(0f, _dim.DOFade(DIM_ALPHA, DIM_SECONDS));
            AddPop(alert);
            AddShake(alert);
            AddTitle(alert);
            if (flyToHeader) AddShrinkToHeader(alert);
            else AddFadeOut(alert);
            _tweens.Play(_overlayGroup, MotionChannel.Fade, alert, Finish);
        }

        private void AddPop(Sequence alert)
        {
            var pop = DOVirtual.Float(0f, 1f, POP_SECONDS, value => _clock.localScale = Vector3.one * (_bigScale * value));
            pop.SetEase(Ease.OutBack, 2.2f);
            alert.Insert(0f, pop);
        }

        private void AddShake(Sequence alert)
        {
            var shake = DOVirtual.Float(1f, 0f, SHAKE_SECONDS, strength =>
            {
                float angle = Mathf.Sin(strength * SHAKE_VIBRATO) * strength * SHAKE_DEGREES;
                _clock.localRotation = Quaternion.Euler(0f, 0f, angle);
            });
            shake.SetEase(Ease.Linear);
            alert.Insert(SHAKE_START, shake);

            if (_hand == null) return;

            // The hand races once round the face and stops where the real clock's hand is.
            float resting = _hand.localEulerAngles.z;
            var spin = DOVirtual.Float(0f, 1f, SPIN_SECONDS,
                progress => _hand.localRotation = Quaternion.Euler(0f, 0f, resting - 360f * (1f - progress)));
            spin.SetEase(Ease.OutCubic);
            alert.Insert(0f, spin);
        }

        private void AddTitle(Sequence alert)
        {
            _title.localScale = Vector3.zero;
            var pop = _title.DOScale(Vector3.one, TITLE_SECONDS);
            pop.SetEase(Ease.OutBack, 3f);
            alert.Insert(TITLE_START, pop);
        }

        private void AddShrinkToHeader(Sequence alert)
        {
            var shrink = DOVirtual.Float(0f, 1f, SHRINK_SECONDS, FlyTowardHeader);
            shrink.SetEase(Ease.InOutCubic);
            alert.Insert(SHRINK_START, shrink);
            alert.Insert(SHRINK_START, _dim.DOFade(0f, SHRINK_SECONDS));
            alert.Insert(SHRINK_START, _titleLabel.DOFade(0f, SHRINK_SECONDS * 0.5f));
        }

        private void AddFadeOut(Sequence alert)
        {
            var group = GroupOf(_clock);
            alert.Insert(SHRINK_START, group.DOFade(0f, FADE_OUT_SECONDS));
            alert.Insert(SHRINK_START, _dim.DOFade(0f, FADE_OUT_SECONDS));
            alert.Insert(SHRINK_START, _titleLabel.DOFade(0f, FADE_OUT_SECONDS));
        }

        private void FlyTowardHeader(float progress)
        {
            // Read the header clock every frame, so a scroll or the keyboard lift cannot leave the big clock behind.
            var header = _timer.Clock;
            Vector3 world = header.TransformPoint(header.rect.center);
            Vector2 local = _overlay.InverseTransformPoint(world);
            Vector2 destination = local - _overlay.rect.center;
            float destinationScale = header.lossyScale.x / _overlay.lossyScale.x;

            _clock.anchoredPosition = Vector2.Lerp(Vector2.zero, destination, progress);
            _clock.localScale = Vector3.one * Mathf.Lerp(_bigScale, destinationScale, progress);
            _clock.localRotation = Quaternion.identity;
            _title.anchoredPosition = new Vector2(0f, -(BIG_CLOCK_SIZE * 0.5f + TITLE_GAP)) + _clock.anchoredPosition;
        }

        private void Finish()
        {
            if (_headerClockGroup != null) _headerClockGroup.alpha = 1f;
            if (_clock != null)
            {
                _clock.gameObject.SetActive(false);
                Object.Destroy(_clock.gameObject);
                _clock = null;
                _hand = null;
            }
            if (_overlay != null) _overlay.gameObject.SetActive(false);
        }
        #endregion

        #region Setup
        /// <summary>A fresh copy of the header clock each time, so the face, sweep and hand match it now.</summary>
        private void PrepareClock()
        {
            var header = _timer.Clock;
            var copy = Object.Instantiate(header.gameObject, _overlay);
            copy.name = "Big Clock";
            _clock = (RectTransform)copy.transform;
            var layout = copy.GetComponent<LayoutElement>();
            if (layout != null) layout.ignoreLayout = true;
            var copyGroup = copy.GetComponent<CanvasGroup>();
            if (copyGroup != null) copyGroup.alpha = 1f;
            foreach (var graphic in copy.GetComponentsInChildren<Graphic>(true))
                graphic.raycastTarget = false;

            _clock.anchorMin = new Vector2(0.5f, 0.5f);
            _clock.anchorMax = new Vector2(0.5f, 0.5f);
            _clock.pivot = new Vector2(0.5f, 0.5f);
            _clock.sizeDelta = header.rect.size;
            _clock.anchoredPosition = Vector2.zero;
            _clock.localRotation = Quaternion.identity;
            _bigScale = BIG_CLOCK_SIZE / Mathf.Max(1f, header.rect.width);
            _clock.localScale = Vector3.zero;
            _clock.SetSiblingIndex(_dim.transform.GetSiblingIndex() + 1);
            var hand = _clock.Find("Hand");
            _hand = hand == null ? null : (RectTransform)hand;

            _title.anchoredPosition = new Vector2(0f, -(BIG_CLOCK_SIZE * 0.5f + TITLE_GAP));
            _titleLabel.alpha = 1f;
            _dim.color = WithAlpha(DIM_COLOR, 0f);
            // The header clock waits hidden until the big one lands on it.
            _headerClockGroup.alpha = 0f;
        }

        private void CreateOverlay(Transform parent, Transform loadingOverlay, TMP_Text titleStyle)
        {
            _overlay = CreateRect("Hurry Up Overlay", parent);
            Stretch(_overlay);
            if (loadingOverlay != null && loadingOverlay.parent == parent)
                _overlay.SetSiblingIndex(loadingOverlay.GetSiblingIndex());
            _overlayGroup = _overlay.gameObject.AddComponent<CanvasGroup>();
            _overlayGroup.blocksRaycasts = false;
            _overlayGroup.interactable = false;

            var dim = CreateRect("Dim", _overlay);
            Stretch(dim);
            _dim = dim.gameObject.AddComponent<Image>();
            _dim.color = WithAlpha(DIM_COLOR, 0f);
            _dim.raycastTarget = false;

            _title = CreateRect("Title", _overlay);
            _title.sizeDelta = new Vector2(TITLE_WIDTH, TITLE_HEIGHT);
            _titleLabel = _title.gameObject.AddComponent<TextMeshProUGUI>();
            if (titleStyle != null)
            {
                _titleLabel.font = titleStyle.font;
                _titleLabel.fontSharedMaterial = titleStyle.fontSharedMaterial;
            }
            _titleLabel.text = "Hurry up!";
            _titleLabel.enableAutoSizing = true;
            _titleLabel.fontSizeMin = TITLE_MIN_FONT_SIZE;
            _titleLabel.fontSizeMax = TITLE_FONT_SIZE;
            _titleLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _titleLabel.color = TITLE_COLOR;
            _titleLabel.alignment = TextAlignmentOptions.Center;
            _titleLabel.raycastTarget = false;

            _overlay.gameObject.SetActive(false);
        }

        private static CanvasGroup GroupOf(Component element)
        {
            var group = element.GetComponent<CanvasGroup>();
            if (group == null) group = element.gameObject.AddComponent<CanvasGroup>();
            return group;
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.gameObject.layer = parent.gameObject.layer;
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
        #endregion
    }
}
