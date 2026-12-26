using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using NamePlaceThing.Answers;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using System;
using System.Threading.Tasks;
using NamePlaceThing.Match;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;
using NamePlaceThing.Session;
using Unity.Netcode;
using UnityEngine;

namespace NamePlaceThing.Bootstrap
{
    public sealed class BootstrapSystem : MonoBehaviour, IBootstrapHandler, ISessionHandler, IMatchHandler, IAnswersHandler, IRecoveryHandler
    {
        [SerializeField] private SessionSystem Session;
        [SerializeField] private MatchSystem Match;
        [SerializeField] private BootstrapView View;
        [SerializeField] private NetworkManager NetworkManager;
        [SerializeField] private FrameRateSettings FrameRate;
        private ConnectionStatus _status = ConnectionStatus.Entry;
        private string _message = "Create a room, browse public rooms, or enter a private code.";
        private string _settingsValidationMessage;
        private string _matchError;
        private string _reviewError;
        private string _joinCode = string.Empty;
        private bool _isHost;
        private bool _isPrivate;
        private bool _roomsLoading;
        private bool _roomsLoaded;
        private bool _roomsRefreshFailed;
        private bool _publicationFailed;
        private bool _publicationBusy;
        // Room-list status this host last published, as RoomStatusPublication.Key; null when none (QA M7).
        private string _publishedStatus;
        // The status whose publication failed; a later status is tried automatically, this one via Try Again.
        private string _failedStatus;
        private LobbySnapshot _lobby = new();
        private long _lastAuthorityEpoch = 1;
        private long _transferSourceEpoch;
        // Newest authoritative host state this client received, on that host's server-time timeline (H4).
        private RecoveryAnchor _recoveryAnchor;
        private LobbySettings _editableSettings;
        private RoomSummary[] _rooms = Array.Empty<RoomSummary>();
        private RecoverySystem _recovery;
        private AnswerSystem _answers;
        private const double MISSING_ANSWERS_GRACE_SECONDS = 5;
        private int _missingAnswersRound;
        private double _missingAnswersSince;
        private int _answerRound;
        private DraftSystem _drafts;
        private string _draftRoomLifetime;
        private bool _leaving;
        private readonly Dictionary<int, Dictionary<string, Dictionary<string, string[]>>> _lockedAnswers = new();
        private readonly List<LockedCategoryResult> _lockedReviewResults = new();
        private ScoringSystem _scoring = new();
        private int _reportedPublishFailureRound;
        [NonSerialized] private bool _initialized;
        private bool _sessionConnected;
        private int _shownRecoverySeconds;
        private int _shownRejoinSeconds;
        private bool _shownHostSilent;
        private readonly ChatTranscript _chat = new();
        // Request 15: this player's own actions, shown before the host confirms them.
        private readonly PendingActions _pending = new();
        private string _chatError;
        private uint _chatRequest;
        private string _sendingChatText;
        private string _rejectedChatText;
        private int _selectedHistoryRound;
        private HistoryRound _historyDetail;
        private bool _historyLoading;
        private string _historyError;
        private const string PROFILE_NAME_KEY = "Profile.Name";
        private const string PROFILE_FACE_KEY = "Profile.Face";
        private const string PROFILE_COLOR_KEY = "Profile.Color";
        private const string CHAT_LOST_MESSAGE = "Your message wasn't sent because the connection dropped. Send it again.";
        private PlayerProfile _localProfile;
        private bool _hasSavedProfile;
        private bool _profileSubmissionPending;

        private void Awake()
        {
            if (FrameRate != null) FrameRate.Apply();
            else Debug.LogWarning("BootstrapSystem has no FrameRateSettings; platform frame-rate defaults apply.", this);
            if (Session == null || Match == null || View == null || NetworkManager == null)
            {
                Debug.LogError("BootstrapSystem requires Session, Match, View and NetworkManager references.", this);
                enabled = false;
                return;
            }
            _recovery = new RecoverySystem(this);
            Session.ConfigureRecovery(_recovery);
            Session.Initialize(this, NetworkManager);
            Match.Initialize(this);
            _drafts = new DraftSystem(this);
            LoadProfile();
            View.Initialize(this);
            _initialized = true;
            Render();
        }

