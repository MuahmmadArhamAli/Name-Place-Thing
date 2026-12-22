using UnityEngine;

namespace NamePlaceThing.UI
{
    public interface IPagerDragHandler
    {
        bool TryBeginPageDrag(Vector2 dragOffset);
        void DragPage(Vector2 screenDelta);
        void EndPageDrag();
    }
}
