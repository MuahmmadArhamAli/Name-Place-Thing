using Newtonsoft.Json.Linq;
namespace NamePlaceThing.Recovery
{
    // Private migration-storage envelope. Never send through LobbySnapshot or gameplay RPCs.
    public sealed class RecoveryCheckpoint
    {
        public int SchemaVersion;
        public long AuthorityEpoch;
        public long Revision;
        public string SourceHostIdentity;
        public string RoomId;
        public long CapturedUnixMilliseconds;
        public JObject State;
    }
}
