using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Feedback motion for single elements: pops, shakes, loops, colors and tab selection.</summary>
    internal sealed class ElementMotion
    {
        private const float ACCENT_SCALE = 1.045f;
        private const float ACCENT_SECONDS = 0.19f;
        private const float POP_SECONDS = 0.25f;
        private const float SHAKE_SECONDS = 0.3f;
        private const float SHAKE_DISTANCE = 14f;
        private const int SHAKE_VIBRATO = 12;
        private const float PULSE_SCALE = 1.05f;
        private const float PULSE_SECONDS = 0.55f;
        private const float BOUNCE_SCALE = 1.3f;
        private const float BOUNCE_SECONDS = 0.16f;
        private const float BOUNCE_OFFSET_SECONDS = 0.14f;
        private const float BOUNCE_REST_SECONDS = 0.5f;
        private const float COLOR_SECONDS = 0.2f;
        private const float TAB_SECONDS = 0.25f;
        private const float TAB_OVERSHOOT = 3f;

        private readonly TweenRegistry _tweens;
        private readonly Dictionary<Graphic, Color> _colorTargets = new();

        public ElementMotion(TweenRegistry tweens)
        {
            _tweens = tweens;
        }

        #region One-shot feedback
        public void Accent(Component decoration)
        {
            if (decoration == null || !decoration.gameObject.activeInHierarchy) return;

            ScaleFrom(decoration.transform, ACCENT_SCALE, ACCENT_SECONDS, Ease.OutQuad);
        }

        public void Pop(Component target, float fromScale)
        {
            if (target == null || !target.gameObject.activeInHierarchy) return;

            ScaleFrom(target.transform, fromScale, POP_SECONDS, Ease.OutBack);
        }

        public void Shake(RectTransform target)
        {
            if (target == null || !target.gameObject.activeInHierarchy) return;

            _tweens.Stop(target, MotionChannel.Position);
            Canvas.ForceUpdateCanvases();
            var resting = target.anchoredPosition;
            var strength = new Vector2(SHAKE_DISTANCE, 0f);
            var shake = target.DOPunchAnchorPos(strength, SHAKE_SECONDS, SHAKE_VIBRATO, 1f);
            _tweens.Play(target, MotionChannel.Position, shake, () =>
            {
                if (target == null) return;
                target.anchoredPosition = resting;
                LayoutRebuilder.MarkLayoutForRebuild(target);
            });
        }

        private void ScaleFrom(Transform target, float fromScale, float seconds, Ease ease)
        {
            _tweens.Stop(target, MotionChannel.Scale);
            var resting = target.localScale;
            target.localScale = resting * fromScale;
            var scale = target.DOScale(resting, seconds);
            scale.SetEase(ease);
            _tweens.Play(target, MotionChannel.Scale, scale, () =>
            {
                if (target != null) target.localScale = resting;
            });
        }
        #endregion

        #region Loops
        public void StartPulse(Component target)
        {
            var element = target.transform;
            if (_tweens.IsPlaying(element, MotionChannel.Scale)) return;

            var resting = element.localScale;
            var squash = target.GetComponent<ButtonSquash>();
            float amount = 1f;
            var pulse = DOTween.To(() => amount, value =>
            {
                amount = value;
                // A press owns the scale until the button has sprung back.
                if (squash == null || !squash.IsBusy) element.localScale = resting * value;
            }, PULSE_SCALE, PULSE_SECONDS);
            pulse.SetEase(Ease.InOutSine);
            pulse.SetLoops(-1, LoopType.Yoyo);
            _tweens.Play(element, MotionChannel.Scale, pulse, () =>
            {
                if (element != null) element.localScale = resting;
            });
        }

        /// <summary>Bounces one of a group of elements so the group moves in sequence.</summary>
        public void StartBounce(Component target, int index, int count)
        {
            var element = target.transform;
            if (_tweens.IsPlaying(element, MotionChannel.Scale)) return;

            var resting = element.localScale;
            var bounce = DOTween.Sequence();
            bounce.AppendInterval(index * BOUNCE_OFFSET_SECONDS);
            bounce.Append(element.DOScale(resting * BOUNCE_SCALE, BOUNCE_SECONDS).SetEase(Ease.OutQuad));
            bounce.Append(element.DOScale(resting, BOUNCE_SECONDS).SetEase(Ease.InQuad));
            bounce.AppendInterval((count - 1 - index) * BOUNCE_OFFSET_SECONDS + BOUNCE_REST_SECONDS);
            bounce.SetLoops(-1, LoopType.Restart);
            _tweens.Play(element, MotionChannel.Scale, bounce, () =>
            {
                if (element != null) element.localScale = resting;
            });
        }

        public void StopScale(Component target)
        {
            _tweens.Stop(target.transform, MotionChannel.Scale);
        }
        #endregion

        #region Color
        public void FadeColor(Graphic graphic, Color color)
        {
            bool fading = _tweens.IsPlaying(graphic, MotionChannel.Color);
            if (fading && _colorTargets[graphic] == color) return;

            var current = graphic.color;
            _tweens.Stop(graphic, MotionChannel.Color);
            graphic.color = current;
            if (current == color) return;

            _colorTargets[graphic] = color;
            var fade = graphic.DOColor(color, COLOR_SECONDS);
            _tweens.Play(graphic, MotionChannel.Color, fade, () =>
            {
                _colorTargets.Remove(graphic);
                if (graphic != null) graphic.color = color;
            });
        }
        #endregion

        #region Tabs
        public void SelectTab(RectTransform icon, Component label, float lift, float scale, bool animate)
        {
            var position = new Vector2(0f, lift);
            var size = new Vector3(scale, scale, 1f);
            _tweens.Stop(icon, MotionChannel.Position);
            _tweens.Stop(icon, MotionChannel.Scale);
            if (!animate)
            {
                icon.anchoredPosition = position;
                icon.localScale = size;
                return;
            }

            var move = icon.DOAnchorPos(position, TAB_SECONDS);
            move.SetEase(Ease.OutBack, TAB_OVERSHOOT);
            _tweens.Play(icon, MotionChannel.Position, move, () =>
            {
                if (icon != null) icon.anchoredPosition = position;
            });
            var grow = icon.DOScale(size, TAB_SECONDS);
            grow.SetEase(Ease.OutBack, TAB_OVERSHOOT);
            _tweens.Play(icon, MotionChannel.Scale, grow, () =>
            {
                if (icon != null) icon.localScale = size;
            });
            if (label != null && label.gameObject.activeSelf) FadeInLabel(label);
        }

        private void FadeInLabel(Component label)
        {
            _tweens.Stop(label, MotionChannel.Fade);
            var group = label.GetComponent<CanvasGroup>();
            if (group == null) group = label.gameObject.AddComponent<CanvasGroup>();

            group.alpha = 0f;
            var fade = group.DOFade(1f, TAB_SECONDS);
            _tweens.Play(label, MotionChannel.Fade, fade, () =>
            {
                if (group != null) group.alpha = 1f;
            });
        }
        #endregion
    }
}
