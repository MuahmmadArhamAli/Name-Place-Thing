using System;

namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class LobbyPlayer
    {
        public ulong ClientId;
        public string PlayerKey;
        public string DisplayName;
        public bool IsHost;
        public bool IsReady;
    }
}
