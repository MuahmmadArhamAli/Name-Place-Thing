using System;

namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class LobbySnapshot
    {
        public LobbySettings Settings;
        public LobbyPlayer[] Players = Array.Empty<LobbyPlayer>();
        public MatchPhase Phase;
        public int CurrentRound;
        public bool CanStart;
        public RoundSnapshot Round;
    }
}
