using System;

namespace NamePlaceThing.Chat
{
    [Serializable]
    public sealed class ChatBatch
    {
        public string RoomLifetime;
        public long ProjectionRevision;
        public ChatMessage[] Messages;
    }
}