        #region UI commands
        public async void Host(string roomName, bool isPrivate, int maximumPlayers, LobbySettings settings)
        {
            if (!_initialized) return;
            if (maximumPlayers < 2 || maximumPlayers > 20)
            { OnSessionChanged(ConnectionStatus.Error, "Choose between 2 and 20 players.", string.Empty, false); return; }
            if (_status == ConnectionStatus.Connected || _status == ConnectionStatus.Connecting || _status == ConnectionStatus.Leaving) return;
            _isPrivate = isPrivate;
            _publishedStatus = null;
            _failedStatus = null;
            _publicationFailed = false;
            _recovery.Reset();
            Match.ConfigureRoom(maximumPlayers, settings);
            await Session.HostAsync(roomName, isPrivate, maximumPlayers);
        }
        public async void Join(string code) { if (_initialized) { _recovery.Reset(); await Session.JoinByCodeAsync(code); } }
        public async void JoinRoom(string roomId) { if (_initialized) { _recovery.Reset(); await Session.JoinPublicAsync(roomId); } }
        public async void RefreshRooms() { if (_initialized) await Session.RefreshPublicRoomsAsync(); }
        public async void Rejoin() { if (_initialized) { _recovery.Reset(); await Session.RejoinAsync(); } }
        public async void Leave()
        {
            if (!_initialized || _leaving) return;
            _leaving = true;
            try
            {
                // Request 16 A: a host leaves at once like anyone else; the Lobby elects a successor, which restores the
                // match in the background (Session stores a last checkpoint first). No waiting on a transfer here.
                if (CanSendIntent() && !_isHost) await Match.NotifyVoluntaryLeaveAsync();
                await Session.LeaveAsync();
            }
            finally { _leaving = false; }
        }
        public void SetReady(bool ready)
        {
            if (!CanSendIntent()) return;
            _matchError = null;
            _pending.Add(PendingActionKind.Ready, 0, null, null, ready, true, Time.realtimeSinceStartupAsDouble);
            Match.SetReady(ready);
            Render();
        }
        public void UpdateSettings(LobbySettings settings)
        {
            if (!CanSendIntent()) return;
            _settingsValidationMessage = null;
            Match.UpdateSettings(settings);
            Render();
        }
        public void StartMatch()
        {
            if (!CanSendIntent()) return;
            _matchError = null;
            Match.StartMatch();
            Render();
        }
        public void SetWritingDone(bool done)
        {
            if (!CanSendIntent()) return;
            _matchError = null;
            var round = _lobby.Round?.Number ?? 0;
            // Real time, not frame time: a slow or background frame must not inflate the measured confirmation delay.
            var now = Time.realtimeSinceStartupAsDouble;
            if (done)
            {
                // Shown at once; sent once the answers have saved (SendAcknowledgedDone).
                _drafts.RequestDone();
                if (_drafts.IsDoneRequested) _pending.Add(PendingActionKind.WritingDone, round, null, null, true, false, now);
            }
            else
            {
                _drafts.CancelDone();
                _pending.Add(PendingActionKind.WritingDone, round, null, null, false, true, now);
                Match.SetWritingDone(false);
            }
            ConfigureAnswers();
            Render();
        }
        // Request 16 A: typing goes on while the host changes or this player reconnects; the drafts send once back.
        public void EditAnswer(string categoryId, string text)
        {
            if (CanSendIntent() || IsHoldingRoom()) _drafts.Edit(categoryId, text, Time.unscaledTimeAsDouble);
        }
        public void RetryAnswer(string categoryId) { if (CanSendIntent()) _drafts.Retry(categoryId); }
        public void SendDraftChunk(DraftChunk chunk) { Match.SendDraftChunk(chunk); }
        public void SendAcknowledgedDone()
        {
            if (!CanSendIntent()) return;
            _pending.MarkSent(PendingActionKind.WritingDone, Time.realtimeSinceStartupAsDouble);
            Match.SetWritingDone(true);
        }
        public void OnDraftsChanged() { Render(); }
        private void Update()
        {
            if (!_initialized) return;
            if (_status != ConnectionStatus.Connected && _shownRecoverySeconds != Session.RecoverySecondsRemaining) Render();
            else if (_status != ConnectionStatus.Connected && _shownRejoinSeconds != ReadRejoinSeconds()) Render();
            else if (_shownHostSilent != (_status == ConnectionStatus.Connected && Session.IsHostSilent)) Render();
            SubmitPendingProfile();
            if (!CanSendIntent()) return;
            var round = _lobby.Round;
            var writingOpen = round == null || round.Number == 0 || Match.ServerTime >= round.WritingStartsAt;
            _drafts.SetWritingOpen(writingOpen);
            _drafts.Tick(Time.unscaledTimeAsDouble);
            ExpirePendingActions();
            View.RenderClock(Match.ServerTime);
        }
        public void SetEndVote(bool yes)
        {
            if (!CanSendIntent()) return;
            _matchError = null;
            _pending.Add(PendingActionKind.EndVote, _lobby.Round?.Number ?? 0, null, null, yes, true, Time.realtimeSinceStartupAsDouble);
            Match.SetEndVote(yes);
            Render();
        }
        public void SetInvalidVote(int round, string categoryId, string answerId, bool invalid)
        {
            if (!CanSendIntent()) return;
            _reviewError = null;
            _pending.Add(PendingActionKind.InvalidVote, round, categoryId, answerId, invalid, true, Time.realtimeSinceStartupAsDouble);
            Match.SetInvalidVote(round, categoryId, answerId, invalid);
            Render();
        }
        public void SetReviewDone(int round, string categoryId, bool done)
        {
            if (!CanSendIntent()) return;
            _reviewError = null;
            _pending.Add(PendingActionKind.ReviewDone, round, categoryId, null, done, true, Time.realtimeSinceStartupAsDouble);
            Match.SetReviewDone(round, categoryId, done);
            Render();
        }
        public void Kick(ulong clientId) { if (CanSendIntent()) Match.Kick(clientId); }
        public void KickAway(string playerKey) { if (CanSendIntent()) Match.KickAway(playerKey); }
        public void SendChat(string text)
        {
            if (!CanSendIntent() || _sendingChatText != null) return;
            _chatError = null;
            _rejectedChatText = null;
            _sendingChatText = text ?? string.Empty;
            Match.SendChat(_sendingChatText, ++_chatRequest);
            Render();
        }
        public void LoadEarlierChat(long beforeSequence)
        {
            if (!CanSendIntent()) return;
            _chatError = null;
            Match.LoadEarlierChat(beforeSequence);
            Render();
        }
        public void ClearChatFeedback()
        {
            _chatError = null;
            _rejectedChatText = null;
            Render();
        }
        public void LoadHistoryRound(int round)
        {
            if (!CanSendIntent()) return;
            _selectedHistoryRound = round;
            _historyDetail = null;
            _historyLoading = true;
            _historyError = null;
            Match.LoadHistoryRound(round);
            Render();
        }
        public void RetryPublication()
        {
            if (!_publicationFailed) return;
            _failedStatus = null;
            PublishRoomStatus();
        }
        public void SetProfile(PlayerProfile profile)
        {
            if (!_initialized) return;
            SaveProfile(PlayerProfileRules.Sanitize(profile));
            // Outside a connected room this stays pending until the local player is admitted.
            _profileSubmissionPending = true;
            SubmitPendingProfile();
            Render();
        }
        private bool CanSendIntent() { return _initialized && _status == ConnectionStatus.Connected; }
        private bool IsHoldingRoom()
        {
            return _initialized && (_status == ConnectionStatus.WaitingForHost || _status == ConnectionStatus.TransferringHost ||
                _status == ConnectionStatus.Admitting || _status == ConnectionStatus.Reconnecting);
        }
        #endregion

