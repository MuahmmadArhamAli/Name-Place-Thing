using System;
using NamePlaceThing.Scoring;

namespace NamePlaceThing.History
{
    [Serializable]
    public sealed class HistoryRound
    {
        public HistoryRoundSummary Summary;
        public HistoryCategory[] Categories;
        public ScoreRowSnapshot[] Standings;
    }
}
