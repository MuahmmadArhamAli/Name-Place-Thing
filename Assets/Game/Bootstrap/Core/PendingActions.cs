using System;
using System.Collections.Generic;
using NamePlaceThing.Match;
using NamePlaceThing.Review;

namespace NamePlaceThing.Bootstrap
{
    // Request 15, client-first: the local player's own Ready, Writing Done, end vote, Review Done and invalid votes
    // show at once. Each stays pending until a host snapshot shows the same value (confirmed), the host rejects it,
    // its context closes (round, category or phase moved on), or the host has not confirmed it in time. In the
    // last three cases the host's value wins: the action is rolled back. The host stays the source of truth.
    public sealed class PendingActions
    {
        public const double CONFIRM_TIMEOUT_SECONDS = 5;
        public const string TIMEOUT_REASON = "The host didn't confirm that in time, so it was undone. Try again.";

        private readonly List<PendingAction> _actions = new();

        public int Count => _actions.Count;

        #region Recording
        public void Add(PendingActionKind kind, int round, string categoryId, string answerId, bool value, bool sent, double now)
        {
            var action = new PendingAction { Kind = kind, Round = round, CategoryId = categoryId, AnswerId = answerId,
                Value = value, Sent = sent, CreatedAt = now, SentAt = now };
            var index = Find(action);
            if (index >= 0) _actions[index] = action;
            else _actions.Add(action);
        }

        // A Writing Done waits for the answers to save; the clock for the host's confirmation starts when it is sent.
        public void MarkSent(PendingActionKind kind, double now)
        {
            for (var index = 0; index < _actions.Count; index++)
            {
                var action = _actions[index];
                if (action.Kind != kind || action.Sent) continue;
                action.Sent = true;
                action.SentAt = now;
                _actions[index] = action;
            }
        }

        public bool Has(PendingActionKind kind)
        {
            foreach (var action in _actions) if (action.Kind == kind) return true;
            return false;
        }

        // The host rejected a command: its pending actions of these kinds roll back.
        public List<PendingActionResult> Reject(Func<PendingAction, bool> matches, string reason)
        {
            var results = new List<PendingActionResult>();
            for (var index = _actions.Count - 1; index >= 0; index--)
            {
                var action = _actions[index];
                if (!matches(action)) continue;
                _actions.RemoveAt(index);
                results.Add(new PendingActionResult(action, false, 0, reason));
            }
            return results;
        }

        public void Clear() { _actions.Clear(); }

        private int Find(PendingAction other)
        {
            for (var index = 0; index < _actions.Count; index++)
            {
                var action = _actions[index];
                if (action.Kind == other.Kind && action.Round == other.Round &&
                    action.CategoryId == other.CategoryId && action.AnswerId == other.AnswerId) return index;
            }
            return -1;
        }
        #endregion

        #region Reconciliation
        // Compare each pending action with the host's snapshot. Still-open actions stay pending.
        public List<PendingActionResult> Reconcile(LobbySnapshot snapshot, ulong localClientId, double now)
        {
            var results = new List<PendingActionResult>();
            for (var index = _actions.Count - 1; index >= 0; index--)
            {
                var action = _actions[index];
                var open = TryReadHostValue(snapshot, localClientId, action, out var hostValue);
                if (open && hostValue == action.Value)
                {
                    _actions.RemoveAt(index);
                    results.Add(new PendingActionResult(action, true, now - action.SentAt, null));
                }
                else if (!open)
                {
                    _actions.RemoveAt(index);
                    results.Add(new PendingActionResult(action, false, 0, null));
                }
                else if (action.Sent && now - action.SentAt > CONFIRM_TIMEOUT_SECONDS)
                {
                    _actions.RemoveAt(index);
                    results.Add(new PendingActionResult(action, false, 0, TIMEOUT_REASON));
                }
            }
            return results;
        }

