using System;
using System.Threading.Tasks;
using System.Threading;
using System.Collections.Generic;
using System.Globalization;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace NamePlaceThing.Session
{
    public sealed class SessionSystem : MonoBehaviour
    {
        private ISessionHandler _handler;
        private NetworkManager _networkManager;
        private ISession _session;
        private Task _initialization;
        private int _initializationRuns;
        private NetworkTransport _transport;
        private bool _busy;
        private bool _connected;
        private bool _transportFailed;
        private bool _disposed;
        private bool _publishing;
        private CancellationTokenSource _connectionCancellation;
        private Task<string> _releaseTask;
        private RoomSummary[] _rooms = Array.Empty<RoomSummary>();
        private readonly HashSet<string> _bannedIdentities = new HashSet<string>();
        private readonly Dictionary<ulong, string> _verifiedIdentities = new();
        private readonly HashSet<string> _pendingRemovals = new();
        private int _roomGeneration;
        private string _removalReason;
        private const int PACKET_QUEUE_CAPACITY = 1024;
        private const int RECOVERY_CLEANUP_TIMEOUT_SECONDS = 15;
        private const string RECOVERY_FAILED_MESSAGE = "Relay recovery failed. Leave to return to entry and rejoin if the room is still open.";
        private const string IDENTITY_PROOF_KEY = "nptIdentityProof";
        private const string GAME_KEY = "nptGame";
        private const string GAME_VALUE = "name-place-thing-v1";
        private const string STATUS_KEY = "nptStatus";
        private const string ROUND_KEY = "nptRound";
        public string RoomName => _session?.Name ?? string.Empty;
        public bool IsPrivate => _session?.IsPrivate ?? false;
        public int MaximumPlayers => _session?.MaxPlayers ?? 0;
        public int RoomGeneration => _roomGeneration;
        public string LocalPlayerIdentity => AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : string.Empty;
        internal ConnectionAttempt CurrentAttempt { get; private set; }

        public void Initialize(ISessionHandler handler, NetworkManager networkManager)
        {
            _handler = handler;
            _networkManager = networkManager;
            _transport = _networkManager.NetworkConfig.NetworkTransport;
            if (_transport is UnityTransport transport)
            {
                // Match the Sessions Relay protocol below. WSS avoids failed DTLS delivery on restrictive networks.
                transport.UseWebSockets = true;
                // Leave room for packet bursts while an Editor instance briefly stalls.
                transport.MaxPacketQueueSize = Math.Max(transport.MaxPacketQueueSize, PACKET_QUEUE_CAPACITY);
            }
            if (_transport != null) _transport.OnTransportEvent += OnTransportEvent;
            _networkManager.OnTransportFailure += OnTransportFailure;
            _networkManager.OnServerStarted += OnServerStarted;
            _networkManager.OnClientConnectedCallback += OnClientConnected;
            _networkManager.OnClientDisconnectCallback += OnClientDisconnected;
            _networkManager.OnClientStopped += OnClientStopped;
            _ = PrepareServicesAsync();
        }

        #region Connection
        public Task HostAsync() => HostAsync("My room", true, 2);

        public async Task HostAsync(string roomName, bool isPrivate, int maximumPlayers)
        {
            if (_busy || _session != null || _disposed) return;
            var name = roomName?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 40)
            {
                Publish(ConnectionStatus.Error, "Enter a room name of 1-40 characters.");
                return;
            }
            if (maximumPlayers < 2 || maximumPlayers > 20)
            {
                Publish(ConnectionStatus.Error, "Room capacity must be from 2 to 20.");
                return;
            }
            var options = new SessionOptions { Name = name, MaxPlayers = maximumPlayers, IsPrivate = isPrivate };
            options.SessionProperties[GAME_KEY] = new SessionProperty(GAME_VALUE, VisibilityPropertyOptions.Public, PropertyIndex.String1);
            options.SessionProperties[STATUS_KEY] = new SessionProperty("Waiting", VisibilityPropertyOptions.Public);
            options.SessionProperties[ROUND_KEY] = new SessionProperty("0", VisibilityPropertyOptions.Public);
            options.WithRelayNetwork();
            await ConnectAsync(options, null, null);
        }

        public Task JoinAsync(string code) => JoinByCodeAsync(code);

        public async Task JoinByCodeAsync(string code)
        {
            if (_busy || _session != null || _disposed) return;
            if (string.IsNullOrWhiteSpace(code))
            {
                Publish(ConnectionStatus.Error, "Enter a join code.");
                return;
            }
            await ConnectAsync(null, code.Trim().ToUpperInvariant(), null);
        }

        public async Task JoinPublicAsync(string roomId)
        {
            if (_busy || _session != null || _disposed) return;
            RoomSummary? selected = null;
            foreach (var room in _rooms)
            {
                if (room.Id == roomId) selected = room;
            }
            if (!selected.HasValue || !selected.Value.IsJoinable)
            {
                Publish(ConnectionStatus.Error, "This room is unavailable or full. Refresh the room list.");
                return;
            }
            await ConnectAsync(null, null, roomId);
        }

        public async Task RefreshPublicRoomsAsync()
        {
            if (_busy || _session != null || _disposed) return;
            _busy = true;
            _handler?.OnPublicRoomsChanged(_rooms, true, string.Empty);
            try
            {
                await EnsureServicesAsync();
                if (_disposed) return;
                var options = new QuerySessionsOptions { Count = 25 };
                options.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, GAME_VALUE, FilterOperation.Equal));
                var results = await MultiplayerService.Instance.QuerySessionsAsync(options);
                if (_disposed) return;
                var rooms = new List<RoomSummary>();
                foreach (var result in results.Sessions)
                {
                    var ongoing = ReadProperty(result.Properties, STATUS_KEY) == "Ongoing";
                    int.TryParse(ReadProperty(result.Properties, ROUND_KEY), NumberStyles.Integer, CultureInfo.InvariantCulture, out var round);
                    rooms.Add(new RoomSummary(result.Id, result.Name, result.MaxPlayers - result.AvailableSlots,
                        result.MaxPlayers, ongoing, ongoing ? Math.Max(1, round) : 0,
                        !result.IsLocked && result.AvailableSlots > 0));
                }
                _rooms = rooms.ToArray();
                _handler?.OnPublicRoomsChanged(_rooms, false, string.Empty);
            }
            catch (Exception exception)
            {
                if (!_disposed) _handler?.OnPublicRoomsChanged(_rooms, false, "Room refresh failed: " + exception.Message);
            }
            finally { _busy = false; }
        }

        public async Task<bool> PublishRoomStatusAsync(bool ongoing, int currentRound)
        {
            if (_disposed || _publishing || _session == null || !_session.IsHost || !_networkManager.IsServer) return false;
            if ((ongoing && (currentRound < 1 || currentRound > 26)) || (!ongoing && currentRound != 0)) return false;
            _publishing = true;
            try
            {
                var host = _session.AsHost();
                host.SetProperty(STATUS_KEY, new SessionProperty(ongoing ? "Ongoing" : "Waiting", VisibilityPropertyOptions.Public));
                host.SetProperty(ROUND_KEY, new SessionProperty(currentRound.ToString(CultureInfo.InvariantCulture), VisibilityPropertyOptions.Public));
                await host.SavePropertiesAsync();
                if (!_disposed) _handler?.OnRoomStatusPublished(string.Empty);
                return true;
            }
            catch (Exception exception)
            {
                if (!_disposed) _handler?.OnRoomStatusPublished("Room status update failed. Retry: " + exception.Message);
                return false;
            }
            finally { _publishing = false; }
        }

        private async Task ConnectAsync(SessionOptions options, string code, string roomId, string previousAllocationId = null)
        {
            if (_busy || _session != null || _disposed) return;
            _busy = true;
            var previousAttemptFailed = CurrentAttempt?.Failed == true;
            var isRecovery = previousAllocationId != null;
            var operation = options != null ? "host" : roomId != null ? "join_by_id" : "join_by_code";
            var attempt = new ConnectionAttempt(operation, this, isRecovery);
            CurrentAttempt = attempt;
            _transportFailed = false;
            var trigger = isRecovery ? "transport_failure" : previousAttemptFailed ? "user_after_failure" : "user";
            attempt.Record("attempt", "started", detail: $" trigger={trigger} protocol=WSS");
            var generation = ++_roomGeneration;
            var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            _connectionCancellation = cancellation;
            if (!isRecovery) Publish(ConnectionStatus.Connecting, options != null ? "Creating room..." : "Joining room...");
            var stage = "services_auth_wait";
            var stageStartedAt = attempt.ElapsedMs;
            var servicesState = _initialization?.IsCompletedSuccessfully == true ? "ready" :
                _initialization != null ? "in_progress" : "starting";
            attempt.Record(stage, "started", detail: " state=" + servicesState);
            try
            {
                await InitializeForConnectionAsync(cancellation.Token);
                if (_disposed || generation != _roomGeneration) return;
                cancellation.Token.ThrowIfCancellationRequested();
                attempt.Record(stage, "completed", stageStartedAt);
                _bannedIdentities.Clear();
                _verifiedIdentities.Clear();
                _pendingRemovals.Clear();
                _removalReason = null;
                var networkOptions = new NetworkOptions { RelayProtocol = RelayProtocol.WSS };
                if (options != null) options.WithNetworkOptions(networkOptions);
                var joinOptions = new JoinSessionOptions();
                joinOptions.WithNetworkOptions(networkOptions);
                stage = "sessions_relay_ngo";
                stageStartedAt = attempt.ElapsedMs;
                attempt.Record(stage, "started", detail: " relaySubsteps=unobservable sdkRetries=unobservable");
                if (options != null) _session = await MultiplayerService.Instance.CreateSessionAsync(options, cancellation.Token);
                else if (roomId != null) _session = await MultiplayerService.Instance.JoinSessionByIdAsync(roomId, joinOptions, cancellation.Token);
                else _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, joinOptions, cancellation.Token);
                if (_disposed || generation != _roomGeneration)
                {
                    await ReleaseSessionAsync();
                    return;
                }
                if (isRecovery)
                {
                    var allocationId = _session.CurrentPlayer?.AllocationId;
                    if (string.IsNullOrEmpty(allocationId) || allocationId == previousAllocationId)
                        throw new InvalidOperationException("A fresh Relay allocation was unavailable.");
                    attempt.Record("relay_allocation", "replaced");
                }
                attempt.Record(stage, "completed", stageStartedAt);
                _session.RemovedFromSession += OnRemovedFromSession;
                _session.SessionHostChanged += OnSessionHostChanged;
                _connected = _networkManager.IsConnectedClient;
                stage = "ngo_connection";
                stageStartedAt = attempt.ElapsedMs;
                if (!_connected) throw new InvalidOperationException("The network connection ended. Please try again.");
                attempt.RecordNgoConnected("networkmanager_state");
                stage = "lobby_admission";
                stageStartedAt = attempt.ElapsedMs;
                Publish(ConnectionStatus.Connected, "Connected.");
            }
            catch (Exception exception)
            {
                if (_disposed || generation != _roomGeneration)
                {
                    attempt.Finish("cancelled");
                    return;
                }
                var outcome = "failed";
                if (exception is OperationCanceledException)
                    outcome = cancellation.IsCancellationRequested ? "timed_out" : "cancelled";
                attempt.Record(stage, outcome, stageStartedAt, ConnectionAttempt.ExceptionDetail(exception));
                attempt.SetOutcome(outcome);
                var cleanup = ReleaseSessionAsync();
                var cleanupGeneration = _roomGeneration;
                await cleanup;
                if (_disposed || cleanupGeneration != _roomGeneration) return;
                var message = isRecovery ? RECOVERY_FAILED_MESSAGE :
                    exception is OperationCanceledException ? "Connection timed out or was cancelled. Please try again." : "Connection failed: " + exception.Message;
                Publish(isRecovery ? ConnectionStatus.Disconnected : ConnectionStatus.Error, message);
            }
            finally
            {
                if (_disposed || generation != _roomGeneration) attempt.Finish("cancelled");
                cancellation.Dispose();
                if (ReferenceEquals(_connectionCancellation, cancellation))
                {
                    _connectionCancellation = null;
                    _busy = false;
                }
            }
        }

        private async Task InitializeForConnectionAsync(CancellationToken cancellationToken)
        {
            var initialization = EnsureServicesAsync(CurrentAttempt);
            var cancelled = new TaskCompletionSource<bool>();
            using (cancellationToken.Register(() => cancelled.TrySetCanceled()))
            {
                var completed = await Task.WhenAny(initialization, cancelled.Task);
                await completed;
            }
        }

        private async Task PrepareServicesAsync()
        {
            var startedAt = Time.realtimeSinceStartup;
            try
            {
                await EnsureServicesAsync();
                if (!_disposed) Debug.Log($"Services preparation: ready in {Time.realtimeSinceStartup - startedAt:F2}s.", this);
            }
            catch (Exception exception)
            {
                if (!_disposed) Debug.LogWarning("Services preparation failed; a later request can retry." +
                    ConnectionAttempt.ExceptionDetail(exception), this);
            }
        }

        private async Task EnsureServicesAsync(ConnectionAttempt attempt = null)
        {
            if (string.IsNullOrEmpty(Application.cloudProjectId))
                throw new InvalidOperationException("Link this project to Unity Services before hosting or joining.");
            if (_initialization == null)
            {
                _initializationRuns++;
                if (_initializationRuns > 1)
                    attempt?.Record("services_auth_wait", "retry", detail: " trigger=request_after_initialization_failure run=" +
                        _initializationRuns.ToString(CultureInfo.InvariantCulture));
                _initialization = InitializeServicesAsync();
            }
            try { await _initialization; }
            catch { _initialization = null; throw; }
        }

        private static string ReadProperty(IReadOnlyDictionary<string, SessionProperty> properties, string key)
        {
            if (properties != null && properties.TryGetValue(key, out var property)) return property.Value;
            return string.Empty;
        }

        private static async Task InitializeServicesAsync()
        {
            var options = new InitializationOptions();
#if UNITY_EDITOR
            if (Array.IndexOf(Unity.Multiplayer.Playmode.CurrentPlayer.ReadOnlyTags(), "Player2") >= 0)
            {
                // Clone editors share assets; keep their anonymous identities separate.
                var cloneId = Hash128.Compute(Application.dataPath).ToString().Substring(0, 16);
                options.SetProfile("mppm-" + cloneId);
            }
#endif
            await UnityServices.InitializeAsync(options);
            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }
        }
        #endregion

        #region Service membership
        public bool TryGetVerifiedIdentity(ulong clientId, out string identity)
        {
            identity = null;
            if (_session == null || !_networkManager.IsServer) return false;
            if (clientId == NetworkManager.ServerClientId)
            {
                identity = LocalPlayerIdentity;
                return !string.IsNullOrEmpty(identity);
            }
            return _verifiedIdentities.TryGetValue(clientId, out identity) && !IsIdentityBanned(identity);
        }

        public async Task<string> WriteIdentityProofAsync(string challenge)
        {
            var session = _session;
            var generation = _roomGeneration;
            if (session == null || session.IsHost || string.IsNullOrEmpty(challenge) || challenge.Length > 64)
                throw new InvalidOperationException("Room identity verification is unavailable.");
            session.CurrentPlayer.SetProperty(IDENTITY_PROOF_KEY,
                new PlayerProperty(challenge, VisibilityPropertyOptions.Member));
            await session.SaveCurrentPlayerDataAsync();
            if (_session != session || generation != _roomGeneration || !_networkManager.IsConnectedClient)
                throw new InvalidOperationException("The room connection ended during verification.");
            return LocalPlayerIdentity;
        }

        public async Task<bool> VerifyIdentityAsync(ulong clientId, string identity, string challenge)
        {
            var session = _session;
            var generation = _roomGeneration;
            if (!CanVerifyIdentity(clientId, identity, session)) return false;
            await session.RefreshAsync();
            if (_session != session || generation != _roomGeneration || !CanVerifyIdentity(clientId, identity, session)) return false;
            foreach (var player in session.Players)
            {
                if (player.Id != identity) continue;
                return player.Properties.TryGetValue(IDENTITY_PROOF_KEY, out var property) && property.Value == challenge;
            }
            return false;
        }

        private bool CanVerifyIdentity(ulong clientId, string identity, ISession session)
        {
            if (_disposed || session == null || !session.IsHost || !_networkManager.IsServer ||
                !_networkManager.ConnectedClients.ContainsKey(clientId) || string.IsNullOrEmpty(identity) || identity.Length > 128 ||
                identity == LocalPlayerIdentity || IsIdentityBanned(identity) || _verifiedIdentities.ContainsKey(clientId)) return false;
            foreach (var verified in _verifiedIdentities.Values) if (verified == identity) return false;
            return true;
        }

        public bool CommitVerifiedIdentity(ulong clientId, string identity)
        {
            if (!CanVerifyIdentity(clientId, identity, _session) || !IsSessionMember(identity)) return false;
            _verifiedIdentities.Add(clientId, identity);
            return true;
        }

        public void SetRemovalReason(string reason) { _removalReason = reason; }

        public bool IsIdentityBanned(string identity) => !string.IsNullOrEmpty(identity) && _bannedIdentities.Contains(identity);

        public bool IsSessionMember(string identity)
        {
            if (_session == null || string.IsNullOrEmpty(identity)) return false;
            foreach (var player in _session.Players)
            {
                if (player.Id == identity) return true;
            }
            return false;
        }

        public async Task<bool> RemovePlayerAsync(string identity)
        {
            if (_disposed || _session == null || !_session.IsHost || !_networkManager.IsServer ||
                string.IsNullOrEmpty(identity) || identity == LocalPlayerIdentity) return false;
            // Keep the ban even on service failure: a simultaneous join must not regain admission.
            // The owner must authenticate its NGO-to-service identity binding before using this method.
            _bannedIdentities.Add(identity);
            _pendingRemovals.Add(identity);
            var generation = _roomGeneration;
            var session = _session;
            try
            {
                await session.AsHost().RemovePlayerAsync(identity);
                if (_session != session || generation != _roomGeneration) return false;
                _pendingRemovals.Remove(identity);
                return true;
            }
            catch (Exception exception)
            {
                if (_session == session && generation == _roomGeneration)
                    Publish(ConnectionStatus.Connected, "Player removal failed. Retry: " + exception.Message);
                return false;
            }
        }

        public async Task<bool> RetryPendingRemovalAsync(string identity)
        {
            var generation = _roomGeneration;
            var session = _session;
            if (session == null || !session.IsHost || !_pendingRemovals.Contains(identity)) return false;
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                await Task.Delay(attempt * 1000);
                if (_disposed || _session != session || generation != _roomGeneration ||
                    !_pendingRemovals.Contains(identity) || !_networkManager.IsServer) return false;
                var connection = CurrentAttempt;
                var startedAt = connection?.ElapsedMs;
                var detail = " trigger=automatic retryNumber=" + attempt.ToString(CultureInfo.InvariantCulture);
                connection?.Record("member_removal", "retry", detail: detail);
                var removed = await RemovePlayerAsync(identity);
                connection?.Record("member_removal", removed ? "completed" : "failed", startedAt, detail);
                if (removed) return true;
            }
            return false;
        }
        #endregion

        #region Leave and disconnect
        public async Task LeaveAsync()
        {
            if (_busy || _disposed) return;
            _busy = true;
            _connected = false;
            CurrentAttempt?.Record("disconnect", "requested", detail: " source=leave");
            Publish(ConnectionStatus.Leaving, "Leaving session...");
            var error = await ReleaseSessionAsync();
            _busy = false;
            Publish(ConnectionStatus.Entry, error == null ? "Host or enter a join code." : "Disconnected locally. Service cleanup: " + error);
        }

        private Task<string> ReleaseSessionAsync()
        {
            if (_releaseTask != null && !_releaseTask.IsCompleted) return _releaseTask;
            _releaseTask = ReleaseSessionCoreAsync();
            return _releaseTask;
        }

        private async Task<string> ReleaseSessionCoreAsync()
        {
            var attempt = CurrentAttempt;
            if (attempt?.CleanupRecorded == true && _session == null)
                return await ReleaseRoomAsync(null);

            if (attempt != null) attempt.CleanupRecorded = true;
            var cleanupStartedAt = attempt?.ElapsedMs;
            attempt?.Record("cleanup", "started");
            var completed = false;
            try
            {
                var error = await ReleaseRoomAsync(attempt);
                completed = error == null;
                return error;
            }
            finally
            {
                attempt?.Record("cleanup", completed ? "completed" : "failed", cleanupStartedAt);
                attempt?.Finish("cancelled");
            }
        }

        private async Task<string> ReleaseRoomAsync(ConnectionAttempt attempt)
        {
            _roomGeneration++;
            _verifiedIdentities.Clear();
            _pendingRemovals.Clear();
            _connected = false;
            var session = _session;
            _session = null;
            if (session != null)
            {
                session.RemovedFromSession -= OnRemovedFromSession;
                session.SessionHostChanged -= OnSessionHostChanged;
                try
                {
                    if (session.IsHost) await session.AsHost().DeleteAsync();
                    else await session.LeaveAsync();
                }
                catch (Exception exception)
                {
                    attempt?.Record("cleanup_service", "failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                    if (_networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
                    return exception.Message;
                }
            }
            if (_networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            return null;
        }

        private void OnClientConnected(ulong clientId)
        {
            var attempt = CurrentAttempt;
            if (attempt == null || attempt.IsFinished || clientId != _networkManager.LocalClientId) return;
            attempt.RecordNgoConnected("networkmanager_callback");
        }

        private void OnServerStarted()
        {
            CurrentAttempt?.Record("ngo_server", "started", detail: " source=networkmanager_callback");
        }

        private void OnTransportEvent(NetworkEvent eventType, ulong clientId, ArraySegment<byte> payload, float receiveTime)
        {
            var attempt = CurrentAttempt;
            if (attempt == null) return;
            if (eventType == NetworkEvent.Connect && !attempt.IsHost)
                attempt.Record("transport", "connected", detail: " source=transport_callback");
            if (eventType == NetworkEvent.Disconnect)
            {
                var scope = attempt.IsHost ? "peer" : "local";
                attempt.Record("transport", "disconnected", detail: $" scope={scope} code={_transport.DisconnectEvent}");
            }
        }

        private void OnTransportFailure()
        {
            _transportFailed = _connected && string.IsNullOrEmpty(_networkManager.DisconnectReason);
            var frameMs = (Time.unscaledDeltaTime * 1000).ToString("F1", CultureInfo.InvariantCulture);
            var detail = $" source=ngo_transport_failure protocol=WSS server={_networkManager.IsServer}" +
                $" connected={_networkManager.IsConnectedClient} focused={Application.isFocused}" +
                $" unscaledFrameMs={frameMs} sessionConnected={_connected}" +
                $" hasDisconnectReason={!string.IsNullOrEmpty(_networkManager.DisconnectReason)}";
#if UNITY_EDITOR
            detail += $" paused={UnityEditor.EditorApplication.isPaused} compiling={UnityEditor.EditorApplication.isCompiling}";
#endif
            CurrentAttempt?.Record("transport", "failed", detail: detail);
        }

        private void OnClientDisconnected(ulong clientId)
        {
            _verifiedIdentities.Remove(clientId);
            if (_networkManager.IsServer || clientId != _networkManager.LocalClientId) return;
            CurrentAttempt?.Record("ngo_connection", "disconnected", detail: " source=client_callback");
            if (_connected) HandleDisconnect("client_callback");
        }

        private void OnClientStopped(bool wasHost)
        {
            if (_connected) HandleDisconnect("client_stopped");
        }

        private void OnSessionHostChanged(string hostId)
        {
            if (_connected) HandleDisconnect("session_host_changed");
        }

        private void OnRemovedFromSession()
        {
            if (_connected) HandleDisconnect("session_removed");
        }

        private async void HandleDisconnect(string source)
        {
            var attempt = CurrentAttempt;
            attempt?.Record("disconnect", "observed", detail: " source=" + source);
            attempt?.SetOutcome("disconnected");
            var networkReason = _networkManager.DisconnectReason;
            // NGO returns a server-supplied reason in preference to its generated transport diagnostic.
            var serverReason = !string.IsNullOrEmpty(networkReason) &&
                !networkReason.StartsWith("[Disconnect Event]", StringComparison.Ordinal);
            var transportTimeout = source == "client_callback" &&
                _networkManager.DisconnectEvent == NetworkTransport.DisconnectEvents.ProtocolTimeout;
            var relayAllocationInvalid = source == "client_callback" &&
                _networkManager.DisconnectEvent == NetworkTransport.DisconnectEvents.ClosedByRemote &&
                HasInvalidRelayAllocation();
            var transportFailure = (_transportFailed || transportTimeout || relayAllocationInvalid) &&
                (source == "client_callback" || source == "client_stopped");
            var session = _session;
            var allocationId = session?.CurrentPlayer?.AllocationId;
            var canRecover = transportFailure && attempt is { IsHost: false, IsRecovery: false, IsFinished: true, Failed: false } &&
                session != null && !session.IsHost && !string.IsNullOrEmpty(allocationId) &&
                string.IsNullOrEmpty(_removalReason) && !serverReason;
            if (source == "client_callback" || source == "client_stopped")
            {
                attempt?.Record("relay_recovery_eligibility", canRecover ? "eligible" : "ineligible", detail:
                    $" ngoTransportFailure={_transportFailed} transportTimeout={transportTimeout} relayAllocationInvalid={relayAllocationInvalid}" +
                    $" attemptHost={attempt.IsHost} attemptRecovery={attempt.IsRecovery} attemptFinished={attempt.IsFinished}" +
                    $" attemptFailed={attempt.Failed} hasSession={session != null} sessionHost={session?.IsHost == true}" +
                    $" hasAllocationId={!string.IsNullOrEmpty(allocationId)} hasRemovalReason={!string.IsNullOrEmpty(_removalReason)}" +
                    $" hasServerReason={serverReason}");
            }
            _connected = false;
            _busy = true;
            if (canRecover)
            {
                var recoverySource = relayAllocationInvalid ? "relay_allocation_invalid" :
                    transportTimeout ? "protocol_timeout" : "ngo_transport_failure";
                await RecoverRelayAsync(session.Id, allocationId, attempt, recoverySource);
                return;
            }
            var reason = _removalReason;
            if (string.IsNullOrEmpty(reason) && transportFailure && !serverReason)
            {
                reason = attempt?.IsHost == true
                    ? "Relay connection lost. Leave to return to entry and create a new room."
                    : "Relay connection lost. Leave to return to entry, then join again.";
            }
            if (string.IsNullOrEmpty(reason)) reason = networkReason;
            if (string.IsNullOrEmpty(reason) && attempt?.IsRecovery == true) reason = RECOVERY_FAILED_MESSAGE;
            if (string.IsNullOrEmpty(reason)) reason = "The host or connection was lost. Leave to return to entry.";
            Publish(ConnectionStatus.Disconnected, reason);
            await ReleaseSessionAsync();
            _busy = false;
        }

        private bool HasInvalidRelayAllocation()
        {
            if (_transport is not UnityTransport transport) return false;
            // The driver can invalidate Relay and disconnect the peer before NGO receives OnTransportFailure.
            ref var driver = ref transport.GetNetworkDriver();
            return driver.IsCreated && driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid;
        }

        private async Task RecoverRelayAsync(string roomId, string previousAllocationId, ConnectionAttempt attempt, string source)
        {
            Publish(ConnectionStatus.Connecting, "Relay connection lost. Rejoining the room...");
            attempt.Record("relay_recovery", "started", detail: " source=" + source);
            var cleanup = ReleaseSessionAsync();
            var deadline = Time.realtimeSinceStartupAsDouble + RECOVERY_CLEANUP_TIMEOUT_SECONDS;
            var timeout = Task.Delay(TimeSpan.FromSeconds(RECOVERY_CLEANUP_TIMEOUT_SECONDS));
            if (await Task.WhenAny(cleanup, timeout) != cleanup)
            {
                attempt.Record("relay_recovery", "cleanup_timed_out");
                Publish(ConnectionStatus.Disconnected, "Relay recovery timed out waiting for Unity Services. Leave once cleanup completes, or restart the game.");
                await cleanup;
                _busy = false;
                return;
            }

            var cleanupError = await cleanup;
            // NGO can still be completing its end-of-frame shutdown after Sessions has left.
            while (!_disposed && (_networkManager.IsListening || _networkManager.ShutdownInProgress) &&
                Time.realtimeSinceStartupAsDouble < deadline)
                await Task.Yield();

            _busy = false;
            if (_disposed) return;
            if (cleanupError != null || _networkManager.IsListening || _networkManager.ShutdownInProgress)
            {
                attempt.Record("relay_recovery", "cleanup_failed");
                Publish(ConnectionStatus.Disconnected, RECOVERY_FAILED_MESSAGE);
                return;
            }

            await ConnectAsync(null, null, roomId, previousAllocationId);
        }

        private void OnDestroy()
        {
            _disposed = true;
            _connectionCancellation?.Cancel();
            if (_transport != null) _transport.OnTransportEvent -= OnTransportEvent;
            if (_networkManager != null)
            {
                _networkManager.OnTransportFailure -= OnTransportFailure;
                _networkManager.OnServerStarted -= OnServerStarted;
                _networkManager.OnClientConnectedCallback -= OnClientConnected;
                _networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
                _networkManager.OnClientStopped -= OnClientStopped;
            }
            _handler = null;
            _ = ReleaseSessionAsync();
        }
        #endregion

        #region Presentation
        private void Publish(ConnectionStatus status, string message)
        {
            if (_disposed) return;
            _handler?.OnSessionChanged(status, message, _session?.Code ?? string.Empty, _connected && _session != null && _session.IsHost && _networkManager.IsServer);
        }
        #endregion
    }
}


