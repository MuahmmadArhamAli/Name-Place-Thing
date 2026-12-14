using System;

namespace NamePlaceThing.Chat
{
    [Serializable]
    public struct ChatMessage
    {
        public long Sequence;
        public string Author;
        public string Text;
    }
}
