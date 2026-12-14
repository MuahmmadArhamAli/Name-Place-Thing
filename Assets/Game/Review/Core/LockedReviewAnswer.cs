namespace NamePlaceThing.Review
{
    public readonly struct LockedReviewAnswer
    {
        public readonly string AnswerId;
        public readonly string AuthorIdentity;
        public readonly string Text;
        public readonly bool IsValid;

        public LockedReviewAnswer(string answerId, string authorIdentity, string text, bool isValid)
        { AnswerId = answerId; AuthorIdentity = authorIdentity; Text = text; IsValid = isValid; }
    }
}
