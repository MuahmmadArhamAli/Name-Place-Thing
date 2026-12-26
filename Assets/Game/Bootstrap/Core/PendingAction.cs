namespace NamePlaceThing.Bootstrap
{
    // One of the local player's own actions, shown at once and waiting for the host to confirm it (request 15).
    public struct PendingAction
    {
        public PendingActionKind Kind;
        public int Round;
        public string CategoryId;
        public string AnswerId;
        public bool Value;
        // False while a Writing Done waits for the answers to save before it is sent.
        public bool Sent;
        public double CreatedAt;
        public double SentAt;
    }
}
