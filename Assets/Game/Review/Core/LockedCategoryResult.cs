using System;

namespace NamePlaceThing.Review
{
    public sealed class LockedCategoryResult
    {
        private readonly LockedReviewAnswer[] _answers;
        public int Round { get; }
        public string CategoryId { get; }
        public LockedReviewAnswer[] Answers => (LockedReviewAnswer[])_answers.Clone();

        public LockedCategoryResult(int round, string categoryId, LockedReviewAnswer[] answers)
        {
            Round = round;
            CategoryId = categoryId;
            _answers = (LockedReviewAnswer[])(answers ?? Array.Empty<LockedReviewAnswer>()).Clone();
        }
    }
}
