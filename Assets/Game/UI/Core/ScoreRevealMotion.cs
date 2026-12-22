using System.Collections.Generic;
using DG.Tweening;
using NamePlaceThing.Scoring;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Scores reveal: the trophy drops, the title pops, rows arrive from last place to first while their
    /// totals count up, and the winner's row gets a shine.
    /// </summary>
    internal sealed class ScoreRevealMotion
    {
        private const float TROPHY_SECONDS = 0.55f;
        private const float TROPHY_DROP = 90f;
        private const float TROPHY_FADE_SECONDS = 0.15f;
        private const float TITLE_START = 0.3f;
        private const float TITLE_SECONDS = 0.3f;
        private const float ROWS_START = 0.55f;
        private const float ROWS_SPAN = 0.9f;
        private const float ROW_STAGGER_SECONDS = 0.12f;
        private const float ROW_SECONDS = 0.25f;
        private const float ROW_OFFSET = 70f;
        private const float POINTS_DELAY = 0.18f;
        private const float POINTS_SECONDS = 0.25f;
        private const float COUNT_DELAY = 0.25f;
        private const float COUNT_SECONDS = 0.45f;
        private const float SHINE_DELAY = 0.45f;
        private const float SHINE_SECONDS = 0.55f;
        private const float SHINE_WIDTH = 34f;
        private const float SHINE_ANGLE = -22f;
        private const float SHINE_ALPHA = 0.7f;
        private const float SHINE_INSET = 8f;

        private TweenRegistry _tweens;
        private RectTransform _panel;
        private RectTransform _content;
        private RectTransform _rowTemplate;
        private RectTransform _trophy;
        private RectTransform _title;
        private int _seenRound;
        private readonly List<Row> _rows = new();
        private readonly List<Behaviour> _suspendedLayouts = new();
        private Vector2 _trophyResting;
        private CanvasGroup _trophyGroup;

        private sealed class Row
        {
            public RectTransform Rect;
            public CanvasGroup Group;
            public Vector2 Resting;
            public Transform Points;
            public TMP_Text Total;
            public int PreviousTotal;
            public int NewTotal;
            public RectTransform Shine;
        }

        public bool IsPlaying => _panel != null && _tweens.IsPlaying(_panel, MotionChannel.Fade);

        public void Initialize(GameObject panel, RectTransform trophy, TMP_Text title, RectTransform rowTemplate,
            TweenRegistry tweens)
        {
            _tweens = tweens;
            if (panel == null || rowTemplate == null) return;

            _panel = (RectTransform)panel.transform;
            _rowTemplate = rowTemplate;
            // The rows sit in their own list inside the scrolling content.
            _content = (RectTransform)rowTemplate.parent.parent;
            _trophy = trophy;
            _title = title == null ? null : (RectTransform)title.transform.parent;
        }

        #region Playback
        /// <summary>Plays once per standings round. The rows must already be built in standings order.</summary>
        public void Present(int round, IReadOnlyList<ScoreRowSnapshot> standings)
        {
            if (_panel == null || round == _seenRound || !_panel.gameObject.activeInHierarchy) return;

            _seenRound = round;
            Play(standings);
        }

        /// <summary>Jumps to the finished scoreboard.</summary>
        public void Complete()
        {
            if (_panel != null) _tweens.Stop(_panel, MotionChannel.Fade);
        }

        /// <summary>Completes and forgets which round was shown.</summary>
        public void Reset()
        {
            Complete();
            _seenRound = 0;
        }

        private void Play(IReadOnlyList<ScoreRowSnapshot> standings)
        {
            Complete();
            ScrollToTop();
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
            CollectRows(standings);
            // Layout groups would put moving elements back whenever a label changes, such as the countdown.
            SuspendLayout(_content);
            SuspendLayout((RectTransform)_rowTemplate.parent);

            var reveal = DOTween.Sequence();
            AddTrophyDrop(reveal);
            AddTitlePop(reveal);
            AddRows(reveal);
            _tweens.Play(_panel, MotionChannel.Fade, reveal, ShowFinished);
        }

        private void AddTrophyDrop(Sequence reveal)
        {
            if (_trophy == null) return;

            _trophyResting = _trophy.anchoredPosition;
            _trophyGroup = GroupOf(_trophy);
            _trophyGroup.alpha = 0f;
            var raised = _trophyResting + new Vector2(0f, TROPHY_DROP);
            _trophy.anchoredPosition = raised;

            var drop = DOVirtual.Float(0f, 1f, TROPHY_SECONDS,
                progress => _trophy.anchoredPosition = Vector2.LerpUnclamped(raised, _trophyResting, progress));
            drop.SetEase(Ease.OutBounce);
            reveal.Insert(0f, drop);
            reveal.Insert(0f, _trophyGroup.DOFade(1f, TROPHY_FADE_SECONDS));
        }

        private void AddTitlePop(Sequence reveal)
        {
            if (_title == null) return;

            _title.localScale = Vector3.zero;
            var pop = _title.DOScale(Vector3.one, TITLE_SECONDS);
            pop.SetEase(Ease.OutBack);
            reveal.Insert(TITLE_START, pop);
        }

        private void AddRows(Sequence reveal)
        {
            float step = 0f;
            if (_rows.Count > 1) step = Mathf.Min(ROW_STAGGER_SECONDS, ROWS_SPAN / (_rows.Count - 1));

            // Last place first, so the winner arrives at the end.
            for (int i = _rows.Count - 1; i >= 0; i--)
            {
                var row = _rows[i];
                float start = ROWS_START + (_rows.Count - 1 - i) * step;
                AddRowSlide(reveal, row, start);
                AddRowScore(reveal, row, start);
                if (row.Shine != null) AddShine(reveal, row, start + SHINE_DELAY);
            }
        }

        private static void AddRowSlide(Sequence reveal, Row row, float start)
        {
            var from = row.Resting + new Vector2(ROW_OFFSET, 0f);
            row.Rect.anchoredPosition = from;
            row.Group.alpha = 0f;
            var slide = DOVirtual.Float(0f, 1f, ROW_SECONDS,
                progress => row.Rect.anchoredPosition = Vector2.LerpUnclamped(from, row.Resting, progress));
            slide.SetEase(Ease.OutCubic);
            reveal.Insert(start, slide);
            reveal.Insert(start, row.Group.DOFade(1f, ROW_SECONDS));
        }

        private static void AddRowScore(Sequence reveal, Row row, float start)
        {
            if (row.Points != null)
            {
                row.Points.localScale = Vector3.zero;
                var pop = row.Points.DOScale(Vector3.one, POINTS_SECONDS);
                pop.SetEase(Ease.OutBack, 3f);
                reveal.Insert(start + POINTS_DELAY, pop);
            }

            if (row.Total == null) return;

            row.Total.text = row.PreviousTotal.ToString();
            var count = DOVirtual.Float(row.PreviousTotal, row.NewTotal, COUNT_SECONDS,
                value => row.Total.text = Mathf.RoundToInt(value).ToString());
            count.SetEase(Ease.OutQuad);
            reveal.Insert(start + COUNT_DELAY, count);
        }

        private static void AddShine(Sequence reveal, Row row, float start)
        {
            var shine = (RectTransform)row.Shine.GetChild(0);
            float edge = row.Rect.rect.width * 0.5f + SHINE_WIDTH;
            shine.anchoredPosition = new Vector2(-edge, 0f);
            var sweep = DOVirtual.Float(-edge, edge, SHINE_SECONDS,
                x => shine.anchoredPosition = new Vector2(x, 0f));
            sweep.SetEase(Ease.InOutSine);
            reveal.Insert(start, sweep);
        }

        private void ShowFinished()
        {
            if (_trophy != null)
            {
                _trophy.anchoredPosition = _trophyResting;
                _trophyGroup.alpha = 1f;
            }

            if (_title != null) _title.localScale = Vector3.one;
            foreach (var row in _rows)
            {
                if (row.Rect == null) continue;

                row.Rect.anchoredPosition = row.Resting;
                row.Group.alpha = 1f;
                if (row.Points != null) row.Points.localScale = Vector3.one;
                if (row.Total != null) row.Total.text = row.NewTotal.ToString();
                if (row.Shine != null)
                {
                    row.Shine.gameObject.SetActive(false);
                    Object.Destroy(row.Shine.gameObject);
                }
            }

            _rows.Clear();
            foreach (var layout in _suspendedLayouts)
                if (layout != null) layout.enabled = true;
            _suspendedLayouts.Clear();
            if (_content != null) LayoutRebuilder.MarkLayoutForRebuild(_content);
        }
        #endregion

        #region Setup
        private void ScrollToTop()
        {
            var scroll = _content.GetComponentInParent<ScrollRect>();
            if (scroll == null) return;

            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
        }

        private void CollectRows(IReadOnlyList<ScoreRowSnapshot> standings)
        {
            _rows.Clear();
            foreach (Transform child in _rowTemplate.parent)
            {
                if (child == _rowTemplate || !child.gameObject.activeSelf) continue;
                if (_rows.Count >= standings.Count) break;

                var score = standings[_rows.Count];
                var rect = (RectTransform)child;
                var total = rect.Find("Total");
                _rows.Add(new Row
                {
                    Rect = rect,
                    Group = GroupOf(rect),
                    Resting = rect.anchoredPosition,
                    Points = rect.Find("Round Points"),
                    Total = total == null ? null : total.GetComponent<TMP_Text>(),
                    PreviousTotal = score.TotalPoints - score.RoundPoints,
                    NewTotal = score.TotalPoints,
                    Shine = score.Rank == 1 ? CreateShine(rect) : null
                });
            }
        }

        private void SuspendLayout(RectTransform owner)
        {
            var fitter = owner.GetComponent<ContentSizeFitter>();
            if (fitter != null && fitter.enabled) Suspend(fitter);
            var group = owner.GetComponent<LayoutGroup>();
            if (group != null && group.enabled) Suspend(group);
        }

        private void Suspend(Behaviour layout)
        {
            layout.enabled = false;
            _suspendedLayouts.Add(layout);
        }

        private static CanvasGroup GroupOf(Component element)
        {
            var group = element.GetComponent<CanvasGroup>();
            if (group == null) group = element.gameObject.AddComponent<CanvasGroup>();
            return group;
        }

        /// <summary>A tilted white band clipped to the row. The sweep moves it from one side to the other.</summary>
        private static RectTransform CreateShine(RectTransform row)
        {
            var mask = new GameObject("Shine", typeof(RectTransform), typeof(RectMask2D), typeof(LayoutElement));
            var maskRect = (RectTransform)mask.transform;
            maskRect.SetParent(row, false);
            mask.layer = row.gameObject.layer;
            mask.GetComponent<LayoutElement>().ignoreLayout = true;
            maskRect.anchorMin = Vector2.zero;
            maskRect.anchorMax = Vector2.one;
            maskRect.offsetMin = new Vector2(SHINE_INSET, 2f);
            maskRect.offsetMax = new Vector2(-SHINE_INSET, -2f);

            var band = new GameObject("Band", typeof(RectTransform), typeof(Image));
            var bandRect = (RectTransform)band.transform;
            bandRect.SetParent(maskRect, false);
            band.layer = mask.layer;
            bandRect.sizeDelta = new Vector2(SHINE_WIDTH, row.rect.height * 2.5f);
            bandRect.localRotation = Quaternion.Euler(0f, 0f, SHINE_ANGLE);
            // Waits outside the mask until its turn.
            bandRect.anchoredPosition = new Vector2(-row.rect.width, 0f);
            var image = band.GetComponent<Image>();
            image.color = new Color(1f, 1f, 1f, SHINE_ALPHA);
            image.raycastTarget = false;
            return maskRect;
        }
        #endregion
    }
}
