using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Shows the status banner with a bouncing drop and hides it by sliding it back up.</summary>
    internal sealed class StatusBannerMotion
    {
        private const float DROP_SECONDS = 0.35f;
        private const float SHAKE_SECONDS = 0.25f;
        private const float SHAKE_DISTANCE = 8f;
        private const int SHAKE_VIBRATO = 14;
        private const float HIDE_SECONDS = 0.2f;
        private const float OFFSCREEN_MARGIN = 40f;

        private TweenRegistry _tweens;
        private GameObject _banner;
        private GameObject _status;
        private bool _visible;

        public void Initialize(GameObject banner, GameObject status, TweenRegistry tweens)
        {
            _tweens = tweens;
            _banner = banner;
            _status = status;
            _visible = _banner != null && _banner.activeSelf;
        }

        #region Visibility
        public void SetVisible(bool visible)
        {
            if (_banner == null)
            {
                _status.SetActive(visible);
                return;
            }

            if (visible == _visible)
            {
                // The label must also be active while the banner stays up.
                if (visible) _status.SetActive(true);
                return;
            }

            _visible = visible;
            var rect = (RectTransform)_banner.transform;
            _tweens.Stop(rect, MotionChannel.Position);
            _tweens.Stop(rect, MotionChannel.Fade);
            if (visible) Drop(rect);
            else SlideAway(rect);
        }

        private void Drop(RectTransform rect)
        {
            _status.SetActive(true);
            _banner.SetActive(true);
            var group = Group();
            group.alpha = 1f;
            Canvas.ForceUpdateCanvases();
            var resting = rect.anchoredPosition;
            var above = resting + new Vector2(0f, rect.rect.height + OFFSCREEN_MARGIN);
            rect.anchoredPosition = above;

            var drop = DOTween.Sequence();
            drop.Append(rect.DOAnchorPos(resting, DROP_SECONDS).SetEase(Ease.OutBounce));
            var strength = new Vector2(SHAKE_DISTANCE, 0f);
            drop.Append(rect.DOPunchAnchorPos(strength, SHAKE_SECONDS, SHAKE_VIBRATO, 1f));
            _tweens.Play(rect, MotionChannel.Position, drop, () =>
            {
                if (rect == null) return;
                rect.anchoredPosition = resting;
                LayoutRebuilder.MarkLayoutForRebuild(rect);
            });
        }

        private void SlideAway(RectTransform rect)
        {
            var group = Group();
            var resting = rect.anchoredPosition;
            var above = resting + new Vector2(0f, rect.rect.height + OFFSCREEN_MARGIN);
            var leave = DOTween.Sequence();
            leave.Append(rect.DOAnchorPos(above, HIDE_SECONDS).SetEase(Ease.InQuad));
            leave.Join(group.DOFade(0f, HIDE_SECONDS));
            _tweens.Play(rect, MotionChannel.Position, leave, () =>
            {
                if (rect == null) return;
                rect.anchoredPosition = resting;
                group.alpha = 1f;
                _banner.SetActive(false);
                _status.SetActive(false);
                LayoutRebuilder.MarkLayoutForRebuild((RectTransform)rect.parent);
            });
        }

        private CanvasGroup Group()
        {
            var group = _banner.GetComponent<CanvasGroup>();
            if (group == null) group = _banner.AddComponent<CanvasGroup>();
            return group;
        }
        #endregion
    }
}
