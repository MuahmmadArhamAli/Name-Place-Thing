using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;

namespace NamePlaceThing.Match
{
    // Server-owned deterministic decisions. The owner supplies authenticated identities and time.
    public sealed class RoundRules
    {
        public const double ROUND_INTRO_SECONDS = 3.5;

        private readonly List<char> _unusedLetters = new();
        private readonly Dictionary<ulong, string> _identities = new();
        private readonly Dictionary<ulong, double> _doneTimes = new();
        private readonly List<RoundParticipant> _participants = new();
        private readonly Func<int, int> _drawIndex;
        private readonly int _roundLimit;
        private readonly int _writingSeconds;
        private readonly bool _writingTimeInfinite;
        private readonly int _hurryUpSeconds;
        private readonly bool _hurryUpEnabled;
        private RoundSnapshot _state = new();

        public RoundRules(LobbySettings settings, Func<int, int> drawIndex)
        {
            if (settings.Rounds < 1 || settings.Rounds > 26) throw new ArgumentOutOfRangeException(nameof(settings));
            _roundLimit = settings.Rounds;
            _writingSeconds = settings.WritingSeconds;
            _writingTimeInfinite = settings.WritingTimeInfinite;
            _hurryUpSeconds = settings.TickTickSeconds;
            _hurryUpEnabled = settings.HasHurryUp;
            _drawIndex = drawIndex;
            for (var letter = 'A'; letter <= 'Z'; letter++) _unusedLetters.Add(letter);
        }

        #region Round lifecycle
        public bool BeginNextRound(IReadOnlyDictionary<ulong, string> participants, double now)
        {
            if (_state.Number > 0 && _state.Stage != WritingStage.Locked) return false;
            if (_state.Number >= _roundLimit || _unusedLetters.Count == 0 || participants.Count == 0) return false;
            var index = _drawIndex(_unusedLetters.Count);
            var letter = _unusedLetters[index];
            _unusedLetters.RemoveAt(index);
            _participants.Clear();
            _identities.Clear();
            _doneTimes.Clear();
            foreach (var pair in participants)
            {
                _identities.Add(pair.Key, pair.Value);
                _participants.Add(new RoundParticipant { ClientId = pair.Key });
            }
            var writingStartsAt = now + ROUND_INTRO_SECONDS;
            _state = new RoundSnapshot { Number = _state.Number + 1, Letter = letter.ToString(),
                Stage = WritingStage.Open, WritingStartsAt = writingStartsAt,
                HasWritingDeadline = !_writingTimeInfinite, WritingDeadline = writingStartsAt + _writingSeconds };
            UpdateDeadline();
            return true;
        }

        // Request 15: writing ends at the writing deadline or the hurry-up deadline, whichever comes first.
        public bool Advance(double now)
        {
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked) return false;
            // Without any deadline, only a participant can end writing, so an empty round is closed at once.
            if (LockIfNoParticipants()) return true;
            if (!_state.HasDeadline || now < _state.Deadline) return false;
            var hurryUpEnded = _state.Stage == WritingStage.HurryUp &&
                (!_state.HasWritingDeadline || _state.HurryUpDeadline <= _state.WritingDeadline);
            Lock(hurryUpEnded ? WritingLockReason.HurryUpDeadline : WritingLockReason.WritingDeadline);
            return true;
        }

        public RoundSnapshot Snapshot()
        {
            var players = new RoundParticipant[_participants.Count];
            var votes = 0;
            for (var index = 0; index < players.Length; index++)
            {
                var player = _participants[index];
                players[index] = new RoundParticipant { ClientId = player.ClientId, Done = player.Done,
                    IsWritingLocked = IsWritingLocked(player), EndVote = player.EndVote };
                if (player.EndVote) votes++;
            }
            return new RoundSnapshot { Number = _state.Number, Letter = _state.Letter, Stage = _state.Stage,
                HasDeadline = _state.HasDeadline, Deadline = _state.Deadline, WritingStartsAt = _state.WritingStartsAt,
                HasWritingDeadline = _state.HasWritingDeadline, WritingDeadline = _state.WritingDeadline,
                HurryUpStartedAt = _state.HurryUpStartedAt, HurryUpDeadline = _state.HurryUpDeadline,
                Participants = players,
                HasTrigger = _state.HasTrigger, TriggerClientId = _state.TriggerClientId,
                YesVotes = votes, VoteThreshold = Threshold(players.Length), LockReason = _state.LockReason };
        }
        #endregion

        #region Participant commands
        public bool HasParticipant(ulong clientId) => _identities.ContainsKey(clientId);

