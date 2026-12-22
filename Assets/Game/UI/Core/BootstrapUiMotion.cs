using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Entrance motion for screens and the rows that appear on them.</summary>
    internal sealed class BootstrapUiMotion
    {
        private const float ENTRANCE_SECONDS = 0.18f;
        private const float ENTRANCE_TOTAL_SECONDS = 0.35f;
        private const float STAGGER_SECONDS = 0.04f;
        private const float SLIDE_OFFSET = 40f;
        private const float POP_FROM_SCALE = 0.6f;

        private readonly TweenRegistry _tweens;
        private GameObject _screen;

        public BootstrapUiMotion(TweenRegistry tweens)
        {
            _tweens = tweens;
        }

        #region Screen changes
        /// <summary>Returns true when the visible screen replaced a different one.</summary>
        public bool ChangeScreen(GameObject screen)
        {
            if (_screen == screen) return false;

            bool hadPreviousScreen = _screen != null;
            _screen = screen;
            return hadPreviousScreen && screen != null;
        }

        public void Reset()
        {
            _screen = null;
        }

        /// <summary>The visible scrolling content of a screen plus anything pinned outside the scroll view.</summary>
        public static List<RectTransform> ContentOf(GameObject screen)
        {
            var items = new List<RectTransform>();
            var scroll = screen.GetComponentInChildren<ScrollRect>();
            if (scroll == null)
            {
                AddActiveChildren(items, screen.transform, null);
                return items;
            }

            AddActiveChildren(items, scroll.content, null);
            if (scroll.gameObject != screen)
                AddActiveChildren(items, screen.transform, scroll.transform);
            return items;
        }

        public static void AddActiveChildren(List<RectTransform> items, Transform parent, Transform excluded)
        {
            foreach (Transform child in parent)
            {
                if (child == excluded || !child.gameObject.activeSelf) continue;
                if (child is RectTransform rect) items.Add(rect);
            }
        }
        #endregion

        #region Staggered entrances
        public void SlideIn(IReadOnlyList<RectTransform> items)
        {
            foreach (var item in items)
            {
                _tweens.Stop(item, MotionChannel.Position);
                _tweens.Stop(item, MotionChannel.Fade);
            }

            // Layout groups place new content at the end of the frame, so place it now before reading positions.
            Canvas.ForceUpdateCanvases();
            float step = StaggerStep(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                float delay = i * step;
                SlideUp(items[i], delay);
                FadeIn(items[i], delay);
            }
        }

        public void PopIn(IReadOnlyList<RectTransform> items)
        {
            float step = StaggerStep(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                float delay = i * step;
                ScaleUp(items[i], delay);
                FadeIn(items[i], delay);
            }
        }

        private static float StaggerStep(int count)
        {
            if (count < 2) return 0f;

            float available = ENTRANCE_TOTAL_SECONDS - ENTRANCE_SECONDS;
            float fittedStep = available / (count - 1);
            return Mathf.Min(STAGGER_SECONDS, fittedStep);
        }

        private void SlideUp(RectTransform item, float delay)
        {
            var resting = item.anchoredPosition;
            item.anchoredPosition = resting - new Vector2(0f, SLIDE_OFFSET);
            var slide = item.DOAnchorPos(resting, ENTRANCE_SECONDS);
            slide.SetEase(Ease.OutCubic);
            slide.SetDelay(delay);
            _tweens.Play(item, MotionChannel.Position, slide, () =>
            {
                if (item == null) return;
                item.anchoredPosition = resting;
                LayoutRebuilder.MarkLayoutForRebuild(item);
            });
        }

        private void ScaleUp(RectTransform item, float delay)
        {
            _tweens.Stop(item, MotionChannel.Scale);
            var resting = item.localScale;
            item.localScale = resting * POP_FROM_SCALE;
            var scale = item.DOScale(resting, ENTRANCE_SECONDS);
            scale.SetEase(Ease.OutBack);
            scale.SetDelay(delay);
            _tweens.Play(item, MotionChannel.Scale, scale, () =>
            {
                if (item != null) item.localScale = resting;
            });
        }

        private void FadeIn(RectTransform item, float delay)
        {
            _tweens.Stop(item, MotionChannel.Fade);
            var group = item.GetComponent<CanvasGroup>();
            if (group == null) group = item.gameObject.AddComponent<CanvasGroup>();

            float resting = group.alpha;
            group.alpha = 0f;
            var fade = group.DOFade(resting, ENTRANCE_SECONDS);
            fade.SetDelay(delay);
            _tweens.Play(item, MotionChannel.Fade, fade, () =>
            {
                if (group != null) group.alpha = resting;
            });
        }
        #endregion
    }
}