        #region Client-first actions
        // A Done waiting for its saves rolls back when the saves fail; a sent action rolls back when unconfirmed.
        private void ExpirePendingActions()
        {
            if (_pending.Count == 0) return;
            var results = _pending.Reconcile(_lobby, NetworkManager.LocalClientId, Time.realtimeSinceStartupAsDouble);
            if (_pending.Has(PendingActionKind.WritingDone) && !_drafts.IsDoneRequested)
                results.AddRange(_pending.Reject(action => action.Kind == PendingActionKind.WritingDone && !action.Sent, null));
            if (results.Count == 0) return;
            ReportPendingResults(results);
            ConfigureAnswers();
            Render();
        }

        private void ReportPendingResults(List<PendingActionResult> results)
        {
            foreach (var result in results)
            {
                var action = result.Action;
                if (result.Confirmed)
                {
                    Debug.Log($"[ClientFirst] {action.Kind}={action.Value} shown at click, host confirmed after " +
                        $"{result.DelaySeconds * 1000:0} ms (round {action.Round}).");
                    continue;
                }
                if (result.RollbackReason == null) continue;
                Debug.Log($"[ClientFirst] {action.Kind}={action.Value} rolled back: {result.RollbackReason}");
                if (action.Kind == PendingActionKind.ReviewDone || action.Kind == PendingActionKind.InvalidVote)
                    _reviewError = result.RollbackReason;
                else _matchError = result.RollbackReason;
            }
        }
        #endregion

        #region Local profile
        private void LoadProfile()
        {
            _hasSavedProfile = PlayerPrefs.HasKey(PROFILE_NAME_KEY);
            var saved = new PlayerProfile
            {
                Name = PlayerPrefs.GetString(PROFILE_NAME_KEY, PlayerProfileRules.DEFAULT_NAME),
                Face = PlayerPrefs.GetString(PROFILE_FACE_KEY, PlayerProfileRules.DEFAULT_FACE),
                Color = PlayerPrefs.GetInt(PROFILE_COLOR_KEY, 0)
            };
            _localProfile = PlayerProfileRules.Sanitize(saved);
        }

        private void SaveProfile(PlayerProfile profile)
        {
            _localProfile = profile;
            _hasSavedProfile = true;
            PlayerPrefs.SetString(PROFILE_NAME_KEY, profile.Name);
            PlayerPrefs.SetString(PROFILE_FACE_KEY, profile.Face);
            PlayerPrefs.SetInt(PROFILE_COLOR_KEY, profile.Color);
            PlayerPrefs.Save();
        }

        private void SubmitPendingProfile()
        {
            // Also sent while Admitting: the server holds it and applies it at admission, so the first roster
            // snapshot already shows the saved name instead of "Player" (QA Low 2).
            var canSend = CanSendIntent() || _initialized && _status == ConnectionStatus.Admitting &&
                NetworkManager.IsConnectedClient;
            if (!_profileSubmissionPending || !canSend || !Match.IsSpawned) return;
            _profileSubmissionPending = false;
            Match.SubmitProfile(_localProfile);
        }
        #endregion

        #region Child reports
        public void OnSessionChanged(ConnectionStatus status, string message, string joinCode, bool isHost)
        {
            if (status == ConnectionStatus.Connected)
            {
                if (_status == ConnectionStatus.TransferringHost)
                {
                    _status = ConnectionStatus.Connected;
                    _sessionConnected = true;
                    _profileSubmissionPending = true;
                }
                _message = message;
                Render();
                return;
            }
            _sessionConnected = status == ConnectionStatus.Admitting;
            _status = status;
            _message = message;
            _settingsValidationMessage = null;
            _matchError = null;
            _reviewError = null;
            _joinCode = joinCode;
            _isHost = isHost && NetworkManager.IsServer && NetworkManager.IsConnectedClient;
            if (status == ConnectionStatus.Admitting)
            {
                _isPrivate = Session.IsPrivate;
                var attempt = Session.CurrentAttempt;
                if (attempt != null && !attempt.IsFinished && !attempt.LobbyStartedAt.HasValue)
                {
                    attempt.LobbyStartedAt = attempt.ElapsedMs;
                    attempt.Record("lobby_admission", "started");
                    if (!_isHost)
                    {
                        attempt.IdentityStartedAt = attempt.ElapsedMs;
                        attempt.Record("identity_verification", "requested", detail: " source=bootstrap");
                    }
                }
                if (Session.IsMigrating)
                {
                    Match.SetMinimumAuthorityEpoch(_lastAuthorityEpoch + 1);
                    _lobby = new LobbySnapshot();
                }
                Match.AdmitHost();
                Match.BeginIdentityVerification();
                _profileSubmissionPending = true;
                CompleteLobbyConnection();
                PublishRoomStatus();
            }
            else if (status == ConnectionStatus.WaitingForHost || status == ConnectionStatus.TransferringHost)
            {
                _drafts.Suspend();
                MarkChatSendLost();
            }
            else
            {
                // A message in flight when the connection drops gets no reply; keep it so the player can resend it (M20).
                // A return passes through Reconnecting and then Connecting; Entry and Disconnected clear it first, so
                // a fresh join never inherits one.
                string lostChat = null;
                string lostChatError = null;
                var returning = status == ConnectionStatus.Reconnecting || status == ConnectionStatus.Connecting;
                if (returning && _sendingChatText != null)
                {
                    lostChat = _sendingChatText;
                    lostChatError = CHAT_LOST_MESSAGE;
                }
                else if (returning && _rejectedChatText != null)
                {
                    lostChat = _rejectedChatText;
                    lostChatError = _chatError;
                }
                if (status == ConnectionStatus.Connecting || status == ConnectionStatus.Entry)
                {
                    _transferSourceEpoch = 0;
                    _lastAuthorityEpoch = 1;
                    _recoveryAnchor = default;
                    Match.SetMinimumAuthorityEpoch(1);
                }
                _lobby = new LobbySnapshot();
                _editableSettings = null;
                _chat.Clear();
                _chatError = null;
                _sendingChatText = null;
                _rejectedChatText = null;
                ClearHistory();
                _answers = null; _answerRound = 0; _lockedAnswers.Clear(); _lockedReviewResults.Clear();
                _scoring = new ScoringSystem();
                if (status == ConnectionStatus.Reconnecting)
                    _drafts.Suspend();
                else
                    ResetLocalDrafts();
                _publishedStatus = null;
                _failedStatus = null;
                _publicationFailed = false;
                if (lostChat != null)
                {
                    _rejectedChatText = lostChat;
                    _chatError = lostChatError;
                }
            }
            Render();
        }

