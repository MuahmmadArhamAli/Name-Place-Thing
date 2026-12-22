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

        public RoundReturnSlot(ulong clientId, int round, MatchPhase phase, string categoryId, double deadline,
            bool writingLocked)
        {
            ClientId = clientId;
            Round = round;
            Phase = phase;
            CategoryId = categoryId;
            Deadline = deadline;
            WritingLocked = writingLocked;
        }
    }
}
