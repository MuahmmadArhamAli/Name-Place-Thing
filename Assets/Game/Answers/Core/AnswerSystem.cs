using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Text;
namespace NamePlaceThing.Answers
{
    // Created and called only by the server's Bootstrap owner. Never serialized publicly.
    public sealed class AnswerSystem
    {
        private int _round;
        private string _letter;
        private bool _locked;
        private readonly HashSet<string> _categories = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, string[]>> _accepted = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, DraftChunk>> _staging = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Dictionary<string, long>> _versions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, Queue<double>> _requests = new(StringComparer.Ordinal);
        public AnswerSystem(int round, string letter, IEnumerable<string> categories)
        {
            _round = round; _letter = letter;
            foreach (var category in categories) _categories.Add(category);
        }
        #region Draft acceptance
        public DraftAcknowledgement Receive(string identity, DraftChunk chunk, bool canEdit, double now)
        {
            var ack = new DraftAcknowledgement { Round = chunk.Round, CategoryId = chunk.CategoryId, Version = chunk.Version };
            if (_locked || !canEdit || string.IsNullOrEmpty(identity)) return Reject(ack, "Writing is closed or you are not eligible. Unsaved text was not accepted.");
            if (chunk.Round != _round || chunk.CategoryId == null || !_categories.Contains(chunk.CategoryId)) return Reject(ack, "Unknown round or category.");
            if (!_requests.TryGetValue(identity, out var requests)) { requests = new Queue<double>(); _requests.Add(identity, requests); }
            while (requests.Count > 0 && now - requests.Peek() >= 1) requests.Dequeue();
            if (requests.Count >= AnswerParser.REQUESTS_PER_SECOND) return Reject(ack, "Saving too quickly. Edit or retry to save again.");
            requests.Enqueue(now);
            if (chunk.Text == null || Encoding.UTF8.GetByteCount(chunk.Text) > AnswerParser.MAX_CHUNK_BYTES || chunk.Version <= 0 || chunk.Offset < 0)
                return Reject(ack, "Invalid or oversized draft chunk.");
            if (!_staging.TryGetValue(identity, out var staging))
            {
                staging = new Dictionary<string, DraftChunk>(StringComparer.Ordinal); _staging.Add(identity, staging);
                _versions.Add(identity, new Dictionary<string, long>(StringComparer.Ordinal));
                _accepted.Add(identity, new Dictionary<string, string[]>(StringComparer.Ordinal));
            }
            var versions = _versions[identity];
            versions.TryGetValue(chunk.CategoryId, out var committed);
            if (chunk.Version <= committed) return Reject(ack, "Stale draft version.");
            staging.TryGetValue(chunk.CategoryId, out var pending);
            if (chunk.Offset == 0 && (pending == null || chunk.Version > pending.Version))
            {
                pending = new DraftChunk { Version = chunk.Version, Text = string.Empty };
                staging[chunk.CategoryId] = pending;
            }
            if (pending == null || pending.Version != chunk.Version || pending.Text.Length != chunk.Offset)
                return Reject(ack, "Out-of-order draft chunk. Retry the category.");
            pending.Text += chunk.Text;
            ack.NextOffset = pending.Text.Length;
            if (!chunk.Final) return ack;
            // QA M3: a version with invalid lines still keeps its valid lines, so a category is never lost
            // at lock. The error is returned with the commit and the owner keeps Done blocked until it is fixed.
            var answers = AnswerParser.ParseValidLines(pending.Text, _letter, out var error);
            _accepted[identity][chunk.CategoryId] = answers;
            versions[chunk.CategoryId] = chunk.Version;
            staging.Remove(chunk.CategoryId);
            ack.Committed = true;
            ack.Error = error;
            return ack;
        }
        private static DraftAcknowledgement Reject(DraftAcknowledgement ack, string error) { ack.Error = error; return ack; }
        #endregion
        #region Review handoff
        public void ClearPendingDrafts(string identity)
        {
            if (_staging.TryGetValue(identity, out var staging)) staging.Clear();
            _requests.Remove(identity);
        }

        public void Lock() { _locked = true; _staging.Clear(); }
        public Dictionary<string, Dictionary<string, string[]>> CopyLockedAnswers()
        {
            if (!_locked) throw new InvalidOperationException("Answers are private until the server locks writing.");
            var copy = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
            foreach (var player in _accepted)
            {
                var categories = new Dictionary<string, string[]>(StringComparer.Ordinal);
                foreach (var category in player.Value) categories.Add(category.Key, (string[])category.Value.Clone());
                copy.Add(player.Key, categories);
            }
            return copy;
        }
        #endregion
        #region Private recovery
        public JObject ExportRecovery()
        {
            return RecoveryJson.Capture(new { Round = _round, Letter = _letter, Locked = _locked,
                Categories = _categories, Accepted = _accepted, Versions = _versions, Staging = _staging });
        }
        public static AnswerSystem ImportRecovery(JObject state)
        {
            var result = new AnswerSystem(RecoveryJson.Read<int>(state, "Round"),
                RecoveryJson.Read<string>(state, "Letter"), RecoveryJson.Read<string[]>(state, "Categories"));
            result._locked = RecoveryJson.Read<bool>(state, "Locked");
            RecoveryJson.Replace(result._accepted, RecoveryJson.Read<Dictionary<string, Dictionary<string, string[]>>>(state, "Accepted"));
            RecoveryJson.Replace(result._versions, RecoveryJson.Read<Dictionary<string, Dictionary<string, long>>>(state, "Versions"));
            RecoveryJson.Replace(result._staging, RecoveryJson.Read<Dictionary<string, Dictionary<string, DraftChunk>>>(state, "Staging"));
            return result;
        }
        #endregion

    }
}
