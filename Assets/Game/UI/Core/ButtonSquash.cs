using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Squashes its button while pressed and springs it back on release.</summary>
    public sealed class ButtonSquash : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private const float PRESSED_SCALE = 0.95f;
        private const float PRESS_SECONDS = 0.07f;
        private const float RELEASE_SECONDS = 0.15f;

        // Serialized so that rows cloned from a template keep the resting scale.
        [SerializeField, HideInInspector] private Vector3 RestingScale = Vector3.one;

        private Tween _tween;
        private bool _pressed;

        public bool IsBusy => _pressed || _tween != null;

        public void Initialize()
        {
            RestingScale = transform.localScale;
        }

        private void OnDisable()
        {
            if (!IsBusy) return;

            _tween?.Kill();
            _tween = null;
            _pressed = false;
            transform.localScale = RestingScale;
        }

        #region Pointer feedback
        public void OnPointerDown(PointerEventData eventData)
        {
            var button = GetComponent<Button>();
            if (button == null || !button.IsInteractable()) return;

            _pressed = true;
            ScaleTo(RestingScale * PRESSED_SCALE, PRESS_SECONDS, Ease.OutQuad);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Release();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Release();
        }

        private void Release()
        {
            if (!_pressed) return;

            _pressed = false;
            ScaleTo(RestingScale, RELEASE_SECONDS, Ease.OutBack);
        }

        private void ScaleTo(Vector3 scale, float seconds, Ease ease)
        {
            _tween?.Kill();
            _tween = transform.DOScale(scale, seconds);
            _tween.SetEase(ease);
            _tween.SetUpdate(true);
            _tween.SetRecyclable(false);
            _tween.SetLink(gameObject);
            _tween.OnComplete(() => _tween = null);
        }
        #endregion
    }
}
