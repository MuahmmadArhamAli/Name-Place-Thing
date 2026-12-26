using UnityEngine;

namespace NamePlaceThing.UI
{
    /// <summary>
    /// Request 16 B: the shared colours of the game's containers. Every card is opaque, so the game background never
    /// shows through, and a little darker than the old cream so it sits well on the grey screen frame.
    /// </summary>
    public static class UiPalette
    {
        /// <summary>The frame behind every screen (the host's opaque grey from the phone test).</summary>
        public static readonly Color FRAME = new Color(0.8018868f, 0.8018868f, 0.8018868f, 1f);
        /// <summary>Section cards, banners and panels on top of the frame or the background.</summary>
        public static readonly Color CARD = new Color(0.93f, 0.91f, 0.87f, 1f);
        /// <summary>Dark ink for words on cards.</summary>
        public static readonly Color INK = new Color32(23, 43, 66, 255);
        /// <summary>Request 16 C: the game's teal (captions, selected chips).</summary>
        public static readonly Color TEAL = new Color32(0, 148, 160, 255);
        /// <summary>Softer words on cards (hints, small captions).</summary>
        public static readonly Color SOFT_INK = new Color32(110, 122, 140, 255);
        /// <summary>A point gain ("+10").</summary>
        public static readonly Color GAIN = new Color32(40, 160, 60, 255);
        /// <summary>A rejected answer's word and its card.</summary>
        public static readonly Color REJECTED = new Color32(200, 40, 55, 255);
        public static readonly Color REJECTED_CARD = new Color32(255, 214, 214, 255);
        /// <summary>The local player's own row.</summary>
        public static readonly Color OWN_ROW = new Color32(214, 242, 244, 255);
        public static readonly Color FIRST_ROW = new Color32(255, 240, 190, 255);

        /// <summary>The rank badge: gold, silver, bronze, then blue.</summary>
        public static Color RankColor(int rank)
        {
            if (rank == 1) return new Color32(255, 200, 40, 255);
            if (rank == 2) return new Color32(190, 205, 220, 255);
            if (rank == 3) return new Color32(225, 140, 80, 255);
            return new Color32(150, 205, 240, 255);
        }
    }
}
