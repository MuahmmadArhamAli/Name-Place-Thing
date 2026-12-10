using NamePlaceThing.Answers;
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
        private IMatchHandler _handler;
        private LobbySnapshot _snapshot = new();
        private int _maximumPlayers = 2;
        private readonly HashSet<ulong> _pendingKicks = new();
        private readonly Dictionary<ulong, string> _identityChallenges = new();
        private readonly HashSet<ulong> _verifyingIdentities = new();
        private int _networkGeneration;
        private bool _identityVerificationRequested;
        private RoundRules _roundRules;
        private int _notifiedLockedRound;
        private Dictionary<ulong, string> _roundParticipantIdentities = new();

        public double ServerTime => NetworkManager == null ? 0 : NetworkManager.ServerTime.Time;

        public void Initialize(IMatchHandler handler) { _handler = handler; }
        public void ConfigureRoom(int maximumPlayers) { _maximumPlayers = maximumPlayers; }

        #region Network lifecycle
        public override void OnNetworkSpawn()
        {
            _networkGeneration++;
            if (IsServer)
            {
                _snapshot = new LobbySnapshot { Settings = _rules.CreateDefaults(_maximumPlayers) };
                _pendingKicks.Clear();
                _roundRules = null;
                _roundParticipantIdentities.Clear();
                _notifiedLockedRound = 0;
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                foreach (var clientId in NetworkManager.ConnectedClientsIds) AddPlayer(clientId);
                PublishState();
            }
            else
            {
                RequestSnapshotRpc();
                if (_identityVerificationRequested) BeginIdentityVerification();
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
            _snapshot = new LobbySnapshot();
            _roundRules = null;
            _roundParticipantIdentities.Clear();
            _handler?.OnMatchChanged(_snapshot);
        }

        private void OnClientConnected(ulong clientId)
        {
            AddPlayer(clientId);
            PublishState();
            if (clientId != Unity.Netcode.NetworkManager.ServerClientId)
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
            if (FindPlayer(clientId) == null) return;
            var players = new List<LobbyPlayer>(_snapshot.Players);
            players.RemoveAll(player => player.ClientId == clientId);
            _snapshot.Players = players.ToArray();
            _roundRules?.RemoveParticipant(clientId, ServerTime);
            SynchronizeRound();
            PublishState();
        }

        public void AdmitConnectedPlayers()
        {
            if (!IsSpawned || !IsServer) return;
            foreach (var clientId in NetworkManager.ConnectedClientsIds) AddPlayer(clientId);
            PublishState();
        }

        private void AddPlayer(ulong clientId)
        {
            if (FindPlayer(clientId) != null || _handler == null || !_handler.CanAdmitPlayer(clientId)) return;
            if (_snapshot.Players.Length >= _maximumPlayers) return;
            var players = new List<LobbyPlayer>(_snapshot.Players);
            players.Add(new LobbyPlayer { ClientId = clientId, IsHost = clientId == Unity.Netcode.NetworkManager.ServerClientId,
                DisplayName = clientId == Unity.Netcode.NetworkManager.ServerClientId ? "Host" : "Player " + clientId });
            _snapshot.Players = players.ToArray();
            ClearReady();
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
            if (accepted)
            {
                AddPlayer(clientId);
                _handler?.OnPeerAdmission(FindPlayer(clientId) != null);
                PublishState();
            }
            else
            {
                _handler?.OnPeerAdmission(false);
                NetworkManager.DisconnectClient(clientId, error);
            }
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
            if (_snapshot.Phase != MatchPhase.Waiting || player == null || _pendingKicks.Count > 0)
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
            _snapshot.Settings = accepted;
            ClearReady();
            PublishState();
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
            _snapshot.Settings = JsonUtility.FromJson<LobbySettings>(JsonUtility.ToJson(_snapshot.Settings));
            _roundRules = new RoundRules(_snapshot.Settings, count => UnityEngine.Random.Range(0, count));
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
            if (removed) OnClientDisconnected(clientId);
            else PublishState();
        }

        private bool ValidateHost(ulong sender, bool waitingOnly, bool settingsCommand = false)
        {
            if (sender != Unity.Netcode.NetworkManager.ServerClientId || FindPlayer(sender) == null)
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

        #region Authoritative writing
        private void Update()
        {
            if (!IsSpawned || !IsServer || _roundRules == null) return;
            if (_roundRules.Advance(ServerTime))
            {
                SynchronizeRound();
                PublishState();
            }
        }

        public void SetWritingDone(bool done) { if (IsSpawned) SetWritingDoneRpc(done); }
        public void SetEndVote(bool yes) { if (IsSpawned) SetEndVoteRpc(yes); }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetWritingDoneRpc(bool done, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateRoundSender(sender)) return;
            var accepted = _roundRules.SetDone(sender, done, ServerTime, out var error);
            SynchronizeRound();
            PublishState();
            if (!accepted) Reject(sender, error);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetEndVoteRpc(bool yes, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateRoundSender(sender)) return;
            var accepted = _roundRules.SetEndVote(sender, yes, ServerTime, out var error);
            SynchronizeRound();
            PublishState();
            if (!accepted) Reject(sender, error);
        }

        // Answer commands must call this on the server immediately before accepting a draft version.
        public bool CanEditAnswers(ulong clientId)
        {
            if (!IsSpawned || !IsServer || _roundRules == null || !IsAuthenticated(clientId)) return false;
            var now = ServerTime;
            var changed = _roundRules.Advance(now);
            var allowed = _roundRules.CanEdit(clientId, now);
            SynchronizeRound();
            if (changed) PublishState();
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
            if (json == null || Encoding.UTF8.GetByteCount(json) > AnswerParser.MAX_MESSAGE_BYTES)
            { Reject(sender, "Draft message exceeds 4096 bytes."); return; }
            DraftChunk chunk;
            try { chunk = JsonUtility.FromJson<DraftChunk>(json); }
            catch (Exception) { Reject(sender, "Draft message could not be read."); return; }
            if (chunk == null) { Reject(sender, "Missing draft message."); return; }
            // Owner resolves the verified identity and calls CanEditAnswers immediately before acceptance.
            _handler?.OnDraftReceived(sender, chunk);
        }

        public void AcknowledgeDraft(ulong clientId, DraftAcknowledgement acknowledgement)
        {
            if (!IsSpawned || !IsServer) return;
            ReceiveDraftAcknowledgementRpc(JsonUtility.ToJson(acknowledgement), RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveDraftAcknowledgementRpc(string json, RpcParams rpcParams = default)
        { _handler?.OnDraftAcknowledged(JsonUtility.FromJson<DraftAcknowledgement>(json)); }
        #endregion

        // Milestone 4 calls this only after review has completed. Never exposed as an RPC.
        public bool BeginNextRound()
        {
            if (!IsSpawned || !IsServer || _roundRules == null || _snapshot.Phase != MatchPhase.WritingLocked) return false;
            var participants = AuthenticatedParticipants();
            if (!_roundRules.BeginNextRound(participants, ServerTime)) return false;
            _roundParticipantIdentities = participants;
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
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var player in _snapshot.Players)
            {
                if (_pendingKicks.Contains(player.ClientId) || !_handler.TryGetPlayerIdentity(player.ClientId, out var identity) ||
                    string.IsNullOrEmpty(identity) || !identities.Add(identity)) continue;
                participants.Add(player.ClientId, identity);
            }
            return participants;
        }

        private bool IsAuthenticated(ulong clientId)
        {
            return !_pendingKicks.Contains(clientId) && FindPlayer(clientId) != null &&
                _handler != null && _handler.TryGetPlayerIdentity(clientId, out _);
        }

        private bool ValidateRoundSender(ulong clientId)
        {
            if (_roundRules != null && IsAuthenticated(clientId)) return true;
            Reject(clientId, "Writing commands require a verified active round participant.");
            return false;
        }

        private void SynchronizeRound()
        {
            if (_roundRules == null) return;
            _snapshot.Round = _roundRules.Snapshot();
            _snapshot.CurrentRound = _snapshot.Round.Number;
            _snapshot.Phase = _snapshot.Round.Stage == WritingStage.Locked ? MatchPhase.WritingLocked : MatchPhase.Ongoing;
            if (_snapshot.Phase != MatchPhase.WritingLocked || _notifiedLockedRound == _snapshot.CurrentRound) return;
            // Close the edit gate and latch before asking the owner to capture private drafts.
            _notifiedLockedRound = _snapshot.CurrentRound;
            _handler?.OnWritingLocked(_snapshot.CurrentRound);
        }
        #endregion

        #region Snapshot and errors
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestSnapshotRpc(RpcParams rpcParams = default) { PublishState(); }

        private void PublishState()
        {
            _snapshot.CanStart = _pendingKicks.Count == 0 && _rules.CanStart(_snapshot);
            var json = JsonUtility.ToJson(_snapshot);
            ReceiveSnapshotRpc(json);
        }

        [Rpc(SendTo.ClientsAndHost, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveSnapshotRpc(string json)
        {
            var snapshot = JsonUtility.FromJson<LobbySnapshot>(json);
            if (!IsServer) _snapshot = snapshot;
            _handler?.OnLobbySnapshotReceived();
            _handler?.OnMatchChanged(snapshot);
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