        private void MarkChatSendLost()
        {
            if (_sendingChatText == null) return;
            _rejectedChatText = _sendingChatText;
            _sendingChatText = null;
            _chatError = CHAT_LOST_MESSAGE;
        }

        public void OnPublicRoomsChanged(RoomSummary[] rooms, bool loading, string error)
        {
            _rooms = rooms;
            _roomsLoading = loading;
            _roomsRefreshFailed = !string.IsNullOrEmpty(error);
            if (!loading && !_roomsRefreshFailed) _roomsLoaded = true;
            Render();
        }

        public void OnRoomStatusPublished(string error)
        {
            _publicationFailed = !string.IsNullOrEmpty(error);
            Render();
        }

        // Called again by Match until review opens (QA M6), so every step here must be repeatable.
        public void OnWritingLocked(int round)
        {
            if (!NetworkManager.IsServer) return;
            if (!_lockedAnswers.ContainsKey(round))
            {
                var hasAnswers = _answers != null && _answerRound == round;
                if (!hasAnswers && !ShouldStartReviewWithoutAnswers(round)) return;
                var locked = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
                if (hasAnswers)
                {
                    _answers.Lock();
                    locked = _answers.CopyLockedAnswers();
                }
                _lockedAnswers.Add(round, locked);
            }
            Match.StartReview(round, CopyLockedAnswers(round));
        }

        // Without a stored answer set the round would wait in WritingLocked for good. After a short grace
        // the review opens with no answers instead, so the match can continue.
        private bool ShouldStartReviewWithoutAnswers(int round)
        {
            var now = Match.ServerTime;
            if (_missingAnswersRound != round)
            {
                _missingAnswersRound = round;
                _missingAnswersSince = now;
                Debug.LogWarning("Writing locked for round " + round + " but no answers are stored for it. Retrying.", this);
                return false;
            }
            if (now - _missingAnswersSince < MISSING_ANSWERS_GRACE_SECONDS) return false;
            Debug.LogWarning("Starting review for round " + round + " without answers.", this);
            return true;
        }

        public void OnCategoryReviewLocked(LockedCategoryResult result)
        {
            if (!NetworkManager.IsServer || result == null) return;
            // Retained before publishing so a retry, also by a successor host, still has the locked input.
            if (!_lockedReviewResults.Exists(retained => retained.Round == result.Round && retained.CategoryId == result.CategoryId))
                _lockedReviewResults.Add(result);
            _reportedPublishFailureRound = 0;
            TryPublishLockedCategory(result);
        }

        public void OnReviewComplete(int round)
        {
            if (!NetworkManager.IsServer) return;
            foreach (var locked in _lockedReviewResults)
                if (locked.Round == round && !_scoring.IsCategoryCommitted(round, locked.CategoryId))
                    TryPublishLockedCategory(locked);
            if (!Match.MarkRoundResultPublished(round, _scoring.GetStandings(round)))
                ReportPublishFailure(round, "Round standings could not be published.");
        }

        private bool TryPublishLockedCategory(LockedCategoryResult locked)
        {
            var participants = Match.GetRoundParticipantIdentities();
            var score = _scoring.ScoreLockedCategory(locked, participants.Values);
            if (!Match.HasPublishedCategory(locked.Round, locked.CategoryId) && !Match.PublishCategoryScore(score, locked))
            {
                ReportPublishFailure(locked.Round, "Locked category score could not be published.");
                return false;
            }
            _scoring.CommitCategory(score);
            return true;
        }

        // Publication is retried every second; report a failing round only once.
        private void ReportPublishFailure(int round, string message)
        {
            if (_reportedPublishFailureRound == round) return;
            _reportedPublishFailureRound = round;
            Debug.LogWarning(message, this);
        }

        // Server-only handoff returns a copy and is never part of a public/owner RPC.
        public Dictionary<string, Dictionary<string, string[]>> CopyLockedAnswers(int round)
        {
            if (!NetworkManager.IsServer || !_lockedAnswers.TryGetValue(round, out var retained)) return null;
            var copy = new Dictionary<string, Dictionary<string, string[]>>(StringComparer.Ordinal);
            foreach (var player in retained)
            {
                var categories = new Dictionary<string, string[]>(StringComparer.Ordinal);
                foreach (var category in player.Value) categories.Add(category.Key, (string[])category.Value.Clone());
                copy.Add(player.Key, categories);
            }
            return copy;
        }

        public void OnDraftReceived(ulong sender, DraftChunk chunk)
        {
            if (!NetworkManager.IsServer) return;
            var canEdit = Match.TryGetEditingIdentity(sender, out var identity);
            var ack = _answers == null
                ? new DraftAcknowledgement { Round = chunk.Round, CategoryId = chunk.CategoryId, Version = chunk.Version, Error = "No writing round is open." }
                : _answers.Receive(identity, chunk, canEdit, Match.ServerTime);
            if (!canEdit && _answers != null && Match.IsWritingPending) ack.Error = AnswerParser.WRITING_NOT_STARTED;
            Match.AcknowledgeDraft(sender, ack);
        }

