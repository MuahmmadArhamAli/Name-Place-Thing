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
    }
}
