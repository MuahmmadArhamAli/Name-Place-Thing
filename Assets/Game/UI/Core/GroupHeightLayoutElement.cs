using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Reports a layout group's content height as this object's preferred height, above the
    /// priority of a LayoutElement or a sliced Image on the same object. A sliced Image reports
    /// its sprite borders as a preferred height, which would otherwise stop a row from being
    /// shorter than its background sprite while still letting it grow with its text.
    /// </summary>
    [RequireComponent(typeof(HorizontalOrVerticalLayoutGroup))]
    public sealed class GroupHeightLayoutElement : MonoBehaviour, ILayoutElement
    {
        private const int LAYOUT_PRIORITY = 2;
        private const float UNSET = -1f;

        [SerializeField] private HorizontalOrVerticalLayoutGroup Group;

        #region Layout element

        public float preferredHeight
        {
            get
            {
                if (Group == null) return UNSET;
                return Group.preferredHeight;
            }
        }

        public int layoutPriority => LAYOUT_PRIORITY;
        public float minWidth => UNSET;
        public float preferredWidth => UNSET;
        public float flexibleWidth => UNSET;
        public float minHeight => UNSET;
        public float flexibleHeight => UNSET;

        public void CalculateLayoutInputHorizontal()
        {
        }

        public void CalculateLayoutInputVertical()
        {
        }

        #endregion
    }
}
