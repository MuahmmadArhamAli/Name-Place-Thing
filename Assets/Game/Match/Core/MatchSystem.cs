using NamePlaceThing.Answers;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using NamePlaceThing.Review;
using NamePlaceThing.Scoring;
using System.Text;
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Unity.Netcode;
using UnityEngine;

namespace NamePlaceThing.Match
{
    public sealed class MatchSystem : NetworkBehaviour
    {
        private const int MAX_SETTINGS_JSON_LENGTH = 20000;
        private readonly LobbyRules _rules = new();
        private ChatSystem _chat;
        private HistorySystem _history;
        private StringBuilder _historyBuffer;
        private HistoryRoundSummary _historySelection;
        private int _historyRequest;
        private double _historyDeadline;
        private const double HISTORY_TIMEOUT_SECONDS = 10;
        private IMatchHandler _handler;
        private LobbySnapshot _snapshot = new();
        private int _maximumPlayers = 2;
        private readonly HashSet<ulong> _pendingKicks = new();
        private readonly Dictionary<ulong, string> _admittedIdentities = new();
        private readonly Dictionary<ulong, string> _identityChallenges = new();
        private readonly HashSet<ulong> _verifyingIdentities = new();
        private int _networkGeneration;
        private bool _identityVerificationRequested;
        private RoundRules _roundRules;
        private int _notifiedLockedRound;
        private Dictionary<ulong, string> _roundParticipantIdentities = new();
        private readonly Dictionary<string, string> _publicScorerKeys = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _publicScorerLabels = new(StringComparer.Ordinal);
        private ReviewSystem _review;
        private bool _roundResultPublished;
        private const double SCOREBOARD_SECONDS = 15;

        public double ServerTime => NetworkManager == null ? 0 : NetworkManager.ServerTime.Time;

        public void Initialize(IMatchHandler handler) { _handler = handler; }
        public void ConfigureRoom(int maximumPlayers) { _maximumPlayers = maximumPlayers; }

        #region Network lifecycle
        public override void OnNetworkSpawn()
        {
            _networkGeneration++;
            if (IsServer)
            {
                _chat = new ChatSystem();
                _history = new HistorySystem();
                _snapshot = new LobbySnapshot
                {
                    RoomLifetime = Guid.NewGuid().ToString("N"),
                    Settings = _rules.CreateDefaults(_maximumPlayers)
                };
                _pendingKicks.Clear();
                _admittedIdentities.Clear();
                _roundRules = null;
                _review = null;
                _roundResultPublished = false;
                _roundParticipantIdentities.Clear();
                _publicScorerKeys.Clear();
                _publicScorerLabels.Clear();
                _notifiedLockedRound = 0;
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                var host = Unity.Netcode.NetworkManager.ServerClientId;
                if (AddPlayer(host)) PublishAdmission(host);
                else PublishState();
            }
            else if (_identityVerificationRequested)
            {
                RequestIdentityRpc();
            }
        }

        public override void OnNetworkDespawn()
        {
            _networkGeneration++;
            _identityVerificationRequested = false;
            _identityChallenges.Clear();
            _verifyingIdentities.Clear();
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            _pendingKicks.Clear();
            _admittedIdentities.Clear();
            _chat = null;
            _history = null;
            _historyBuffer = null;
            _snapshot = new LobbySnapshot();
            _roundRules = null;
            _review = null;
            _roundResultPublished = false;
            _roundParticipantIdentities.Clear();
            _publicScorerKeys.Clear();
            _publicScorerLabels.Clear();
            _handler?.OnMatchChanged(_snapshot);
        }

        private void OnClientConnected(ulong clientId)
        {
            if (clientId == Unity.Netcode.NetworkManager.ServerClientId)
            {
                if (AddPlayer(clientId)) PublishAdmission(clientId);
                return;
            }
            ExpireUnverifiedConnection(clientId, _networkGeneration);
        }

        private async void ExpireUnverifiedConnection(ulong clientId, int generation)
        {
            await Task.Delay(25000);
            if (generation != _networkGeneration || !IsSpawned || !IsServer || FindPlayer(clientId) != null) return;
            if (NetworkManager.ConnectedClients.ContainsKey(clientId))
            {
                _handler?.OnIdentityVerificationTimedOut(false);
                NetworkManager.DisconnectClient(clientId, "Room identity verification timed out. Please join again.");
            }
        }
        private void OnClientDisconnected(ulong clientId)
        {
            _identityChallenges.Remove(clientId);
            _verifyingIdentities.Remove(clientId);
            _pendingKicks.Remove(clientId);
            // NGO disconnect and successful kick completion can both report the same departure.
            if (!_admittedIdentities.Remove(clientId)) return;
            _chat?.Remove(clientId);
            var players = new List<LobbyPlayer>(_snapshot.Players);
            players.RemoveAll(player => player.ClientId == clientId);
            _snapshot.Players = players.ToArray();
            _roundRules?.RemoveParticipant(clientId, ServerTime);
            _review?.RemoveParticipant(clientId);
            SynchronizeRound();
            AdvanceReview(ServerTime);
            if (_snapshot.Phase == MatchPhase.Review) _snapshot.Review = SnapshotReview();
            PublishState();
        }

