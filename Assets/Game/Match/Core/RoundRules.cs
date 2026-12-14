using System;
using System.Collections.Generic;

namespace NamePlaceThing.Match
{
    // Server-owned deterministic decisions. The owner supplies authenticated identities and time.
    public sealed class RoundRules
    {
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
            _state = new RoundSnapshot { Number = _state.Number + 1, Letter = letter.ToString(),
                Stage = WritingStage.Protected, HasDeadline = true, Deadline = now + _writingSeconds };
            return true;
        }

        public bool Advance(double now)
        {
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked || !_state.HasDeadline || now < _state.Deadline) return false;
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
                players[index] = new RoundParticipant { ClientId = player.ClientId, Done = player.Done, EndVote = player.EndVote };
                if (player.EndVote) votes++;
            }
            return new RoundSnapshot { Number = _state.Number, Letter = _state.Letter, Stage = _state.Stage,
                HasDeadline = _state.HasDeadline, Deadline = _state.Deadline, Participants = players,
                HasTrigger = _state.HasTrigger, TriggerClientId = _state.TriggerClientId,
                YesVotes = votes, VoteThreshold = Threshold(players.Length), LockReason = _state.LockReason };
        }
        #endregion

        #region Participant commands
        public bool HasParticipant(ulong clientId) => _identities.ContainsKey(clientId);

        public bool CanEdit(ulong clientId, double now)
        {
            Advance(now);
            var player = Find(clientId);
            return _state.Number > 0 && _state.Stage != WritingStage.Locked && player != null && !player.Done;
        }

        public bool SetDone(ulong clientId, bool done, double now, out string error)
        {
            Advance(now);
            var player = Find(clientId);
            error = "Only active participants can change Writing Done while writing is open.";
            if (_state.Number == 0 || _state.Stage == WritingStage.Locked || player == null) return false;
            if (!done && player.Done && (!_editAfterDone || _state.HasTrigger && _state.TriggerClientId == clientId))
            { error = "Writing Done cannot be cleared for this participant."; return false; }
            if (player.Done == done) return true;
            player.Done = done;
            if (done) _doneTimes[clientId] = now;
            else _doneTimes.Remove(clientId);
            if (done && _state.Stage == WritingStage.WaitingForDone) StartTickTick(clientId, now);
            error = "";
            return true;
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

        public void RemoveParticipant(ulong clientId, double now)
        {
            Advance(now);
            _participants.RemoveAll(player => player.ClientId == clientId);
            _identities.Remove(clientId);
            _doneTimes.Remove(clientId);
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
        private void Lock(WritingLockReason reason)
        {
            if (_state.Stage == WritingStage.Locked) return;
            _state.Stage = WritingStage.Locked;
            _state.HasDeadline = false;
            _state.LockReason = reason;
        }
        #endregion
    }
}
