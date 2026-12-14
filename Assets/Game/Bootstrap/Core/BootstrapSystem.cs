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
    public sealed class BootstrapSystem : MonoBehaviour, IBootstrapHandler, ISessionHandler, IMatchHandler, IAnswersHandler
    {
        [SerializeField] private SessionSystem Session;
        [SerializeField] private MatchSystem Match;
        [SerializeField] private BootstrapView View;
        [SerializeField] private NetworkManager NetworkManager;
        private ConnectionStatus _status = ConnectionStatus.Entry;
        private string _message = "Create a room, browse public rooms, or enter a private code.";
        private string _settingsValidationMessage;
        private string _joinCode = string.Empty;
        private bool _isHost;
        private bool _isPrivate;
        private bool _roomsLoading;
        private bool _publicationFailed;
        private bool _publicationBusy;
        private bool _publishedOngoing;
        private LobbySnapshot _lobby = new();
        private LobbySettings _editableSettings;
        private RoomSummary[] _rooms = Array.Empty<RoomSummary>();
        private AnswerSystem _answers;
        private int _answerRound;
        private DraftSystem _drafts;
        private readonly Dictionary<int, Dictionary<string, Dictionary<string, string[]>>> _lockedAnswers = new();
        private readonly List<LockedCategoryResult> _lockedReviewResults = new();
        private ScoringSystem _scoring = new();
        [NonSerialized] private bool _initialized;
        private bool _sessionConnected;
        private readonly ChatTranscript _chat = new();
        private string _chatError;
        private int _selectedHistoryRound;
        private HistoryRound _historyDetail;
        private bool _historyLoading;
        private string _historyError;

        private void Awake()
        {
            if (Session == null || Match == null || View == null || NetworkManager == null)
            {
                Debug.LogError("BootstrapSystem requires Session, Match, View and NetworkManager references.", this);
                enabled = false;
                return;
            }
            Session.Initialize(this, NetworkManager);
            Match.Initialize(this);
            _drafts = new DraftSystem(this);
            View.Initialize(this);
            _initialized = true;
            Render();
        }

        #region UI commands
        public async void Host(string roomName, bool isPrivate, int maximumPlayers)
        {
            if (!_initialized) return;
            if (maximumPlayers < 2 || maximumPlayers > 20)
            { OnMatchError("Room capacity must be 2–20."); return; }
            if (_status == ConnectionStatus.Connected || _status == ConnectionStatus.Connecting || _status == ConnectionStatus.Leaving) return;
            _isPrivate = isPrivate;
            _publishedOngoing = false;
            _publicationFailed = false;
            Match.ConfigureRoom(maximumPlayers);
            await Session.HostAsync(roomName, isPrivate, maximumPlayers);
        }
        public async void Join(string code) { if (_initialized) await Session.JoinByCodeAsync(code); }
        public async void JoinRoom(string roomId) { if (_initialized) await Session.JoinPublicAsync(roomId); }
        public async void RefreshRooms() { if (_initialized) await Session.RefreshPublicRoomsAsync(); }
        public async void Leave() { if (_initialized) await Session.LeaveAsync(); }
        public void SetReady(bool ready) { if (CanSendIntent()) Match.SetReady(ready); }
        public void UpdateSettings(LobbySettings settings) { if (CanSendIntent()) Match.UpdateSettings(settings); }
        public void StartMatch() { if (CanSendIntent()) Match.StartMatch(); }
        public void SetWritingDone(bool done)
        {
            if (!CanSendIntent()) return;
            if (done) _drafts.RequestDone();
            else Match.SetWritingDone(false);
        }
        public void EditAnswer(string categoryId, string text) { if (CanSendIntent()) _drafts.Edit(categoryId, text, Time.unscaledTimeAsDouble); }
        public void RetryAnswer(string categoryId) { if (CanSendIntent()) _drafts.Retry(categoryId); }
        public void SendDraftChunk(DraftChunk chunk) { Match.SendDraftChunk(chunk); }
        public void SendAcknowledgedDone() { if (CanSendIntent()) Match.SetWritingDone(true); }
        public void OnDraftsChanged() { Render(); }
        private void Update()
        {
            if (!_initialized || !CanSendIntent()) return;
            _drafts.Tick(Time.unscaledTimeAsDouble);
            View.RenderClock(Match.ServerTime);
        }
        public void SetEndVote(bool yes) { if (CanSendIntent()) Match.SetEndVote(yes); }
        public void SetInvalidVote(int round, string categoryId, string answerId, bool invalid)
        { if (CanSendIntent()) Match.SetInvalidVote(round, categoryId, answerId, invalid); }
        public void SetReviewDone(int round, string categoryId, bool done)
        { if (CanSendIntent()) Match.SetReviewDone(round, categoryId, done); }
        public void Kick(ulong clientId) { if (CanSendIntent()) Match.Kick(clientId); }
        public void SendChat(string text)
        {
            if (!CanSendIntent()) return;
            _chatError = null;
            Match.SendChat(text);
            Render();
        }
        public void LoadEarlierChat(long beforeSequence)
        {
            if (!CanSendIntent()) return;
            _chatError = null;
            Match.LoadEarlierChat(beforeSequence);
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
        public void RetryPublication() { if (_publicationFailed) PublishOngoing(); }
        private bool CanSendIntent() { return _initialized && _status == ConnectionStatus.Connected; }
        #endregion

        #region Child reports
        public void OnSessionChanged(ConnectionStatus status, string message, string joinCode, bool isHost)
        {
            _sessionConnected = status == ConnectionStatus.Connected;
            _status = status;
            _message = message;
            _settingsValidationMessage = null;
            _joinCode = joinCode;
            _isHost = isHost && NetworkManager.IsServer && NetworkManager.IsConnectedClient;
            if (status == ConnectionStatus.Connected)
            {
                _isPrivate = Session.IsPrivate;
                _status = ConnectionStatus.Connecting;
                _message = "Verifying room identity and synchronizing lobby...";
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
                Match.AdmitHost();
                Match.BeginIdentityVerification();
                CompleteLobbyConnection();
                ExpireLobbyConnection(Session.RoomGeneration);
                if (_lobby.Phase != MatchPhase.Waiting && !_publishedOngoing) PublishOngoing();
            }
            else
            {
                _lobby = new LobbySnapshot();
                _editableSettings = null;
                _chat.Clear();
                _chatError = null;
                ClearHistory();
                _answers = null; _answerRound = 0; _lockedAnswers.Clear(); _lockedReviewResults.Clear();
                _scoring = new ScoringSystem();
                ConfigureAnswers();
                _publishedOngoing = false;
                _publicationFailed = false;
            }
            Render();
        }

        public void OnPublicRoomsChanged(RoomSummary[] rooms, bool loading, string error)
        {
            _rooms = rooms;
            _roomsLoading = loading;
            if (!string.IsNullOrEmpty(error))
            {
                _message = error;
                _settingsValidationMessage = null;
            }
            Render();
        }

        public void OnRoomStatusPublished(string error)
        {
            _settingsValidationMessage = null;
            _publicationFailed = !string.IsNullOrEmpty(error);
            if (_publicationFailed) _message = "The match started, but room listing publication failed: " + error + " Retry publication.";
            else _message = "Writing round started.";
            Render();
        }

        public void OnWritingLocked(int round)
        {
            if (!NetworkManager.IsServer || _answers == null || _answerRound != round || _lockedAnswers.ContainsKey(round)) return;
            _answers.Lock();
            _lockedAnswers.Add(round, _answers.CopyLockedAnswers());
            Match.StartReview(round, CopyLockedAnswers(round));
        }

        public void OnCategoryReviewLocked(LockedCategoryResult result)
        {
            if (!NetworkManager.IsServer || result == null) return;
            var participants = Match.GetRoundParticipantIdentities();
            var award = _scoring.AwardLockedCategory(result, participants.Values);
            if (!Match.PublishCategoryScore(award, result))
            { Debug.LogError("Locked category score could not be published.", this); return; }
            _lockedReviewResults.Add(result);
        }

        public void OnReviewComplete(int round)
        {
            if (!NetworkManager.IsServer) return;
            if (!Match.MarkRoundResultPublished(round, _scoring.GetStandings(round)))
                Debug.LogError("Round standings could not be published.", this);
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
            Match.AcknowledgeDraft(sender, ack);
        }

        public void OnDraftAcknowledged(DraftAcknowledgement acknowledgement) { _drafts?.Acknowledge(acknowledgement); }

        private void ConfigureAnswers()
        {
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
            var canEdit = false;
            if (round != null && _lobby.Phase == MatchPhase.Ongoing)
                foreach (var participant in round.Participants)
                    if (participant.ClientId == NetworkManager.LocalClientId) canEdit = !participant.Done;
            _drafts?.Configure(number, round?.Letter, categories, canEdit, _lobby.Phase == MatchPhase.WritingLocked);
        }

        public void OnMatchChanged(LobbySnapshot snapshot, LobbySettings editableSettings = null)
        {
            if (_lobby.RoomLifetime != snapshot.RoomLifetime)
            {
                _chat.Clear();
                _chatError = null;
                ClearHistory();
            }
            else if (_lobby.ChatProjectionRevision != snapshot.ChatProjectionRevision)
                _chat.Clear();

            _lobby = snapshot;
            _editableSettings = editableSettings;
            ConfigureAnswers();
            CompleteLobbyConnection();
            if (_status == ConnectionStatus.Connected && _lobby.Phase != MatchPhase.Waiting && !_publishedOngoing && !_publicationFailed)
                PublishOngoing();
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
                    _status = ConnectionStatus.Connected;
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

        private async void ExpireLobbyConnection(int generation)
        {
            await Task.Delay(30000);
            if (this == null || generation != Session.RoomGeneration || !_sessionConnected ||
                _status != ConnectionStatus.Connecting) return;
            var attempt = Session.CurrentAttempt;
            attempt?.Record("lobby_admission", "timed_out", attempt.LobbyStartedAt);
            attempt?.SetOutcome("timed_out");
            var leave = Session.LeaveAsync();
            var cleanupGeneration = Session.RoomGeneration;
            await leave;
            if (this == null || cleanupGeneration != Session.RoomGeneration ||
                _status != ConnectionStatus.Entry) return;
            OnMatchError("Lobby synchronization timed out. Please try joining again.");
        }

        public void OnMatchError(string message)
        {
            _settingsValidationMessage = null;
            _message = message;
            Render();
        }
        public void OnSettingsRejected(string message)
        {
            _settingsValidationMessage = message;
            _message = message;
            Render();
        }
        public void OnSettingsAccepted()
        {
            if (_settingsValidationMessage != null && _message == _settingsValidationMessage)
                _message = "Lobby settings updated.";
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
            attempt?.Record("identity_proof_write", "started");
            try
            {
                var identity = await Session.WriteIdentityProofAsync(challenge);
                attempt?.Record("identity_proof_write", "completed", startedAt);
                Match.SubmitIdentityProof(identity);
            }
            catch (Exception exception)
            {
                attempt?.Record("identity_proof_write", "failed", startedAt, ConnectionAttempt.ExceptionDetail(exception));
                OnMatchError("Room identity verification failed: " + exception.Message);
            }
        }

        public async void OnIdentityProof(ulong clientId, string identity, string challenge)
        {
            var attempt = Session.CurrentAttempt;
            var startedAt = attempt?.ElapsedMs;
            attempt?.Record("peer_identity_verification", "started");
            var accepted = false;
            var error = "Room identity could not be verified, or this identity is banned. Please leave and join again.";
            try
            {
                accepted = await Session.VerifyIdentityAsync(clientId, identity, challenge);
                if (!Match.IsIdentityChallengeCurrent(clientId, challenge))
                {
                    attempt?.Record("peer_identity_verification", "stale", startedAt);
                    return;
                }
                accepted = accepted && Session.CommitVerifiedIdentity(clientId, identity);
                attempt?.Record("peer_identity_verification", accepted ? "accepted" : "rejected", startedAt);
            }
            catch (Exception exception)
            {
                attempt?.Record("peer_identity_verification", "failed", startedAt, ConnectionAttempt.ExceptionDetail(exception));
                error = "Room identity verification failed: " + exception.Message;
            }
            Match.CompleteIdentityVerification(clientId, challenge, accepted, error);
        }

        public void OnIdentityVerificationTimedOut(bool challengeIssued)
        {
            Session.CurrentAttempt?.Record("peer_identity_verification", "timed_out", detail:
                challengeIssued ? " source=challenge_deadline" : " source=admission_deadline");
        }

        public void OnPeerAdmission(ulong clientId, bool admitted)
        {
            Session.CurrentAttempt?.Record("peer_admission", admitted ? "completed" : "rejected");
        }

        public void OnRemovalReason(string reason) { Session.SetRemovalReason(reason); OnMatchError(reason); }

        public async void OnKickRequested(ulong clientId, string identity, string reason)
        {
            var generation = Session.RoomGeneration;
            Match.SendRemovalReason(clientId, reason);
            var removed = await Session.RemovePlayerAsync(identity);
            if (generation != Session.RoomGeneration) return;
            if (NetworkManager.IsServer && NetworkManager.ConnectedClients.ContainsKey(clientId))
                NetworkManager.DisconnectClient(clientId, reason);
            Match.CompleteKick(clientId, true);
            if (removed) return;
            OnMatchError("Player disconnected and banned. Service cleanup failed; retrying twice automatically...");
            var cleanedUp = await Session.RetryPendingRemovalAsync(identity);
            if (generation != Session.RoomGeneration) return;
            if (cleanedUp) OnMatchError("Player disconnected and banned. Service cleanup completed after retry.");
            else OnMatchError("Player disconnected and banned. Service cleanup failed after three attempts; a stale service member may remain until the room closes.");
        }
        #endregion

        #region Publication and presentation
        private async void PublishOngoing()
        {
            if (!_isHost || _publicationBusy || _lobby.Phase == MatchPhase.Waiting) return;
            _publicationBusy = true;
            var published = await Session.PublishRoomStatusAsync(true, _lobby.CurrentRound);
            _publishedOngoing = published;
            _publicationFailed = !published;
            _publicationBusy = false;
            Render();
        }

        private void Render()
        {
            if (!_initialized) return;
            var presentation = new BootstrapPresentation(_status, _message, _joinCode, _isHost,
                _isPrivate, Session.MaximumPlayers, _roomsLoading, _publicationFailed, _lobby, NetworkManager.LocalClientId, _rooms,
                _drafts?.Present(), Match.ServerTime, _chat.Messages, _chatError, _selectedHistoryRound,
                _historyDetail, _historyLoading, _historyError, _editableSettings);
            View.Render(presentation);
        }
        #endregion
    }
}





