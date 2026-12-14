namespace NamePlaceThing.Match
{
    public enum MatchPhase : byte
    {
        Waiting,
        Ongoing,
        WritingLocked,
        Review,
        ReviewComplete,
        RoundScoreboard,
        FinalStandings
    }
}
