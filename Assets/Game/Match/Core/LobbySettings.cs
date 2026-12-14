using System;

namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class LobbySettings
    {
        public int MaximumPlayers = 2;
        public int Rounds = 3;
        public int WritingSeconds = 60;
        public int ReviewSeconds = 30;
        public bool TickTickEnabled;
        public int TickTickSeconds = 15;
        public bool EditAfterDone;
        public bool MaskVulgarWords = true;
        public CategorySettings[] Categories;
    }
}
