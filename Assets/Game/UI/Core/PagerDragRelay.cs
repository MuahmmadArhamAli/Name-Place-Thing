using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    public sealed class PagerDragRelay : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private IPagerDragHandler _handler;
        private ScrollRect _scroll;
        private bool _routing;
        private bool _scrollWasVertical;

        public void Initialize(IPagerDragHandler handler)
        {
            _handler = handler;
            _scroll = GetComponent<ScrollRect>();
        }

        private void OnDisable()
        {
            FinishRouting();
        }

        #region Drag routing
        public void OnBeginDrag(PointerEventData eventData)
        {
            if (_handler == null) return;

            var dragOffset = eventData.position - eventData.pressPosition;
            _routing = _handler.TryBeginPageDrag(dragOffset);
            if (!_routing || _scroll == null) return;

            // The page owns this gesture, so the vertical list must not scroll with it.
            _scrollWasVertical = _scroll.vertical;
            _scroll.vertical = false;
            _scroll.StopMovement();
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_routing) return;

            _handler.DragPage(eventData.delta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_routing) return;

            _handler.EndPageDrag();
            FinishRouting();
        }

        private void FinishRouting()
        {
            if (!_routing) return;

            _routing = false;
            if (_scroll != null) _scroll.vertical = _scrollWasVertical;
        }
        #endregion
    }
}
