namespace NamePlaceThing.Session
{
    public readonly struct RoomSummary
    {
        public readonly string Id;
        public readonly string Name;
        public readonly int PlayerCount;
        public readonly int MaximumPlayers;
        public readonly bool IsOngoing;
        public readonly int CurrentRound;
        public readonly bool IsJoinable;
        public readonly bool IsFinished;

        public RoomSummary(string id, string name, int playerCount, int maximumPlayers,
            bool isOngoing, int currentRound, bool isJoinable, bool isFinished = false)
        {
            Id = id;
            Name = name;
            PlayerCount = playerCount;
            MaximumPlayers = maximumPlayers;
            IsOngoing = isOngoing;
            CurrentRound = currentRound;
            IsJoinable = isJoinable;
            IsFinished = isFinished;
        }
    }
}
