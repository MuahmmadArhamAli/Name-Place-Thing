using System;
namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class RoundParticipant
    {
        public ulong ClientId;
        public bool Done;
        public bool IsWritingLocked;
        public bool EndVote;
    }
}