        // What a departing participant gets back on return: its own lock and its Writing Done with the time it was set.
        public bool TryGetReturnState(ulong clientId, out bool writingLocked, out bool done, out double doneAt)
        {
            var player = Find(clientId);
            writingLocked = player != null && player.IsWritingLocked;
            done = player != null && player.Done;
            doneAt = 0;
            if (done) _doneTimes.TryGetValue(clientId, out doneAt);
            return player != null;
        }

        public bool RestoreParticipant(int round, ulong previousClientId, ulong clientId, string identity,
            bool writingLocked, bool done, double doneAt, double now)
        {
            Advance(now);
            if (_state.Number != round || _state.Stage == WritingStage.Locked ||
                _identities.ContainsKey(clientId) || _identities.ContainsValue(identity)) return false;
            _identities.Add(clientId, identity);
            _participants.Add(new RoundParticipant { ClientId = clientId, IsWritingLocked = writingLocked, Done = done });
            if (done) _doneTimes[clientId] = doneAt;
            if (_state.HasTrigger && _state.TriggerClientId == previousClientId) _state.TriggerClientId = clientId;
            // A Done that never started the hurry-up (the room had none running yet) starts it now.
            if (done && _hurryUpEnabled && !_state.HasTrigger) StartHurryUp(clientId, now);
            LockIfAllDone();
            return true;
        }

        // Request 15: only the player whose Done started the hurry-up is locked for the round. Everyone else may
        // un-tick Done; nobody edits while Done is ticked (CanEdit).
        private bool IsWritingLocked(RoundParticipant player) =>
            player.IsWritingLocked || _state.HasTrigger && _state.TriggerClientId == player.ClientId;

        public bool CanEdit(ulong clientId, double now)
        {
            Advance(now);
            var player = Find(clientId);
            return _state.Number > 0 && _state.Stage != WritingStage.Locked && HasWritingStarted(now) &&
                player != null && !player.Done && !IsWritingLocked(player);
        }

        public bool HasWritingStarted(double now) => now >= _state.WritingStartsAt;