        public void OnPlayerDeparted(string identity) { _answers?.ClearPendingDrafts(identity); }

        public void OnDraftAcknowledged(DraftAcknowledgement acknowledgement)
        {
            if (_status == ConnectionStatus.Connected) RecordRecoveryAnchor(_lastAuthorityEpoch);
            _drafts?.Acknowledge(acknowledgement);
        }

        private void ResetLocalDrafts()
        {
            _drafts?.Configure(0, null, Array.Empty<string>(), false, false);
            _draftRoomLifetime = null;
        }

        private void ConfigureAnswers()
        {
            if (string.IsNullOrEmpty(_lobby.RoomLifetime)) return;
            if (_draftRoomLifetime != _lobby.RoomLifetime)
            {
                ResetLocalDrafts();
                _draftRoomLifetime = _lobby.RoomLifetime;
            }
            var round = _lobby.Round;
            var categories = new List<string>();
            if (_lobby.Settings?.Categories != null)
                foreach (var category in _lobby.Settings.Categories) categories.Add(category.Id);
            var number = round?.Number ?? 0;
            if (NetworkManager.IsServer && number > 0 && _answerRound != number)
            {
                _answers = new AnswerSystem(number, round.Letter, categories);
                _answerRound = number;
            }
            // Client-first: an un-Done this player just pressed lets it type at once. A Done it just pressed does not
            // stop the drafts here: they must still save before the Done is sent (the UI already locks the fields).
            var shown = _pending.Apply(_lobby, NetworkManager.LocalClientId);
            var canEdit = CanLocalPlayerEdit(_lobby) || CanLocalPlayerEdit(shown);
            _drafts?.Configure(number, round?.Letter, categories, canEdit, round?.Stage == WritingStage.Locked);
        }

        private bool CanLocalPlayerEdit(LobbySnapshot lobby)
        {
            if (lobby.Round == null || lobby.Phase != MatchPhase.Ongoing) return false;
            foreach (var participant in lobby.Round.Participants)
                if (participant.ClientId == NetworkManager.LocalClientId) return !participant.Done && !participant.IsWritingLocked;
            return false;
        }

        public void OnMatchChanged(LobbySnapshot snapshot, LobbySettings editableSettings = null)
        {
            if (string.IsNullOrEmpty(snapshot.RoomLifetime) &&
                (_status == ConnectionStatus.WaitingForHost || _status == ConnectionStatus.TransferringHost)) return;
            if (!string.IsNullOrEmpty(snapshot.RoomLifetime))
            {
                _lastAuthorityEpoch = snapshot.AuthorityEpoch;
                RecordRecoveryAnchor(snapshot.AuthorityEpoch);
            }
            if (_lobby.RoomLifetime != snapshot.RoomLifetime)
            {
                _pending.Clear();
                _chat.Clear();
                // QA R3: losing the connection despawns Match, whose empty snapshot arrives here before the session
                // reports the drop. That is not a new room: the message in flight got no reply, so keep it to resend.
                // Returning to the same room after a drop starts from an empty lifetime: keep an unsent message.
                if (string.IsNullOrEmpty(snapshot.RoomLifetime)) MarkChatSendLost();
                else if (!string.IsNullOrEmpty(_lobby.RoomLifetime))
                {
                    _chatError = null;
                    _sendingChatText = null;
                    _rejectedChatText = null;
                }
                ClearHistory();
            }
            else if (_lobby.ChatProjectionRevision != snapshot.ChatProjectionRevision)
                _chat.Clear();

            if (_lobby.Phase != snapshot.Phase || _lobby.RoomLifetime != snapshot.RoomLifetime)
            {
                _settingsValidationMessage = null;
                _matchError = null;
            }
            if (_lobby.Review?.Round != snapshot.Review?.Round || _lobby.Review?.CategoryId != snapshot.Review?.CategoryId)
                _reviewError = null;
            _lobby = snapshot;
            _editableSettings = editableSettings;
            ReportPendingResults(_pending.Reconcile(_lobby, NetworkManager.LocalClientId, Time.realtimeSinceStartupAsDouble));
            // Request 14: nothing is held once the match is over, so no Rejoin is offered for it.
            if (!string.IsNullOrEmpty(snapshot.RoomLifetime)) Session.SetRejoinAllowed(snapshot.Phase != MatchPhase.FinalStandings);
            ConfigureAnswers();
            CompleteLobbyConnection();
            if (_status == ConnectionStatus.Connected) PublishRoomStatus();
            Render();
        }

        public void OnLobbySnapshotReceived()
        {
            var attempt = Session.CurrentAttempt;
            if (attempt == null || attempt.IsFinished || attempt.SnapshotReceived) return;
            attempt.SnapshotReceived = true;
            attempt.Record("lobby_snapshot", "received", attempt.LobbyStartedAt);
        }

        public void OnChatReceived(ChatMessage[] messages)
        {
            _chat.Merge(messages);
            Render();
        }

        public void OnChatError(string message)
        {
            _chatError = message;
            Render();
        }

        public void OnChatSendCompleted(uint request, string error)
        {
            if (request != _chatRequest || _sendingChatText == null) return;
            _chatError = string.IsNullOrEmpty(error) ? null : error;
            _rejectedChatText = _chatError == null ? null : _sendingChatText;
            _sendingChatText = null;
            Render();
        }

        public void OnReviewRejected(int round, string categoryId, string message)
        {
            ReportPendingResults(_pending.Reject(action => action.Round == round && action.CategoryId == categoryId &&
                (action.Kind == PendingActionKind.ReviewDone || action.Kind == PendingActionKind.InvalidVote), message));
            var review = _lobby.Review;
            if (review == null || review.Round != round || review.CategoryId != categoryId) return;
            _reviewError = message;
            Render();
        }

