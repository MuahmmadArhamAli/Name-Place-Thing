using System;
namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class RoundSnapshot
    {
        public int Number;
        public string Letter;
        public WritingStage Stage;
        // When writing ends: the earlier of the writing deadline and the hurry-up deadline. False while neither runs.
        public bool HasDeadline;
        public double Deadline;
        public double WritingStartsAt; // Server time when writing opens, after the round intro.
        // The writing-time limit; false when writing time is infinite.
        public bool HasWritingDeadline;
        public double WritingDeadline;
        // Set when the first Done starts the hurry-up countdown (Stage HurryUp).
        public double HurryUpStartedAt;
        public double HurryUpDeadline;
        public RoundParticipant[] Participants = Array.Empty<RoundParticipant>();
        // The player whose Done started the hurry-up countdown; locked for the round.
        public bool HasTrigger;
        public ulong TriggerClientId;
        public int YesVotes;
        public int VoteThreshold;
        public WritingLockReason LockReason;
    }
}
