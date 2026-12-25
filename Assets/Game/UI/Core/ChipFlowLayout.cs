using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 15 group C: lays chips out left to right and wraps them onto new rows. A child wider than the row is
    /// narrowed to the row width, so its text wraps and the chip grows taller.
    /// </summary>
    public sealed class ChipFlowLayout : LayoutGroup
    {
        [SerializeField] private float Spacing = 6f;

        private readonly List<int> _rowOfChild = new();
        private readonly List<float> _rowHeights = new();

        #region Horizontal
        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            float minimum = padding.horizontal;
            SetLayoutInputForAxis(minimum, minimum, 1f, 0);
        }

        public override void SetLayoutHorizontal()
        {
            _rowOfChild.Clear();
            float available = Mathf.Max(0f, rectTransform.rect.width - padding.horizontal);
            float x = 0f;
            int row = 0;
            foreach (var child in rectChildren)
            {
                float preferred = LayoutUtility.GetPreferredWidth(child);
                float width = Mathf.Min(preferred, available);
                bool startsNewRow = x > 0f && x + width > available;
                if (startsNewRow)
                {
                    row++;
                    x = 0f;
                }

                SetChildAlongAxis(child, 0, padding.left + x, width);
                _rowOfChild.Add(row);
                x += width + Spacing;
            }
        }
        #endregion

        #region Vertical
        public override void CalculateLayoutInputVertical()
        {
            _rowHeights.Clear();
            for (int i = 0; i < rectChildren.Count; i++)
            {
                int row = i < _rowOfChild.Count ? _rowOfChild[i] : 0;
                while (_rowHeights.Count <= row) _rowHeights.Add(0f);
                float height = LayoutUtility.GetPreferredHeight(rectChildren[i]);
                _rowHeights[row] = Mathf.Max(_rowHeights[row], height);
            }

            float total = padding.vertical;
            for (int i = 0; i < _rowHeights.Count; i++)
                total += _rowHeights[i] + (i > 0 ? Spacing : 0f);
            SetLayoutInputForAxis(total, total, 0f, 1);
        }

        public override void SetLayoutVertical()
        {
            var rowTops = new List<float>();
            float y = padding.top;
            foreach (var height in _rowHeights)
            {
                rowTops.Add(y);
                y += height + Spacing;
            }

            for (int i = 0; i < rectChildren.Count; i++)
            {
                int row = i < _rowOfChild.Count ? _rowOfChild[i] : 0;
                if (row >= rowTops.Count) continue;

                var child = rectChildren[i];
                float height = LayoutUtility.GetPreferredHeight(child);
                float offset = (_rowHeights[row] - height) * 0.5f;
                SetChildAlongAxis(child, 1, rowTops[row] + offset, height);
            }
        }
        #endregion
    }
}
