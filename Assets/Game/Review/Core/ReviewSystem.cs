using NamePlaceThing.Match;
using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace NamePlaceThing.Review
{
    // Server-only rules. The owner supplies the locked copy, authenticated identities, and server time.
    public sealed class ReviewSystem
    {
        // QA Low 3: a category nobody answered is shown only long enough to read "Nobody answered this one".
        public const int EMPTY_CATEGORY_SECONDS = 3;

        private readonly int _round;
        private readonly string[] _categories;
        private readonly Dictionary<string, Dictionary<string, string[]>> _answers;
        private readonly Dictionary<ulong, string> _eligible;
        private readonly Dictionary<string, ulong> _authorClients = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _answerAuthors = new(StringComparer.Ordinal);
        private readonly Dictionary<string, HashSet<ulong>> _votes = new(StringComparer.Ordinal);
        private readonly HashSet<ulong> _done = new();
        private ReviewAnswerSnapshot[] _current = Array.Empty<ReviewAnswerSnapshot>();
        private int _index = -1;
        private double _deadline;
        private bool _open;

        public bool IsComplete => _index >= _categories.Length;
        public bool IsOpen => _open;
        public double Deadline => _deadline;
        public string OpenCategoryId => _open ? _categories[_index] : null;

        public ReviewSystem(int round, string[] categories, Dictionary<string, Dictionary<string, string[]>> answers,
            Dictionary<ulong, string> eligible, Dictionary<ulong, string> originalParticipants)
        {
            _round = round;
            _categories = (string[])categories.Clone();
            _answers = answers;
            _eligible = new Dictionary<ulong, string>(eligible);
            foreach (var participant in originalParticipants) _authorClients[participant.Value] = participant.Key;
        }

        #region Category lifecycle
        public bool OpenNext(double now, int reviewSeconds)
        {
            if (_open || IsComplete) return false;
            _index++;
            if (IsComplete) return false;
            _deadline = now + reviewSeconds;
            _done.Clear();
            _votes.Clear();
            _answerAuthors.Clear();
            var lines = new List<ReviewAnswerSnapshot>();
            var authors = new List<string>(_answers.Keys);
            authors.Sort(StringComparer.Ordinal);
            foreach (var author in authors)
            {
                if (!_answers[author].TryGetValue(_categories[_index], out var accepted)) continue;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var ordinal = 0;
                foreach (var raw in accepted)
                {
                    var canonical = raw?.Trim();
                    if (string.IsNullOrEmpty(canonical) || !seen.Add(canonical)) continue;
                    _authorClients.TryGetValue(author, out var authorClientId);
                    // Public IDs contain only round, category and frozen round client ID, never service identity.
                    var id = _round + ":" + _categories[_index].Length + ":" + _categories[_index] + ":" +
                        authorClientId + ":" + ordinal++;
                    lines.Add(new ReviewAnswerSnapshot { AnswerId = id, AuthorDisplayName = PlayerProfileRules.DEFAULT_NAME,
                        AuthorAvatarFace = PlayerProfileRules.DEFAULT_FACE,
                        AuthorClientId = authorClientId, Text = canonical });
                    _answerAuthors.Add(id, author);
                    _votes.Add(id, new HashSet<ulong>());
                }
            }
            _current = lines.ToArray();
            if (_current.Length == 0) _deadline = now + Math.Min(reviewSeconds, EMPTY_CATEGORY_SECONDS);
            _open = true;
            Recompute();
            return true;
        }

        public LockedCategoryResult Lock(double now)
        {
            if (!_open || now < _deadline && !AllDone()) return null;
            _open = false;
            Recompute();
            var result = new LockedReviewAnswer[_current.Length];
            for (var i = 0; i < result.Length; i++)
            {
                var answer = _current[i];
                result[i] = new LockedReviewAnswer(answer.AnswerId, _answerAuthors[answer.AnswerId], answer.Text, answer.IsValid,
                    answer.InvalidVotes, answer.EligibleOthers);
            }
            return new LockedCategoryResult(_round, _categories[_index], result);
        }

        public bool ShouldLock(double now) => _open && (now >= _deadline || AllDone());
        #endregion

        #region Commands
        public bool HasParticipant(ulong clientId) => _eligible.ContainsKey(clientId);

        public bool SetVote(ulong sender, int round, string categoryId, string answerId, bool invalid, double now, out string error)
        {
            if (!Validate(sender, round, categoryId, now, out error)) return false;
            ReviewAnswerSnapshot answer = null;
            foreach (var candidate in _current) if (candidate.AnswerId == answerId) { answer = candidate; break; }
            if (answer == null) { error = "Unknown answer for this category."; return false; }
            if (_eligible[sender] == _answerAuthors[answerId]) { error = "You cannot vote on your own answer."; return false; }
            if (invalid) _votes[answerId].Add(sender);
            else _votes[answerId].Remove(sender);
            Recompute();
            return true;
        }

        public bool SetDone(ulong sender, int round, string categoryId, bool done, double now, out string error)
        {
            if (!Validate(sender, round, categoryId, now, out error)) return false;
            if (done) _done.Add(sender);
            else _done.Remove(sender);
            return true;
        }

        // A returning participant gets review eligibility back for whichever category of its round is open now. Its
        // departure usually completed "all Done" and locked the category it left in (Low 13).
        public bool RestoreParticipant(int round, ulong clientId, string identity, double now)
        {
            if (_round != round || IsComplete || ShouldLock(now) ||
                _eligible.ContainsKey(clientId) || _eligible.ContainsValue(identity) ||
                !_authorClients.ContainsKey(identity)) return false;
            _eligible.Add(clientId, identity);
            _authorClients[identity] = clientId;
            foreach (var answer in _current)
                if (_answerAuthors[answer.AnswerId] == identity) answer.AuthorClientId = clientId;
            Recompute();
            return true;
        }

        public void RebindRecovery(IReadOnlyDictionary<ulong, ulong> active, IReadOnlyDictionary<ulong, ulong> authors)
        {
            var eligible = new Dictionary<ulong, string>();
            foreach (var pair in _eligible)
                if (active.TryGetValue(pair.Key, out var rebound)) eligible.Add(rebound, pair.Value);
            RecoveryJson.Replace(_eligible, eligible);
            RebindVoters(_done, active);
            foreach (var votes in _votes.Values) RebindVoters(votes, active);
            foreach (var identity in new List<string>(_authorClients.Keys))
                if (authors.TryGetValue(_authorClients[identity], out var rebound)) _authorClients[identity] = rebound;
            foreach (var answer in _current)
                answer.AuthorClientId = _authorClients[_answerAuthors[answer.AnswerId]];
            Recompute();
        }

        private static void RebindVoters(HashSet<ulong> voters, IReadOnlyDictionary<ulong, ulong> bindings)
        {
            var previous = new List<ulong>(voters);
            voters.Clear();
            foreach (var clientId in previous)
                if (bindings.TryGetValue(clientId, out var rebound)) voters.Add(rebound);
        }

        public void RemoveParticipant(ulong clientId)
        {
            if (!_eligible.Remove(clientId)) return;
            _done.Remove(clientId);
            foreach (var votes in _votes.Values) votes.Remove(clientId);
            Recompute();
        }

        private bool Validate(ulong sender, int round, string categoryId, double now, out string error)
        {
            error = null;
            if (!_open || now >= _deadline || round != _round || categoryId != _categories[_index])
            { error = "This review category is closed or stale."; return false; }
            if (!_eligible.ContainsKey(sender)) { error = "Only active round participants can review."; return false; }
            return true;
        }

        private bool AllDone() => _done.Count == _eligible.Count;

        private void Recompute()
        {
            foreach (var answer in _current)
            {
                var others = 0;
                foreach (var identity in _eligible.Values) if (identity != _answerAuthors[answer.AnswerId]) others++;
                answer.EligibleOthers = others;
                answer.InvalidVotes = _votes[answer.AnswerId].Count;
                answer.InvalidVoterClientIds = new ulong[answer.InvalidVotes];
                _votes[answer.AnswerId].CopyTo(answer.InvalidVoterClientIds);
                Array.Sort(answer.InvalidVoterClientIds);
                answer.IsValid = others == 0 || answer.InvalidVotes < (others + 1) / 2;
            }
        }
        #endregion

        #region Presentation
        public ReviewSnapshot Snapshot()
        {
            if (!_open) return null;
            var answers = new ReviewAnswerSnapshot[_current.Length];
            for (var i = 0; i < answers.Length; i++)
            {
                var source = _current[i];
                answers[i] = new ReviewAnswerSnapshot { AnswerId = source.AnswerId, AuthorDisplayName = source.AuthorDisplayName,
                    AuthorAvatarFace = source.AuthorAvatarFace, AuthorAvatarColor = source.AuthorAvatarColor,
                    AuthorClientId = source.AuthorClientId,
                    Text = source.Text, InvalidVotes = source.InvalidVotes, EligibleOthers = source.EligibleOthers, IsValid = source.IsValid };
                answers[i].InvalidVoterClientIds = (ulong[])source.InvalidVoterClientIds.Clone();
            }
            var participants = new ReviewParticipantSnapshot[_eligible.Count];
            var ids = new List<ulong>(_eligible.Keys);
            ids.Sort();
            for (var i = 0; i < ids.Count; i++) participants[i] = new ReviewParticipantSnapshot { ClientId = ids[i], Done = _done.Contains(ids[i]) };
            return new ReviewSnapshot { Round = _round, CategoryId = _categories[_index], Deadline = _deadline,
                Answers = answers, Participants = participants };
        }
        #endregion
        #region Private recovery
        public JObject ExportRecovery(double now)
        {
            return RecoveryJson.Capture(new { Round = _round, Categories = _categories, Answers = _answers,
                Eligible = _eligible, AuthorClients = _authorClients, AnswerAuthors = _answerAuthors,
                Votes = _votes, Done = _done, Current = _current, Index = _index,
                Remaining = Math.Max(0, _deadline - now), Open = _open });
        }
        public static ReviewSystem ImportRecovery(JObject state, double now)
        {
            var authors = RecoveryJson.Read<Dictionary<string, ulong>>(state, "AuthorClients");
            var original = new Dictionary<ulong, string>();
            foreach (var pair in authors) original.Add(pair.Value, pair.Key);
            var result = new ReviewSystem(RecoveryJson.Read<int>(state, "Round"),
                RecoveryJson.Read<string[]>(state, "Categories"),
                RecoveryJson.Read<Dictionary<string, Dictionary<string, string[]>>>(state, "Answers"),
                RecoveryJson.Read<Dictionary<ulong, string>>(state, "Eligible"), original);
            RecoveryJson.Replace(result._answerAuthors, RecoveryJson.Read<Dictionary<string, string>>(state, "AnswerAuthors"));
            RecoveryJson.Replace(result._votes, RecoveryJson.Read<Dictionary<string, HashSet<ulong>>>(state, "Votes"));
            result._done.UnionWith(RecoveryJson.Read<ulong[]>(state, "Done"));
            result._current = RecoveryJson.Read<ReviewAnswerSnapshot[]>(state, "Current");
            result._index = RecoveryJson.Read<int>(state, "Index");
            result._deadline = now + RecoveryJson.Read<double>(state, "Remaining");
            result._open = RecoveryJson.Read<bool>(state, "Open");
            result.Recompute();
            return result;
        }
        public void ShiftRecoveryClock(double duration) { _deadline += duration; }
        #endregion

    }
}
