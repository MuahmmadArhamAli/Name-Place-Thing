using System;

namespace NamePlaceThing.History
{
    [Serializable]
    public struct HistoryRoundSummary
    {
        public int Round;
        public string Letter;
        public long PublishedRevision;
    }
}
