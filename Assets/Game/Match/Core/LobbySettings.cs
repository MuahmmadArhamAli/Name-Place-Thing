using System;

namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class LobbySettings
    {
        public int MaximumPlayers = 2;
        public int Rounds = 3;
        // Used only while WritingTimeInfinite is off, so the last finite value survives switching infinite on and off.
        public int WritingSeconds = 60;
        public bool WritingTimeInfinite;
        public int ReviewSeconds = 30;
        // The hurry-up (tick-tick) timer. Infinite writing time forces it on: read HasHurryUp, not this flag.
        public bool TickTickEnabled;
        public int TickTickSeconds = 15;
        public bool MaskVulgarWords = true;
        public CategorySettings[] Categories;

        public bool HasHurryUp => TickTickEnabled || WritingTimeInfinite;
    }
}
