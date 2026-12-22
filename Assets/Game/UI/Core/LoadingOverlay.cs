using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    internal sealed class LoadingOverlay
    {
        private const float TURN_SECONDS = 1.1f;
        private const float FADE_SECONDS = 0.15f;

        private GameObject _root;
        private RectTransform _spinner;
        private TMP_Text _caption;
        private CanvasGroup _opacity;
        private Tween _spin;
        private Tween _fade;

        public void Initialize(GameObject root, RectTransform spinner, TMP_Text caption)
        {
            _root = root;
            _spinner = spinner;
            _caption = caption;
            if (_root == null) return;

            _opacity = _root.GetComponent<CanvasGroup>();
            if (_opacity == null) _opacity = _root.AddComponent<CanvasGroup>();
            _root.SetActive(false);
        }

        #region Visibility
        public void Show(string caption)
        {
            if (_root == null) return;

            _caption.text = caption;
            if (_root.activeSelf) return;

            _root.SetActive(true);
            _fade?.Kill();
            _opacity.alpha = 0f;
            _fade = _opacity.DOFade(1f, FADE_SECONDS);
            _fade.SetUpdate(true);
            StartSpin();
        }

        public void Hide()
        {
            if (_root == null || !_root.activeSelf) return;

            _fade?.Kill();
            _fade = null;
            _spin?.Kill();
            _spin = null;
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
