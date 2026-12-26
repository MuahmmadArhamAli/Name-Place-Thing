using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Match-start reveal: letters roll on a full-screen overlay, the real one lands, gets its tile,
    /// and flies onto the board tile while the answer cards deal in.
    /// </summary>
    internal sealed class RoundIntroMotion
    {
        private const float MINIMUM_SECONDS = 1.5f;
        private const float MARGIN_SECONDS = 0.05f;
        private const float LAND_SECONDS = 0.4f;
        private const float FLY_SECONDS = 0.5f;
        private const float PUNCH_SECONDS = 0.22f;
        private const float PUNCH_SCALE = 1.3f;
        private const float SHAKE_DISTANCE = 9f;
        private const int SHAKE_VIBRATO = 24;
        private const float TILE_FADE_START = 0.2f;
        private const float TILE_FADE_SECONDS = 0.2f;
        private const float DIM_FADE_IN_SECONDS = 0.15f;
        private const float DIM_ALPHA = 0.93f;
        private const float FAST_INTERVAL = 0.05f;
        private const float SLOW_INTERVAL = 0.35f;
        private const float BIG_LETTER_SIZE = 250f;
        private const float BIG_TILE_WIDTH_RATIO = 0.9f;
        private const float CARD_SECONDS = 0.25f;
        private const float CARD_STAGGER_SECONDS = 0.06f;
        private const float CARD_OFFSET = 40f;
        // Request 15 group D: each drawn letter beeps, from this pitch while the draw is fast down to the low one.
        private const float FAST_BEEP_PITCH = 1.6f;
        private const float SLOW_BEEP_PITCH = 0.85f;
        private const float PICK_BEEP_PITCH = 0.7f;
        private const float MIN_BEEP_GAP_SECONDS = 0.03f;

        private TweenRegistry _tweens;
        private IRoundIntroMotionHandler _handler;
        private Image _boardTile;
        private Image _boardLetter;
        private Sprite[] _letters;
        private Transform _answerList;
        private Transform _answerTemplate;
        private CanvasGroup _boardTileGroup;
        private RectTransform _overlay;
        private CanvasGroup _overlayGroup;
        private Image _dim;
        private RectTransform _flyingTile;
        private Image _flyingBackground;
        private Image _flyingLetter;
        private float _bigScale;
        private float _lastBeepTime = float.NegativeInfinity;
        private int _seenRound;
        private readonly List<Card> _cards = new();

        private sealed class Card
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector2? Resting;
        }

        public bool IsPlaying => _overlayGroup != null && _tweens.IsPlaying(_overlayGroup, MotionChannel.Fade);

        public void Initialize(IRoundIntroMotionHandler handler, Transform overlayParent, Transform loadingOverlay,
            Image boardTile, Image boardLetter, Sprite[] letters, Transform answerList, Transform answerTemplate,
            TweenRegistry tweens)
        {
            _handler = handler;
            _tweens = tweens;
            _boardTile = boardTile;
            _boardLetter = boardLetter;
            _letters = letters;
            _answerList = answerList;
            _answerTemplate = answerTemplate;
            if (_boardTile == null || _boardLetter == null || _letters == null || _letters.Length == 0) return;

            _boardTileGroup = _boardTile.GetComponent<CanvasGroup>();
            if (_boardTileGroup == null) _boardTileGroup = _boardTile.gameObject.AddComponent<CanvasGroup>();
            CreateOverlay(overlayParent, loadingOverlay);
        }

        #region Playback
        /// <summary>Plays once per round, the first time the round is seen with enough intro time left.</summary>
        public void Present(int round, Sprite letter, double secondsUntilWriting, bool visible)
        {
            if (!visible) Complete();
            if (_overlay == null || round == _seenRound) return;

            _seenRound = round;
            if (!visible || letter == null || secondsUntilWriting < MINIMUM_SECONDS) return;

            float available = Mathf.Min((float)secondsUntilWriting, (float)Match.RoundRules.ROUND_INTRO_SECONDS);
            Play(letter, available - LAND_SECONDS - FLY_SECONDS - MARGIN_SECONDS);
        }

        /// <summary>Jumps to the finished board.</summary>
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

        private void Play(Sprite letter, float rollSeconds)
        {
            Complete();
            ScrollBoardToTop();
            _overlay.gameObject.SetActive(true);
            Canvas.ForceUpdateCanvases();

            PrepareFlyingTile();
            _boardTileGroup.alpha = 0f;
            CollectCards();

            var intro = DOTween.Sequence();
            intro.Insert(0f, _dim.DOFade(DIM_ALPHA, DIM_FADE_IN_SECONDS));
            AddRoll(intro, letter, rollSeconds);
            AddLanding(intro, rollSeconds);
            AddFlight(intro, rollSeconds + LAND_SECONDS);
            _tweens.Play(_overlayGroup, MotionChannel.Fade, intro, ShowBoard);
        }

        private void AddRoll(Sequence intro, Sprite letter, float rollSeconds)
        {
            // Intervals ease from fast to slow, then are stretched so the last one ends exactly on the landing.
            var intervals = new List<float>();
            float elapsed = 0f;
            while (elapsed < rollSeconds)
            {
                float progress = elapsed / rollSeconds;
                float interval = Mathf.Lerp(FAST_INTERVAL, SLOW_INTERVAL, progress * progress * progress);
                intervals.Add(interval);
                elapsed += interval;
            }

            float stretch = rollSeconds / elapsed;
            float time = 0f;
            var shown = RandomLetterExcept(null, letter);
            // An Image without a sprite draws a white box, so one is set before the first frame.
            _flyingLetter.sprite = shown;
            foreach (float interval in intervals)
            {
                var sprite = RandomLetterExcept(shown, letter);
                shown = sprite;
                float pitch = BeepPitch(interval);
                intro.InsertCallback(time, () => ShowDrawnLetter(sprite, pitch, false));
                time += interval * stretch;
            }

            intro.InsertCallback(rollSeconds, () => ShowDrawnLetter(letter, PICK_BEEP_PITCH, true));
        }

        private void ShowDrawnLetter(Sprite sprite, float pitch, bool picked)
        {
            _flyingLetter.sprite = sprite;
            // A slow frame can pass several letters at once; they beep once, so the beeps never pile up.
            float now = Time.unscaledTime;
            bool sameFrame = now - _lastBeepTime < MIN_BEEP_GAP_SECONDS;
            if (sameFrame && !picked) return;

            _lastBeepTime = now;
            _handler.OnDrawLetterShown(pitch, picked);
        }

        /// <summary>The slower the draw (the longer this letter stays), the lower its beep, in steps of one letter.</summary>
        private static float BeepPitch(float interval)
        {
            float slowness = Mathf.InverseLerp(FAST_INTERVAL, SLOW_INTERVAL, interval);
            return Mathf.Lerp(FAST_BEEP_PITCH, SLOW_BEEP_PITCH, slowness);
        }

        private Sprite RandomLetterExcept(Sprite previous, Sprite answer)
        {
            // The answer is kept out of the roll so that landing on it always reads as a change.
            Sprite sprite = previous;
            for (int attempt = 0; attempt < 8 && (sprite == previous || sprite == answer); attempt++)
                sprite = _letters[Random.Range(0, _letters.Length)];
            return sprite;
        }

        private void AddLanding(Sequence intro, float landTime)
        {
            var punch = DOVirtual.Float(PUNCH_SCALE, 1f, PUNCH_SECONDS,
                value => _flyingTile.localScale = Vector3.one * (_bigScale * value));
            punch.SetEase(Ease.OutQuad);
            intro.Insert(landTime, punch);

            var shake = DOVirtual.Float(1f, 0f, PUNCH_SECONDS, strength =>
            {
                float offset = Mathf.Sin(strength * SHAKE_VIBRATO) * strength * SHAKE_DISTANCE;
                _flyingTile.anchoredPosition = new Vector2(offset, 0f);
            });
            shake.SetEase(Ease.Linear);
            intro.Insert(landTime, shake);

            intro.Insert(landTime + TILE_FADE_START, _flyingBackground.DOFade(1f, TILE_FADE_SECONDS));
        }

        private void AddFlight(Sequence intro, float flightTime)
        {
            intro.InsertCallback(flightTime, () => _overlayGroup.blocksRaycasts = false);

            var flight = DOVirtual.Float(0f, 1f, FLY_SECONDS, FlyTowardBoard);
            flight.SetEase(Ease.InOutCubic);
            intro.Insert(flightTime, flight);
            intro.Insert(flightTime, _dim.DOFade(0f, FLY_SECONDS));

            float step = 0f;
            if (_cards.Count > 1)
                step = Mathf.Min(CARD_STAGGER_SECONDS, (FLY_SECONDS - CARD_SECONDS) / (_cards.Count - 1));
            for (int i = 0; i < _cards.Count; i++)
            {
                var card = _cards[i];
                var deal = DOVirtual.Float(0f, 1f, CARD_SECONDS, progress => DealCard(card, progress));
                deal.SetEase(Ease.OutCubic);
                intro.Insert(flightTime + i * step, deal);
            }
        }

        private void FlyTowardBoard(float progress)
        {
            // Read the destination every frame so a layout change or a settling page cannot leave the letter behind.
            var tile = _boardTile.rectTransform;
            Vector3 world = tile.TransformPoint(tile.rect.center);
            Vector2 local = _overlay.InverseTransformPoint(world);
            Vector2 destination = local - _overlay.rect.center;
            float destinationScale = tile.lossyScale.x / _overlay.lossyScale.x;

            _flyingTile.anchoredPosition = Vector2.Lerp(Vector2.zero, destination, progress);
            _flyingTile.localScale = Vector3.one * Mathf.Lerp(_bigScale, destinationScale, progress);
        }

        private static void DealCard(Card card, float progress)
        {
            if (card.Rect == null) return;

            card.Resting ??= card.Rect.anchoredPosition;
            card.Rect.anchoredPosition = card.Resting.Value - new Vector2(0f, CARD_OFFSET * (1f - progress));
            card.Group.alpha = progress;
        }

        private void ShowBoard()
        {
            foreach (var card in _cards)
            {
                if (card.Rect == null) continue;

                if (card.Resting.HasValue) card.Rect.anchoredPosition = card.Resting.Value;
                card.Group.alpha = 1f;
                LayoutRebuilder.MarkLayoutForRebuild(card.Rect);
            }

            _cards.Clear();
            if (_boardTileGroup != null) _boardTileGroup.alpha = 1f;
            if (_overlay != null) _overlay.gameObject.SetActive(false);
        }
        #endregion

        #region Setup
        private void ScrollBoardToTop()
        {
            // Request 15 group C: the letter is pinned above the scrolling answers, so scroll the answers.
            var scroll = _answerList.GetComponentInParent<ScrollRect>();
            if (scroll == null) return;

            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void CollectCards()
        {
            _cards.Clear();
            foreach (Transform child in _answerList)
            {
                if (child == _answerTemplate || !child.gameObject.activeSelf) continue;

                var group = child.GetComponent<CanvasGroup>();
                if (group == null) group = child.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                _cards.Add(new Card { Rect = (RectTransform)child, Group = group });
            }
        }

        /// <summary>Sizes the overlay tile like the board tile, so that at scale 1 the two overlap exactly.</summary>
        private void PrepareFlyingTile()
        {
            var tile = _boardTile.rectTransform;
            var letter = _boardLetter.rectTransform;
            var tileSize = VisibleSize(_boardTile, tile.rect.size);
            _flyingBackground.sprite = _boardTile.sprite;
            _flyingTile.sizeDelta = tileSize;

            var flyingLetter = _flyingLetter.rectTransform;
            Vector2 letterCenter = tile.InverseTransformPoint(letter.TransformPoint(letter.rect.center));
            flyingLetter.anchoredPosition = letterCenter - tile.rect.center;
            flyingLetter.sizeDelta = letter.rect.size;

            float widestScale = _overlay.rect.width * BIG_TILE_WIDTH_RATIO / Mathf.Max(1f, tileSize.x);
            _bigScale = Mathf.Min(BIG_LETTER_SIZE / Mathf.Max(1f, letter.rect.width), widestScale);
            _flyingTile.anchoredPosition = Vector2.zero;
            _flyingTile.localScale = Vector3.one * _bigScale;

            _flyingBackground.color = WithAlpha(_boardTile.color, 0f);
            _dim.color = WithAlpha(_dim.color, 0f);
            _overlayGroup.blocksRaycasts = true;
        }

        private static Vector2 VisibleSize(Image image, Vector2 area)
        {
            if (!image.preserveAspect || image.sprite == null) return area;

            var sprite = image.sprite.rect.size;
            float fit = Mathf.Min(area.x / sprite.x, area.y / sprite.y);
            return sprite * fit;
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private void CreateOverlay(Transform parent, Transform loadingOverlay)
        {
            _overlay = CreateRect("Round Intro Overlay", parent);
            Stretch(_overlay);
            if (loadingOverlay != null && loadingOverlay.parent == parent)
                _overlay.SetSiblingIndex(loadingOverlay.GetSiblingIndex());
            _overlayGroup = _overlay.gameObject.AddComponent<CanvasGroup>();

            var dim = CreateRect("Dim", _overlay);
            Stretch(dim);
            _dim = dim.gameObject.AddComponent<Image>();
            _dim.color = new Color32(4, 18, 32, 255);

            _flyingTile = CreateRect("Flying Tile", _overlay);
            _flyingBackground = _flyingTile.gameObject.AddComponent<Image>();
            _flyingBackground.preserveAspect = true;
            _flyingBackground.raycastTarget = false;

            var letter = CreateRect("Flying Letter", _flyingTile);
            _flyingLetter = letter.gameObject.AddComponent<Image>();
            _flyingLetter.preserveAspect = true;
            _flyingLetter.raycastTarget = false;

            _overlay.gameObject.SetActive(false);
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
