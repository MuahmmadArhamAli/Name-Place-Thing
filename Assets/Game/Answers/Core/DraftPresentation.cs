namespace NamePlaceThing.Answers
{
    public readonly struct DraftPresentation
    {
        public readonly string CategoryId;
        public readonly string Text;
        public readonly string Status;
        public readonly bool CanEdit;
        public DraftPresentation(string categoryId, string text, string status, bool canEdit)
        { CategoryId = categoryId; Text = text; Status = status; CanEdit = canEdit; }
    }
}
