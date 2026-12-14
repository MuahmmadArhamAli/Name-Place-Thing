namespace NamePlaceThing.Scoring
{
    public readonly struct ScoreRow
    {
        public readonly string Identity;
        public readonly int RoundPoints;
        public readonly int TotalPoints;
        public readonly int Rank;

        public ScoreRow(string identity, int roundPoints, int totalPoints, int rank)
        { Identity = identity; RoundPoints = roundPoints; TotalPoints = totalPoints; Rank = rank; }
    }
}
