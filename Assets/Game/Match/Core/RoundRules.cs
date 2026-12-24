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
        private readonly int _tickTickSeconds;
        private readonly bool _tickTickEnabled;
        private readonly bool _editAfterDone;
        private RoundSnapshot _state = new();

        public RoundRules(LobbySettings settings, Func<int, int> drawIndex)
        {
            if (settings.Rounds < 1 || settings.Rounds > 26) throw new ArgumentOutOfRangeException(nameof(settings));
            _roundLimit = settings.Rounds;
            _writingSeconds = settings.WritingSeconds;
            _tickTickSeconds = settings.TickTickSeconds;
            _tickTickEnabled = settings.TickTickEnabled;
            _editAfterDone = settings.EditAfterDone;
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
                Stage = WritingStage.Protected, HasDeadline = true, WritingStartsAt = writingStartsAt,
                Deadline = writingStartsAt + _writingSeconds };
            return true;
        }

        public bool Advance(double now)
        {
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked) return false;
            // WaitingForDone has no deadline, so an empty round (also an imported one) must be closed first.
            if (LockIfNoParticipants()) return true;
            if (!_state.HasDeadline || now < _state.Deadline) return false;
            if (_state.Stage == WritingStage.TickTick) Lock(WritingLockReason.TickTickDeadline);
            else if (!_tickTickEnabled) Lock(WritingLockReason.NormalDeadline);
            else
            {
                var normalDeadline = _state.Deadline;
                _state.Stage = WritingStage.WaitingForDone;
                _state.HasDeadline = false;
                RoundParticipant trigger = null;
                foreach (var player in _participants)
                {
                    if (!player.Done) continue;
                    if (trigger == null || _doneTimes[player.ClientId] < _doneTimes[trigger.ClientId] ||
                        _doneTimes[player.ClientId] == _doneTimes[trigger.ClientId] &&
                        string.CompareOrdinal(_identities[player.ClientId], _identities[trigger.ClientId]) < 0) trigger = player;
                }
                if (trigger != null) StartTickTick(trigger.ClientId, normalDeadline);
                if (_state.HasDeadline && now >= _state.Deadline) Lock(WritingLockReason.TickTickDeadline);
                LockIfNoParticipants();
            }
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
            // Normal time ended while this Done player was away and nobody else was Done: their Done counts now.
            if (done && _state.Stage == WritingStage.WaitingForDone) StartTickTick(clientId, now);
            return true;
        }

        private bool IsWritingLocked(RoundParticipant player) =>
            player.IsWritingLocked || player.Done && (!_editAfterDone ||
                _state.HasTrigger && _state.TriggerClientId == player.ClientId);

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
            if (done && _state.Stage == WritingStage.WaitingForDone) StartTickTick(clientId, now);
            error = "";
            return true;
        }

        // QA N7: say why Done stays set, so a refused unmark is never silent.
        private string DoneLockReason(RoundParticipant player)
        {
            if (_state.HasTrigger && _state.TriggerClientId == player.ClientId)
                return "Your Done started the countdown, so it can't be undone this round.";
            if (!_editAfterDone) return "Editing after Done is off in this room, so Done can't be undone.";
            return "Your answers are locked for this round.";
        }

        public bool SetEndVote(ulong clientId, bool yes, double now, out string error)
        {
            Advance(now);
            var player = Find(clientId);
            error = "End votes require an active participant after normal writing time, while writing is open.";
            if (_state.Number == 0 || _state.Stage == WritingStage.Protected || _state.Stage == WritingStage.Locked || player == null) return false;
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
        }

        public void RemoveParticipant(ulong clientId, double now)
        {
            Advance(now);
            _participants.RemoveAll(player => player.ClientId == clientId);
            _identities.Remove(clientId);
            _doneTimes.Remove(clientId);
            LockIfNoParticipants();
            EvaluateVotes();
        }

        public static int Threshold(int count) { return (7 * count + 9) / 10; }
        private RoundParticipant Find(ulong clientId) { return _participants.Find(player => player.ClientId == clientId); }
        private void StartTickTick(ulong clientId, double now)
        {
            _state.Stage = WritingStage.TickTick;
            _state.HasDeadline = true;
            _state.Deadline = now + _tickTickSeconds;
            _state.HasTrigger = true;
            _state.TriggerClientId = clientId;
        }
        private void EvaluateVotes()
        {
            if (_state.Stage != WritingStage.WaitingForDone && _state.Stage != WritingStage.TickTick) return;
            var votes = 0;
            foreach (var player in _participants) if (player.EndVote) votes++;
            if (_participants.Count > 0 && votes >= Threshold(_participants.Count)) Lock(WritingLockReason.EndVote);
        }
        // Without a deadline, only a participant can end writing through Done or an end vote.
        private bool LockIfNoParticipants()
        {
            if (_state.Stage != WritingStage.WaitingForDone || _participants.Count > 0) return false;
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
            _state.WritingStartsAt += duration;
            var ids = new List<ulong>(_doneTimes.Keys);
            foreach (var id in ids) _doneTimes[id] += duration;
        }
        #endregion

    }
}
