namespace NamePlaceThing.Bootstrap
{
    // What happened to a pending action when a host snapshot arrived: confirmed after DelaySeconds, or rolled back.
    public readonly struct PendingActionResult
    {
        public readonly PendingAction Action;
        public readonly bool Confirmed;
        public readonly double DelaySeconds;
        public readonly string RollbackReason;

        public PendingActionResult(PendingAction action, bool confirmed, double delaySeconds, string rollbackReason)
        {
            Action = action;
            Confirmed = confirmed;
            DelaySeconds = delaySeconds;
            RollbackReason = rollbackReason;
        }
    }
}
