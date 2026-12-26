namespace NamePlaceThing.Review
{
    public readonly struct LockedReviewAnswer
    {
        public readonly string AnswerId;
        public readonly string AuthorIdentity;
        public readonly string Text;
        public readonly bool IsValid;
        // Request 16 C: the votes behind the mark, kept so Past rounds shows what the review showed.
        public readonly int InvalidVotes;
        public readonly int EligibleOthers;

        public LockedReviewAnswer(string answerId, string authorIdentity, string text, bool isValid,
            int invalidVotes = 0, int eligibleOthers = 0)
        {
            AnswerId = answerId; AuthorIdentity = authorIdentity; Text = text; IsValid = isValid;
            InvalidVotes = invalidVotes; EligibleOthers = eligibleOthers;
        }
    }
}
