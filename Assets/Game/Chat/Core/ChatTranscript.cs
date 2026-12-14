using System;
using System.Collections.Generic;

namespace NamePlaceThing.Chat
{
    public sealed class ChatTranscript
    {
        private readonly SortedDictionary<long, ChatMessage> _messages = new();

        public ChatMessage[] Messages { get; private set; } = Array.Empty<ChatMessage>();

        #region Presentation
        public void Merge(ChatMessage[] incoming)
        {
            foreach (var message in incoming) _messages[message.Sequence] = message;
            Messages = new ChatMessage[_messages.Count];
            _messages.Values.CopyTo(Messages, 0);
        }

        public void Clear()
        {
            _messages.Clear();
            Messages = Array.Empty<ChatMessage>();
        }
        #endregion
    }
}