        public void AdmitHost()
        {
            if (!IsSpawned || !IsServer) return;
            var host = Unity.Netcode.NetworkManager.ServerClientId;
            if (AddPlayer(host)) PublishAdmission(host);
        }

        private bool AddPlayer(ulong clientId)
        {
            if (_admittedIdentities.ContainsKey(clientId) || _pendingKicks.Contains(clientId) ||
                _snapshot.Players.Length >= _maximumPlayers || _handler == null ||
                !_handler.TryGetPlayerIdentity(clientId, out var identity) || string.IsNullOrEmpty(identity)) return false;
            foreach (var admitted in _admittedIdentities.Values)
                if (string.Equals(admitted, identity, StringComparison.Ordinal)) return false;

            var isHost = clientId == Unity.Netcode.NetworkManager.ServerClientId;
            if (!_publicScorerKeys.TryGetValue(identity, out var playerKey))
            {
                playerKey = "scorer-" + (_publicScorerKeys.Count + 1);
                _publicScorerKeys.Add(identity, playerKey);
                _publicScorerLabels.Add(identity, isHost ? "Host" : "Player " + clientId);
            }
            var players = new List<LobbyPlayer>(_snapshot.Players);
            players.Add(new LobbyPlayer { ClientId = clientId, IsHost = isHost, PlayerKey = playerKey,
                DisplayName = _publicScorerLabels[identity] });
            _admittedIdentities.Add(clientId, identity);
            _snapshot.Players = players.ToArray();
            ClearReady();
            return true;
        }

        public bool TryGetAdmittedIdentity(ulong clientId, out string identity)
        {
            identity = null;
            if (!IsSpawned || !IsServer || _pendingKicks.Contains(clientId) ||
                !_admittedIdentities.TryGetValue(clientId, out var admitted) ||
                !_handler.TryGetPlayerIdentity(clientId, out var verified) || admitted != verified) return false;
            identity = admitted;
            return true;
        }
        #endregion