        public void OnHistoryRoundReceived(int round, HistoryRound detail, string error)
        {
            if (round != _selectedHistoryRound || !_historyLoading) return;
            _historyDetail = detail;
            _historyLoading = false;
            _historyError = error;
            Render();
        }

        private void ClearHistory()
        {
            _selectedHistoryRound = 0;
            _historyDetail = null;
            _historyLoading = false;
            _historyError = null;
        }

        private void CompleteLobbyConnection()
        {
            if (!_sessionConnected || !NetworkManager.IsConnectedClient || !Match.IsSpawned) return;
            foreach (var player in _lobby.Players)
            {
                if (player.ClientId != NetworkManager.LocalClientId) continue;
                if (_status != ConnectionStatus.Connected)
                {
                    if (!Session.ConfirmAdmission()) return;
                    _status = ConnectionStatus.Connected;
                    // Sent from Update: admission can be reported from inside the server's own publication.
                    _profileSubmissionPending = true;
                    _roomsRefreshFailed = false;
                    _message = "Connected.";
                    var attempt = Session.CurrentAttempt;
                    if (attempt != null && !attempt.IsFinished)
                    {
                        if (attempt.IdentityStartedAt.HasValue)
                            attempt.Record("identity_verification", "confirmed_by_admission", attempt.IdentityStartedAt);
                        attempt.Record("lobby_admission", "completed", attempt.LobbyStartedAt);
                        attempt.Finish("connected");
                    }
                }
                return;
            }
        }

        public void OnMatchError(string message)
        {
            ReportPendingResults(_pending.Reject(action => action.Kind == PendingActionKind.Ready ||
                action.Kind == PendingActionKind.WritingDone || action.Kind == PendingActionKind.EndVote, message));
            if (_status == ConnectionStatus.Connected) _matchError = message;
            else _message = message;
            Render();
        }
        public void OnSettingsRejected(string message)
        {
            _settingsValidationMessage = message;
            Render();
        }
        public void OnSettingsAccepted()
        {
            _settingsValidationMessage = null;
            Render();
        }
        public bool TryGetPlayerIdentity(ulong clientId, out string identity)
        {
            return Session.TryGetVerifiedIdentity(clientId, out identity);
        }

        public async void OnIdentityChallenge(string challenge)
        {
            var attempt = Session.CurrentAttempt;
            var startedAt = attempt?.ElapsedMs;
            var generation = Session.RoomGeneration;
            attempt?.Record("identity_proof_write", "started");
            try
            {
                var identity = await Session.WriteIdentityProofAsync(challenge);
                if (this == null || generation != Session.RoomGeneration) return;
                attempt?.Record("identity_proof_write", "completed", startedAt);
                Match.SubmitIdentityProof(identity);
            }
            catch (Exception exception)
            {
                attempt?.Record("identity_proof_write", "failed", startedAt, ConnectionAttempt.ExceptionDetail(exception));
                if (this != null && generation == Session.RoomGeneration && _status == ConnectionStatus.Admitting)
                    OnMatchError("Room identity verification failed: " + exception.Message);
            }
        }

        public async void OnIdentityProof(ulong clientId, string identity, string challenge)
        {
            var attempt = Session.CurrentAttempt;
            var startedAt = attempt?.ElapsedMs;
            attempt?.Record("peer_identity_verification", "started");
            var accepted = false;
            ulong? previousClientId = null;
            var error = Session.IsIdentityBanned(identity) ? RemovalMessage.BANNED :
                Session.WasRefusedForCapacity(identity) ? RoomCapacity.FULL_REASON :
                "Something went wrong joining. Please leave and join again.";
            try
            {
                accepted = await Session.VerifyIdentityAsync(clientId, identity, challenge);
                if (accepted && Match.IsIdentityChallengeCurrent(clientId, challenge))
                {
                    previousClientId = Session.FindVerifiedConnection(identity);
                    if (previousClientId.HasValue && await Match.IsConnectionResponsiveAsync(previousClientId.Value))
                    {
                        accepted = false;
                        error = "You're already in this room on another device.";
                    }
                }
                if (!Match.IsIdentityChallengeCurrent(clientId, challenge))
                {
                    attempt?.Record("peer_identity_verification", "stale", startedAt);
                    return;
                }
                accepted = accepted && Session.CommitVerifiedIdentity(clientId, identity, previousClientId);
                attempt?.Record("peer_identity_verification", accepted ? "accepted" : "rejected", startedAt,
                    detail: accepted && previousClientId.HasValue ? " replacedPreviousConnection=true" : string.Empty);
            }
            catch (Exception exception)
            {
                attempt?.Record("peer_identity_verification", "failed", startedAt, ConnectionAttempt.ExceptionDetail(exception));
                error = "Room identity verification failed: " + exception.Message;
            }
            Match.CompleteIdentityVerification(clientId, challenge, accepted, error, previousClientId);
        }

        public void OnIdentityVerificationTimedOut(bool challengeIssued)
        {
            Session.CurrentAttempt?.Record("peer_identity_verification", "timed_out", detail:
                challengeIssued ? " source=challenge_deadline" : " source=admission_deadline");
        }

        public void OnPeerAdmission(ulong clientId, bool admitted)
        {
            Session.CurrentAttempt?.Record("peer_admission", admitted ? "completed" : "rejected");
            // Store the room with this player in it at once, so an early host crash still has a checkpoint (T1).
            if (admitted) Session.RequestCheckpointUpload();
        }

        public void OnRemovalReason(string reason) { Session.SetRemovalReason(reason); OnMatchError(reason); }
        public void OnKickNotice(bool pending) { Session.SetKickNotice(pending); }
        public void OnHeldSeatsChanged(string[] identities) { Session.UpdateHeldSeats(identities); }

