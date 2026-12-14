using System;

namespace NamePlaceThing.Scoring
{
    [Serializable]
    public sealed class CompletedAnswerSnapshot
    {
        public string AnswerId;
        public string PlayerKey;
        public string DisplayName;
        public string Text;
        public bool IsValid;
    }
}
