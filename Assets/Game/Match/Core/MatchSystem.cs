using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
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
        private readonly Dictionary<string, long> _joinOrder = new(StringComparer.Ordinal);
        private bool _recoveryPaused;
        private double _recoveryPausedAt;
        private Dictionary<ulong, string> _savedAdmissions;
        private long _minimumEpoch = 1;
        private double _nextRecoveryIdentityRequest;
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
        private LobbySettings _chosenSettings;
        private readonly HashSet<ulong> _pendingKicks = new();
        // Round participation a pending kick took away, given back if the service removal fails (QA Low 10).
        private readonly Dictionary<ulong, RoundReturnSlot> _kickSuspensions = new();
        // Players who dropped without leaving, by gameplay identity, so the host can still kick them (QA Low 9).
        private readonly Dictionary<string, LobbyPlayer> _awayPlayers = new(StringComparer.Ordinal);
        private readonly HashSet<string> _pendingAwayKicks = new(StringComparer.Ordinal);
        // A pending-kick target who drops meanwhile; becomes an away row if the kick then fails.
        private readonly Dictionary<ulong, (string Identity, LobbyPlayer Row)> _droppedKickTargets = new();
        private double _nextAwayPrune;
        private const double AWAY_PRUNE_SECONDS = 2;
        // One applied profile change per player per window; later submissions wait, latest wins (QA Low 15).
        private readonly Dictionary<string, double> _nextProfileChange = new(StringComparer.Ordinal);
        private double _nextProfileFlush;
        private const double PROFILE_CHANGE_SECONDS = 3;
        private const double PROFILE_FLUSH_SECONDS = 0.25;
        private readonly Dictionary<string, RoundReturnSlot> _roundReturnSlots = new(StringComparer.Ordinal);
        // How long a dropped player's seat is held (request 14). Matches the client's own return window
        // (SessionSystem.CLIENT_RETURN_SECONDS) and its Rejoin button.
        private const double ROUND_RETURN_SECONDS = SeatHolds.HOLD_SECONDS;
        // Request 14: the held seats last reported to the session, which lists and enforces them.
        private string _reportedHeldSeats;
        private double _nextHeldSeatsReport;
        private const double HELD_SEATS_REPORT_SECONDS = 0.5;
        // Set while this host pauses to hand the room over; exported so the successor holds no seat for it.
        private bool _hostLeavingVoluntarily;
        // Read from the checkpoint: the previous host handed the room over on purpose.
        private bool _previousHostLeftVoluntarily;
        // Identities that started a round or were away holding a seat when one started. A returning one may join the
        // round open now while writing is still open (QA R1); a first-time late joiner still waits for the next round.
        private readonly HashSet<string> _matchPlayers = new(StringComparer.Ordinal);
        private TaskCompletionSource<bool> _leaveConfirmation;
        private readonly Dictionary<ulong, string> _admittedIdentities = new();
        private readonly Dictionary<ulong, string> _identityChallenges = new();
        private readonly HashSet<ulong> _verifyingIdentities = new();
        private readonly Dictionary<ulong, (string Nonce, TaskCompletionSource<bool> Response)> _connectionProbes = new();
        private const int CONNECTION_PROBE_MILLISECONDS = 1500;
        private int _networkGeneration;
        private bool _identityVerificationRequested;
        private RoundRules _roundRules;
        private int _notifiedLockedRound;
        private Dictionary<ulong, string> _roundParticipantIdentities = new();
        private readonly Dictionary<string, string> _publicScorerKeys = new(StringComparer.Ordinal);
        private readonly Dictionary<string, PlayerProfile> _publicProfiles = new(StringComparer.Ordinal);
        // Latest submission per connection that could not be applied yet (not admitted, or recovery paused).
        private readonly Dictionary<ulong, PlayerProfile> _pendingProfiles = new();
        private ReviewSystem _review;
        private bool _roundResultPublished;
        private double _nextReviewCompleteRetry;
        private double _nextWritingLockedRetry;
        private const double SCOREBOARD_SECONDS = 15;
        private const double REVIEW_COMPLETE_RETRY_SECONDS = 1;
        public const int MINIMUM_ROUND_PLAYERS = 2;

        public double ServerTime => NetworkManager == null ? 0 : NetworkManager.ServerTime.Time;

        public void Initialize(IMatchHandler handler) { _handler = handler; }
        // Request 15 group C: the settings the host chose before creating the room. Used once, by the next spawn.
        public void ConfigureRoom(int maximumPlayers, LobbySettings chosenSettings)
        {
            _maximumPlayers = maximumPlayers;
            _chosenSettings = chosenSettings;
        }

        #region Network lifecycle
        public override void OnNetworkSpawn()
        {
            _networkGeneration++;
            if (IsServer)
            {
                _recoveryPaused = _handler.IsStartingRecoveredAuthority;
                _savedAdmissions = null;
                _joinOrder.Clear();
                _chat = new ChatSystem();
                _history = new HistorySystem();
                _snapshot = new LobbySnapshot
                {
                    RoomLifetime = Guid.NewGuid().ToString("N"),
                    Settings = _rules.CreateInitialSettings(_maximumPlayers, _chosenSettings)
                };
                // A later spawn on this client (a host transfer) is not this room's creation.
                _chosenSettings = null;
                _pendingKicks.Clear();
                ClearModeration();
                _roundReturnSlots.Clear();
                _matchPlayers.Clear();
                // Server time starts again at 0 in every room and on every new host.
                _reportedHeldSeats = null;
                _nextHeldSeatsReport = 0;
                _hostLeavingVoluntarily = false;
                _previousHostLeftVoluntarily = false;
                _admittedIdentities.Clear();
                _roundRules = null;
                _review = null;
                _roundResultPublished = false;
                _nextReviewCompleteRetry = 0;
                _nextWritingLockedRetry = 0;
                _roundParticipantIdentities.Clear();
                _publicScorerKeys.Clear();
                _publicProfiles.Clear();
                _pendingProfiles.Clear();
                _notifiedLockedRound = 0;
                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                if (_recoveryPaused) return;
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
            _connectionProbes.Clear();
            if (NetworkManager != null)
            {
                NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }
            _pendingKicks.Clear();
            ClearModeration();
            _roundReturnSlots.Clear();
            _matchPlayers.Clear();
            _leaveConfirmation?.TrySetResult(false);
            _admittedIdentities.Clear();
            _savedAdmissions = null;
            _chat = null;
            _history = null;
            _historyBuffer = null;
            _snapshot = new LobbySnapshot();
            _roundRules = null;
            _review = null;
            _roundResultPublished = false;
            _roundParticipantIdentities.Clear();
            _publicScorerKeys.Clear();
            _publicProfiles.Clear();
            _pendingProfiles.Clear();
            _handler?.OnMatchChanged(_snapshot);
        }

        private void OnClientConnected(ulong clientId)
        {
            if (_recoveryPaused && clientId == Unity.Netcode.NetworkManager.ServerClientId) return;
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
            _pendingProfiles.Remove(clientId);
            if (_connectionProbes.Remove(clientId, out var probe)) probe.Response.TrySetResult(false);
            RememberAway(clientId);
            RemovePlayer(clientId, allowReturn: true);
        }

        private void ClearModeration()
        {
            _kickSuspensions.Clear();
            _droppedKickTargets.Clear();
            _awayPlayers.Clear();
            _pendingAwayKicks.Clear();
            _nextProfileChange.Clear();
            _nextAwayPrune = 0;
            _nextProfileFlush = 0;
        }

        // keepSeatState: a voluntary leave holds no seat, but a rejoin in the same round gets its own Done and lock back
        // instead of a fresh seat (request 13 lets it return at any time).
        private void RemovePlayer(ulong clientId, bool allowReturn, bool keepSeatState = false)
        {
            // Transport, voluntary leave and kick completion can report the same departure.
            if (_recoveryPaused)
            {
                if (_savedAdmissions != null && _admittedIdentities.Remove(clientId))
                    _snapshot.Players = Array.FindAll(_snapshot.Players, player => player.ClientId != clientId);
                return;
            }
            if (!_admittedIdentities.TryGetValue(clientId, out var identity)) return;
            var now = ServerTime;
            if (_snapshot.Phase == MatchPhase.Ongoing && _roundRules.Advance(now)) SynchronizeRound();
            AdvanceReview(now);
            if (allowReturn && clientId != Unity.Netcode.NetworkManager.ServerClientId)
                RememberRoundSlot(clientId, identity, now);
            else if (keepSeatState && TryCreateRoundSlot(clientId, now, out var leftSeat))
                _roundReturnSlots[identity] = leftSeat;
            else
                _roundReturnSlots.Remove(identity);

            _admittedIdentities.Remove(clientId);
            // A drop during a pending kick keeps the seat the suspension took, as a return slot.
            if (_kickSuspensions.Remove(clientId, out var suspended) && allowReturn &&
                suspended.Round == _snapshot.CurrentRound && suspended.Phase == _snapshot.Phase)
                _roundReturnSlots[identity] = new RoundReturnSlot(clientId, suspended.Round, suspended.Phase,
                    suspended.CategoryId, now + ROUND_RETURN_SECONDS, suspended.WritingLocked, suspended.WritingDone, suspended.DoneAt);
            _handler?.OnPlayerDeparted(identity);
            _chat?.Remove(clientId);
            var players = new List<LobbyPlayer>(_snapshot.Players);
            players.RemoveAll(player => player.ClientId == clientId);
            _snapshot.Players = players.ToArray();
            _roundRules?.RemoveParticipant(clientId, now);
            _review?.RemoveParticipant(clientId);
            SynchronizeRound();
            AdvanceReview(now);
            if (_snapshot.Phase == MatchPhase.Review) _snapshot.Review = SnapshotReview();
            PublishState();
        }

        private void RememberRoundSlot(ulong clientId, string identity, double now)
        {
            if (TryCreateRoundSlot(clientId, now + ROUND_RETURN_SECONDS, out var slot)) _roundReturnSlots[identity] = slot;
        }

        // A writing participant keeps its lock and Writing Done (M1); a reviewer keeps its review eligibility.
        private bool TryCreateRoundSlot(ulong clientId, double deadline, out RoundReturnSlot slot)
        {
            slot = default;
            if (_snapshot.Phase == MatchPhase.Ongoing && _roundRules != null &&
                _roundRules.TryGetReturnState(clientId, out var locked, out var done, out var doneAt))
            {
                slot = new RoundReturnSlot(clientId, _snapshot.CurrentRound, _snapshot.Phase, null, deadline, locked, done, doneAt);
                return true;
            }
            if (_snapshot.Phase == MatchPhase.Review && _review != null && _review.HasParticipant(clientId))
            {
                slot = new RoundReturnSlot(clientId, _snapshot.CurrentRound, _snapshot.Phase, _review.OpenCategoryId,
                    deadline, false, false, 0);
                return true;
            }
            // Not in the current round (waiting room, scoreboard, a late joiner): the slot only holds the seat (M5),
            // and a match player who returns joins the round that is open then (QA R1).
            if (_snapshot.Phase == MatchPhase.FinalStandings) return false;
            slot = new RoundReturnSlot(clientId, _snapshot.CurrentRound, _snapshot.Phase, null, deadline, false, false, 0);
            return true;
        }

        // Request 13: a return of any length restores the player. The slot's deadline only limits how long its seat
        // is held (M5); a slot from this round still gives back its own writing or review seat after that.
        private void RestoreRoundSlot(ulong clientId, string identity, double now)
        {
            if (!_roundReturnSlots.Remove(identity, out var slot) || slot.Round != _snapshot.CurrentRound ||
                !_roundParticipantIdentities.TryGetValue(slot.ClientId, out var original) || identity != original)
            {
                TryJoinOpenRound(clientId, identity, now);
                return;
            }

            var restored = false;
            if (slot.Phase == MatchPhase.Ongoing && _snapshot.Phase == MatchPhase.Ongoing)
                restored = _roundRules.RestoreParticipant(slot.Round, slot.ClientId, clientId, identity,
                    slot.WritingLocked, slot.WritingDone, slot.DoneAt, now);
            // A writer who returns once review has started reviews the rest of its round, like a reviewer who dropped.
            else if (_snapshot.Phase == MatchPhase.Review && _review != null)
                restored = _review.RestoreParticipant(slot.Round, clientId, identity, now);
            if (!restored)
            {
                TryJoinOpenRound(clientId, identity, now);
                return;
            }
            _roundParticipantIdentities.Remove(slot.ClientId);
            _roundParticipantIdentities.Add(clientId, identity);
            SynchronizeRound();
            if (_snapshot.Phase == MatchPhase.Review) _snapshot.Review = SnapshotReview();
        }

        // QA R1: a match player who returns while writing is open takes part in that round, without the flags of a
        // seat it no longer has. A former seat in this round (its slot gone) is rebound so it keeps its answers.
        private void TryJoinOpenRound(ulong clientId, string identity, double now)
        {
            if (_snapshot.Phase != MatchPhase.Ongoing || _roundRules == null || !_matchPlayers.Contains(identity)) return;
            ulong? previous = null;
            foreach (var pair in _roundParticipantIdentities)
            {
                if (pair.Value != identity) continue;
                // Still seated under a live connection: nothing to restore.
                if (_admittedIdentities.ContainsKey(pair.Key) && pair.Key != clientId) return;
                previous = pair.Key;
                break;
            }
            if (!_roundRules.RestoreParticipant(_snapshot.CurrentRound, previous ?? clientId, clientId, identity,
                false, false, 0, now)) return;
            if (previous.HasValue) _roundParticipantIdentities.Remove(previous.Value);
            _roundParticipantIdentities[clientId] = identity;
            SynchronizeRound();
        }

        private void RememberMatchPlayers(Dictionary<ulong, string> participants, double now)
        {
            foreach (var identity in participants.Values) _matchPlayers.Add(identity);
            // Away players with a seat when the round starts would have played it; they may join it on return.
            foreach (var pair in _roundReturnSlots)
                if (now < pair.Value.Deadline) _matchPlayers.Add(pair.Key);
        }

        // Seats held for players who dropped mid-round and may still return (M5).
        private int CountReservedSeats(string joiningIdentity, double now)
        {
            var reserved = 0;
            foreach (var pair in _roundReturnSlots)
            {
                if (pair.Key == joiningIdentity || now >= pair.Value.Deadline) continue;
                if (IsAdmittedIdentity(pair.Key)) continue;
                reserved++;
            }
            return reserved;
        }

        private bool IsAdmittedIdentity(string identity)
        {
            foreach (var admitted in _admittedIdentities.Values)
                if (string.Equals(admitted, identity, StringComparison.Ordinal)) return true;
            return false;
        }

        public void AdmitHost()
        {
            if (!IsSpawned || !IsServer || _recoveryPaused) return;
            var host = Unity.Netcode.NetworkManager.ServerClientId;
            if (AddPlayer(host)) PublishAdmission(host);
        }

        // Every player, a former host included, keeps one identity for the whole room: a returning player gets its
        // scorer key and points back (request 13). Kicked identities never get here: the session refuses them.
        private bool AddPlayer(ulong clientId) => AddPlayer(clientId, out _);

        private bool AddPlayer(ulong clientId, out bool roomFull)
        {
            roomFull = false;
            if (_admittedIdentities.ContainsKey(clientId) || _pendingKicks.Contains(clientId) || _handler == null ||
                !_handler.TryGetPlayerIdentity(clientId, out var identity) || string.IsNullOrEmpty(identity)) return false;
            if (IsAdmittedIdentity(identity)) return false;
            if (_pendingAwayKicks.Contains(identity)) return false;
            var seatsTaken = _snapshot.Players.Length;
            if (!_recoveryPaused) seatsTaken += CountReservedSeats(identity, ServerTime);
            if (seatsTaken >= _maximumPlayers) { roomFull = true; return false; }

            var isHost = clientId == Unity.Netcode.NetworkManager.ServerClientId;
            if (!_publicScorerKeys.TryGetValue(identity, out var playerKey))
            {
                playerKey = "scorer-" + (_publicScorerKeys.Count + 1);
                _publicScorerKeys.Add(identity, playerKey);
            }
            if (!_publicProfiles.ContainsKey(identity)) _publicProfiles.Add(identity, PlayerProfileRules.CreateDefault());
            var profile = _publicProfiles[identity];
            var players = new List<LobbyPlayer>(_snapshot.Players);
            players.Add(new LobbyPlayer { ClientId = clientId, IsHost = isHost, PlayerKey = playerKey,
                DisplayName = profile.Name, AvatarFace = profile.Face, AvatarColor = profile.Color });
            _admittedIdentities.Add(clientId, identity);
            if (!_joinOrder.ContainsKey(identity)) _joinOrder.Add(identity, _joinOrder.Count + 1);
            _snapshot.Players = players.ToArray();
            _awayPlayers.Remove(identity);
            // A profile sent before admission is applied here, so the first published row already has the name.
            ApplyPendingProfile(clientId);
            // Joining or reconnecting no longer clears anyone's Ready (QA M21). The new row starts not Ready,
            // which already holds Start until that player taps Ready.
            if (!_recoveryPaused) RestoreRoundSlot(clientId, identity, ServerTime);
            return true;
        }

        public bool TryGetAdmittedIdentity(ulong clientId, out string identity)
        {
            identity = null;
            if (!IsSpawned || !IsServer || _recoveryPaused || _pendingKicks.Contains(clientId) ||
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
            if (_recoveryPaused && _savedAdmissions == null) return;
            if (_snapshot.AuthorityEpoch > 1 && !_recoveryPaused && TryGetAdmittedIdentity(clientId, out _))
            {
                SendPublicSnapshot(clientId);
                return;
            }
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

        public async Task<bool> IsConnectionResponsiveAsync(ulong clientId)
        {
            if (!IsSpawned || !IsServer || !NetworkManager.ConnectedClients.ContainsKey(clientId)) return false;
            // Deny a concurrent duplicate while the first claim checks the old client's liveness.
            if (_connectionProbes.ContainsKey(clientId)) return true;
            var nonce = Guid.NewGuid().ToString("N");
            var response = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _connectionProbes.Add(clientId, (nonce, response));
            var generation = _networkGeneration;
            try
            {
                ProbeConnectionRpc(nonce, RpcTarget.Single(clientId, RpcTargetUse.Temp));
                var completed = await Task.WhenAny(response.Task, Task.Delay(CONNECTION_PROBE_MILLISECONDS));
                return completed == response.Task && await response.Task;
            }
            finally
            {
                if (generation == _networkGeneration && _connectionProbes.TryGetValue(clientId, out var probe) &&
                    probe.Nonce == nonce) _connectionProbes.Remove(clientId);
            }
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ProbeConnectionRpc(string nonce, RpcParams rpcParams = default)
        {
            if (IsSpawned && IsClient && !IsServer) RespondToConnectionProbeRpc(nonce);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RespondToConnectionProbeRpc(string nonce, RpcParams rpcParams = default)
        {
            if (_connectionProbes.TryGetValue(rpcParams.Receive.SenderClientId, out var probe) && probe.Nonce == nonce)
                probe.Response.TrySetResult(true);
        }

        public void CompleteIdentityVerification(ulong clientId, string challenge, bool accepted, string error,
            ulong? previousClientId = null)
        {
            if (!IsIdentityChallengeCurrent(clientId, challenge)) return;
            _identityChallenges.Remove(clientId);
            _verifyingIdentities.Remove(clientId);
            if (accepted && previousClientId.HasValue)
            {
                var previous = previousClientId.Value;
                OnClientDisconnected(previous);
                if (NetworkManager.ConnectedClients.ContainsKey(previous))
                    NetworkManager.DisconnectClient(previous, "This verified account connected again.");
            }
            if (accepted && !_recoveryPaused) AdvanceMatch(ServerTime);
            var roomFull = false;
            if (!accepted || !AddPlayer(clientId, out roomFull))
            {
                _handler?.OnPeerAdmission(clientId, false);
                if (accepted) error = roomFull ? NamePlaceThing.Session.RoomCapacity.FULL_REASON : "This room couldn't admit you right now. If you are signed in elsewhere, close that first, then try again.";
                NetworkManager.DisconnectClient(clientId, error);
                return;
            }
            if (!_recoveryPaused) PublishAdmission(clientId);
            _handler?.OnPeerAdmission(clientId, true);
        }

        private void PublishAdmission(ulong clientId)
        {
            var start = _chat.Admit(clientId);
            var end = _chat.Count;
            PublishState();
            SendChatRange(start, end, new List<ulong> { clientId });
        }

        public async Task NotifyVoluntaryLeaveAsync()
        {
            if (!IsSpawned || IsServer || _leaveConfirmation != null) return;
            var confirmation = new TaskCompletionSource<bool>();
            _leaveConfirmation = confirmation;
            LeaveRoomRpc();
            await Task.WhenAny(confirmation.Task, Task.Delay(1000));
            if (_leaveConfirmation == confirmation) _leaveConfirmation = null;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void LeaveRoomRpc(RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (_recoveryPaused || !TryGetAdmittedIdentity(sender, out _) || sender == Unity.Netcode.NetworkManager.ServerClientId) return;
            RemovePlayer(sender, allowReturn: false, keepSeatState: true);
            ConfirmLeaveRpc(RpcTarget.Single(sender, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ConfirmLeaveRpc(RpcParams rpcParams = default)
        {
            _leaveConfirmation?.TrySetResult(true);
        }

        // Request 14: told before the room service removes the target, whose network the removal stops at once.
        public void SendKickNotice(ulong clientId, bool pending)
        {
            if (IsSpawned && IsServer && NetworkManager.ConnectedClients.ContainsKey(clientId))
                ReceiveKickNoticeRpc(pending, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveKickNoticeRpc(bool pending, RpcParams rpcParams = default)
        {
            _handler?.OnKickNotice(pending);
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

        #region Player profiles
        public void SubmitProfile(PlayerProfile profile)
        {
            if (!IsSpawned) return;
            profile = PlayerProfileRules.Sanitize(profile);
            if (IsServer) ReceiveProfile(Unity.Netcode.NetworkManager.ServerClientId, profile);
            else SubmitProfileRpc(profile.Name, profile.Face, profile.Color);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SubmitProfileRpc(string name, string face, int color, RpcParams rpcParams = default)
        {
            var profile = new PlayerProfile { Name = name, Face = face, Color = color };
            ReceiveProfile(rpcParams.Receive.SenderClientId, PlayerProfileRules.Sanitize(profile));
        }

        // Only the latest submission per connection is kept, so a flood of RPCs costs one dictionary write each.
        private void ReceiveProfile(ulong clientId, PlayerProfile profile)
        {
            _pendingProfiles[clientId] = profile;
            if (ApplyPendingProfile(clientId, throttled: true)) PublishState();
        }

        // Returns true when the public state changed. An unadmitted sender's profile stays held, and so does a
        // throttled change made too soon after the last one; ApplyHeldProfiles applies it when its window opens.
        // Admission and recovery apply immediately (throttled: false) so a joining player's name is never late.
        private bool ApplyPendingProfile(ulong clientId, bool throttled = false)
        {
            if (!_pendingProfiles.TryGetValue(clientId, out var profile) ||
                !TryGetAdmittedIdentity(clientId, out var identity)) return false;
            var current = ProfileFor(identity);
            if (current.Name == profile.Name && current.Face == profile.Face && current.Color == profile.Color)
            {
                _pendingProfiles.Remove(clientId);
                return false;
            }
            var now = ServerTime;
            if (throttled && _nextProfileChange.TryGetValue(identity, out var next) && now < next) return false;
            _pendingProfiles.Remove(clientId);
            _nextProfileChange[identity] = now + PROFILE_CHANGE_SECONDS;
            StoreProfile(identity, profile);
            return true;
        }

        private void ApplyHeldProfiles(double now)
        {
            if (_pendingProfiles.Count == 0 || now < _nextProfileFlush) return;
            _nextProfileFlush = now + PROFILE_FLUSH_SECONDS;
            var changed = false;
            foreach (var clientId in new List<ulong>(_pendingProfiles.Keys))
                changed |= ApplyPendingProfile(clientId, throttled: true);
            // One snapshot for every change that came due together.
            if (changed) PublishState();
        }

        private void ApplyPendingProfiles()
        {
            foreach (var clientId in new List<ulong>(_admittedIdentities.Keys)) ApplyPendingProfile(clientId);
        }

        private PlayerProfile ProfileFor(string identity)
        {
            return _publicProfiles.TryGetValue(identity, out var profile) ? profile : PlayerProfileRules.CreateDefault();
        }

        // Also rewrites every live row that already names this player. Published history and sent chat stay as written.
        private void StoreProfile(string identity, PlayerProfile profile)
        {
            _publicProfiles[identity] = profile;
            if (!_publicScorerKeys.TryGetValue(identity, out var key)) return;
            foreach (var player in _snapshot.Players)
            {
                if (player.PlayerKey != key) continue;
                player.DisplayName = profile.Name;
                player.AvatarFace = profile.Face;
                player.AvatarColor = profile.Color;
            }
            foreach (var row in _snapshot.Standings)
            {
                if (row.PlayerKey != key) continue;
                row.DisplayName = profile.Name;
                row.AvatarFace = profile.Face;
                row.AvatarColor = profile.Color;
            }
            foreach (var category in _snapshot.CompletedCategories)
            {
                foreach (var award in category.Awards)
                {
                    if (award.PlayerKey != key) continue;
                    award.DisplayName = profile.Name;
                    award.AvatarFace = profile.Face;
                    award.AvatarColor = profile.Color;
                }
                foreach (var decision in category.Decisions)
                {
                    if (decision.PlayerKey != key) continue;
                    decision.DisplayName = profile.Name;
                    decision.AvatarFace = profile.Face;
                    decision.AvatarColor = profile.Color;
                }
            }
            if (_snapshot.Review == null) return;
            foreach (var answer in _snapshot.Review.Answers)
            {
                if (!_roundParticipantIdentities.TryGetValue(answer.AuthorClientId, out var author) || author != identity) continue;
                answer.AuthorDisplayName = profile.Name;
                answer.AuthorAvatarFace = profile.Face;
                answer.AuthorAvatarColor = profile.Color;
            }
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
            // A pending kick blocks only its target, through TryGetAdmittedIdentity (QA Low 10).
            if (_snapshot.Phase != MatchPhase.Waiting || player == null || !TryGetAdmittedIdentity(sender, out _))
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
            // Ready means "I accept these settings": only an actual change asks everyone again (QA M21).
            if (!LobbyRules.HaveSameSettings(_snapshot.Settings, accepted)) ClearReady();
            _snapshot.Settings = accepted;
            PublishState();
            if (maskingChanged) RepublishChat();
            _handler?.OnSettingsAccepted();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void StartMatchRpc(RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateHost(sender, true)) return;
            if (_pendingKicks.Count > 0)
            { Reject(sender, "A player is still being removed. Try again in a moment."); return; }
            if (!_rules.CanStart(_snapshot))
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
            _matchPlayers.Clear();
            RememberMatchPlayers(participants, ServerTime);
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
            SuspendForKick(clientId);
            PublishState();
            _handler.OnKickRequested(clientId, identity, NamePlaceThing.Session.RemovalMessage.KICKED);
        }

        public void CompleteKick(ulong clientId, string identity, bool removed)
        {
            if (!IsSpawned || !IsServer) return;
            _pendingKicks.Remove(clientId);
            var dropped = _droppedKickTargets.Remove(clientId, out var droppedTarget);
            if (removed)
            {
                _roundReturnSlots.Remove(identity);
                if (dropped) _roundReturnSlots.Remove(droppedTarget.Identity);
                RemovePlayer(clientId, allowReturn: false);
                return;
            }
            // The target dropped while the kick was pending: list them as away so the host can try again.
            if (dropped && !_admittedIdentities.ContainsValue(droppedTarget.Identity))
                _awayPlayers[droppedTarget.Identity] = droppedTarget.Row;
            ResumeAfterFailedKick(clientId);
            ApplyPendingProfile(clientId);
            PublishState();
            if (TryGetAdmittedIdentity(clientId, out _) && _chat.TryGetStart(clientId, out var start))
                SendChatRange(start, _chat.Count, new List<ulong> { clientId });
        }

        // While the room service removes the target, their live Done flags and votes stop counting, as for any
        // departure (implementation.md rule 6). Their saved answers stay. A failed kick gives the seat back.
        private void SuspendForKick(ulong clientId)
        {
            if (_recoveryPaused || !_admittedIdentities.ContainsKey(clientId)) return;
            var now = ServerTime;
            if (_snapshot.Phase == MatchPhase.Ongoing && _roundRules.Advance(now)) SynchronizeRound();
            AdvanceReview(now);
            var inRound = (_snapshot.Phase == MatchPhase.Ongoing || _snapshot.Phase == MatchPhase.WritingLocked) &&
                _roundRules.HasParticipant(clientId);
            var inReview = _snapshot.Phase == MatchPhase.Review && _review.HasParticipant(clientId);
            if (!inRound && !inReview) return;
            var writingLocked = false;
            var writingDone = false;
            var doneAt = 0d;
            if (inRound) _roundRules.TryGetReturnState(clientId, out writingLocked, out writingDone, out doneAt);
            _kickSuspensions[clientId] = new RoundReturnSlot(clientId, _snapshot.CurrentRound, _snapshot.Phase,
                inReview ? _review.OpenCategoryId : null, 0, writingLocked, writingDone, doneAt);
            if (inRound) _roundRules.RemoveParticipant(clientId, now);
            if (inReview) _review.RemoveParticipant(clientId);
            SynchronizeRound();
            AdvanceReview(now);
            if (_snapshot.Phase == MatchPhase.Review) _snapshot.Review = SnapshotReview();
        }

        private void ResumeAfterFailedKick(ulong clientId)
        {
            if (!_kickSuspensions.Remove(clientId, out var slot) || !_admittedIdentities.TryGetValue(clientId, out var identity) ||
                slot.Round != _snapshot.CurrentRound) return;
            var now = ServerTime;
            if (_snapshot.Phase == MatchPhase.Ongoing && slot.Phase == MatchPhase.Ongoing)
                _roundRules.RestoreParticipant(slot.Round, clientId, clientId, identity, slot.WritingLocked, slot.WritingDone, slot.DoneAt, now);
            else if (_snapshot.Phase == MatchPhase.Review && _review.IsOpen)
                _review.RestoreParticipant(slot.Round, clientId, identity, now);
            SynchronizeRound();
            if (_snapshot.Phase == MatchPhase.Review) _snapshot.Review = SnapshotReview();
        }

        public void KickAway(string playerKey) { if (IsSpawned) KickAwayRpc(playerKey); }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void KickAwayRpc(string playerKey, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateHost(sender, false)) return;
            var identity = FindAwayIdentity(playerKey);
            if (identity == null || !_pendingAwayKicks.Add(identity))
            { Reject(sender, "That player is no longer away. Check the roster and try again."); return; }
            PublishState();
            _handler.OnAwayKickRequested(identity, identity);
        }

        public void CompleteAwayKick(string identity, bool removed)
        {
            if (!IsSpawned || !IsServer || identity == null || !_pendingAwayKicks.Remove(identity)) return;
            if (removed)
            {
                _awayPlayers.Remove(identity);
                _roundReturnSlots.Remove(identity);
            }
            PublishState();
        }

        private string FindAwayIdentity(string playerKey)
        {
            if (string.IsNullOrEmpty(playerKey)) return null;
            foreach (var pair in _awayPlayers)
                if (pair.Value.PlayerKey == playerKey) return pair.Key;
            return null;
        }

        // Only a drop is remembered: voluntary leave and kicks remove the player before NGO reports the disconnect.
        private void RememberAway(ulong clientId)
        {
            if (_recoveryPaused || clientId == Unity.Netcode.NetworkManager.ServerClientId ||
                !_admittedIdentities.TryGetValue(clientId, out var identity)) return;
            var row = FindPlayer(clientId);
            if (row == null) return;
            var away = new LobbyPlayer { PlayerKey = row.PlayerKey, DisplayName = row.DisplayName,
                AvatarFace = row.AvatarFace, AvatarColor = row.AvatarColor };
            if (_pendingKicks.Contains(clientId)) _droppedKickTargets[clientId] = (identity, away);
            else _awayPlayers[identity] = away;
        }

        // An away player who has also left the room service can no longer return, so the host no longer needs them.
        private void PruneAwayPlayers(double now)
        {
            if (_awayPlayers.Count == 0 || now < _nextAwayPrune) return;
            _nextAwayPrune = now + AWAY_PRUNE_SECONDS;
            var changed = false;
            foreach (var identity in new List<string>(_awayPlayers.Keys))
            {
                // A seat still held for them (M5) keeps the row too, so the host can remove whoever holds a seat.
                if (_pendingAwayKicks.Contains(identity) || _handler.IsRoomMember(identity) ||
                    _roundReturnSlots.TryGetValue(identity, out var slot) && now < slot.Deadline) continue;
                _awayPlayers.Remove(identity);
                changed = true;
            }
            if (changed) PublishState();
        }

        private LobbyPlayer[] AwayRows()
        {
            var rows = new List<(long Order, LobbyPlayer Row)>(_awayPlayers.Count);
            foreach (var pair in _awayPlayers)
            {
                if (_pendingAwayKicks.Contains(pair.Key)) continue;
                var order = _joinOrder.TryGetValue(pair.Key, out var joined) ? joined : long.MaxValue;
                var profile = ProfileFor(pair.Key);
                rows.Add((order, new LobbyPlayer { PlayerKey = pair.Value.PlayerKey, DisplayName = profile.Name,
                    AvatarFace = profile.Face, AvatarColor = profile.Color }));
            }
            rows.Sort((first, second) => first.Order.CompareTo(second.Order));
            var result = new LobbyPlayer[rows.Count];
            for (var index = 0; index < rows.Count; index++) result[index] = rows[index].Row;
            return result;
        }

        // Request 14: the session publishes the held seats for the room list and removes outsiders who take one.
        private void ReportHeldSeats(double now)
        {
            if (_handler == null || now < _nextHeldSeatsReport) return;
            _nextHeldSeatsReport = now + HELD_SEATS_REPORT_SECONDS;
            var held = SeatHolds.HeldIdentities(_roundReturnSlots, IsAdmittedIdentity, now);
            var key = string.Join(",", held);
            if (key == _reportedHeldSeats) return;
            _reportedHeldSeats = key;
            _handler.OnHeldSeatsChanged(held);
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
        public void SendChat(string text, uint request)
        {
            if (!IsSpawned)
            {
                _handler?.OnChatSendCompleted(request, "Chat is unavailable. Reopen Chat after reconnecting.");
                return;
            }
            if (!ChatSystem.TryValidate(text, out var trimmed, out var error))
            {
                _handler?.OnChatSendCompleted(request, error);
                return;
            }
            SendChatRpc(trimmed, request);
        }

        public void LoadEarlierChat(long beforeSequence)
        {
            if (IsSpawned) LoadEarlierChatRpc(beforeSequence);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SendChatRpc(string text, uint request, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            var author = FindPlayer(sender);
            if (author == null || !TryGetAdmittedIdentity(sender, out var identity))
            {
                ReplyToChatSend(sender, request, "Chat requires a verified room identity. Rejoin if this continues.");
                return;
            }
            if (!_chat.TryAccept(identity, ProfileFor(identity), text, ServerTime, out var error))
            {
                ReplyToChatSend(sender, request, error);
                return;
            }

            var recipients = new List<ulong>(_snapshot.Players.Length);
            foreach (var player in _snapshot.Players)
                if (TryGetAdmittedIdentity(player.ClientId, out _)) recipients.Add(player.ClientId);
            SendChatRange(_chat.Count - 1, _chat.Count, recipients);
            ReplyToChatSend(sender, request, string.Empty);
        }

        private void ReplyToChatSend(ulong clientId, uint request, string error)
        {
            if (clientId == Unity.Netcode.NetworkManager.ServerClientId)
                _handler?.OnChatSendCompleted(request, error);
            else if (NetworkManager.ConnectedClients.ContainsKey(clientId))
                ReceiveChatSendResultRpc(request, error, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveChatSendResultRpc(uint request, string error, RpcParams rpcParams = default)
        {
            if (IsSpawned && !IsServer) _handler?.OnChatSendCompleted(request, error);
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
            if (IsSpawned && IsServer && !_recoveryPaused)
            {
                var now = ServerTime;
                AdvanceMatch(now);
                ApplyHeldProfiles(now);
                PruneAwayPlayers(now);
                ReportHeldSeats(now);
            }
            if (IsSpawned && !IsServer && _identityVerificationRequested && _minimumEpoch > _snapshot.AuthorityEpoch &&
                Time.realtimeSinceStartupAsDouble >= _nextRecoveryIdentityRequest)
            {
                _nextRecoveryIdentityRequest = Time.realtimeSinceStartupAsDouble + 1;
                RequestIdentityRpc();
            }
            if (_historyBuffer != null && Time.unscaledTimeAsDouble >= _historyDeadline)
                FinishHistoryRequest(null, "Round history timed out. Try again.");
        }

        private void AdvanceMatch(double now)
        {
            if (_roundRules == null) return;
            if (_snapshot.Phase == MatchPhase.Review) { AdvanceReview(now); return; }
            if (_snapshot.Phase == MatchPhase.ReviewComplete) { RetryReviewComplete(now); return; }
            if (_snapshot.Phase == MatchPhase.WritingLocked) { RetryWritingLocked(now); return; }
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

        // A failed result publication leaves the match here until the owner publishes it.
        private void RetryReviewComplete(double now)
        {
            if (_roundResultPublished || now < _nextReviewCompleteRetry) return;
            _nextReviewCompleteRetry = now + REVIEW_COMPLETE_RETRY_SECONDS;
            var completedCount = _snapshot.CompletedCategories.Length;
            _handler?.OnReviewComplete(_snapshot.CurrentRound);
            if (_snapshot.Phase != MatchPhase.ReviewComplete || _snapshot.CompletedCategories.Length != completedCount)
                PublishState();
        }

        // QA M6: the lock handoff runs once from SynchronizeRound. If the owner could not start review then,
        // ask it again every second until review opens.
        private void RetryWritingLocked(double now)
        {
            if (_review != null || _notifiedLockedRound != _snapshot.CurrentRound || now < _nextWritingLockedRetry) return;
            _nextWritingLockedRetry = now + REVIEW_COMPLETE_RETRY_SECONDS;
            _handler?.OnWritingLocked(_snapshot.CurrentRound);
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

        public bool IsWritingPending => _roundRules != null && !_roundRules.HasWritingStarted(ServerTime);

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
            if (!IsSpawned || !IsServer || result == null || locked == null ||
                _snapshot.Phase != MatchPhase.Review && _snapshot.Phase != MatchPhase.ReviewComplete ||
                result.Round != _snapshot.CurrentRound || locked.Round != result.Round ||
                locked.CategoryId != result.CategoryId ||
                !Array.Exists(_snapshot.Settings.Categories, category => category.Id == result.CategoryId)) return false;
            if (HasPublishedCategory(result.Round, result.CategoryId)) return false;
            var completed = CategoryScoreSnapshot.Create(result, locked, _publicScorerKeys, _publicProfiles);
            if (completed == null) return false;
            var completedCategories = new List<CategoryScoreSnapshot>(_snapshot.CompletedCategories);
            completedCategories.Add(completed);
            _snapshot.CompletedCategories = completedCategories.ToArray();
            return true;
        }

        public bool HasPublishedCategory(int round, string categoryId) =>
            round == _snapshot.CurrentRound &&
            Array.Exists(_snapshot.CompletedCategories, completed => completed.CategoryId == categoryId);

        public bool MarkRoundResultPublished(int round, ScoreRow[] standings)
        {
            if (!IsSpawned || !IsServer || _snapshot.Phase != MatchPhase.ReviewComplete ||
                _snapshot.CurrentRound != round || _roundResultPublished || standings == null ||
                _snapshot.CompletedCategories.Length != _snapshot.Settings.Categories.Length) return false;
            var publicRows = new ScoreRowSnapshot[standings.Length];
            for (int i = 0; i < standings.Length; i++)
            {
                if (!_publicScorerKeys.TryGetValue(standings[i].Identity, out string key)) return false;
                var profile = ProfileFor(standings[i].Identity);
                publicRows[i] = new ScoreRowSnapshot { PlayerKey = key,
                    DisplayName = profile.Name, AvatarFace = profile.Face, AvatarColor = profile.Color,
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
            // A pending kick target is not an authenticated participant; wait so a failed kick does not leave
            // them watching the next round (QA Low 10). AdvanceMatch retries every frame.
            if (_pendingKicks.Count > 0) return false;
            var participants = AuthenticatedParticipants();
            // QA Low 4: a lone player's answers can't be reviewed by anyone, so the next round waits on the
            // scoreboard until a second player joins or returns (request 13 keeps their points).
            if (participants.Count < MINIMUM_ROUND_PLAYERS) return false;
            if (!_roundRules.BeginNextRound(participants, ServerTime)) return false;
            _roundParticipantIdentities = participants;
            // Slots outlive the round (QA R1): an away player keeps the seat and joins this round on return.
            var now = ServerTime;
            foreach (var key in new List<string>(_roundReturnSlots.Keys))
                if (now >= _roundReturnSlots[key].Deadline) _roundReturnSlots.Remove(key);
            RememberMatchPlayers(participants, now);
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
            _nextWritingLockedRetry = ServerTime + REVIEW_COMPLETE_RETRY_SECONDS;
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
                if (_roundRules.HasParticipant(pair.Key) &&
                    _admittedIdentities.TryGetValue(pair.Key, out var identity) && identity == pair.Value)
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
            if (!ValidateReviewer(sender, round, categoryId)) return;
            AdvanceReview(ServerTime);
            string error = null;
            if (_snapshot.Phase != MatchPhase.Review ||
                !_review.SetVote(sender, round, categoryId, answerId, invalid, ServerTime, out error))
            {
                RejectReview(sender, round, categoryId, error);
                return;
            }
            _snapshot.Review = SnapshotReview();
            PublishState();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void SetReviewDoneRpc(int round, string categoryId, bool done, RpcParams rpcParams = default)
        {
            var sender = rpcParams.Receive.SenderClientId;
            if (!ValidateReviewer(sender, round, categoryId)) return;
            AdvanceReview(ServerTime);
            string error = null;
            if (_snapshot.Phase != MatchPhase.Review ||
                !_review.SetDone(sender, round, categoryId, done, ServerTime, out error))
            {
                RejectReview(sender, round, categoryId, error);
                return;
            }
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

        private bool ValidateReviewer(ulong clientId, int round, string categoryId)
        {
            if (_snapshot.Phase != MatchPhase.Review)
            {
                RejectReview(clientId, round, categoryId, null);
                return false;
            }
            if (_review.HasParticipant(clientId) && TryGetAdmittedIdentity(clientId, out var identity) &&
                _roundParticipantIdentities.TryGetValue(clientId, out var original) && identity == original) return true;
            RejectReview(clientId, round, categoryId, "Only verified active round participants can review.");
            return false;
        }

        private void RejectReview(ulong clientId, int round, string categoryId, string error)
        {
            string message = _snapshot.Phase == MatchPhase.Review
                ? error ?? "Wait for the current category, then use its available controls."
                : "This review category closed. Continue with the current screen.";
            ReceiveReviewErrorRpc(round, categoryId, message, RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveReviewErrorRpc(int round, string categoryId, string message, RpcParams rpcParams = default)
        {
            _handler?.OnReviewRejected(round, categoryId, message);
        }

        private ReviewSnapshot SnapshotReview()
        {
            var review = _review.Snapshot();
            foreach (var answer in review.Answers)
            {
                if (!_roundParticipantIdentities.TryGetValue(answer.AuthorClientId, out var identity)) continue;
                var profile = ProfileFor(identity);
                answer.AuthorDisplayName = profile.Name;
                answer.AuthorAvatarFace = profile.Face;
                answer.AuthorAvatarColor = profile.Color;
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
            publicSnapshot.ClearEmptySections();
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

        private void SendPublicSnapshot(ulong clientId)
        {
            var snapshot = CreatePublicSnapshot();
            if (snapshot.Settings.MaskVulgarWords)
            {
                snapshot = JsonUtility.FromJson<LobbySnapshot>(JsonUtility.ToJson(snapshot));
                snapshot.ClearEmptySections();
                LobbyDisplayProjection.ApplyMask(snapshot);
            }
            ReceiveSnapshotRpc(JsonUtility.ToJson(snapshot), RpcTarget.Single(clientId, RpcTargetUse.Temp));
        }

        private LobbySnapshot CreatePublicSnapshot()
        {
            // Only presentation DTOs cross this boundary. Round and review rule systems retain private inputs.
            return new LobbySnapshot
            {
                RoomLifetime = _snapshot.RoomLifetime,
                Revision = _snapshot.Revision,
                AuthorityEpoch = _snapshot.AuthorityEpoch,
                ChatProjectionRevision = _snapshot.ChatProjectionRevision,
                Settings = _snapshot.Settings,
                Players = _snapshot.Players,
                AwayPlayers = AwayRows(),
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
            snapshot?.ClearEmptySections();
            if (snapshot == null || string.IsNullOrEmpty(snapshot.RoomLifetime) || snapshot.AuthorityEpoch < _minimumEpoch ||
                snapshot.AuthorityEpoch < _snapshot.AuthorityEpoch ||
                snapshot.AuthorityEpoch == _snapshot.AuthorityEpoch && snapshot.Revision <= _snapshot.Revision ||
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
        #region Private recovery
        public void SetMinimumAuthorityEpoch(long epoch)
        {
            _minimumEpoch = epoch;
            if (!IsServer && epoch > _snapshot.AuthorityEpoch) _snapshot = new LobbySnapshot();
        }

        public string FindTransferSuccessor()
        {
            string successor = null;
            var order = long.MaxValue;
            foreach (var pair in _admittedIdentities)
            {
                if (pair.Key == Unity.Netcode.NetworkManager.ServerClientId || !NetworkManager.ConnectedClients.ContainsKey(pair.Key) ||
                    !TryGetAdmittedIdentity(pair.Key, out var identity) || !_joinOrder.TryGetValue(identity, out var joined)) continue;
                if (joined > order || joined == order && string.CompareOrdinal(identity, successor) >= 0) continue;
                order = joined;
                _handler.TryGetPlayerIdentity(pair.Key, out successor);
            }
            return successor;
        }

        public void PauseForHostTransfer()
        {
            _recoveryPausedAt = ServerTime;
            _recoveryPaused = true;
            _hostLeavingVoluntarily = true;
            NotifyHostTransferRpc();
        }

        public void CancelHostTransfer()
        {
            ShiftRecoveryClock();
            _recoveryPaused = false;
            _hostLeavingVoluntarily = false;
            foreach (var clientId in new List<ulong>(_admittedIdentities.Keys))
                if (!NetworkManager.ConnectedClients.ContainsKey(clientId)) RemovePlayer(clientId, allowReturn: true);
            ApplyPendingProfiles();
            NotifyHostTransferCancelledRpc();
            PublishState();
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        private void NotifyHostTransferCancelledRpc()
        {
            _handler?.OnHostTransferCancelled();
        }

        [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
        private void NotifyHostTransferRpc()
        {
            _handler?.OnHostTransferStarting();
        }

        public void RequestTransferReceipt()
        {
            if (IsSpawned && IsClient && !IsServer) RequestTransferReceiptRpc();
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        private void RequestTransferReceiptRpc(RpcParams rpcParams = default)
        {
            if (_recoveryPaused || _snapshot.AuthorityEpoch <= 1) return;
            var client = rpcParams.Receive.SenderClientId;
            ReceiveTransferReceiptRpc(_snapshot.AuthorityEpoch, RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        private void ReceiveTransferReceiptRpc(long epoch, RpcParams rpcParams = default)
        {
            _handler?.OnTransferReceipt(epoch);
        }

        public JObject ExportRecovery()
        {
            if (!IsSpawned || !IsServer) throw new InvalidOperationException("Only the authoritative server captures recovery state.");
            var now = _recoveryPaused ? _recoveryPausedAt : ServerTime;
            var snapshot = JsonUtility.FromJson<LobbySnapshot>(JsonUtility.ToJson(_snapshot));
            snapshot.ClearEmptySections();
            snapshot.ScoreboardDeadline = Math.Max(0, snapshot.ScoreboardDeadline - now);
            if (snapshot.Round != null && snapshot.Round.HasDeadline)
                snapshot.Round.Deadline = Math.Max(0, snapshot.Round.Deadline - now);
            if (snapshot.Round != null && snapshot.Round.Number > 0) snapshot.Round.WritingStartsAt -= now;
            if (snapshot.Review != null) snapshot.Review.Deadline = Math.Max(0, snapshot.Review.Deadline - now);
            // Slot times are stored relative to the capture.
            var slots = new Dictionary<string, RoundReturnSlot>();
            foreach (var pair in _roundReturnSlots) slots.Add(pair.Key, pair.Value.WithTimeOffset(-now));
            return RecoveryJson.Capture(new { Snapshot = snapshot, MaximumPlayers = _maximumPlayers,
                Admitted = _admittedIdentities, Participants = _roundParticipantIdentities,
                ScorerKeys = _publicScorerKeys, Profiles = _publicProfiles, JoinOrder = _joinOrder,
                ReturnSlots = slots, MatchPlayers = _matchPlayers, SourceHostLeaving = _hostLeavingVoluntarily, NotifiedLockedRound = _notifiedLockedRound, ResultPublished = _roundResultPublished,
                Round = _roundRules?.ExportRecovery(now), Review = _review?.ExportRecovery(now),
                Chat = _chat.ExportRecovery(), History = _history.ExportRecovery() });
        }

        // Restores frozen source connection IDs. The transfer owner must rebind verified identities
        // before calling ResumeRecovery; no public snapshot or phase event is replayed during import.
        public void ImportRecovery(JObject state, string previousHost, long epoch)
        {
            if (!IsSpawned || !IsServer) throw new InvalidOperationException("Recovery import requires a new NGO server.");
            var now = ServerTime;
            var snapshot = RecoveryJson.Read<LobbySnapshot>(state, "Snapshot");
            if (snapshot?.Settings == null || string.IsNullOrEmpty(snapshot.RoomLifetime))
                throw new ArgumentException("Incomplete match checkpoint.");
            snapshot.ClearEmptySections();
            var round = state["Round"] is JObject roundState
                ? RoundRules.ImportRecovery(roundState, snapshot.Settings, count => UnityEngine.Random.Range(0, count), now) : null;
            var review = state["Review"] is JObject reviewState ? ReviewSystem.ImportRecovery(reviewState, now) : null;
            var chat = ChatSystem.ImportRecovery(RecoveryJson.Read<JObject>(state, "Chat"));
            var history = HistorySystem.ImportRecovery(RecoveryJson.Read<JObject>(state, "History"));
            var admitted = RecoveryJson.Read<Dictionary<ulong, string>>(state, "Admitted");
            var participants = RecoveryJson.Read<Dictionary<ulong, string>>(state, "Participants");
            var keys = RecoveryJson.Read<Dictionary<string, string>>(state, "ScorerKeys");
            // Checkpoints captured before profiles existed have none; those players get the defaults.
            var profiles = state["Profiles"] != null
                ? RecoveryJson.Read<Dictionary<string, PlayerProfile>>(state, "Profiles")
                : new Dictionary<string, PlayerProfile>();
            var slots = RecoveryJson.Read<Dictionary<string, RoundReturnSlot>>(state, "ReturnSlots");
            snapshot.ScoreboardDeadline += now;
            if (snapshot.Round != null && snapshot.Round.HasDeadline) snapshot.Round.Deadline += now;
            if (snapshot.Round != null && snapshot.Round.Number > 0) snapshot.Round.WritingStartsAt += now;
            if (snapshot.Review != null) snapshot.Review.Deadline += now;
            _maximumPlayers = RecoveryJson.Read<int>(state, "MaximumPlayers");
            // Checkpoints from before request 14 have no flag: the previous host is treated as dropped.
            _previousHostLeftVoluntarily = state["SourceHostLeaving"] != null && RecoveryJson.Read<bool>(state, "SourceHostLeaving");
            _reportedHeldSeats = null;
            _nextHeldSeatsReport = 0;
            _notifiedLockedRound = RecoveryJson.Read<int>(state, "NotifiedLockedRound");
            _roundResultPublished = RecoveryJson.Read<bool>(state, "ResultPublished");
            RecoveryJson.Replace(_joinOrder, RecoveryJson.Read<Dictionary<string, long>>(state, "JoinOrder"));
            _savedAdmissions = admitted;
            _admittedIdentities.Clear();
            snapshot.Players = Array.Empty<LobbyPlayer>();
            snapshot.AwayPlayers = Array.Empty<LobbyPlayer>();
            snapshot.AuthorityEpoch = epoch;
            chat.ClearRecipients();
            RecoveryJson.Replace(_roundParticipantIdentities, participants);
            RecoveryJson.Replace(_publicScorerKeys, keys);
            _publicProfiles.Clear();
            foreach (var identity in keys.Keys)
                _publicProfiles.Add(identity, profiles.TryGetValue(identity, out var saved)
                    ? PlayerProfileRules.Sanitize(saved) : PlayerProfileRules.CreateDefault());
            _roundReturnSlots.Clear();
            foreach (var pair in slots) _roundReturnSlots.Add(pair.Key, pair.Value.WithTimeOffset(now));
            _matchPlayers.Clear();
            // Checkpoints from before QA R1 have no list: the round's players and seat holders stand in for it.
            if (state["MatchPlayers"] != null)
                foreach (var identity in RecoveryJson.Read<string[]>(state, "MatchPlayers")) _matchPlayers.Add(identity);
            else if (snapshot.Phase != MatchPhase.Waiting)
            {
                foreach (var identity in participants.Values) _matchPlayers.Add(identity);
                foreach (var identity in slots.Keys) _matchPlayers.Add(identity);
            }
            _snapshot = snapshot;
            _roundRules = round;
            _review = review;
            _chat = chat;
            _history = history;
            _pendingKicks.Clear();
            _recoveryPaused = true;
            _recoveryPausedAt = now;
            foreach (var identity in new List<string>(_publicProfiles.Keys))
                StoreProfile(identity, _publicProfiles[identity]);
            _nextReviewCompleteRetry = 0;
            _nextWritingLockedRetry = 0;
            AddPlayer(Unity.Netcode.NetworkManager.ServerClientId);
        }

        // isMember: a player the new host must wait for. isBanned: a restored ban, also a kick that was still pending.
        public bool ResumeRecovery(string previousHost, Func<string, bool> isMember, Func<string, bool> isBanned,
            bool allowMissingPlayers)
        {
            if (!IsSpawned || !IsServer || !_recoveryPaused || _savedAdmissions == null) return false;
            var active = new Dictionary<ulong, ulong>();
            var missing = new Dictionary<ulong, string>();
            foreach (var pair in _savedAdmissions)
            {
                var found = false;
                foreach (var rebound in _admittedIdentities)
                {
                    if (rebound.Value != pair.Value) continue;
                    active.Add(pair.Key, rebound.Key);
                    found = true;
                    break;
                }
                if (found) continue;
                missing.Add(pair.Key, pair.Value);
                if (pair.Value != previousHost && !allowMissingPlayers && isMember(pair.Value)) return false;
            }

            var historical = new Dictionary<ulong, ulong>(active);
            var nextHistoricalId = ulong.MaxValue;
            var participants = new Dictionary<ulong, string>();
            foreach (var pair in _roundParticipantIdentities)
            {
                if (!historical.TryGetValue(pair.Key, out var rebound))
                {
                    rebound = nextHistoricalId--;
                    historical.Add(pair.Key, rebound);
                }
                participants.Add(rebound, pair.Value);
            }
            foreach (var key in new List<string>(_roundReturnSlots.Keys))
            {
                var slot = _roundReturnSlots[key];
                if (historical.TryGetValue(slot.ClientId, out var rebound))
                    _roundReturnSlots[key] = slot.WithClient(rebound);
            }
            // Players who were in the match but didn't come back to this host (the crashed host among them) get the
            // same return slot as a player who dropped now (Low 12). The clock shift below moves it past the pause.
            // A host that handed the room over on purpose left voluntarily: its slot holds no seat and it gets no away
            // row, but a rejoin in the same round still gets its own Done and lock back (request 14).
            // A missing player who was in no round (the waiting room, a late joiner) gets its own placeholder too, so
            // a crashed host in the waiting room also holds its seat (request 14).
            foreach (var pair in missing)
            {
                if (isBanned(pair.Value) || _roundReturnSlots.ContainsKey(pair.Value)) continue;
                if (!historical.TryGetValue(pair.Key, out var placeholder)) placeholder = nextHistoricalId--;
                var dropped = SeatHolds.HoldsAfterResume(pair.Value, previousHost, _previousHostLeftVoluntarily);
                if (TryCreateRoundSlot(pair.Key, SeatHolds.HoldUntil(dropped, _recoveryPausedAt), out var slot))
                    _roundReturnSlots[pair.Value] = slot.WithClient(placeholder);
            }
            // A banned player never returns, so it must not hold a seat (M5).
            foreach (var key in new List<string>(_roundReturnSlots.Keys))
                if (isBanned(key)) _roundReturnSlots.Remove(key);
            // QA R2: every player this host holds a seat for is listed as away, so it can also remove them. That
            // covers players missing at resume (the crashed host among them) and players already away before.
            foreach (var pair in _roundReturnSlots)
                if (pair.Value.Deadline > _recoveryPausedAt && !IsAdmittedIdentity(pair.Key) &&
                    _publicScorerKeys.TryGetValue(pair.Key, out var playerKey))
                    _awayPlayers[pair.Key] = new LobbyPlayer { PlayerKey = playerKey };
            _roundParticipantIdentities = participants;
            _roundRules?.RebindRecovery(active, historical);
            _review?.RebindRecovery(active, historical);
            _savedAdmissions = null;
            ShiftRecoveryClock();
            _recoveryPaused = false;
            // Players who came back during the pause skipped their return slot; restore them now (QA R1).
            var resumedAt = ServerTime;
            foreach (var pair in new List<KeyValuePair<ulong, string>>(_admittedIdentities))
                if (_roundReturnSlots.ContainsKey(pair.Value) ||
                    _snapshot.Phase == MatchPhase.Ongoing && _roundRules != null && !_roundRules.HasParticipant(pair.Key))
                    RestoreRoundSlot(pair.Key, pair.Value, resumedAt);
            ApplyPendingProfiles();
            SynchronizeRound();
            foreach (var clientId in new List<ulong>(_admittedIdentities.Keys))
                PublishAdmission(clientId);
            return true;
        }

        private void ShiftRecoveryClock()
        {
            var duration = ServerTime - _recoveryPausedAt;
            _roundRules?.ShiftRecoveryClock(duration);
            _review?.ShiftRecoveryClock(duration);
            _snapshot.ScoreboardDeadline += duration;
            foreach (var key in new List<string>(_roundReturnSlots.Keys))
                _roundReturnSlots[key] = _roundReturnSlots[key].WithTimeOffset(duration);
            if (_roundRules != null) _snapshot.Round = _roundRules.Snapshot();
            if (_review != null && _review.IsOpen) _snapshot.Review = SnapshotReview();
        }
        #endregion
    }
}



