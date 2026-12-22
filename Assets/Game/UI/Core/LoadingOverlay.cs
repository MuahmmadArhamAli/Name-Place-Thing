using DG.Tweening;
using TMPro;
using UnityEngine;

namespace NamePlaceThing.UI
{
    internal sealed class LoadingOverlay
    {
        private const float TURN_SECONDS = 1.1f;
        private const float FADE_SECONDS = 0.15f;
        private const float CARD_HIDDEN_SCALE = 0.9f;

        private GameObject _root;
        private Transform _card;
        private RectTransform _spinner;
        private TMP_Text _caption;
        private CanvasGroup _opacity;
        private Tween _spin;
        private Sequence _transition;
        private bool _shown;

        public void Initialize(GameObject root, RectTransform spinner, TMP_Text caption)
        {
            _root = root;
            _spinner = spinner;
            _caption = caption;
            if (_root == null) return;

            _card = _spinner.parent;
            _opacity = _root.GetComponent<CanvasGroup>();
            if (_opacity == null) _opacity = _root.AddComponent<CanvasGroup>();
            _root.SetActive(false);
        }

        #region Visibility
        public void Show(string caption)
        {
            if (_root == null) return;

            _caption.text = caption;
            if (_shown) return;

            _shown = true;
            _transition?.Kill();
            if (!_root.activeSelf)
            {
                _opacity.alpha = 0f;
                _card.localScale = Vector3.one * CARD_HIDDEN_SCALE;
                _root.SetActive(true);
                StartSpin();
            }

            _opacity.blocksRaycasts = true;
            _transition = CreateTransition(1f, 1f, Ease.OutBack);
        }

        public void Hide()
        {
            if (_root == null || !_shown) return;

            _shown = false;
            _transition?.Kill();
            _opacity.blocksRaycasts = false;
            _transition = CreateTransition(0f, CARD_HIDDEN_SCALE, Ease.InQuad);
            _transition.OnComplete(Deactivate);
        }

        /// <summary>Removes the overlay without animating and restores its resting visuals.</summary>
        public void Reset()
        {
            if (_root == null) return;

            _shown = false;
            _transition?.Kill();
            Deactivate();
        }

        private Sequence CreateTransition(float alpha, float cardScale, Ease cardEase)
        {
            var transition = DOTween.Sequence();
            transition.Append(_opacity.DOFade(alpha, FADE_SECONDS));
            transition.Join(_card.DOScale(Vector3.one * cardScale, FADE_SECONDS).SetEase(cardEase));
            transition.SetUpdate(true);
            transition.SetRecyclable(false);
            return transition;
        }

        private void Deactivate()
        {
            _transition = null;
            _spin?.Kill();
            _spin = null;
            _opacity.alpha = 1f;
            _opacity.blocksRaycasts = true;
            _card.localScale = Vector3.one;
            _root.SetActive(false);
        }

        private void StartSpin()
        {
            _spin?.Kill();
            _spinner.localRotation = Quaternion.identity;
            var fullTurn = new Vector3(0f, 0f, -360f);
            _spin = _spinner.DOLocalRotate(fullTurn, TURN_SECONDS, RotateMode.FastBeyond360);
            _spin.SetEase(Ease.Linear);
            _spin.SetLoops(-1, LoopType.Restart);
            _spin.SetUpdate(true);
        }
        #endregion
    }
}