        #region Identity admission
        public void BeginIdentityVerification()
        {
            _identityVerificationRequested = true;
            if (IsSpawned && !IsServer) RequestIdentityRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestIdentityRpc(RpcParams rpcParams = default)
        {
            var clientId = rpcParams.Receive.SenderClientId;
            if (clientId == Unity.Netcode.NetworkManager.ServerClientId || FindPlayer(clientId) != null ||
                _identityChallenges.ContainsKey(clientId)) return;
            var bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            var challenge = Convert.ToBase64String(bytes);
            _identityChallenges.Add(clientId, challenge);
            ReceiveIdentityChallengeRpc(challenge, RpcTarget.Single(clientId, RpcTargetUse.Temp));
            ExpireIdentityChallenge(clientId, challenge, _networkGeneration);
        }

        private async void ExpireIdentityChallenge(ulong clientId, string challenge, int generation)
        {
            await Task.Delay(20000);
            if (generation != _networkGeneration || !IsSpawned || !IsServer) return;
            if (_identityChallenges.TryGetValue(clientId, out var pending) && pending == challenge)
            {
                _handler?.OnIdentityVerificationTimedOut(true);
                CompleteIdentityVerification(clientId, challenge, false, "Room identity verification timed out. Please join again.");
            }
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveIdentityChallengeRpc(string challenge, RpcParams rpcParams = default)
        {
            _handler?.OnIdentityChallenge(challenge);
        }

        public void SubmitIdentityProof(string identity)
        {
            if (IsSpawned && !IsServer) IdentityProofRpc(identity);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void IdentityProofRpc(string identity, RpcParams rpcParams = default)
        {
            var clientId = rpcParams.Receive.SenderClientId;
            if (!_identityChallenges.TryGetValue(clientId, out var challenge) || !_verifyingIdentities.Add(clientId)) return;
            _handler?.OnIdentityProof(clientId, identity, challenge);
        }

        public bool IsIdentityChallengeCurrent(ulong clientId, string challenge)
        {
            return IsSpawned && IsServer && NetworkManager.ConnectedClients.ContainsKey(clientId) &&
                _identityChallenges.TryGetValue(clientId, out var pending) && pending == challenge;
        }

        public void CompleteIdentityVerification(ulong clientId, string challenge, bool accepted, string error)
        {
            if (!IsIdentityChallengeCurrent(clientId, challenge)) return;
            _identityChallenges.Remove(clientId);
            _verifyingIdentities.Remove(clientId);
            if (accepted) AdvanceMatch(ServerTime);
            if (!accepted || !AddPlayer(clientId))
            {
                _handler?.OnPeerAdmission(clientId, false);
                if (accepted) error = "This room is full or your identity is already connected.";
                NetworkManager.DisconnectClient(clientId, error);
                return;
            }
            PublishAdmission(clientId);
            _handler?.OnPeerAdmission(clientId, true);
        }

        private void PublishAdmission(ulong clientId)
        {
            var start = _chat.Admit(clientId);
            var end = _chat.Count;
            PublishState();
            SendChatRange(start, end, new List<ulong> { clientId });
        }

        public void SendRemovalReason(ulong clientId, string reason)
        {
            if (IsSpawned && IsServer) ReceiveRemovalReasonRpc(reason, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveRemovalReasonRpc(string reason, RpcParams rpcParams = default)
        {
            _handler?.OnRemovalReason(reason);
        }
        #endregion

        #region Lobby commands
        public void SetReady(bool ready) { if (IsSpawned) SetReadyRpc(ready); }
        public void UpdateSettings(LobbySettings settings)
        {
            if (!IsSpawned) return;
            var json = JsonUtility.ToJson(settings);
            if (json.Length > MAX_SETTINGS_JSON_LENGTH) { _handler?.OnSettingsRejected("Settings payload is too large."); return; }
            UpdateSettingsRpc(json);
        }
        public void StartMatch() { if (IsSpawned) StartMatchRpc(); }
        public void Kick(ulong clientId) { if (IsSpawned) KickRpc(clientId); }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetReadyRpc(bool ready, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var player = FindPlayer(sender);
            if (_snapshot.Phase != MatchPhase.Waiting || player == null || _pendingKicks.Count > 0 ||
                !TryGetAdmittedIdentity(sender, out _))
            { Reject(sender, "Ready is only available in the waiting lobby."); return; }
            player.IsReady = ready;
            PublishState();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void UpdateSettingsRpc(string json, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateHost(sender, true, true)) return;
            if (json == null || json.Length > MAX_SETTINGS_JSON_LENGTH) { Reject(sender, "Settings payload is too large.", true); return; }
            LobbySettings proposed;
            try { proposed = JsonUtility.FromJson<LobbySettings>(json); }
            catch (Exception) { Reject(sender, "Settings could not be read.", true); return; }
            if (!_rules.TryValidate(proposed, _snapshot.Settings, out var accepted, out var error))
            { Reject(sender, error, true); return; }
            var maskingChanged = _snapshot.Settings.MaskVulgarWords != accepted.MaskVulgarWords;
            if (maskingChanged) _snapshot.ChatProjectionRevision = _snapshot.Revision + 1;
            _snapshot.Settings = accepted;
            ClearReady();
            PublishState();
            if (maskingChanged) RepublishChat();
            _handler?.OnSettingsAccepted();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void StartMatchRpc(RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateHost(sender, true)) return;
            if (!_rules.CanStart(_snapshot) || _pendingKicks.Count > 0)
            { Reject(sender, "At least two players must be present and everyone, including the host, must be Ready."); return; }
            var participants = AuthenticatedParticipants();
            if (participants.Count != _snapshot.Players.Length)
            { Reject(sender, "Every player must have a verified room identity before starting."); return; }
            // Freeze settings independently of the presentation object supplied to the owner.
            _snapshot.Settings = CopyCanonicalSettings();
            _roundRules = new RoundRules(_snapshot.Settings, count => UnityEngine.Random.Range(0, count));
            _review = null;
            _roundResultPublished = false;
            _notifiedLockedRound = 0;
            _roundRules.BeginNextRound(participants, ServerTime);
            _roundParticipantIdentities = participants;
            SynchronizeRound();
            PublishState();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void KickRpc(ulong clientId, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateHost(sender, false)) return;
            var target = FindPlayer(clientId);
            if (target == null || target.IsHost || !_pendingKicks.Add(clientId))
            { Reject(sender, "Choose a connected non-host player."); return; }
            if (!_handler.TryGetPlayerIdentity(clientId, out var identity))
            { _pendingKicks.Remove(clientId); Reject(sender, "The selected player's room identity is no longer verified. Refresh the roster and try again."); return; }
            PublishState();
            _handler.OnKickRequested(clientId, identity, "You were removed by the host and cannot rejoin this room.");
        }

        public void CompleteKick(ulong clientId, bool removed)
        {
            if (!IsServer) return;
            _pendingKicks.Remove(clientId);
            if (removed)
            {
                OnClientDisconnected(clientId);
                return;
            }
            PublishState();
            if (TryGetAdmittedIdentity(clientId, out _) && _chat.TryGetStart(clientId, out var start))
                SendChatRange(start, _chat.Count, new List<ulong> { clientId });
        }

        private bool ValidateHost(ulong sender, bool waitingOnly, bool settingsCommand = false)
        {
            if (sender != Unity.Netcode.NetworkManager.ServerClientId || !TryGetAdmittedIdentity(sender, out _))
            { Reject(sender, "Only the host can do that.", settingsCommand); return false; }
            if (waitingOnly && _snapshot.Phase != MatchPhase.Waiting)
            { Reject(sender, "Match settings are frozen after starting.", settingsCommand); return false; }
            return true;
        }
        private LobbyPlayer FindPlayer(ulong clientId)
        {
            foreach (var player in _snapshot.Players) if (player.ClientId == clientId) return player;
            return null;
        }
        private void ClearReady() { foreach (var player in _snapshot.Players) player.IsReady = false; }
        #endregion

        #region Chat
        public void SendChat(string text)
        {
            if (!IsSpawned) return;
            if (!ChatSystem.TryValidate(text, out var trimmed, out var error))
            {
                _handler?.OnChatError(error);
                return;
            }
            SendChatRpc(trimmed);
        }

        public void LoadEarlierChat(long beforeSequence)
        {
            if (IsSpawned) LoadEarlierChatRpc(beforeSequence);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SendChatRpc(string text, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var author = FindPlayer(sender);
            if (author == null || !TryGetAdmittedIdentity(sender, out var identity))
            {
                RejectChat(sender, "Chat requires a verified room identity.");
                return;
            }
            if (!_chat.TryAccept(identity, author.DisplayName, text, ServerTime, out var error))
            {
                RejectChat(sender, error);
                return;
            }

            var recipients = new List<ulong>(_snapshot.Players.Length);
            foreach (var player in _snapshot.Players)
                if (TryGetAdmittedIdentity(player.ClientId, out _)) recipients.Add(player.ClientId);
            SendChatRange(_chat.Count - 1, _chat.Count, recipients);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void LoadEarlierChatRpc(long beforeSequence, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!TryGetAdmittedIdentity(sender, out _) ||
                !_chat.TryLoadEarlier(sender, beforeSequence, out var start, out var end))
            {
                RejectChat(sender, "Earlier chat is unavailable. Use the current transcript to try again.");
                return;
            }
            SendChatRange(start, end, new List<ulong> { sender });
        }

        private void RepublishChat()
        {
            foreach (var player in _snapshot.Players)
            {
                var clientId = player.ClientId;
                if (!TryGetAdmittedIdentity(clientId, out _) || !_chat.TryGetStart(clientId, out var start)) continue;
                SendChatRange(start, _chat.Count, new List<ulong> { clientId });
            }
        }

        private string ProjectChatText(string text)
        {
            return _snapshot.Settings.MaskVulgarWords ? VulgarWordMask.Apply(text) : text;
        }

        private void SendChatRange(int start, int end, List<ulong> recipients)
        {
            var includeHost = recipients.Remove(Unity.Netcode.NetworkManager.ServerClientId);
            foreach (var json in _chat.SerializeChunks(_snapshot.RoomLifetime, start, end, ProjectChatText,
                         _snapshot.ChatProjectionRevision))
            {
                if (recipients.Count > 0) ReceiveChatRpc(json, RpcTarget.Group(recipients, RpcTargetUse.Temp));
                if (includeHost) ApplyChat(json);
            }
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveChatRpc(string json, RpcParams rpcParams = default)
        {
            if (IsSpawned && !IsServer) ApplyChat(json);
        }

        private void ApplyChat(string json)
        {
            var batch = JsonUtility.FromJson<ChatBatch>(json);
            if (batch != null && batch.RoomLifetime == _snapshot.RoomLifetime &&
                batch.ProjectionRevision == _snapshot.ChatProjectionRevision && batch.Messages != null)
                _handler?.OnChatReceived(batch.Messages);
        }

        private void RejectChat(ulong clientId, string message)
        {
            if (clientId == Unity.Netcode.NetworkManager.ServerClientId) _handler?.OnChatError(message);
            else if (NetworkManager.ConnectedClients.ContainsKey(clientId))
                ReceiveChatErrorRpc(message, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveChatErrorRpc(string message, RpcParams rpcParams = default)
        {
            if (IsSpawned && !IsServer) _handler?.OnChatError(message);
        }
        #endregion

        #region Completed-round history transport
        public void LoadHistoryRound(int round)
        {
            _historyBuffer = null;
            var selected = Array.Find(_snapshot.History, entry => entry.Round == round);
            if (!IsSpawned || selected.Round == 0)
            {
                _handler?.OnHistoryRoundReceived(round, null, "That round has not been published.");
                return;
            }

            if (IsServer)
            {
                var host = Unity.Netcode.NetworkManager.ServerClientId;
                var detail = TryGetAdmittedIdentity(host, out _)
                    ? _history.ReadRound(round, selected.PublishedRevision, ProjectHistoryText)
                    : null;
                _handler?.OnHistoryRoundReceived(round, detail, detail == null ? "Round history is unavailable." : null);
                return;
            }

            _historySelection = selected;
            _historyRequest++;
            _historyBuffer = new StringBuilder();
            RequestNextHistoryChunk();
        }

        private void RequestNextHistoryChunk()
        {
            _historyDeadline = Time.unscaledTimeAsDouble + HISTORY_TIMEOUT_SECONDS;
            RequestHistoryChunkRpc(_snapshot.RoomLifetime, _historySelection.Round,
                _historySelection.PublishedRevision, _historyRequest, _historyBuffer.Length);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestHistoryChunkRpc(string roomLifetime, int round, long revision, int request,
            int offset, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!TryGetAdmittedIdentity(sender, out _) || roomLifetime != _snapshot.RoomLifetime) return;
            if (!_history.TryReadChunk(round, revision, offset, ProjectHistoryText, out var chunk, out var complete))
                chunk = string.Empty;
            ReceiveHistoryChunkRpc(roomLifetime, round, revision, request, offset, chunk, complete,
                RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveHistoryChunkRpc(string roomLifetime, int round, long revision, int request,
            int offset, string chunk, bool complete, RpcParams rpcParams = default)
        {
            if (!IsSpawned || IsServer || _historyBuffer == null || roomLifetime != _snapshot.RoomLifetime ||
                round != _historySelection.Round || revision != _historySelection.PublishedRevision ||
                request != _historyRequest || offset != _historyBuffer.Length) return;

            if (!HistorySystem.FitsChunk(chunk))
            {
                FinishHistoryRequest(null, "Round history is unavailable. Try again.");
                return;
            }

            _historyBuffer.Append(chunk);
            if (!complete)
            {
                RequestNextHistoryChunk();
                return;
            }

            HistoryRound detail;
            try { detail = JsonUtility.FromJson<HistoryRound>(_historyBuffer.ToString()); }
            catch (ArgumentException) { detail = null; }
            if (detail == null || detail.Summary.Round != round || detail.Summary.PublishedRevision != revision)
                FinishHistoryRequest(null, "Round history could not be read. Try again.");
            else
                FinishHistoryRequest(detail, null);
        }

        private void FinishHistoryRequest(HistoryRound detail, string error)
        {
            _historyBuffer = null;
            _handler?.OnHistoryRoundReceived(_historySelection.Round, detail, error);
        }

        private string ProjectHistoryText(string text)
        {
            return _snapshot.Settings.MaskVulgarWords ? VulgarWordMask.Apply(text) : text;
        }
        #endregion

        #region Authoritative writing
        private void Update()
        {
            if (IsSpawned && IsServer) AdvanceMatch(ServerTime);
            if (_historyBuffer != null && Time.unscaledTimeAsDouble >= _historyDeadline)
                FinishHistoryRequest(null, "Round history timed out. Try again.");
        }

        private void AdvanceMatch(double now)
        {
            if (_roundRules == null) return;
            if (_snapshot.Phase == MatchPhase.Review) { AdvanceReview(now); return; }
            if (_snapshot.Phase == MatchPhase.RoundScoreboard)
            {
                if (now >= _snapshot.ScoreboardDeadline) BeginNextRound();
                return;
            }
            if (_snapshot.Phase == MatchPhase.FinalStandings) return;
            if (_roundRules.Advance(now))
            {
                SynchronizeRound();
                PublishState();
            }
        }

        public void SetWritingDone(bool done) { if (IsSpawned) SetWritingDoneRpc(_snapshot.CurrentRound, done); }
        public void SetEndVote(bool yes) { if (IsSpawned) SetEndVoteRpc(_snapshot.CurrentRound, yes); }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetWritingDoneRpc(int round, bool done, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateRoundSender(sender, round)) return;
            var accepted = _roundRules.SetDone(sender, done, ServerTime, out var error);
            SynchronizeRound();
            PublishState();
            if (!accepted) Reject(sender, error);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetEndVoteRpc(int round, bool yes, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateRoundSender(sender, round)) return;
            var accepted = _roundRules.SetEndVote(sender, yes, ServerTime, out var error);
            SynchronizeRound();
            PublishState();
            if (!accepted) Reject(sender, error);
        }

        public bool TryGetEditingIdentity(ulong clientId, out string identity)
        {
            identity = null;
            if (!TryGetWritingIdentity(clientId, out var participant)) return false;
            var now = ServerTime;
            var changed = _roundRules.Advance(now);
            var allowed = _roundRules.CanEdit(clientId, now);
            SynchronizeRound();
            if (changed) PublishState();
            if (allowed) identity = participant;
            return allowed;
        }

        #region Private answer transport
        public void SendDraftChunk(DraftChunk chunk)
        {
            if (!IsSpawned) return;
            var json = JsonUtility.ToJson(chunk);
            if (Encoding.UTF8.GetByteCount(json) > AnswerParser.MAX_MESSAGE_BYTES)
            {
                _handler?.OnDraftAcknowledged(new DraftAcknowledgement { Round = chunk.Round, CategoryId = chunk.CategoryId,
                    Version = chunk.Version, Error = "Draft message exceeds 4096 bytes." });
                return;
            }
            SaveDraftRpc(json);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SaveDraftRpc(string json, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!TryGetAdmittedIdentity(sender, out _)) return;
            if (json == null || Encoding.UTF8.GetByteCount(json) > AnswerParser.MAX_MESSAGE_BYTES)
            { Reject(sender, "Draft message exceeds 4096 bytes."); return; }
            DraftChunk chunk;
            try { chunk = JsonUtility.FromJson<DraftChunk>(json); }
            catch (Exception) { Reject(sender, "Draft message could not be read."); return; }
            if (chunk == null) { Reject(sender, "Missing draft message."); return; }
            // The owner resolves live writing eligibility immediately before accepting a version.
            _handler?.OnDraftReceived(sender, chunk);
        }

        public void AcknowledgeDraft(ulong clientId, DraftAcknowledgement acknowledgement)
        {
            if (!TryGetAdmittedIdentity(clientId, out _)) return;
            ReceiveDraftAcknowledgementRpc(JsonUtility.ToJson(acknowledgement), RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveDraftAcknowledgementRpc(string json, RpcParams rpcParams = default)
        { _handler?.OnDraftAcknowledged(JsonUtility.FromJson<DraftAcknowledgement>(json)); }
        #endregion

        // Milestone 4 calls this only after review has completed. Never exposed as an RPC.
        public bool PublishCategoryScore(CategoryScoreResult result, LockedCategoryResult locked)
        {
            if (!IsSpawned || !IsServer || result == null || locked == null || _snapshot.Phase != MatchPhase.Review ||
                result.Round != _snapshot.CurrentRound || _snapshot.Review == null ||
                result.CategoryId != _snapshot.Review.CategoryId || locked.Round != result.Round ||
                locked.CategoryId != result.CategoryId) return false;
            foreach (var prior in _snapshot.CompletedCategories)
                if (prior.CategoryId == result.CategoryId) return false;
            var completed = CategoryScoreSnapshot.Create(result, locked, _publicScorerKeys, _publicScorerLabels);
            if (completed == null) return false;
            var completedCategories = new List<CategoryScoreSnapshot>(_snapshot.CompletedCategories);
            completedCategories.Add(completed);
            _snapshot.CompletedCategories = completedCategories.ToArray();
            return true;
        }

        public bool MarkRoundResultPublished(int round, ScoreRow[] standings)
        {
            if (!IsSpawned || !IsServer || _snapshot.Phase != MatchPhase.ReviewComplete ||
                _snapshot.CurrentRound != round || _roundResultPublished || standings == null ||
                _snapshot.CompletedCategories.Length != _snapshot.Settings.Categories.Length) return false;
            var publicRows = new ScoreRowSnapshot[standings.Length];
            for (int i = 0; i < standings.Length; i++)
            {
                if (!_publicScorerKeys.TryGetValue(standings[i].Identity, out string key)) return false;
                publicRows[i] = new ScoreRowSnapshot { PlayerKey = key,
                    DisplayName = _publicScorerLabels[standings[i].Identity],
                    RoundPoints = standings[i].RoundPoints, TotalPoints = standings[i].TotalPoints,
                    Rank = standings[i].Rank };
            }
            var settings = _snapshot.Settings.Categories;
            var categories = new HistoryCategory[settings.Length];
            for (int index = 0; index < settings.Length; index++)
            {
                var category = settings[index];
                var result = Array.Find(_snapshot.CompletedCategories, completed => completed.CategoryId == category.Id);
                if (result == null) return false;
                categories[index] = new HistoryCategory { Label = category.Name, Result = result };
            }
            var summary = new HistoryRoundSummary
            {
                Round = round,
                Letter = _snapshot.Round.Letter,
                PublishedRevision = _snapshot.Revision + 1
            };
            var historyRound = new HistoryRound { Summary = summary, Categories = categories, Standings = publicRows };
            if (!_history.Record(historyRound)) return false;

            _snapshot.History = _history.ReadIndex();
            _snapshot.Standings = publicRows;
            _snapshot.StandingsRound = round;
            _roundResultPublished = true;
            if (round >= _snapshot.Settings.Rounds) _snapshot.Phase = MatchPhase.FinalStandings;
            else
            {
                _snapshot.Phase = MatchPhase.RoundScoreboard;
                _snapshot.ScoreboardDeadline = ServerTime + SCOREBOARD_SECONDS;
            }
            return true;
        }

        public bool BeginNextRound()
        {
            // Scoring integration must explicitly release this gate after publishing the round result.
            if (!IsSpawned || !IsServer || _roundRules == null || _snapshot.Phase != MatchPhase.RoundScoreboard ||
                !_roundResultPublished || ServerTime < _snapshot.ScoreboardDeadline) return false;
            var participants = AuthenticatedParticipants();
            if (!_roundRules.BeginNextRound(participants, ServerTime)) return false;
            _roundParticipantIdentities = participants;
            _review = null;
            _roundResultPublished = false;
            _snapshot.Review = null;
            _snapshot.CompletedCategories = Array.Empty<CategoryScoreSnapshot>();
            _snapshot.ScoreboardDeadline = 0;
            _snapshot.Phase = MatchPhase.Ongoing;
            SynchronizeRound();
            PublishState();
            return true;
        }

        // Retains original identities, including departures, for the server-only answer/review handoff.
        public Dictionary<ulong, string> GetRoundParticipantIdentities()
        {
            if (!IsSpawned || !IsServer) return new Dictionary<ulong, string>();
            return new Dictionary<ulong, string>(_roundParticipantIdentities);
        }

        private Dictionary<ulong, string> AuthenticatedParticipants()
        {
            var participants = new Dictionary<ulong, string>();
            foreach (var player in _snapshot.Players)
            {
                if (TryGetAdmittedIdentity(player.ClientId, out var identity)) participants.Add(player.ClientId, identity);
            }
            return participants;
        }

        private bool TryGetWritingIdentity(ulong clientId, out string identity)
        {
            identity = null;
            if (_snapshot.Phase != MatchPhase.Ongoing || _roundRules == null || !_roundRules.HasParticipant(clientId) ||
                !TryGetAdmittedIdentity(clientId, out var admitted) ||
                !_roundParticipantIdentities.TryGetValue(clientId, out var original) || admitted != original) return false;
            identity = admitted;
            return true;
        }

        private bool ValidateRoundSender(ulong clientId, int round)
        {
            if (round == _snapshot.CurrentRound && TryGetWritingIdentity(clientId, out _)) return true;
            Reject(clientId, "Writing commands require a verified active round participant.");
            return false;
        }

        private void SynchronizeRound()
        {
            if (_roundRules == null) return;
            _snapshot.Round = _roundRules.Snapshot();
            _snapshot.CurrentRound = _snapshot.Round.Number;
            if (_snapshot.Phase != MatchPhase.Review && _snapshot.Phase != MatchPhase.ReviewComplete &&
                _snapshot.Phase != MatchPhase.RoundScoreboard && _snapshot.Phase != MatchPhase.FinalStandings)
                _snapshot.Phase = _snapshot.Round.Stage == WritingStage.Locked ? MatchPhase.WritingLocked : MatchPhase.Ongoing;
            if (_snapshot.Phase != MatchPhase.WritingLocked || _notifiedLockedRound == _snapshot.CurrentRound) return;
            // Close the edit gate and latch before asking the owner to capture private drafts.
            _notifiedLockedRound = _snapshot.CurrentRound;
            _handler?.OnWritingLocked(_snapshot.CurrentRound);
        }

        public void StartReview(int round, Dictionary<string, Dictionary<string, string[]>> lockedAnswers)
        {
            if (!IsSpawned || !IsServer || _snapshot.Phase != MatchPhase.WritingLocked ||
                _snapshot.CurrentRound != round || _review != null || lockedAnswers == null) return;
            var categoryIds = new string[_snapshot.Settings.Categories.Length];
            for (var i = 0; i < categoryIds.Length; i++) categoryIds[i] = _snapshot.Settings.Categories[i].Id;
            var eligible = new Dictionary<ulong, string>();
            foreach (var pair in _roundParticipantIdentities)
                if (TryGetAdmittedIdentity(pair.Key, out var identity) && identity == pair.Value)
                    eligible.Add(pair.Key, identity);
            _review = new ReviewSystem(round, categoryIds, lockedAnswers, eligible, _roundParticipantIdentities);
            _review.OpenNext(ServerTime, _snapshot.Settings.ReviewSeconds);
            _snapshot.Phase = MatchPhase.Review;
            _snapshot.Review = SnapshotReview();
            PublishState();
            AdvanceReview(ServerTime);
        }

        public void SetInvalidVote(int round, string categoryId, string answerId, bool invalid)
        { if (IsSpawned) SetInvalidVoteRpc(round, categoryId, answerId, invalid); }

        public void SetReviewDone(int round, string categoryId, bool done)
        { if (IsSpawned) SetReviewDoneRpc(round, categoryId, done); }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetInvalidVoteRpc(int round, string categoryId, string answerId, bool invalid, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateReviewer(sender)) return;
            AdvanceReview(ServerTime);
            string error = null;
            if (_snapshot.Phase != MatchPhase.Review ||
                !_review.SetVote(sender, round, categoryId, answerId, invalid, ServerTime, out error))
            { Reject(sender, _snapshot.Phase == MatchPhase.Review ? error ?? "Only verified participants can review." : "This review category is closed."); return; }
            _snapshot.Review = SnapshotReview();
            PublishState();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetReviewDoneRpc(int round, string categoryId, bool done, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateReviewer(sender)) return;
            AdvanceReview(ServerTime);
            string error = null;
            if (_snapshot.Phase != MatchPhase.Review ||
                !_review.SetDone(sender, round, categoryId, done, ServerTime, out error))
            { Reject(sender, _snapshot.Phase == MatchPhase.Review ? error ?? "Only verified participants can review." : "This review category is closed."); return; }
            AdvanceReview(ServerTime);
            if (_snapshot.Phase == MatchPhase.Review) { _snapshot.Review = SnapshotReview(); PublishState(); }
        }

        private void AdvanceReview(double now)
        {
            if (_snapshot.Phase != MatchPhase.Review || _review == null) return;
            while (_review.ShouldLock(now))
            {
                var result = _review.Lock(now);
                if (result == null) break;
                _handler?.OnCategoryReviewLocked(result);
                if (!_review.OpenNext(now, _snapshot.Settings.ReviewSeconds))
                {
                    _snapshot.Phase = MatchPhase.ReviewComplete;
                    _snapshot.Review = null;
                    _handler?.OnReviewComplete(_snapshot.CurrentRound);
                    PublishState();
                    return;
                }
                _snapshot.Review = SnapshotReview();
                PublishState();
            }
        }

        private bool ValidateReviewer(ulong clientId)
        {
            if (_snapshot.Phase != MatchPhase.Review)
            {
                Reject(clientId, "This review category is closed.");
                return false;
            }
            if (_review.HasParticipant(clientId) && TryGetAdmittedIdentity(clientId, out var identity) &&
                _roundParticipantIdentities.TryGetValue(clientId, out var original) && identity == original) return true;
            Reject(clientId, "Only verified active round participants can review.");
            return false;
        }

        private ReviewSnapshot SnapshotReview()
        {
            var review = _review.Snapshot();
            foreach (var answer in review.Answers)
            {
                if (!_roundParticipantIdentities.TryGetValue(answer.AuthorClientId, out var identity)) continue;
                answer.AuthorDisplayName = _publicScorerLabels[identity];
            }
            return review;
        }
        #endregion

        #region Snapshot and errors
        private void PublishState()
        {
            _snapshot.CanStart = _pendingKicks.Count == 0 && _rules.CanStart(_snapshot);
            _snapshot.Revision++;
            var json = JsonUtility.ToJson(CreatePublicSnapshot());
            var publicSnapshot = JsonUtility.FromJson<LobbySnapshot>(json);
            if (_snapshot.Settings.MaskVulgarWords)
            {
                LobbyDisplayProjection.ApplyMask(publicSnapshot);
                json = JsonUtility.ToJson(publicSnapshot);
            }
            var recipients = new List<ulong>(_snapshot.Players.Length);
            foreach (var player in _snapshot.Players)
            {
                if (!player.IsHost && TryGetAdmittedIdentity(player.ClientId, out _)) recipients.Add(player.ClientId);
            }
            if (recipients.Count > 0) ReceiveSnapshotRpc(json, RpcTarget.Group(recipients, RpcTargetUse.Temp));
            if (TryGetAdmittedIdentity(Unity.Netcode.NetworkManager.ServerClientId, out _))
            {
                var editableSettings = _snapshot.Phase == MatchPhase.Waiting ? CopyCanonicalSettings() : null;
                ApplySnapshot(publicSnapshot, editableSettings);
            }
        }

        private LobbySnapshot CreatePublicSnapshot()
        {
            // Only presentation DTOs cross this boundary. Round and review rule systems retain private inputs.
            return new LobbySnapshot
            {
                RoomLifetime = _snapshot.RoomLifetime,
                Revision = _snapshot.Revision,
                ChatProjectionRevision = _snapshot.ChatProjectionRevision,
                Settings = _snapshot.Settings,
                Players = _snapshot.Players,
                Phase = _snapshot.Phase,
                CurrentRound = _snapshot.CurrentRound,
                CanStart = _snapshot.CanStart,
                Round = _snapshot.Round,
                Review = _snapshot.Review,
                CompletedCategories = _roundResultPublished ? Array.Empty<CategoryScoreSnapshot>() : _snapshot.CompletedCategories,
                Standings = _snapshot.Standings,
                History = _snapshot.History,
                StandingsRound = _snapshot.StandingsRound,
                ScoreboardDeadline = _snapshot.ScoreboardDeadline
            };
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveSnapshotRpc(string json, RpcParams rpcParams = default)
        {
            if (!IsSpawned || IsServer) return;
            var snapshot = JsonUtility.FromJson<LobbySnapshot>(json);
            if (snapshot == null || string.IsNullOrEmpty(snapshot.RoomLifetime) || snapshot.Revision <= _snapshot.Revision ||
                !string.IsNullOrEmpty(_snapshot.RoomLifetime) && _snapshot.RoomLifetime != snapshot.RoomLifetime) return;
            if (!Array.Exists(snapshot.Players, player => player.ClientId == NetworkManager.LocalClientId)) return;
            _snapshot = snapshot;
            ApplySnapshot(snapshot);
        }

        private LobbySettings CopyCanonicalSettings()
        {
            var json = JsonUtility.ToJson(_snapshot.Settings);
            return JsonUtility.FromJson<LobbySettings>(json);
        }

        private void ApplySnapshot(LobbySnapshot snapshot, LobbySettings editableSettings = null)
        {
            _handler?.OnLobbySnapshotReceived();
            _handler?.OnMatchChanged(snapshot, editableSettings);
        }

        private void Reject(ulong clientId, string message, bool settingsValidation = false)
        {
            ReceiveErrorRpc(message, settingsValidation, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveErrorRpc(string message, bool settingsValidation, RpcParams rpcParams = default)
        {
            if (settingsValidation) _handler?.OnSettingsRejected(message);
            else _handler?.OnMatchError(message);
        }
        #endregion
    }
}



