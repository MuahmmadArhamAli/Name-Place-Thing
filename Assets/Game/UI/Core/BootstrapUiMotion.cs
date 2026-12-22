using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace NamePlaceThing.UI
{
    internal sealed class BootstrapUiMotion
    {
        private const float ENTRANCE_SECONDS = 0.18f;
        private const float ACCENT_SECONDS = 0.19f;

        private readonly Dictionary<Transform, (Tween Tween, Vector3 Scale)> _accents = new();
        private GameObject _screen;
        private Tween _entrance;
        private CanvasGroup _opacity;
        private float _restingAlpha;

        #region Screen motion
        public void ShowScreen(GameObject screen)
        {
            if (_screen == screen) return;

            bool hasPreviousScreen = _screen != null;
            Reset();
            _screen = screen;
            if (!hasPreviousScreen || screen == null) return;

            _opacity = screen.GetComponent<CanvasGroup>();
            if (_opacity == null) _opacity = screen.AddComponent<CanvasGroup>();

            _restingAlpha = _opacity.alpha;
            _opacity.alpha = _restingAlpha * 0.86f;
            _entrance = _opacity.DOFade(_restingAlpha, ENTRANCE_SECONDS);
            _entrance.SetEase(Ease.OutQuad);
            _entrance.SetUpdate(true);
            _entrance.SetRecyclable(false);
        }

        public void Reset()
        {
            _entrance?.Kill();
            _entrance = null;
            if (_opacity != null) _opacity.alpha = _restingAlpha;
            _opacity = null;
            foreach (var accent in _accents)
            {
                accent.Value.Tween.Kill();
                if (accent.Key != null) accent.Key.localScale = accent.Value.Scale;
            }
            _accents.Clear();
            _screen = null;
        }
        #endregion

        #region Gameplay feedback
        public void Accent(Component decoration)
        {
            if (decoration == null || !decoration.gameObject.activeInHierarchy) return;

            var target = decoration.transform;
            if (_accents.TryGetValue(target, out var previous))
            {
                previous.Tween.Kill();
                target.localScale = previous.Scale;
            }

            var restingScale = target.localScale;
            target.localScale = restingScale * 1.045f;
            var accent = target.DOScale(restingScale, ACCENT_SECONDS);
            accent.SetEase(Ease.OutQuad);
            accent.SetUpdate(true);
            accent.SetRecyclable(false);
            _accents[target] = (accent, restingScale);
        }
        #endregion
    }
}
