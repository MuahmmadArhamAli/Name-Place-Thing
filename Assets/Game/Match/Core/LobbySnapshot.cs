using System;
using NamePlaceThing.History;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;

namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class LobbySnapshot
    {
        public string RoomLifetime;
        public long Revision;
        public long AuthorityEpoch = 1;
        public long ChatProjectionRevision;
        public LobbySettings Settings;
        public LobbyPlayer[] Players = Array.Empty<LobbyPlayer>();
        // Players who dropped and may still return. Not in the roster; shown so the host can kick them (QA Low 9).
        public LobbyPlayer[] AwayPlayers = Array.Empty<LobbyPlayer>();
        public MatchPhase Phase;
        public int CurrentRound;
        public bool CanStart;
        public RoundSnapshot Round;
        public ReviewSnapshot Review;
        public CategoryScoreSnapshot[] CompletedCategories = Array.Empty<CategoryScoreSnapshot>();
        public ScoreRowSnapshot[] Standings = Array.Empty<ScoreRowSnapshot>();
        public HistoryRoundSummary[] History = Array.Empty<HistoryRoundSummary>();
        public int StandingsRound;
        public double ScoreboardDeadline;
    }
}