        // False when the action's context is gone: the snapshot no longer has a place for this value.
        private static bool TryReadHostValue(LobbySnapshot snapshot, ulong localClientId, PendingAction action, out bool value)
        {
            value = false;
            if (snapshot == null) return false;
            if (action.Kind == PendingActionKind.Ready)
            {
                var player = FindPlayer(snapshot.Players, localClientId);
                if (snapshot.Phase != MatchPhase.Waiting || player == null) return false;
                value = player.IsReady;
                return true;
            }
            if (action.Kind == PendingActionKind.WritingDone || action.Kind == PendingActionKind.EndVote)
            {
                var round = snapshot.Round;
                if (snapshot.Phase != MatchPhase.Ongoing || round == null || round.Number != action.Round ||
                    round.Stage == WritingStage.Locked) return false;
                var participant = FindParticipant(round.Participants, localClientId);
                if (participant == null) return false;
                value = action.Kind == PendingActionKind.WritingDone ? participant.Done : participant.EndVote;
                return true;
            }
            var review = snapshot.Review;
            if (snapshot.Phase != MatchPhase.Review || review == null || review.Round != action.Round ||
                review.CategoryId != action.CategoryId) return false;
            if (action.Kind == PendingActionKind.ReviewDone)
            {
                var reviewer = FindReviewer(review.Participants, localClientId);
                if (reviewer == null) return false;
                value = reviewer.Done;
                return true;
            }
            var answer = FindAnswer(review.Answers, action.AnswerId);
            if (answer == null) return false;
            value = Array.IndexOf(answer.InvalidVoterClientIds ?? Array.Empty<ulong>(), localClientId) >= 0;
            return true;
        }
        #endregion

        #region Presentation overlay
        // The snapshot as this player sees it: the host's state with its own pending actions applied. The host's
        // snapshot itself is never changed; only the parts an action touches are copied.
        public LobbySnapshot Apply(LobbySnapshot snapshot, ulong localClientId)
        {
            if (_actions.Count == 0 || snapshot == null) return snapshot;
            var view = CopyLobby(snapshot);
            foreach (var action in _actions)
            {
                if (!TryReadHostValue(view, localClientId, action, out _)) continue;
                if (action.Kind == PendingActionKind.Ready) ApplyReady(view, localClientId, action.Value);
                else if (action.Kind == PendingActionKind.WritingDone || action.Kind == PendingActionKind.EndVote)
                    ApplyWriting(view, localClientId, action);
                else if (action.Kind == PendingActionKind.ReviewDone) ApplyReviewDone(view, localClientId, action.Value);
                else ApplyInvalidVote(view, localClientId, action);
            }
            return view;
        }

        private static void ApplyReady(LobbySnapshot view, ulong localClientId, bool value)
        {
            var players = (LobbyPlayer[])view.Players.Clone();
            for (var index = 0; index < players.Length; index++)
            {
                var player = players[index];
                if (player.ClientId != localClientId) continue;
                players[index] = new LobbyPlayer { ClientId = player.ClientId, PlayerKey = player.PlayerKey,
                    DisplayName = player.DisplayName, AvatarFace = player.AvatarFace, AvatarColor = player.AvatarColor,
                    IsHost = player.IsHost, IsReady = value };
            }
            view.Players = players;
        }

        private static void ApplyWriting(LobbySnapshot view, ulong localClientId, PendingAction action)
        {
            var round = CopyRound(view.Round);
            var participants = (RoundParticipant[])round.Participants.Clone();
            for (var index = 0; index < participants.Length; index++)
            {
                var player = participants[index];
                if (player.ClientId != localClientId) continue;
                var copy = new RoundParticipant { ClientId = player.ClientId, Done = player.Done,
                    IsWritingLocked = player.IsWritingLocked, EndVote = player.EndVote };
                if (action.Kind == PendingActionKind.WritingDone) copy.Done = action.Value;
                else
                {
                    if (copy.EndVote != action.Value) round.YesVotes += action.Value ? 1 : -1;
                    copy.EndVote = action.Value;
                }
                participants[index] = copy;
            }
            round.Participants = participants;
            view.Round = round;
        }

        private static void ApplyReviewDone(LobbySnapshot view, ulong localClientId, bool value)
        {
            var review = CopyReview(view.Review);
            var participants = (ReviewParticipantSnapshot[])review.Participants.Clone();
            for (var index = 0; index < participants.Length; index++)
                if (participants[index].ClientId == localClientId)
                    participants[index] = new ReviewParticipantSnapshot { ClientId = localClientId, Done = value };
            review.Participants = participants;
            view.Review = review;
        }