        public bool IsRoomMember(string serviceIdentity) => Session.IsSessionMember(serviceIdentity);

        // Kicks a player who dropped and has not returned (QA Low 9). While they are still a room-service member
        // they are removed there, which commits the ban; once they have left the service, the ban alone is the kick.
        public async void OnAwayKickRequested(string serviceIdentity, string identity)
        {
            var generation = Session.RoomGeneration;
            var removed = false;
            if (Session.IsSessionMember(serviceIdentity))
            {
                removed = await Session.RemovePlayerAsync(serviceIdentity);
                if (generation != Session.RoomGeneration) return;
                if (!removed && Session.IsSessionMember(serviceIdentity))
                {
                    OnMatchError("Player removal failed. Retrying service removal...");
                    removed = await Session.RetryPendingRemovalAsync(serviceIdentity);
                    if (generation != Session.RoomGeneration) return;
                }
            }
            if (!removed && !Session.IsSessionMember(serviceIdentity)) removed = Session.BanIdentity(serviceIdentity);
            Match.CompleteAwayKick(identity, removed);
            if (removed) ClearRemovalFailure();
            else OnMatchError("Couldn't remove that player. Tap them to try again.");
        }

        public async void OnKickRequested(ulong clientId, string identity, string reason)
        {
            var generation = Session.RoomGeneration;
            if (!Session.TryGetVerifiedIdentity(clientId, out var serviceIdentity))
            {
                Match.CompleteKick(clientId, identity, false);
                return;
            }
            // Request 14: the target hears of the kick first, so the room service's removal is not read as a drop.
            Match.SendKickNotice(clientId, true);
            var removed = await Session.RemovePlayerAsync(serviceIdentity);
            if (generation != Session.RoomGeneration) return;
            if (!removed)
            {
                OnMatchError("Player removal failed. Retrying service removal...");
                removed = await Session.RetryPendingRemovalAsync(serviceIdentity);
                if (generation != Session.RoomGeneration) return;
            }
            if (!removed) Match.SendKickNotice(clientId, false);
            if (removed && NetworkManager.IsServer && NetworkManager.ConnectedClients.ContainsKey(clientId))
            {
                Match.SendRemovalReason(clientId, reason);
                NetworkManager.DisconnectClient(clientId, reason);
            }
            Match.CompleteKick(clientId, identity, removed);
            if (removed) ClearRemovalFailure();
            else OnMatchError("Couldn't remove that player. Tap them to try again.");
        }

        // QA R8: a removal that succeeded on its automatic retry must not leave the earlier failure on screen.
        private void ClearRemovalFailure()
        {
            const string FAILURE_PREFIX = "Player removal failed";
            var changed = false;
            if (_matchError != null && _matchError.StartsWith(FAILURE_PREFIX, StringComparison.Ordinal)) { _matchError = null; changed = true; }
            if (_message != null && _message.StartsWith(FAILURE_PREFIX, StringComparison.Ordinal)) { _message = null; changed = true; }
            if (changed) Render();
        }
        #endregion

        #region Publication and presentation
        // Republishes whenever the listed status or round differs from the match, not only once (QA M7).
        private async void PublishRoomStatus()
        {
            if (!_isHost || _publicationBusy ||
                !RoomStatusPublication.TryDescribe(_lobby.Phase, _lobby.CurrentRound, out var status, out var round)) return;
            var key = RoomStatusPublication.Key(status, round);
            if (key == _publishedStatus || key == _failedStatus) return;
            _publicationBusy = true;
            _publicationFailed = false;
            var generation = Session.RoomGeneration;
            var publication = Session.PublishRoomStatusAsync(status, round);
            Render();
            try
            {
                var published = await publication;
                if (generation != Session.RoomGeneration) return;
                if (published) _publishedStatus = key;
                _failedStatus = published ? null : key;
                _publicationFailed = !published;
            }
            finally
            {
                _publicationBusy = false;
                Render();
            }
            // The match may have moved on while this request was in flight.
            if (generation == Session.RoomGeneration) PublishRoomStatus();
        }

        private void Render()
        {
            if (!_initialized) return;
            _shownRecoverySeconds = _status == ConnectionStatus.Connected ? 0 : Session.RecoverySecondsRemaining;
            _shownRejoinSeconds = ReadRejoinSeconds();
            _shownHostSilent = _status == ConnectionStatus.Connected && Session.IsHostSilent;
            Session.TryGetRejoinOffer(out var rejoinRoom, out _);
            var presentation = new BootstrapPresentation(_status, _message, _joinCode, _isHost,
                _isPrivate, Session.MaximumPlayers, _roomsLoading, _publicationFailed,
                _pending.Apply(_lobby, NetworkManager.LocalClientId), NetworkManager.LocalClientId, _rooms,
                _drafts?.Present(), Match.ServerTime, PresentChat(), _chatError, _selectedHistoryRound,
                _historyDetail, _historyLoading, _historyError, _editableSettings, _shownRecoverySeconds,
                Session.IsExpiredReturnCleaningUp, _roomsLoaded, _roomsRefreshFailed, _settingsValidationMessage,
                _matchError, _reviewError, _sendingChatText != null, _rejectedChatText, _localProfile, _hasSavedProfile,
                rejoinRoom, _shownRejoinSeconds, _shownHostSilent);
            View.Render(presentation);
        }

        // Request 15: a chat message being sent shows in the list at once, under this player's name.
        private ChatMessage[] PresentChat()
        {
            var messages = _chat.Messages;
            if (_sendingChatText == null || _status != ConnectionStatus.Connected) return messages;
            var shown = new ChatMessage[messages.Length + 1];
            Array.Copy(messages, shown, messages.Length);
            shown[messages.Length] = new ChatMessage { Sequence = long.MaxValue, Author = _localProfile.Name,
                AuthorFace = _localProfile.Face, AuthorColor = _localProfile.Color, Text = _sendingChatText };
            return shown;
        }

