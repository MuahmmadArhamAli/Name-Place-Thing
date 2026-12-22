using UnityEngine;
using UnityEngine.EventSystems;

namespace NamePlaceThing.UI
{
    /// <summary>Reports a tap anywhere over its rect to its owner.</summary>
    public sealed class TapCatcher : MonoBehaviour, IPointerDownHandler
    {
        private ITapCatcherHandler _handler;

        public void Initialize(ITapCatcherHandler handler)
        {
            _handler = handler;
        }

        #region Pointer input
        public void OnPointerDown(PointerEventData eventData)
        {
            _handler?.OnTapCaught();
        }
        #endregion
    }
}
