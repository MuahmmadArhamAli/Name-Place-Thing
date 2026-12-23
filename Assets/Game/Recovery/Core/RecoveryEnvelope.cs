namespace NamePlaceThing.Recovery
{
    // Stored migration-storage form. The header stays readable for validation; State is only in Cipher.
    public sealed class RecoveryEnvelope
    {
        public int SchemaVersion;
        // A placeholder means "no checkpoint yet". It is never a corrupt checkpoint.
        public bool Placeholder;
        public long AuthorityEpoch;
        public long Revision;
        public string SourceHostIdentity;
        public string RoomId;
        public long CapturedUnixMilliseconds;
        public double CapturedServerTime;
        public string KeyId;
        public string Iv;
        public string Cipher;
        public string Mac;
    }
}