        public bool SetDone(ulong clientId, bool done, double now, out string error)
        {
            Advance(now);
            var player = Find(clientId);
            error = "Only active participants can change Writing Done while writing is open.";
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked || player == null) return false;
            if (!HasWritingStarted(now)) { error = "Writing hasn't started yet."; return false; }
            if (IsWritingLocked(player) && !done)
            { error = DoneLockReason(player); return false; }
            if (player.Done == done || player.IsWritingLocked) return true;
            player.Done = done;
            if (done) _doneTimes[clientId] = now;
            else _doneTimes.Remove(clientId);
            if (done && _hurryUpEnabled && !_state.HasTrigger) StartHurryUp(clientId, now);
            LockIfAllDone();
            error = "";
            return true;
        }

        // QA N7: say why Done stays set, so a refused unmark is never silent.
        private string DoneLockReason(RoundParticipant player)
        {
            if (_state.HasTrigger && _state.TriggerClientId == player.ClientId)
                return "Your Done started the hurry-up, so it can't be undone this round.";
            return "Your answers are locked for this round.";
        }

        public bool SetEndVote(ulong clientId, bool yes, double now, out string error)
        {
            Advance(now);
            var player = Find(clientId);
            error = "End votes require an active participant while writing is open.";
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked || player == null) return false;
            if (!HasWritingStarted(now)) { error = "Writing hasn't started yet."; return false; }
            player.EndVote = yes;
            EvaluateVotes();
            error = "";
            return true;
        }

        // Bindings: connected participants. Historical: every former connection id, including absent participants,
        // so a trigger that is away keeps a placeholder id its return slot can claim.
        public void RebindRecovery(IReadOnlyDictionary<ulong, ulong> bindings, IReadOnlyDictionary<ulong, ulong> historical)
        {
            var identities = new Dictionary<ulong, string>();
            var doneTimes = new Dictionary<ulong, double>();
            _participants.RemoveAll(player => !bindings.ContainsKey(player.ClientId));
            foreach (var player in _participants)
            {
                var previous = player.ClientId;
                player.ClientId = bindings[previous];
                identities.Add(player.ClientId, _identities[previous]);
                if (_doneTimes.TryGetValue(previous, out var doneAt)) doneTimes.Add(player.ClientId, doneAt);
            }
            RecoveryJson.Replace(_identities, identities);
            RecoveryJson.Replace(_doneTimes, doneTimes);
            if (_state.HasTrigger && historical.TryGetValue(_state.TriggerClientId, out var trigger))
                _state.TriggerClientId = trigger;
            LockIfNoParticipants();
            EvaluateVotes();
            LockIfAllDone();
        }

        public void RemoveParticipant(ulong clientId, double now)
        {
            Advance(now);
            _participants.RemoveAll(player => player.ClientId == clientId);
            _identities.Remove(clientId);
            _doneTimes.Remove(clientId);
            LockIfNoParticipants();
            EvaluateVotes();
            LockIfAllDone();
        }

        public static int Threshold(int count) { return (7 * count + 9) / 10; }
        private RoundParticipant Find(ulong clientId) { return _participants.Find(player => player.ClientId == clientId); }
        private void StartHurryUp(ulong clientId, double now)
        {
            _state.Stage = WritingStage.HurryUp;
            _state.HurryUpStartedAt = now;
            _state.HurryUpDeadline = now + _hurryUpSeconds;
            _state.HasTrigger = true;
            _state.TriggerClientId = clientId;
            UpdateDeadline();
        }
        private void UpdateDeadline()
        {
            var hurryUp = _state.Stage == WritingStage.HurryUp;
            _state.HasDeadline = _state.HasWritingDeadline || hurryUp;
            if (_state.HasWritingDeadline && hurryUp) _state.Deadline = Math.Min(_state.WritingDeadline, _state.HurryUpDeadline);
            else if (hurryUp) _state.Deadline = _state.HurryUpDeadline;
            else if (_state.HasWritingDeadline) _state.Deadline = _state.WritingDeadline;
            else _state.Deadline = 0;
        }
        private void EvaluateVotes()
        {
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked) return;
            var votes = 0;
            foreach (var player in _participants) if (player.EndVote) votes++;
            if (_participants.Count > 0 && votes >= Threshold(_participants.Count)) Lock(WritingLockReason.EndVote);
        }
        // Request 15: when every round participant is Done, writing ends at once.
        private void LockIfAllDone()
        {
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked || _participants.Count == 0) return;
            foreach (var player in _participants) if (!player.Done) return;
            Lock(WritingLockReason.AllDone);
        }
        // Without a deadline (infinite writing time, no hurry-up yet), only a participant can end writing.
        private bool LockIfNoParticipants()
        {
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked || _state.HasDeadline || _participants.Count > 0) return false;
            Lock(WritingLockReason.NoParticipants);
            return true;
        }
        private void Lock(WritingLockReason reason)
        {
            if (_state.Stage == WritingStage.Locked) return;
            _state.Stage = WritingStage.Locked;
            _state.HasDeadline = false;
            _state.LockReason = reason;
        }
        #endregion
        #region Private recovery
        public JObject ExportRecovery(double now)
        {
            var state = Snapshot();
            if (state.HasDeadline) state.Deadline = Math.Max(0, state.Deadline - now);
            if (state.HasWritingDeadline) state.WritingDeadline = Math.Max(0, state.WritingDeadline - now);
            if (state.HasTrigger) { state.HurryUpDeadline = Math.Max(0, state.HurryUpDeadline - now); state.HurryUpStartedAt -= now; }
            // Not clamped: a negative offset keeps how long ago writing opened.
            state.WritingStartsAt -= now;
            var doneAges = new Dictionary<ulong, double>();
            foreach (var pair in _doneTimes) doneAges.Add(pair.Key, pair.Value - now);
            return RecoveryJson.Capture(new { State = state, UnusedLetters = _unusedLetters,
                Identities = _identities, DoneTimes = doneAges });
        }
        public static RoundRules ImportRecovery(JObject state, LobbySettings settings, Func<int, int> drawIndex, double now)
        {
            var result = new RoundRules(settings, drawIndex);
            result._state = RecoveryJson.Read<RoundSnapshot>(state, "State");
            if (result._state.HasDeadline) result._state.Deadline += now;
            if (result._state.HasWritingDeadline) result._state.WritingDeadline += now;
            if (result._state.HasTrigger) { result._state.HurryUpDeadline += now; result._state.HurryUpStartedAt += now; }
            result._state.WritingStartsAt += now;
            result._unusedLetters.Clear();
            result._unusedLetters.AddRange(RecoveryJson.Read<char[]>(state, "UnusedLetters"));
            RecoveryJson.Replace(result._identities, RecoveryJson.Read<Dictionary<ulong, string>>(state, "Identities"));
            result._participants.AddRange(result._state.Participants);
            foreach (var pair in RecoveryJson.Read<Dictionary<ulong, double>>(state, "DoneTimes"))
                result._doneTimes.Add(pair.Key, now + pair.Value);
            return result;
        }
        public void ShiftRecoveryClock(double duration)
        {
            if (_state.HasDeadline) _state.Deadline += duration;
            if (_state.HasWritingDeadline) _state.WritingDeadline += duration;
            if (_state.HasTrigger) { _state.HurryUpDeadline += duration; _state.HurryUpStartedAt += duration; }
            _state.WritingStartsAt += duration;
            var ids = new List<ulong>(_doneTimes.Keys);
            foreach (var id in ids) _doneTimes[id] += duration;
        }
        #endregion

    }
}
