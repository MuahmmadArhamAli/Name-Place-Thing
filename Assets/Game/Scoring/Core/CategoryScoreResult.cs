using System;

namespace NamePlaceThing.Scoring
{
    public sealed class CategoryScoreResult
    {
        private readonly CategoryAward[] _awards;
        public int Round { get; }
        public string CategoryId { get; }
        public CategoryAward[] Awards => (CategoryAward[])_awards.Clone();

        public CategoryScoreResult(int round, string categoryId, CategoryAward[] awards)
        { Round = round; CategoryId = categoryId; _awards = (CategoryAward[])(awards ?? Array.Empty<CategoryAward>()).Clone(); }
    }
}