        private int ReadRejoinSeconds()
        {
            if (_status == ConnectionStatus.Connected || !Session.TryGetRejoinOffer(out _, out var seconds)) return 0;
            return seconds;
        }
        #endregion
        #region Private recovery ownership
        public bool CanCaptureRecovery => NetworkManager != null && NetworkManager.IsServer &&
            Match.IsSpawned && Session.IsRecoveryHost && (!Session.IsMigrating || _status == ConnectionStatus.Connected);
        public bool IsStartingRecoveredAuthority => Session.IsStartingRecoveredAuthority;
        public void OnHostTransferStarting() { Session.WaitForHostTransfer(); }
        public void OnHostTransferCancelled() { Session.CancelHostTransferWait(); }
        public void OnRequestTransferReceipt() { Match.RequestTransferReceipt(); }
        public void OnTransferReceipt(long epoch)
        {
            if (_transferSourceEpoch > 0 && epoch > _transferSourceEpoch)
                Session.ConfirmTransferredAuthority();
        }
        public long ConfirmedRecoveryRevision => _recovery.ConfirmedRevision;
        public string RecoverySourceIdentity => Session.LocalPlayerIdentity;
        public string RecoveryRoomId => Session.RecoveryRoomId;
        public double RecoveryServerTime => Match.ServerTime;
        public bool RecoveryKeyUnavailable => _recovery.SealingKeyUnavailable;
        public bool IsRecoveryPlaceholder(byte[] bytes) => RecoverySystem.IsPlaceholder(bytes);
        public void OnRecoveryKeyReady(byte[] key) { _recovery.SetKey(key); }
        public byte[] RestoredRecoveryKey => _recovery.OpenedKey;

        // Clients only: the host's server-time estimate when its state arrived. Never moves to an older authority.
        private void RecordRecoveryAnchor(long authorityEpoch)
        {
            if (NetworkManager.IsServer || !NetworkManager.IsConnectedClient || authorityEpoch < 1 ||
                authorityEpoch < _recoveryAnchor.AuthorityEpoch) return;
            _recoveryAnchor = new RecoveryAnchor(authorityEpoch, Match.ServerTime);
        }
        public RecoverySystem Recovery => _recovery;

        public JObject CaptureRecoveryState()
        {
            if (!CanCaptureRecovery) throw new InvalidOperationException("Recovery capture requires the admitted authoritative host.");
            return RecoveryJson.Capture(new { RoomGeneration = Session.RoomGeneration,
                Match = Match.ExportRecovery(), AnswerRound = _answerRound, Answers = _answers?.ExportRecovery(),
                LockedAnswers = _lockedAnswers, LockedReviewResults = _lockedReviewResults,
                Scoring = _scoring.ExportRecovery(), KickBans = Session.CopyKickBans() });
        }

        public void OnRecoveryStorageLimit(int maximumBytes) { _recovery.MaximumPayloadBytes = maximumBytes; }
        public void OnRecoveryStorageReadback(byte[] bytes) { _recovery.ConfirmStored(bytes); }

        public bool OnRestoreAuthority(string previousHost, IReadOnlyList<byte[]> recoveryKeys)
        {
            if (!Match.IsSpawned || !Session.CanRestoreAuthority) return false;
            try { return ImportStagedRecovery(previousHost, recoveryKeys); }
            catch (Exception exception)
            {
                Debug.LogWarning("Could not import host checkpoint: " + exception.Message);
                return false;
            }
        }

        public bool OnResumeAuthority(string previousHost, bool allowMissingPlayers)
        {
            return Match.ResumeRecovery(previousHost, IsAwaitedMember, Session.IsIdentityBanned, allowMissingPlayers);
        }

        // A restored ban (also a kick that was still pending) is never waited for: that player can't be admitted.
        private bool IsAwaitedMember(string identity)
        {
            return Session.IsSessionMember(identity) && !Session.IsIdentityBanned(identity);
        }

        private bool ImportStagedRecovery(string previousHost, IReadOnlyList<byte[]> recoveryKeys)
        {
            if (!_recovery.TryCopyFreshStagedCheckpoint(recoveryKeys, _recoveryAnchor, out var checkpoint))
            {
                Debug.LogWarning("Host checkpoint rejected: " + _recovery.LastError, this);
                return false;
            }
            if (!string.IsNullOrEmpty(_recovery.LastWarning)) Debug.LogWarning(_recovery.LastWarning, this);
            if (checkpoint.SourceHostIdentity != previousHost || checkpoint.AuthorityEpoch < _lastAuthorityEpoch) return false;
            var newAuthorityEpoch = checkpoint.AuthorityEpoch + 1;
            var state = checkpoint.State;
            var answers = state["Answers"] is JObject answerState ? AnswerSystem.ImportRecovery(answerState) : null;
            var scoring = ScoringSystem.ImportRecovery(RecoveryJson.Read<JObject>(state, "Scoring"));
            var locked = RecoveryJson.Read<Dictionary<int, Dictionary<string, Dictionary<string, string[]>>>>(state, "LockedAnswers");
            var results = RecoveryJson.Read<List<LockedCategoryResult>>(state, "LockedReviewResults");
            var bans = RecoveryJson.Read<string[]>(state, "KickBans");
            var answerRound = RecoveryJson.Read<int>(state, "AnswerRound");
            if (!Session.RestoreKickBans(bans)) return false;
            Match.ImportRecovery(RecoveryJson.Read<JObject>(state, "Match"), previousHost, newAuthorityEpoch);
            _answers = answers;
            _answerRound = answerRound;
            _scoring = scoring;
            RecoveryJson.Replace(_lockedAnswers, locked);
            _lockedReviewResults.Clear();
            _lockedReviewResults.AddRange(results);
            return _recovery.AcceptSuccessorAuthority(newAuthorityEpoch);
        }
        #endregion
    }
}





