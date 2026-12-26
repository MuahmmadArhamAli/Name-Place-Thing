namespace NamePlaceThing.Answers
{
    internal sealed class LocalDraft
    {
        public string Text = string.Empty;
        public string Sending;
        public long Version;
        public long SendingVersion;
        public long SavedVersion;
        public int Offset;
        public bool Waiting;
        public double SentAt;
        public double EditedAt;
        public string Error;
        public bool NeedsCorrection;
        // Request 16 A: send this draft again once writing reopens, even if it was saved (a new host may lack it).
        public bool Resend;
    }
}
