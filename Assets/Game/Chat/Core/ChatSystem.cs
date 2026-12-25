using NamePlaceThing.Match;
using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace NamePlaceThing.Chat
{
    public sealed class ChatSystem
    {
        private const int PAGE_SIZE = 100;
        private const int MAX_TEXT_BYTES = 256;
        private const int MAX_BURST = 4;
        private const double BURST_SECONDS = 10;
        private const int MAX_CHUNK_BYTES = 4096;
        private const int MAX_CHUNK_MESSAGES = 8;

        private readonly List<ChatMessage> _messages = new();
        private readonly Dictionary<string, Queue<double>> _acceptedTimes = new(StringComparer.Ordinal);
        // The first entry delivered to each admitted client, expressed as a zero-based list index.
        private readonly Dictionary<ulong, int> _starts = new();

        public int Count => _messages.Count;

        #region Acceptance
        public static bool TryValidate(string text, out string trimmed, out string error)
        {
            trimmed = text?.Trim();
            error = null;
            if (string.IsNullOrEmpty(trimmed))
            {
                error = "Enter a message.";
                return false;
            }
            foreach (var character in text)
            {
                if (!char.IsControl(character) && character != '\u2028' && character != '\u2029') continue;
                error = "Chat messages must be a single line without control characters.";
                return false;
            }
            if (Encoding.UTF8.GetByteCount(trimmed) <= MAX_TEXT_BYTES) return true;
            error = "Chat messages are limited to 256 UTF-8 bytes.";
            return false;
        }

        public bool TryAccept(string identity, PlayerProfile author, string text, double serverTime, out string error)
        {
            if (!TryValidate(text, out var trimmed, out error)) return false;
            if (!_acceptedTimes.TryGetValue(identity, out var times))
            {
                times = new Queue<double>();
                _acceptedTimes.Add(identity, times);
            }
            while (times.Count > 0 && serverTime - times.Peek() >= BURST_SECONDS) times.Dequeue();
            if (times.Count >= MAX_BURST)
            {
                error = "Chat rate limit reached. Try again shortly.";
                return false;
            }

            times.Enqueue(serverTime);
            _messages.Add(new ChatMessage { Sequence = (long)_messages.Count + 1, Author = author.Name,
                AuthorFace = author.Face, AuthorColor = author.Color, Text = trimmed });
            return true;
        }
        #endregion

        #region Delivery
        public int Admit(ulong clientId)
        {
            var start = Math.Max(0, Count - PAGE_SIZE);
            _starts.Add(clientId, start);
            return start;
        }

        public void ClearRecipients() { _starts.Clear(); }

        public void Remove(ulong clientId) { _starts.Remove(clientId); }

        public bool TryGetStart(ulong clientId, out int start) { return _starts.TryGetValue(clientId, out start); }

        public bool TryLoadEarlier(ulong clientId, long beforeSequence, out int start, out int end)
        {
            start = 0;
            if (!_starts.TryGetValue(clientId, out end) || end == 0 || beforeSequence != (long)end + 1) return false;
            start = Math.Max(0, end - PAGE_SIZE);
            _starts[clientId] = start;
            return true;
        }

        public IEnumerable<string> SerializeChunks(string roomLifetime, int start, int end, Func<string, string> project,
            long projectionRevision = 0)
        {
            while (start < end)
            {
                var count = Math.Min(MAX_CHUNK_MESSAGES, end - start);
                var messages = new ChatMessage[count];
                for (var index = 0; index < count; index++)
                {
                    var message = _messages[start + index];
                    message.Author = project(message.Author);
                    message.AuthorFace = project(message.AuthorFace);
                    message.Text = project(message.Text);
                    messages[index] = message;
                }

                var batch = new ChatBatch { RoomLifetime = roomLifetime, ProjectionRevision = projectionRevision, Messages = messages };
                var json = JsonUtility.ToJson(batch);
                // NGO sends strings as UTF-16 with a length prefix. Budget for either encoding.
                while (!FitsChunk(json) && batch.Messages.Length > 1)
                {
                    Array.Resize(ref batch.Messages, batch.Messages.Length / 2);
                    json = JsonUtility.ToJson(batch);
                }

                if (!FitsChunk(json))
                    throw new InvalidOperationException("An accepted chat message exceeds the delivery budget.");
                yield return json;
                start += batch.Messages.Length;
            }
        }

        private static bool FitsChunk(string json)
        {
            return json.Length * sizeof(char) + sizeof(int) <= MAX_CHUNK_BYTES &&
                Encoding.UTF8.GetByteCount(json) <= MAX_CHUNK_BYTES;
        }
        #endregion
        #region Private recovery
        public JObject ExportRecovery() => RecoveryJson.Capture(new { Messages = _messages, Starts = _starts });
        public static ChatSystem ImportRecovery(JObject state)
        {
            var result = new ChatSystem();
            foreach (var saved in RecoveryJson.Read<ChatMessage[]>(state, "Messages"))
            {
                var message = saved;
                // Checkpoints captured before avatars existed carry no face.
                if (string.IsNullOrEmpty(message.AuthorFace)) message.AuthorFace = PlayerProfileRules.DEFAULT_FACE;
                result._messages.Add(message);
            }
            RecoveryJson.Replace(result._starts, RecoveryJson.Read<Dictionary<ulong, int>>(state, "Starts"));
            return result;
        }
        #endregion

    }
}
