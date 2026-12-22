namespace NamePlaceThing.Answers
{
    public readonly struct DraftPresentation
    {
        public readonly string CategoryId;
        public readonly string Text;
        public readonly string Status;
        public readonly bool CanEdit;
        public readonly bool NeedsCorrection;
        public readonly bool CanRetry;
        public readonly bool HasUnsavedChanges;
        public DraftPresentation(string categoryId, string text, string status, bool canEdit,
            bool needsCorrection = false, bool canRetry = false, bool hasUnsavedChanges = false)
        {
            CategoryId = categoryId;
            Text = text;
            Status = status;
            CanEdit = canEdit;
            NeedsCorrection = needsCorrection;
            CanRetry = canRetry;
            HasUnsavedChanges = hasUnsavedChanges;
        }
    }
}
