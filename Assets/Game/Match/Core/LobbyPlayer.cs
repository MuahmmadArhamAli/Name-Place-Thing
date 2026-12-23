using System;

namespace NamePlaceThing.Match
{
    [Serializable]
    public sealed class LobbyPlayer
    {
        public ulong ClientId;
        public string PlayerKey;
        public string DisplayName;
        public string AvatarFace;
        public int AvatarColor;
        public bool IsHost;
        public bool IsReady;
    }
}
