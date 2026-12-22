using System;
namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class RoundSnapshot
    {
        public int Number;
        public string Letter;
        public WritingStage Stage;
        public bool HasDeadline;
        public double Deadline;
        public double WritingStartsAt; // Server time when writing opens, after the round intro.
        public RoundParticipant[] Participants = Array.Empty<RoundParticipant>();
        public bool HasTrigger;
        public ulong TriggerClientId;
        public int YesVotes;
        public int VoteThreshold;
        public WritingLockReason LockReason;
    }
}
