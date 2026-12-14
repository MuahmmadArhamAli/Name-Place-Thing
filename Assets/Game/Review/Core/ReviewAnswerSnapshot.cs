using System;

namespace NamePlaceThing.Review
{
    [Serializable]
    public sealed class ReviewAnswerSnapshot
    {
        public string AnswerId;
        public string AuthorDisplayName;
        public ulong AuthorClientId;
        public string Text;
        public int InvalidVotes;
        public int EligibleOthers;
        public ulong[] InvalidVoterClientIds = Array.Empty<ulong>();
        public bool IsValid;
    }
}
