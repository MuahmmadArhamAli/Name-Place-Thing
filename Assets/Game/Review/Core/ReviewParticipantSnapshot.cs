using System;

namespace NamePlaceThing.Review
{
    [Serializable]
    public sealed class ReviewParticipantSnapshot
    {
        public ulong ClientId;
        public bool Done;
    }
}
