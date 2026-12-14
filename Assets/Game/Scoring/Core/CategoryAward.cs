namespace NamePlaceThing.Scoring
{
    public readonly struct CategoryAward
    {
        public readonly string Identity;
        public readonly string SelectedAnswer;
        public readonly int Points;

        public CategoryAward(string identity, string selectedAnswer, int points)
        { Identity = identity; SelectedAnswer = selectedAnswer; Points = points; }
    }
}
