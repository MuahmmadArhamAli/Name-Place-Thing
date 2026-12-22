using DG.Tweening;
using UnityEngine;

namespace NamePlaceThing.UI
{
    public sealed class TabPager : MonoBehaviour, IPagerDragHandler
    {
        private const float SETTLE_SECONDS = 0.3f;
        private const float SWIPE_DISTANCE_RATIO = 0.18f;
        private const float SWIPE_SPEED = 1100f;
        private const float HORIZONTAL_BIAS = 1.15f;
        private const float EDGE_RESISTANCE = 0.35f;

        [SerializeField] private RectTransform Track;
        [SerializeField] private RectTransform[] Pages;
        [SerializeField] private PagerDragRelay[] Relays;

        private ITabPagerHandler _handler;
        private RectTransform _viewport;
        private Canvas _canvas;
        private Tween _settle;
        private int _page;
        private bool _interactable;
        private bool _dragging;
        private float _dragOffset;
        private float _speed;

        public void Initialize(ITabPagerHandler handler)
        {
            _handler = handler;
            _viewport = (RectTransform)transform;
            _canvas = GetComponentInParent<Canvas>();
            foreach (var relay in Relays)
                relay.Initialize(this);
            LayoutPages();
        }

        private void OnRectTransformDimensionsChange()
        {
            if (_viewport == null) return;

            LayoutPages();
        }

        private void OnDisable()
        {
            _settle?.Kill();
            _settle = null;
            _dragging = false;
        }

        #region Page selection
        public void SetInteractable(bool interactable)
        {
            _interactable = interactable;
            if (!interactable) _dragging = false;
        }

        public void ShowPage(int page, bool animate)
        {
            int target = Mathf.Clamp(page, 0, Pages.Length - 1);
            if (_dragging) return;
            if (target == _page)
            {
                if (_settle == null) SnapTo(target);
                return;
            }

            _page = target;
            if (animate) SettleTo(target);
            else SnapTo(target);
        }

        private void LayoutPages()
        {
            float width = PageWidth();
            for (int i = 0; i < Pages.Length; i++)
            {
                var page = Pages[i];
                page.anchorMin = new Vector2(0f, 0f);
                page.anchorMax = new Vector2(0f, 1f);
                page.pivot = new Vector2(0f, 0.5f);
                page.sizeDelta = new Vector2(width, 0f);
                page.anchoredPosition = new Vector2(i * width, 0f);
            }

            if (!_dragging && _settle == null) SnapTo(_page);
        }

        private void SnapTo(int page)
        {
            _settle?.Kill();
            _settle = null;
            Track.anchoredPosition = new Vector2(-page * PageWidth(), Track.anchoredPosition.y);
        }

        private void SettleTo(int page)
        {
            _settle?.Kill();
            float target = -page * PageWidth();
            _settle = Track.DOAnchorPosX(target, SETTLE_SECONDS);
            _settle.SetEase(Ease.OutCubic);
            _settle.SetUpdate(true);
            _settle.SetRecyclable(false);
            _settle.OnComplete(() => _settle = null);
        }

        private float PageWidth()
        {
            return _viewport == null ? 0f : _viewport.rect.width;
        }
        #endregion

        #region Drag handling
        public bool TryBeginPageDrag(Vector2 dragOffset)
        {
            if (!_interactable) return false;

            float horizontal = Mathf.Abs(dragOffset.x);
            float vertical = Mathf.Abs(dragOffset.y);
            if (horizontal <= vertical * HORIZONTAL_BIAS) return false;

            _settle?.Kill();
            _settle = null;
            _dragging = true;
            _dragOffset = Track.anchoredPosition.x + _page * PageWidth();
            _speed = 0f;
            return true;
        }

        public void DragPage(Vector2 screenDelta)
        {
            if (!_dragging) return;

            float scale = _canvas == null ? 1f : _canvas.scaleFactor;
            float delta = screenDelta.x / scale;
            bool pastFirst = _page == 0 && _dragOffset + delta > 0f;
            bool pastLast = _page == Pages.Length - 1 && _dragOffset + delta < 0f;
            if (pastFirst || pastLast) delta *= EDGE_RESISTANCE;

            _dragOffset += delta;
            float frameSeconds = Mathf.Max(Time.unscaledDeltaTime, 0.001f);
            _speed = Mathf.Lerp(_speed, delta / frameSeconds, 0.5f);
            Track.anchoredPosition = new Vector2(-_page * PageWidth() + _dragOffset, Track.anchoredPosition.y);
        }

        public void EndPageDrag()
        {
            if (!_dragging) return;

            _dragging = false;
            int target = ChooseTargetPage();
            SettleTo(target);
            if (target == _page) return;

            _page = target;
            _handler.OnPageSwiped(target);
        }

        private int ChooseTargetPage()
        {
            float threshold = PageWidth() * SWIPE_DISTANCE_RATIO;
            bool towardNext = _dragOffset < -threshold || _speed < -SWIPE_SPEED;
            bool towardPrevious = _dragOffset > threshold || _speed > SWIPE_SPEED;
            int target = _page;
            if (towardNext) target = _page + 1;
            else if (towardPrevious) target = _page - 1;
            return Mathf.Clamp(target, 0, Pages.Length - 1);
        }
        #endregion
    }
}
