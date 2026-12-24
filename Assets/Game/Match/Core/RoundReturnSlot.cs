namespace NamePlaceThing.Match
{
    internal readonly struct RoundReturnSlot
    {
        public readonly ulong ClientId;
        public readonly int Round;
        public readonly MatchPhase Phase;
        public readonly string CategoryId;
        public readonly double Deadline;
        public readonly bool WritingLocked;
        // The player's Writing Done and when it was set, so a returning player keeps it (M1).
        public readonly bool WritingDone;
        public readonly double DoneAt;

        public RoundReturnSlot(ulong clientId, int round, MatchPhase phase, string categoryId, double deadline,
            bool writingLocked, bool writingDone, double doneAt)
        {
            ClientId = clientId;
            Round = round;
            Phase = phase;
            CategoryId = categoryId;
            Deadline = deadline;
            WritingLocked = writingLocked;
            WritingDone = writingDone;
            DoneAt = doneAt;
        }

        public RoundReturnSlot WithClient(ulong clientId) =>
            new RoundReturnSlot(clientId, Round, Phase, CategoryId, Deadline, WritingLocked, WritingDone, DoneAt);

        // Deadline and DoneAt move together: both are server times.
        public RoundReturnSlot WithTimeOffset(double offset) =>
            new RoundReturnSlot(ClientId, Round, Phase, CategoryId, Deadline + offset, WritingLocked, WritingDone, DoneAt + offset);
    }
}