        private static void ApplyInvalidVote(LobbySnapshot view, ulong localClientId, PendingAction action)
        {
            var review = CopyReview(view.Review);
            var answers = (ReviewAnswerSnapshot[])review.Answers.Clone();
            for (var index = 0; index < answers.Length; index++)
            {
                var answer = answers[index];
                if (answer.AnswerId != action.AnswerId) continue;
                var voters = new List<ulong>(answer.InvalidVoterClientIds ?? Array.Empty<ulong>());
                var voted = voters.Contains(localClientId);
                if (action.Value && !voted) voters.Add(localClientId);
                if (!action.Value && voted) voters.Remove(localClientId);
                var copy = new ReviewAnswerSnapshot { AnswerId = answer.AnswerId, AuthorDisplayName = answer.AuthorDisplayName,
                    AuthorAvatarFace = answer.AuthorAvatarFace, AuthorAvatarColor = answer.AuthorAvatarColor,
                    AuthorClientId = answer.AuthorClientId, Text = answer.Text, EligibleOthers = answer.EligibleOthers,
                    InvalidVotes = voters.Count, InvalidVoterClientIds = voters.ToArray() };
                // The same majority rule as the host: invalid at half of the eligible other players.
                var threshold = (copy.EligibleOthers + 1) / 2;
                copy.IsValid = copy.EligibleOthers == 0 || copy.InvalidVotes < threshold;
                answers[index] = copy;
            }
            review.Answers = answers;
            view.Review = review;
        }
        #endregion

        #region Copies
        private static LobbySnapshot CopyLobby(LobbySnapshot source)
        {
            return new LobbySnapshot { RoomLifetime = source.RoomLifetime, Revision = source.Revision,
                AuthorityEpoch = source.AuthorityEpoch, ChatProjectionRevision = source.ChatProjectionRevision,
                Settings = source.Settings, Players = source.Players, AwayPlayers = source.AwayPlayers, Phase = source.Phase,
                CurrentRound = source.CurrentRound, CanStart = source.CanStart, Round = source.Round, Review = source.Review,
                CompletedCategories = source.CompletedCategories, Standings = source.Standings, History = source.History,
                StandingsRound = source.StandingsRound, ScoreboardDeadline = source.ScoreboardDeadline };
        }

        private static RoundSnapshot CopyRound(RoundSnapshot source)
        {
            return new RoundSnapshot { Number = source.Number, Letter = source.Letter, Stage = source.Stage,
                HasDeadline = source.HasDeadline, Deadline = source.Deadline, WritingStartsAt = source.WritingStartsAt,
                HasWritingDeadline = source.HasWritingDeadline, WritingDeadline = source.WritingDeadline,
                HurryUpStartedAt = source.HurryUpStartedAt, HurryUpDeadline = source.HurryUpDeadline,
                Participants = source.Participants, HasTrigger = source.HasTrigger, TriggerClientId = source.TriggerClientId,
                YesVotes = source.YesVotes, VoteThreshold = source.VoteThreshold, LockReason = source.LockReason };
        }

        private static ReviewSnapshot CopyReview(ReviewSnapshot source)
        {
            return new ReviewSnapshot { Round = source.Round, CategoryId = source.CategoryId, Deadline = source.Deadline,
                Answers = source.Answers, Participants = source.Participants };
        }

        private static LobbyPlayer FindPlayer(LobbyPlayer[] players, ulong clientId)
        {
            foreach (var player in players) if (player.ClientId == clientId) return player;
            return null;
        }

        private static RoundParticipant FindParticipant(RoundParticipant[] participants, ulong clientId)
        {
            foreach (var player in participants) if (player.ClientId == clientId) return player;
            return null;
        }

        private static ReviewParticipantSnapshot FindReviewer(ReviewParticipantSnapshot[] participants, ulong clientId)
        {
            foreach (var player in participants) if (player.ClientId == clientId) return player;
            return null;
        }

        private static ReviewAnswerSnapshot FindAnswer(ReviewAnswerSnapshot[] answers, string answerId)
        {
            foreach (var answer in answers) if (answer.AnswerId == answerId) return answer;
            return null;
        }
        #endregion
    }
}
