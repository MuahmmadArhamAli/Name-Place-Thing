using System;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;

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
        public ReviewSnapshot Review;
        public CategoryScoreSnapshot[] CompletedCategories = Array.Empty<CategoryScoreSnapshot>();
        public ScoreRowSnapshot[] Standings = Array.Empty<ScoreRowSnapshot>();
        public double ScoreboardDeadline;
    }
}
