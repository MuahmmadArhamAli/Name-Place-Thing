using System;

namespace NamePlaceThing.Scoring
{
    [Serializable]
    public sealed class CompletedAnswerSnapshot
    {
        public string AnswerId;
        public string PlayerKey;
        public string DisplayName;
        public string AvatarFace;
        public int AvatarColor;
        public string Text;
        public bool IsValid;
        public int InvalidVotes;
        public int EligibleOthers;
    }
}
