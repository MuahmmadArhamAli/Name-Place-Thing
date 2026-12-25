using NamePlaceThing.Match;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NamePlaceThing.UI
{
    /// <summary>Draws a player's avatar: a cartoon head tinted with the chosen color, with the typed text as its face.</summary>
    public sealed class AvatarView : MonoBehaviour
    {
        [SerializeField] private Image Head;
        [SerializeField] private Image[] Ears;
        [SerializeField] private TMP_Text Face;
        [SerializeField] private Color[] Palette = new Color[PlayerProfileRules.COLOR_COUNT];

        public int ColorCount => Palette.Length;

        #region Rendering
        public void Render(string face, int color)
        {
            var tint = PaletteColor(color);
            Head.color = tint;
            if (Ears != null)
                foreach (var ear in Ears)
                    if (ear != null) ear.color = tint;

            Face.richText = false;
            Face.parseCtrlCharacters = false;
            Face.text = string.IsNullOrEmpty(face) ? PlayerProfileRules.DEFAULT_FACE : face;
        }

        public Color PaletteColor(int color)
        {
            if (Palette == null || Palette.Length == 0) return Color.white;
            return Palette[Mathf.Clamp(color, 0, Palette.Length - 1)];
        }
        #endregion
    }
}
