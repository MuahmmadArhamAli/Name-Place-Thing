using System;
using NamePlaceThing.Scoring;

namespace NamePlaceThing.History
{
    [Serializable]
    public sealed class HistoryCategory
    {
        public string Label;
        public CategoryScoreSnapshot Result;
    }
}
