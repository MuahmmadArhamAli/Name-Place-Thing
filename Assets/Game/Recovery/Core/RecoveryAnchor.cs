namespace NamePlaceThing.Recovery
{
    // The last authoritative host state a client received, on that host's own server-time timeline.
    public readonly struct RecoveryAnchor
    {
        public readonly long AuthorityEpoch;
        public readonly double ServerTime;

        public RecoveryAnchor(long authorityEpoch, double serverTime)
        {
            AuthorityEpoch = authorityEpoch;
            ServerTime = serverTime;
        }

        public bool IsSet => AuthorityEpoch > 0;
    }
}
