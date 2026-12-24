using System;
using System.Threading.Tasks;
using System.Threading;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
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
        private IMigrationDataHandler _migrationData;
        private const double RECOVERY_UPLOAD_SECONDS = 5;
        private const double RECOVERY_READBACK_SECONDS = 20;
        // A voluntary transfer stores the paused match itself; the service's answer to that upload is the receipt.
        private const double TRANSFER_CONFIRMATION_SECONDS = 15;
        // Clients wait longer than the host's budget, so a failed transfer's cancel always reaches them first.
        private const double TRANSFER_CLIENT_WAIT_SECONDS = TRANSFER_CONFIRMATION_SECONDS + 10;
        // The SDK uploads one checkpoint at a time; one interval plus a second lets an upload from before the pause finish.
        private const double TRANSFER_UPLOAD_SETTLE_SECONDS = RECOVERY_UPLOAD_SECONDS + 1;
        private const int TRANSFER_UPLOAD_FIRST_RETRY_MS = 1000;
        private const int TRANSFER_SDK_HEAD_START_MS = 1500;
        private const double RATE_LIMIT_BACKOFF_SECONDS = 30;
        private const double MAX_READBACK_BACKOFF_SECONDS = 120;
        // Identity admission must finish inside the host's 20-second challenge: 1 s, 2 s and 4 s waits plus up to 50% jitter.
        private const int ADMISSION_RETRY_ATTEMPTS = 4;
        private const int ADMISSION_FIRST_RETRY_MS = 1000;
        private readonly System.Random _retryJitter = new System.Random();
        private bool _readingRecovery;
        private double _nextRecoveryRead;
        private double _recoveryReadBackoffUntil;
        private int _recoveryReadRateLimits;
        public int RecoveryReadbackAttempts { get; private set; }
        public double RecoveryReadbackDelay => Math.Max(0, _nextRecoveryRead - Time.realtimeSinceStartupAsDouble);
        public string RecoveryStorageError { get; private set; }
        public string RecoveryRoomId => _session?.Id ?? string.Empty;
        public bool IsRecoveryHost => _session != null && _session.IsHost && _networkManager.IsServer && _admitted;
        public void ConfigureRecovery(IMigrationDataHandler migrationData) { _migrationData = migrationData; }
        private NetworkManager _networkManager;
        private ISession _session;
        private Task _initialization;
        private int _initializationRuns;
        private NetworkTransport _transport;
        private bool _busy;
        private bool _connected;
        private bool _admitted;
        private TaskCompletionSource<string> _admission;
        private double _recoveryDeadline;
        private double _hostWaitDeadline;
        private string _roomAuthority;
        private bool _migrationReady;
        private bool _authorityImported;
        private bool _voluntaryTransfer;
        private bool _hostWaitFailed;
        private bool _transferConfirmed;
        private bool _transferAnnounced;
        private string _pendingHost;
        private double _nextTransferReceipt;
        public bool IsMigrating => _session != null && _session.Host != _roomAuthority;
        public bool IsStartingRecoveredAuthority => IsMigrating && _session.IsHost;
        public bool CanRestoreAuthority => IsStartingRecoveredAuthority && _networkManager.IsServer;
        private bool _expiredReturnCleanup;
        private bool _leftExpiredReturn;
        private RelayAllocationId? _clientAllocation;
        private double? _transportFailureAt;
        private bool _transportFailed;
        private bool _disposed;
        private bool _publishing;
        private CancellationTokenSource _connectionCancellation;
        private Task<string> _releaseTask;
        private RoomSummary[] _rooms = Array.Empty<RoomSummary>();
        private readonly TransportProbe _transportProbe = new TransportProbe();
        private readonly HashSet<string> _bannedIdentities = new HashSet<string>();
        private readonly Dictionary<ulong, string> _verifiedIdentities = new();
        private readonly HashSet<string> _pendingRemovals = new();
        private int _roomGeneration;
        private string _removalReason;
        private const int PACKET_QUEUE_CAPACITY = 1024;
        // Relay transport protocol. UDP/DTLS keeps no TCP, TLS or WebSocket stream that can fail underneath Relay.
        private const RelayProtocol RELAY_PROTOCOL = RelayProtocol.DTLS;
        private const int RECOVERY_SECONDS = 20;
        // A client's own outage: the host keeps the room, so the client keeps trying to return for this long.
        private const int CLIENT_RETURN_SECONDS = 60;
        private const int CLIENT_RETURN_RETRY_MS = 2000;
        // A crashed host stays the Lobby host until the service's "Disconnect Host Migration Time" (Unity Dashboard,
        // per environment) has passed, so clients whose host went silent stay in the room and wait for the election.
        // Measured live with identical game code: on 2026-12-23 the election came 138-165 s after the host went silent,
        // on 2026-12-24 after 26-37 s. This wait starts at this client's 30 s transport timeout and covers the slow
        // case. It costs nothing when elections are fast: a host change ends the wait and starts the restore at once,
        // so the length only matters when no election comes at all.
        private const double HOST_LOSS_WAIT_SECONDS = 170;
        // Clients that lose the same host time out within about a second of each other; a lone report after this
        // long means the outage was this client's own.
        private const double HOST_LOSS_CONFIRM_SECONDS = 12;
        private const int HOST_LOSS_POLL_MS = 2000;
        private const long HOST_LOSS_REPORT_MAX_AGE_SECONDS = 60;
        private const string HOST_LOSS_REPORT_KEY = "nptHostLost";
        private double _hostLossWaitSeconds = HOST_LOSS_WAIT_SECONDS;
        // Set while a client waits for an election after its host went silent. If no host change comes,
        // the silence may have been this client's own fault, so it tries to return instead of giving up.
        private bool _hostLossWait;
        private bool _probingHostLoss;
        private const string RECOVERY_FAILED_MESSAGE = "Couldn't get you back into the room. Try joining again.";
        private const string IDENTITY_PROOF_KEY = "nptIdentityProof";
        private const string GAME_KEY = "nptGame";
        private const string GAME_VALUE = "name-place-thing-v1";
        private const string STATUS_KEY = "nptStatus";
        private const string ROUND_KEY = "nptRound";
        // Private: only the room's host can set and read it. Each new authority stores a new key.
        private const string RECOVERY_KEY = "nptRecoveryKey";
        // The key a successor restored with. Storage stays sealed with it until that successor's first capture.
        private const string RECOVERY_SEALING_KEY = "nptRecoverySealingKey";
        private const int RECOVERY_KEY_BYTES = 32;
        private const double RECOVERY_KEY_RETRY_SECONDS = 2;
        private const double RECOVERY_KEY_REFRESH_SECONDS = 1;
        private bool _refreshingRecoveryKey;
        private readonly SemaphoreSlim _propertySave = new SemaphoreSlim(1, 1);
        private ISession _keySession;
        private string _keyText;
        private string _sealingKeyText;
        private double _nextRecoveryKeyRefresh;
        private bool _recoveryKeyMissing;
        // The SDK upload loop stops for good after one failed upload; see TickRecoveryUploadWatchdog.
        private const double RECOVERY_UPLOAD_STALL_SECONDS = 3 * RECOVERY_UPLOAD_SECONDS + 10;
        private int _uploadWatchGeneration = -1;
        private long _uploadWatchCalls;
        private double _uploadWatchSeenAt;
        private bool _manualRecoveryUpload;
        private bool _uploadingRecovery;
        private double _nextManualRecoveryUpload;
        private double _recoveryUploadBackoffUntil;
        private int _recoveryUploadRateLimits;
        // A host whose network dropped leaves the room so the Lobby elects another host.
        private const double STEP_DOWN_RETRY_SECONDS = 2;
        private bool _steppingDown;
        private ISession _stepDownSession;
        private Task _stepDownLeave;
        private string _stepDownCode;
        public string RoomName => _session?.Name ?? string.Empty;
        public bool IsPrivate => _session?.IsPrivate ?? false;
        public int MaximumPlayers => _session?.MaxPlayers ?? 0;
        public int RoomGeneration => _roomGeneration;
        public int RecoverySecondsRemaining => Math.Max(0, (int)Math.Ceiling(
            Math.Max(_recoveryDeadline, _hostWaitDeadline) - Time.realtimeSinceStartupAsDouble));
        public bool IsExpiredReturnCleaningUp => _expiredReturnCleanup;
        public string LocalPlayerIdentity => AuthenticationService.Instance.IsSignedIn ? AuthenticationService.Instance.PlayerId : string.Empty;
        internal ConnectionAttempt CurrentAttempt { get; private set; }

        public void Initialize(ISessionHandler handler, NetworkManager networkManager)
        {
            _handler = handler;
            _networkManager = networkManager;
            _transport = _networkManager.NetworkConfig.NetworkTransport;
            _transportProbe.Initialize(networkManager);
            if (_transport is UnityTransport transport)
            {
                // Match the Sessions Relay protocol below.
                transport.UseWebSockets = RELAY_PROTOCOL == RelayProtocol.WSS;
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
            if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return;
            var name = roomName?.Trim();
            if (string.IsNullOrEmpty(name) || name.Length > 40)
            {
                Publish(ConnectionStatus.Error, "Give your room a name (up to 40 letters).");
                return;
            }
            if (maximumPlayers < 2 || maximumPlayers > 20)
            {
                Publish(ConnectionStatus.Error, "Choose between 2 and 20 players.");
                return;
            }
            var options = new SessionOptions { Name = name, MaxPlayers = maximumPlayers, IsPrivate = isPrivate };
            options.SessionProperties[GAME_KEY] = new SessionProperty(GAME_VALUE, VisibilityPropertyOptions.Public, PropertyIndex.String1);
            options.SessionProperties[STATUS_KEY] = new SessionProperty("Waiting", VisibilityPropertyOptions.Public);
            options.SessionProperties[ROUND_KEY] = new SessionProperty("0", VisibilityPropertyOptions.Public);
            options.WithRelayNetwork();
            if (_migrationData != null)
                options.WithHostMigration(_migrationData, TimeSpan.FromSeconds(RECOVERY_UPLOAD_SECONDS), TimeSpan.FromSeconds(10));
            await ConnectAsync(options, null, null);
        }

        public Task JoinAsync(string code) => JoinByCodeAsync(code);

        public async Task JoinByCodeAsync(string code)
        {
            if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return;
            if (string.IsNullOrWhiteSpace(code))
            {
                Publish(ConnectionStatus.Error, "Type in a room code.");
                return;
            }
            await ConnectAsync(null, code.Trim().ToUpperInvariant(), null);
        }

        public async Task JoinPublicAsync(string roomId)
        {
            if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return;
            RoomSummary? selected = null;
            foreach (var room in _rooms)
            {
                if (room.Id == roomId) selected = room;
            }
            if (!selected.HasValue || !selected.Value.IsJoinable)
            {
                Publish(ConnectionStatus.Error, "That room is full or closed. Tap Refresh to see what's open.");
                return;
            }
            await ConnectAsync(null, null, roomId);
        }

        public async Task RefreshPublicRoomsAsync()
        {
            if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return;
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
                    var status = ReadProperty(result.Properties, STATUS_KEY);
                    var ongoing = status == nameof(RoomListingStatus.Ongoing);
                    var finished = status == nameof(RoomListingStatus.Finished);
                    int.TryParse(ReadProperty(result.Properties, ROUND_KEY), NumberStyles.Integer, CultureInfo.InvariantCulture, out var round);
                    rooms.Add(new RoomSummary(result.Id, result.Name, result.MaxPlayers - result.AvailableSlots,
                        result.MaxPlayers, ongoing, ongoing ? Math.Max(1, round) : 0,
                        !result.IsLocked && result.AvailableSlots > 0 && !finished, finished));
                }
                _rooms = rooms.ToArray();
                _handler?.OnPublicRoomsChanged(_rooms, false, string.Empty);
            }
            catch (Exception exception)
            {
                if (!_disposed)
                {
                    Debug.LogWarning("Public rooms refresh failed: " + ConnectionAttempt.ExceptionDetail(exception), this);
                    _handler?.OnPublicRoomsChanged(_rooms, false, "Public rooms refresh failed.");
                }
            }
            finally { _busy = false; }
        }

        public async Task<bool> PublishRoomStatusAsync(RoomListingStatus status, int currentRound)
        {
            if (_disposed || _publishing || _session == null || !_session.IsHost || !_networkManager.IsServer) return false;
            var ongoing = status == RoomListingStatus.Ongoing;
            if ((ongoing && (currentRound < 1 || currentRound > 26)) || (!ongoing && currentRound != 0)) return false;
            _publishing = true;
            try
            {
                await SaveHostPropertiesAsync(_session, host =>
                {
                    host.SetProperty(STATUS_KEY, new SessionProperty(status.ToString(), VisibilityPropertyOptions.Public));
                    host.SetProperty(ROUND_KEY, new SessionProperty(currentRound.ToString(CultureInfo.InvariantCulture),
                        VisibilityPropertyOptions.Public));
                });
                if (!_disposed) _handler?.OnRoomStatusPublished(string.Empty);
                return true;
            }
            catch (Exception exception)
            {
                if (!_disposed)
                {
                    Debug.LogWarning("Room status update failed: " + ConnectionAttempt.ExceptionDetail(exception), this);
                    _handler?.OnRoomStatusPublished("Room status update failed.");
                }
                return false;
            }
            finally { _publishing = false; }
        }

        private async Task<string> ConnectAsync(SessionOptions options, string code, string roomId,
            RelayAllocationId? previousAllocationId = null, string previousHost = null, CancellationToken recoveryToken = default)
        {
            if (_busy || _session != null || _disposed) return null;
            _busy = true;
            var previousAttemptFailed = CurrentAttempt?.Failed == true;
            var isRecovery = previousAllocationId != null;
            var operation = options != null ? "host" : roomId != null ? "join_by_id" : "join_by_code";
            var attempt = new ConnectionAttempt(operation, this, isRecovery);
            CurrentAttempt = attempt;
            _transportFailed = false;
            _transportFailureAt = null;
            var trigger = isRecovery ? "transport_failure" : previousAttemptFailed ? "user_after_failure" : "user";
            attempt.Record("attempt", "started", detail: $" trigger={trigger} protocol={RELAY_PROTOCOL}");
            var generation = ++_roomGeneration;
            var cancellation = CancellationTokenSource.CreateLinkedTokenSource(recoveryToken);
            if (!isRecovery) cancellation.CancelAfter(TimeSpan.FromSeconds(45));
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
                if (_disposed || generation != _roomGeneration) return null;
                cancellation.Token.ThrowIfCancellationRequested();
                attempt.Record(stage, "completed", stageStartedAt);
                _bannedIdentities.Clear();
                _verifiedIdentities.Clear();
                _pendingRemovals.Clear();
                _removalReason = null;
                var networkOptions = new NetworkOptions { RelayProtocol = RELAY_PROTOCOL };
                if (options != null) options.WithNetworkOptions(networkOptions);
                var joinOptions = new JoinSessionOptions();
                if (_migrationData != null)
                    joinOptions.WithHostMigration(_migrationData, TimeSpan.FromSeconds(RECOVERY_UPLOAD_SECONDS), TimeSpan.FromSeconds(10));
                joinOptions.WithNetworkOptions(networkOptions);
                if (options == null)
                {
                    await LeaveStaleMembershipsAsync(roomId, attempt);
                    if (_disposed || generation != _roomGeneration) return null;
                    cancellation.Token.ThrowIfCancellationRequested();
                }
                stage = "sessions_relay_ngo";
                stageStartedAt = attempt.ElapsedMs;
                attempt.Record(stage, "started", detail: " relaySubsteps=unobservable sdkRetries=unobservable");
                if (options != null) _session = await MultiplayerService.Instance.CreateSessionAsync(options, cancellation.Token);
                else if (roomId != null) _session = await MultiplayerService.Instance.JoinSessionByIdAsync(roomId, joinOptions, cancellation.Token);
                else _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, joinOptions, cancellation.Token);
                if (_disposed || generation != _roomGeneration)
                {
                    await ReleaseSessionAsync();
                    return null;
                }
                cancellation.Token.ThrowIfCancellationRequested();
                _clientAllocation = options == null ? GetClientAllocation() : null;
                if (options != null && _migrationData != null)
                {
                    var info = await Unity.Services.Lobbies.LobbyService.Instance.GetMigrationDataInfoAsync(_session.Id);
                    if (_disposed || generation != _roomGeneration) return null;
                    _handler?.OnRecoveryStorageLimit(info.MaxSize);
                    _nextRecoveryRead = Math.Max(_recoveryReadBackoffUntil,
                        Time.realtimeSinceStartupAsDouble + RECOVERY_READBACK_SECONDS);
                    _ = PersistRecoveryKeyAsync(_session, generation);
                }
                if (isRecovery)
                {
                    if (_session.Host != previousHost)
                        return "The host left the game.";
                    if (!_clientAllocation.HasValue || _clientAllocation == previousAllocationId)
                        throw new InvalidOperationException("A fresh Relay allocation was unavailable.");
                    attempt.Record("relay_allocation", "replaced");
                }
                attempt.Record(stage, "completed", stageStartedAt);
                _session.RemovedFromSession += OnRemovedFromSession;
                _roomAuthority = _session.Host;
                _session.SessionHostChanged += OnSessionHostChanged;
                _session.SessionMigrated += OnSessionMigrated;
                _session.Network.MigrationFailed += OnMigrationFailed;
                _connected = _networkManager.IsConnectedClient;
                stage = "ngo_connection";
                stageStartedAt = attempt.ElapsedMs;
                if (!_connected) throw new InvalidOperationException("Lost connection. Please try again.");
                attempt.RecordNgoConnected("networkmanager_state");
                stage = "lobby_admission";
                stageStartedAt = attempt.ElapsedMs;
                if (!isRecovery) cancellation.CancelAfter(TimeSpan.FromSeconds(30));
                var admission = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
                _admission = admission;
                Publish(ConnectionStatus.Admitting, "Verifying room identity and synchronizing lobby...");
                using (cancellation.Token.Register(() => admission.TrySetCanceled()))
                {
                    var rejection = await admission.Task;
                    if (rejection != null)
                    {
                        attempt.Record(stage, "rejected", stageStartedAt);
                        attempt.Finish("rejected");
                        if (isRecovery) return rejection;
                        await ReleaseSessionAsync();
                        Publish(ConnectionStatus.Disconnected, rejection);
                    }
                }
                return null;
            }
            catch (Exception exception)
            {
                if (_disposed || generation != _roomGeneration)
                {
                    attempt.Finish("cancelled");
                    return null;
                }
                var outcome = "failed";
                if (exception is OperationCanceledException)
                    outcome = cancellation.IsCancellationRequested ? "timed_out" : "cancelled";
                attempt.Record(stage, outcome, stageStartedAt, ConnectionAttempt.ExceptionDetail(exception));
                attempt.SetOutcome(outcome);
                attempt.Finish(outcome);
                if (isRecovery)
                {
                    if (exception is SessionException serviceError)
                    {
                        if (serviceError.Error == SessionError.SessionNotFound || serviceError.Error == SessionError.SessionDeleted)
                            return "That room has closed.";
                        if (serviceError.Error == SessionError.Forbidden)
                            return "Couldn't rejoin that room.";
                    }
                    return null;
                }
                var cleanup = ReleaseSessionAsync();
                var cleanupGeneration = _roomGeneration;
                await cleanup;
                if (_disposed || cleanupGeneration != _roomGeneration) return null;
                bool timedOut = exception is OperationCanceledException;
                var conflict = exception is SessionException { Error: SessionError.SessionConflict };
                var message = conflict
                    ? "You're still listed in that room from before. Wait a moment and try again."
                    : options != null
                    ? (timedOut ? "Creating the room took too long. Please try again." : "Couldn't create the room. Check your internet and try again.")
                    : roomId != null
                        ? "Couldn't join that room. It may be full — tap Refresh and pick another."
                        : "Couldn't find that room. Check the code and try again.";
                Publish(ConnectionStatus.Error, message);
                return null;
            }
            finally
            {
                if (_disposed || generation != _roomGeneration) attempt.Finish("cancelled");
                cancellation.Dispose();
                if (ReferenceEquals(_connectionCancellation, cancellation))
                {
                    _connectionCancellation = null;
                    _admission = null;
                    _busy = false;
                }
            }
        }

        public bool ConfirmAdmission()
        {
            if (!_connected || !_networkManager.IsConnectedClient ||
                (_recoveryDeadline > 0 && Time.realtimeSinceStartupAsDouble >= _recoveryDeadline)) return false;
            if (_admitted) return true;
            if (_migrationReady && _hostWaitDeadline > Time.realtimeSinceStartupAsDouble)
            {
                _admitted = true;
                CurrentAttempt?.Record("host_migration", "snapshot_admitted");
                _roomAuthority = _session.Host;
                ClearHostWait();
                return true;
            }
            if (_connectionCancellation?.IsCancellationRequested != false || _admission?.TrySetResult(null) != true)
                return false;
            _admitted = true;
            return true;
        }

        // A Sessions join that fails after its Lobby join (for example when lobby events can't connect) leaves this
        // player listed in the room. Joining again as a listed member fails inside the SDK's conflict resolver,
        // so remove any leftover membership first. Failures here are logged and never block the join.
        private async Task LeaveStaleMembershipsAsync(string roomId, ConnectionAttempt attempt)
        {
            var playerId = LocalPlayerIdentity;
            if (string.IsNullOrEmpty(playerId)) return;
            var lobbies = Unity.Services.Lobbies.LobbyService.Instance;
            try
            {
                List<string> rooms;
                if (roomId != null) rooms = new List<string> { roomId };
                else rooms = await lobbies.GetJoinedLobbiesAsync();
                foreach (var room in rooms)
                {
                    try
                    {
                        await lobbies.RemovePlayerAsync(room, playerId);
                        attempt?.Record("stale_membership", "removed");
                    }
                    catch (Unity.Services.Lobbies.LobbyServiceException exception) when (IsMissingMembership(exception))
                    {
                        // Not listed there: nothing to clean.
                    }
                    catch (Exception exception)
                    {
                        attempt?.Record("stale_membership", "cleanup_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                    }
                }
            }
            catch (Exception exception)
            {
                attempt?.Record("stale_membership", "cleanup_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
            }
        }

        private static bool IsMissingMembership(Unity.Services.Lobbies.LobbyServiceException exception)
        {
            var reason = exception.Reason;
            return reason == Unity.Services.Lobbies.LobbyExceptionReason.PlayerNotFound ||
                reason == Unity.Services.Lobbies.LobbyExceptionReason.LobbyNotFound ||
                reason == Unity.Services.Lobbies.LobbyExceptionReason.EntityNotFound;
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
            if (_session == null || !_session.IsHost || !_networkManager.IsServer) return false;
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
            await RetryWhenRateLimitedAsync(session.SaveCurrentPlayerDataAsync, "identity_proof_write",
                () => _session == session && generation == _roomGeneration);
            if (_session != session || generation != _roomGeneration || !_networkManager.IsConnectedClient)
                throw new InvalidOperationException("The room connection ended during verification.");
            return LocalPlayerIdentity;
        }

        public async Task<bool> VerifyIdentityAsync(ulong clientId, string identity, string challenge)
        {
            var session = _session;
            var generation = _roomGeneration;
            if (!CanVerifyIdentity(clientId, identity, session)) return false;
            await RetryWhenRateLimitedAsync(session.RefreshAsync, "peer_identity_verification",
                () => _session == session && generation == _roomGeneration && CanVerifyIdentity(clientId, identity, session));
            if (_session != session || generation != _roomGeneration || !CanVerifyIdentity(clientId, identity, session)) return false;
            foreach (var player in session.Players)
            {
                if (player.Id != identity) continue;
                return player.Properties.TryGetValue(IDENTITY_PROOF_KEY, out var property) && property.Value == challenge;
            }
            return false;
        }

        private async Task RetryWhenRateLimitedAsync(Func<Task> request, string stage, Func<bool> isStillCurrent)
        {
            var delay = ADMISSION_FIRST_RETRY_MS;
            for (var retry = 1; ; retry++)
            {
                try
                {
                    await request();
                    return;
                }
                catch (Exception exception) when (IsRateLimited(exception) && retry < ADMISSION_RETRY_ATTEMPTS)
                {
                    var wait = delay + _retryJitter.Next(delay / 2);
                    CurrentAttempt?.Record(stage, "rate_limited_retry", detail: FormattableString.Invariant(
                        $" retryNumber={retry} delayMs={wait}"));
                    await Task.Delay(wait);
                    if (_disposed || !isStillCurrent())
                        throw new InvalidOperationException("The room connection ended during verification.");
                    delay *= 2;
                }
            }
        }

        private static bool IsRateLimited(Exception exception)
        {
            if (exception is SessionException session) return session.Error == SessionError.RateLimitExceeded;
            if (exception is RequestFailedException request) return request.ErrorCode == 429 || request.ErrorCode % 1000 == 429;
            return false;
        }

        private bool CanVerifyIdentity(ulong clientId, string identity, ISession session)
        {
            if (_disposed || session == null || !session.IsHost || !_networkManager.IsServer ||
                !_networkManager.ConnectedClients.ContainsKey(clientId) || string.IsNullOrEmpty(identity) || identity.Length > 128 ||
                identity == LocalPlayerIdentity || IsIdentityBanned(identity) || _pendingRemovals.Contains(identity) ||
                _verifiedIdentities.ContainsKey(clientId)) return false;
            return true;
        }

        public ulong? FindVerifiedConnection(string identity)
        {
            foreach (var verified in _verifiedIdentities)
                if (verified.Value == identity) return verified.Key;
            return null;
        }

        public bool CommitVerifiedIdentity(ulong clientId, string identity, ulong? replaceClientId)
        {
            if (!CanVerifyIdentity(clientId, identity, _session) || !IsSessionMember(identity)) return false;
            var existing = FindVerifiedConnection(identity);
            if (existing.HasValue && existing != replaceClientId) return false;
            if (existing.HasValue) _verifiedIdentities.Remove(existing.Value);
            _verifiedIdentities.Add(clientId, identity);
            return true;
        }

        public void SetRemovalReason(string reason) { _removalReason = reason; }

        public bool IsIdentityBanned(string identity) => !string.IsNullOrEmpty(identity) && _bannedIdentities.Contains(identity);

        // Server-only state for the protected room recovery snapshot.
        public string[] CopyKickBans()
        {
            if (!_networkManager.IsServer) return Array.Empty<string>();
            var identities = new string[_bannedIdentities.Count];
            _bannedIdentities.CopyTo(identities);
            Array.Sort(identities, StringComparer.Ordinal);
            return identities;
        }

        public bool RestoreKickBans(IEnumerable<string> identities)
        {
            if (_session == null || !_session.IsHost || !_networkManager.IsServer || identities == null) return false;
            foreach (var identity in identities)
                if (!string.IsNullOrEmpty(identity)) _bannedIdentities.Add(identity);
            return true;
        }

        // For a kicked player who has already left the room service: there is nothing to remove there, so the
        // ban is the whole kick (QA Low 9). It is exported with the other kick bans.
        public bool BanIdentity(string identity)
        {
            if (_disposed || _session == null || !_session.IsHost || !_networkManager.IsServer ||
                string.IsNullOrEmpty(identity) || identity == LocalPlayerIdentity) return false;
            _bannedIdentities.Add(identity);
            return true;
        }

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
            // Keep admission closed during the request. Commit a room ban only after service removal succeeds.
            _pendingRemovals.Add(identity);
            var generation = _roomGeneration;
            var session = _session;
            try
            {
                await session.AsHost().RemovePlayerAsync(identity);
                if (_session != session || generation != _roomGeneration) return false;
                _bannedIdentities.Add(identity);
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
            if (_session == session && generation == _roomGeneration) _pendingRemovals.Remove(identity);
            return false;
        }
        #endregion

        #region Leave and disconnect
        public async Task<bool> TransferHostAsync(string successor, long generatedRevision, Action pause, Action cancelPause)
        {
            var session = _session;
            if (!IsRecoveryHost || _busy || !IsSessionMember(successor)) return false;
            _busy = true;
            _voluntaryTransfer = true;
            var revision = generatedRevision;
            var deadline = Time.realtimeSinceStartupAsDouble + TRANSFER_CONFIRMATION_SECONDS;
            pause();
            Publish(ConnectionStatus.TransferringHost, "Saving the match before transferring host…");
            try
            {
                await StoreTransferCheckpointAsync(session, revision, deadline);
                if (_disposed || _session != session) return true;
                if (_handler.ConfirmedRecoveryRevision <= revision || !IsSessionMember(successor) ||
                    !IsVerifiedConnected(successor))
                    throw new InvalidOperationException("Could not confirm a final checkpoint or the next host disconnected.");

                await SaveHostPropertiesAsync(session, host => host.Host = successor);
                _transferConfirmed = true;
                _hostWaitDeadline = Time.realtimeSinceStartupAsDouble + RECOVERY_SECONDS;
                return true;
            }
            catch (Exception exception)
            {
                if (_disposed || _session != session || !session.IsHost) return true;
                _voluntaryTransfer = false;
                _transferConfirmed = false;
                _busy = false;
                cancelPause();
                Publish(ConnectionStatus.Connected, "Host transfer failed. The match resumed. " + exception.Message);
                return false;
            }
        }

        // Stores the paused match and confirms it from the service's answer to that upload, so the transfer never
        // depends on the rate-limited readback. Rate limits are retried with short waits inside the transfer budget.
        private async Task StoreTransferCheckpointAsync(ISession session, long pausedRevision, double deadline)
        {
            var callsAtPause = _handler.RecoveryGenerateCalls;
            var settleUntil = Math.Min(deadline, Time.realtimeSinceStartupAsDouble + TRANSFER_UPLOAD_SETTLE_SECONDS);
            // An SDK upload generated before the pause could otherwise land after this one and store older data.
            // The SDK generates its next checkpoint only after the previous upload finished.
            while (IsTransferCurrent(session) && Time.realtimeSinceStartupAsDouble < settleUntil &&
                (_manualRecoveryUpload ? _uploadingRecovery : _handler.RecoveryGenerateCalls == callsAtPause))
                await Task.Yield();
            // That new SDK upload already carries the paused match. Let it go first so the two don't share a rate-limit window.
            if (!_manualRecoveryUpload && _handler.RecoveryGenerateCalls != callsAtPause)
                await Task.Delay(TRANSFER_SDK_HEAD_START_MS);
            var retryDelayMs = TRANSFER_UPLOAD_FIRST_RETRY_MS;
            var uploads = 0;
            while (IsTransferCurrent(session) && _handler.ConfirmedRecoveryRevision <= pausedRevision)
            {
                var remaining = deadline - Time.realtimeSinceStartupAsDouble;
                if (remaining <= 1) return;
                var bytes = _migrationData.Generate();
                if (bytes == null || bytes.Length == 0 || _handler.IsRecoveryPlaceholder(bytes))
                    throw new InvalidOperationException("The match could not be saved for the transfer.");
                uploads++;
                try
                {
                    var timeout = TimeSpan.FromSeconds(Math.Min(10, remaining));
                    await session.AsHost().SetHostMigrationDataAsync(bytes, timeout);
                    if (!IsTransferCurrent(session)) return;
                    _handler.OnRecoveryStorageReadback(bytes);
                    CurrentAttempt?.Record("host_transfer", "checkpoint_stored", detail: FormattableString.Invariant(
                        $" uploads={uploads} confirmedRevision={_handler.ConfirmedRecoveryRevision} pausedRevision={pausedRevision}"));
                    if (_handler.ConfirmedRecoveryRevision <= pausedRevision)
                        throw new InvalidOperationException("The saved match was older than the pause.");
                    return;
                }
                catch (Exception exception) when (IsTransferCurrent(session) && !(exception is InvalidOperationException))
                {
                    var waitMs = (int)Math.Min(retryDelayMs, (deadline - Time.realtimeSinceStartupAsDouble - 1) * 1000);
                    CurrentAttempt?.Record("host_transfer", "checkpoint_retry", detail: FormattableString.Invariant(
                        $" uploads={uploads} delayMs={waitMs} rateLimited={IsRateLimited(exception)}") +
                        ConnectionAttempt.ExceptionDetail(exception));
                    if (waitMs <= 0) return;
                    await Task.Delay(waitMs);
                    retryDelayMs *= 2;
                }
            }
        }

        private bool IsTransferCurrent(ISession session) =>
            !_disposed && _voluntaryTransfer && _session == session && session.IsHost;

        private bool IsVerifiedConnected(string identity)
        {
            var client = FindVerifiedConnection(identity);
            return client.HasValue && _networkManager.ConnectedClients.ContainsKey(client.Value);
        }

        public async void ConfirmTransferredAuthority()
        {
            if (!_voluntaryTransfer || !_transferConfirmed || !_migrationReady || _session == null ||
                !IsMigrating || _session.IsHost) return;
            _voluntaryTransfer = false;
            await ReleaseSessionAsync();
            _busy = false;
            Publish(ConnectionStatus.Entry, "You left the room. Someone else is now the host.");
        }

        public void WaitForHostTransfer()
        {
            if (!_admitted || _session == null || _session.IsHost) return;
            _transferAnnounced = true;
            BeginHostWait("The host is saving and transferring the match.", TRANSFER_CLIENT_WAIT_SECONDS);
        }

        public void CancelHostTransferWait()
        {
            if (_hostWaitDeadline == 0 || IsMigrating || !_networkManager.IsConnectedClient) return;
            _connected = true;
            _admitted = true;
            ClearHostWait();
            Publish(ConnectionStatus.Admitting, "The original host resumed the match.");
        }

        public async Task LeaveAsync()
        {
            if (_disposed) return;
            if (_expiredReturnCleanup)
            {
                _leftExpiredReturn = true;
                Publish(ConnectionStatus.Entry, "Just a moment — finishing up your last game.");
                return;
            }
            if (_busy) return;
            _busy = true;
            _connected = false;
            CurrentAttempt?.Record("disconnect", "requested", detail: " source=leave");
            Publish(ConnectionStatus.Leaving, "Leaving session...");
            var error = await ReleaseSessionAsync();
            _busy = false;
            Publish(ConnectionStatus.Entry, error == null ? "Host or enter a join code." : "You left the room.");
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
            ClearHostWait();
            _voluntaryTransfer = false;
            _transferConfirmed = false;
            _roomAuthority = null;
            _verifiedIdentities.Clear();
            _pendingRemovals.Clear();
            _connected = false;
            _admitted = false;
            _clientAllocation = null;
            var session = _session;
            _session = null;
            if (_recoveryDeadline > 0 && _networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            if (session != null)
            {
                session.RemovedFromSession -= OnRemovedFromSession;
                session.SessionHostChanged -= OnSessionHostChanged;
                session.SessionMigrated -= OnSessionMigrated;
                session.Network.MigrationFailed -= OnMigrationFailed;
                try
                {
                    if (!await AwaitStepDownLeaveAsync(session)) await LeaveOrDeleteRoomAsync(session);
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
            if (eventType == NetworkEvent.Data) _transportProbe.RecordReceived(payload.Count);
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
            _transportFailureAt = Time.realtimeSinceStartupAsDouble;
            _transportFailed = _connected && string.IsNullOrEmpty(_networkManager.DisconnectReason);
            var frameMs = (Time.unscaledDeltaTime * 1000).ToString("F1", CultureInfo.InvariantCulture);
            var detail = $" source=ngo_transport_failure protocol={RELAY_PROTOCOL} server={_networkManager.IsServer}" +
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
            _transportProbe.ForgetPeer(clientId);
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
            // A stepping-down former host only finishes leaving; it never runs the successor or client flow.
            if (_steppingDown) return;
            if (_session == null || _roomAuthority == null || hostId == _roomAuthority) return;
            if (!_voluntaryTransfer && !_admitted && _hostWaitDeadline == 0) return;
            if (_pendingHost == hostId) return;
            _pendingHost = hostId;
            _verifiedIdentities.Clear();
            _pendingRemovals.Clear();
            // A new host has been elected: whatever wait was running, the restore itself gets the full grace period.
            if (_hostWaitDeadline > 0)
                _hostWaitDeadline = Math.Max(_hostWaitDeadline, Time.realtimeSinceStartupAsDouble + RECOVERY_SECONDS);
            if (!_voluntaryTransfer) BeginHostWait("The room is reconnecting to the new host.");
            CurrentAttempt?.Record("host_migration", "service_host_changed");
        }

        private void OnSessionMigrated()
        {
            if (_steppingDown || _session == null || !IsMigrating || _hostWaitFailed) return;
            _migrationReady = true;
            CurrentAttempt?.Record("host_migration", "network_rebound");
            if (_voluntaryTransfer) return;
            if (_hostWaitDeadline == 0) BeginHostWait("Restoring the match on the new connection.");
            if (_session.IsHost) return;

            _connected = _networkManager.IsConnectedClient;
            _clientAllocation = GetClientAllocation();
            Publish(ConnectionStatus.Admitting, "Verifying identity with the new host…");
        }

        private void OnMigrationFailed(SessionError error)
        {
            if (_steppingDown) return;
            if (_hostWaitDeadline > 0) FailHostWait("The new host connection failed: " + error);
        }

        private void OnRemovedFromSession()
        {
            if (_steppingDown)
            {
                CompleteStepDown(_session);
                return;
            }
            if (_hostWaitDeadline > 0) FailHostWait("The room ended before a host could restore the match.");
            else if (_connected) HandleDisconnect("session_removed");
            // HandleDisconnect is probing the room; make sure it ends with the removal, not a wait or a rejoin.
            else if (_probingHostLoss && string.IsNullOrEmpty(_removalReason))
                _removalReason = "The host removed you from the room.";
        }

        private void BeginHostWait(string message, double seconds = RECOVERY_SECONDS)
        {
            if (_hostWaitFailed || _session == null) return;
            if (_hostWaitDeadline == 0)
            {
                _hostWaitDeadline = Time.realtimeSinceStartupAsDouble + seconds;
                _roomGeneration++;
            }
            _connected = false;
            _admitted = false;
            Publish(ConnectionStatus.WaitingForHost, message);
        }

        private void ClearHostWait()
        {
            _hostWaitDeadline = 0;
            _migrationReady = false;
            _authorityImported = false;
            _hostWaitFailed = false;
            _transferAnnounced = false;
            _pendingHost = null;
            _nextTransferReceipt = 0;
            _steppingDown = false;
            _recoveryKeyMissing = false;
            _hostLossWait = false;
        }

        // No election followed the host's silence, so the host may be fine and this client the one that lost the link.
        private async void ReturnAfterUnansweredHostLoss()
        {
            var session = _session;
            var allocationId = _clientAllocation.Value;
            var originalHost = _roomAuthority;
            var attempt = CurrentAttempt;
            ClearHostWait();
            _busy = true;
            attempt?.Record("host_loss", "no_election_returning");
            await RecoverRelayAsync(session.Id, allocationId, originalHost, attempt, "host_loss_unanswered",
                Time.realtimeSinceStartupAsDouble);
        }

        private async void FailHostWait(string message)
        {
            if (_hostWaitFailed) return;
            _hostWaitFailed = true;
            _busy = true;
            _connected = false;
            _admitted = false;
            _hostWaitDeadline = 0;
            var cleanup = ReleaseSessionAsync();
            _expiredReturnCleanup = !cleanup.IsCompleted;
            Publish(ConnectionStatus.Disconnected, message + " Head back to the menu to play again.");
            await cleanup;
            _expiredReturnCleanup = false;
            _busy = false;
            if (_leftExpiredReturn)
            {
                _leftExpiredReturn = false;
                Publish(ConnectionStatus.Entry, "Create or join a room.");
            }
            else Publish(ConnectionStatus.Disconnected, message + " Head back to the menu to play again.");
        }

        private void TickHostWait()
        {
            if (_hostWaitDeadline == 0) return;
            var now = Time.realtimeSinceStartupAsDouble;
            if (now >= _hostWaitDeadline)
            {
                if (_hostLossWait && _pendingHost == null && _session != null && !_session.IsHost && _clientAllocation.HasValue)
                {
                    ReturnAfterUnansweredHostLoss();
                    return;
                }
                FailHostWait(_steppingDown ? "Connection lost, and the room couldn't be handed to another player in time." :
                    _recoveryKeyMissing ? "The new host couldn't read the match's recovery key." :
                    "No host restored the match in time.");
                return;
            }
            if (_voluntaryTransfer && _migrationReady && now >= _nextTransferReceipt)
            {
                _nextTransferReceipt = now + 1;
                _handler.OnRequestTransferReceipt();
                return;
            }
            if (!_migrationReady || !CanRestoreAuthority) return;
            if (!_authorityImported)
            {
                // Retry a missing or mismatched key only after a refresh of the room has finished.
                if (_recoveryKeyMissing && (_refreshingRecoveryKey || now < _nextRecoveryKeyRefresh)) return;
                // The previous host's private key may become visible only after a refresh as the new host.
                if (!TryReadRecoveryKey(_session, RECOVERY_KEY, out var previousKey))
                {
                    _recoveryKeyMissing = true;
                    RefreshForRecoveryKey(_session, _roomGeneration);
                    return;
                }
                _recoveryKeyMissing = false;
                var recoveryKeys = new List<byte[]> { previousKey };
                if (TryReadRecoveryKey(_session, RECOVERY_SEALING_KEY, out var sealingKey)) recoveryKeys.Add(sealingKey);
                if (!_handler.OnRestoreAuthority(_roomAuthority, recoveryKeys))
                {
                    // This client's copy of the room's private keys can be stale (for example a key it wrote itself
                    // while it was host earlier). Read them again and retry until the wait ends.
                    if (_handler.RecoveryKeyUnavailable)
                    {
                        if (!_recoveryKeyMissing) CurrentAttempt?.Record("host_migration", "recovery_key_mismatch_refresh");
                        _recoveryKeyMissing = true;
                        RefreshForRecoveryKey(_session, _roomGeneration);
                        return;
                    }
                    FailHostWait("The new host could not restore a recent complete checkpoint.");
                    return;
                }
                _authorityImported = true;
                _connected = _networkManager.IsConnectedClient;
                _admitted = _connected;
                Publish(ConnectionStatus.Admitting, "Restoring verified players on the new host…");
                _ = ReadRecoveryStorageLimitAsync(_session, _roomGeneration);
            }
            if (!_handler.OnResumeAuthority(_roomAuthority, now >= _hostWaitDeadline - 3)) return;
            _roomAuthority = _session.Host;
            ClearHostWait();
            // Rotate: the former host must not be able to read this authority's checkpoints.
            if (_migrationData != null) _ = PersistRecoveryKeyAsync(_session, _roomGeneration, _handler.RestoredRecoveryKey);
        }

        private async Task ReadRecoveryStorageLimitAsync(ISession session, int generation)
        {
            try
            {
                var info = await Unity.Services.Lobbies.LobbyService.Instance.GetMigrationDataInfoAsync(session.Id);
                if (!_disposed && _session == session && _roomGeneration == generation)
                    _handler.OnRecoveryStorageLimit(info.MaxSize);
            }
            catch (Exception exception)
            {
                RecoveryStorageError = exception.Message;
            }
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
            var allocationId = _clientAllocation;
            var detectedAt = Time.realtimeSinceStartupAsDouble;
            var networkStopped = source == "client_callback" || source == "client_stopped";
            if (networkStopped && (_voluntaryTransfer || _hostWaitDeadline > 0)) return;
            if (networkStopped && _admitted && session != null && session.IsHost)
            {
                BeginStepDown(session);
                return;
            }
            var hostTransportLost = _networkManager.DisconnectEvent == NetworkTransport.DisconnectEvents.ClosedByRemote ||
                relayAllocationInvalid;
            if (networkStopped && _admitted && session != null && !session.IsHost && string.IsNullOrEmpty(_removalReason) &&
                (hostTransportLost || IsMigrating))
            {
                BeginHostWait("The host connection was lost.");
                return;
            }
            // The host went quiet while this client's own Relay link reported no failure. That is either a host crash
            // or this client's own outage; only other members can tell them apart. If one of them lost the same host,
            // stay a member so the Lobby can elect a successor: leaving here would empty the room before any election.
            var hostSilent = networkStopped && transportTimeout && !relayAllocationInvalid && !_transportFailed;
            if (hostSilent && _admitted && session != null && !session.IsHost && string.IsNullOrEmpty(_removalReason) &&
                !serverReason)
            {
                _connected = false;
                var probeGeneration = _roomGeneration;
                attempt?.Record("host_loss", "check_started");
                Publish(ConnectionStatus.Reconnecting, "Connection lost. Checking whether the host is still there…");
                _probingHostLoss = true;
                bool confirmed;
                try { confirmed = await ConfirmHostLossWithPeersAsync(session, session.Host); }
                finally { _probingHostLoss = false; }
                if (_disposed || _session != session) return;
                attempt?.Record("host_loss", confirmed ? "confirmed_by_peer" : "not_confirmed");
                // A host change seen during the check already started the wait for the new host (and may have finished it).
                if (_hostWaitDeadline > 0 || probeGeneration != _roomGeneration || _networkManager.IsConnectedClient) return;
                if (confirmed && string.IsNullOrEmpty(_removalReason))
                {
                    BeginHostWait("The host stopped responding. Waiting for another player to take over…", _hostLossWaitSeconds);
                    _hostLossWait = _hostWaitDeadline > 0;
                    return;
                }
            }
            var canRecover = transportFailure && _admitted && _recoveryDeadline == 0 && attempt is { IsHost: false } &&
                session != null && !session.IsHost && allocationId.HasValue &&
                string.IsNullOrEmpty(_removalReason) && !serverReason;
            if (source == "client_callback" || source == "client_stopped")
            {
                attempt?.Record("relay_recovery_eligibility", canRecover ? "eligible" : "ineligible", detail:
                    $" ngoTransportFailure={_transportFailed} transportTimeout={transportTimeout} relayAllocationInvalid={relayAllocationInvalid}" +
                    $" attemptHost={attempt?.IsHost} attemptRecovery={attempt?.IsRecovery} admitted={_admitted}" +
                    $" attemptFailed={attempt?.Failed} hasSession={session != null} sessionHost={session?.IsHost == true}" +
                    $" hasAllocationId={allocationId.HasValue} hasRemovalReason={!string.IsNullOrEmpty(_removalReason)}" +
                    $" hasServerReason={serverReason}");
            }
            _connected = false;
            if (!_admitted && _admission != null)
            {
                if (source == "session_host_changed")
                    _admission.TrySetResult("The host left the game.");
                else if (!string.IsNullOrEmpty(_removalReason))
                    _admission.TrySetResult(_removalReason);
                else if (serverReason)
                    _admission.TrySetResult(networkReason);
                else if (source == "session_removed")
                    _admission.TrySetResult("The room removed this player. Head back to the menu to play again.");
                else
                    _admission.TrySetException(new InvalidOperationException("The transport disconnected before room admission."));
                return;
            }
            _admitted = false;
            _busy = true;
            if (canRecover)
            {
                var recoverySource = relayAllocationInvalid ? "relay_allocation_invalid" :
                    transportTimeout ? "protocol_timeout" : "ngo_transport_failure";
                await RecoverRelayAsync(session.Id, allocationId.Value, session.Host, attempt, recoverySource, detectedAt);
                return;
            }
            var reason = _removalReason;
            if (string.IsNullOrEmpty(reason) && transportFailure && !serverReason)
            {
                reason = attempt?.IsHost == true
                    ? "Lost connection to the room. Head back to the menu and host a new one."
                    : "Lost connection to the room. Head back to the menu and join again.";
            }
            if (string.IsNullOrEmpty(reason)) reason = networkReason;
            if (string.IsNullOrEmpty(reason) && source == "session_removed")
                reason = "The host removed you from the room.";
            if (string.IsNullOrEmpty(reason) && attempt?.IsRecovery == true) reason = RECOVERY_FAILED_MESSAGE;
            if (string.IsNullOrEmpty(reason)) reason = "Lost connection to the game.";
            Publish(ConnectionStatus.Disconnected, reason);
            await ReleaseSessionAsync();
            _busy = false;
        }

        // Every client that loses its host reports it in its own player data. The host counts as gone only when another
        // member reported the same host recently, or the Lobby already elected someone else. A lone report means this
        // client lost its own link; so does failing to write the report.
        private async Task<bool> ConfirmHostLossWithPeersAsync(ISession session, string host)
        {
            if (!HasOtherMembers(session, host)) return false;
            var stamp = host + "|" + DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            session.CurrentPlayer.SetProperty(HOST_LOSS_REPORT_KEY, new PlayerProperty(stamp, VisibilityPropertyOptions.Member));
            try
            {
                await RetryWhenRateLimitedAsync(session.SaveCurrentPlayerDataAsync, "host_loss_report", () => _session == session);
            }
            catch (Exception exception)
            {
                CurrentAttempt?.Record("host_loss", "report_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                return false;
            }
            var until = Time.realtimeSinceStartupAsDouble + HOST_LOSS_CONFIRM_SECONDS;
            while (!_disposed && _session == session && _hostWaitDeadline == 0)
            {
                if (session.Host != host || PeerReportedHostLoss(session, host)) return true;
                if (Time.realtimeSinceStartupAsDouble >= until) return false;
                await Task.Delay(HOST_LOSS_POLL_MS);
                if (_disposed || _session != session) return false;
                try { await session.RefreshAsync(); }
                catch (Exception exception)
                {
                    CurrentAttempt?.Record("host_loss", "refresh_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                }
            }
            return false;
        }

        private bool HasOtherMembers(ISession session, string host)
        {
            foreach (var player in session.Players)
                if (player.Id != host && player.Id != LocalPlayerIdentity) return true;
            return false;
        }

        private bool PeerReportedHostLoss(ISession session, string host)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var player in session.Players)
            {
                if (player.Id == host || player.Id == LocalPlayerIdentity) continue;
                if (!player.Properties.TryGetValue(HOST_LOSS_REPORT_KEY, out var report) || string.IsNullOrEmpty(report?.Value))
                    continue;
                var parts = report.Value.Split('|');
                if (parts.Length != 2 || parts[0] != host) continue;
                if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var reportedAt)) continue;
                if (Math.Abs(now - reportedAt) <= HOST_LOSS_REPORT_MAX_AGE_SECONDS) return true;
            }
            return false;
        }

        private bool HasInvalidRelayAllocation()
        {
            if (_transport is not UnityTransport transport) return false;
            // The driver can invalidate Relay and disconnect the peer before NGO receives OnTransportFailure.
            ref var driver = ref transport.GetNetworkDriver();
            return driver.IsCreated && driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid;
        }

        private RelayAllocationId? GetClientAllocation()
        {
            if (_transport is not UnityTransport transport) return null;
            ref var driver = ref transport.GetNetworkDriver();
            if (!driver.IsCreated) return null;
            // Sessions can refresh its CurrentPlayer before the local allocation has been saved there.
            var settings = driver.CurrentSettings;
            if (!settings.TryGet<RelayNetworkParameter>(out var relay)) return null;
            return relay.ServerData.AllocationId;
        }

        private async Task RecoverRelayAsync(string roomId, RelayAllocationId previousAllocationId, string originalHost,
            ConnectionAttempt interrupted, string source, double detectedAt)
        {
            _recoveryDeadline = detectedAt + CLIENT_RETURN_SECONDS;
            var secondsLeft = Math.Max(0, _recoveryDeadline - Time.realtimeSinceStartupAsDouble);
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(secondsLeft));
            var expiry = Task.Delay(Timeout.Infinite, grace.Token);
            var detectionDetail = _transportFailureAt.HasValue
                ? FormattableString.Invariant($" sinceNgoTransportFailureMs={(detectedAt - _transportFailureAt.Value) * 1000:F1}")
                : string.Empty;
            interrupted.Record("relay_recovery", "started", detail:
                $" source={source} graceSeconds={CLIENT_RETURN_SECONDS}{detectionDetail}");
            var recovery = ReturnToRoomAsync(roomId, previousAllocationId, originalHost, grace.Token);
            string failure;
            var expired = await Task.WhenAny(recovery, expiry) != recovery;
            if (!expired)
                failure = await recovery;
            else
                failure = RECOVERY_FAILED_MESSAGE;

            if (failure == null && !_disposed)
                interrupted.Record("relay_recovery", "admitted", detail: FormattableString.Invariant(
                    $" sinceDetectionMs={(Time.realtimeSinceStartupAsDouble - detectedAt) * 1000:F1}"));
            _recoveryDeadline = 0;
            if (_disposed) return;
            if (failure != null)
            {
                _expiredReturnCleanup = expired && !recovery.IsCompleted;
                interrupted.Record("relay_recovery", "ended_without_admission", detail: FormattableString.Invariant(
                    $" sinceDetectionMs={(Time.realtimeSinceStartupAsDouble - detectedAt) * 1000:F1}"));
                var message = _expiredReturnCleanup
                    ? "Couldn't get you back in time. Head back to the menu."
                    : failure;
                Publish(ConnectionStatus.Disconnected, message);
                if (_expiredReturnCleanup) ObserveExpiredReturnCleanup(recovery, interrupted);
            }

            // ReturnToRoomAsync retains the busy guard until the cancelled service request has settled.
            grace.Cancel();
        }

        private async void ObserveExpiredReturnCleanup(Task<string> recovery, ConnectionAttempt interrupted)
        {
            interrupted.Record("relay_recovery", "cleanup_pending_at_deadline");
            try { await recovery; }
            catch (Exception exception)
            {
                interrupted.Record("relay_recovery", "cleanup_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
            }
            _expiredReturnCleanup = false;
            if (_disposed) return;
            if (_leftExpiredReturn) Publish(ConnectionStatus.Entry, "Create a room, browse public rooms, or enter a private code.");
            else Publish(ConnectionStatus.Disconnected, RECOVERY_FAILED_MESSAGE);
            _leftExpiredReturn = false;
        }

        private async Task<string> ReturnToRoomAsync(string roomId, RelayAllocationId previousAllocationId, string originalHost,
            CancellationToken cancellationToken)
        {
            try
            {
                var retry = 0;
                while (!cancellationToken.IsCancellationRequested && !_disposed)
                {
                    if (retry == 0) Publish(ConnectionStatus.Reconnecting, "Connection lost. Releasing the old connection...");
                    await ReleaseSessionAsync();
                    while (!_disposed && !cancellationToken.IsCancellationRequested &&
                        (_networkManager.IsListening || _networkManager.ShutdownInProgress))
                        await Task.Yield();
                    if (_disposed || cancellationToken.IsCancellationRequested) break;
                    _busy = false;
                    retry++;
                    Publish(ConnectionStatus.Reconnecting, $"Joining the same room (attempt {retry})...");
                    var failure = await ConnectAsync(null, null, roomId, previousAllocationId, originalHost, cancellationToken);
                    if (_admitted) return null;
                    _busy = true;
                    if (failure != null) return failure;
                    if (cancellationToken.IsCancellationRequested) break;
                    Publish(ConnectionStatus.Reconnecting, "Connection attempt failed. Retrying...");
                    // Lobby joins are tightly rate-limited; quick retries would only collect 429s.
                    await Task.Delay(CLIENT_RETURN_RETRY_MS, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The recovery owner presents the terminal grace outcome.
            }
            finally
            {
                if (!_admitted)
                {
                    _busy = true;
                    await ReleaseSessionAsync();
                    _busy = false;
                }
            }
            return RECOVERY_FAILED_MESSAGE;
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
            _handler?.OnSessionChanged(status, message, _session?.Code ?? string.Empty, _session != null && _session.IsHost && _networkManager.IsServer);
        }
        #endregion
        #region Private recovery storage receipt
        private void Update()
        {
            _transportProbe.Tick();
            TickHostWait();
            TickRecoveryUploadWatchdog();
            // A transfer confirms its own upload; a readback then would only spend the shared rate limit.
            if (_migrationData == null || !IsRecoveryHost || _readingRecovery || _voluntaryTransfer ||
                _session.PlayerCount < 2 || Time.realtimeSinceStartupAsDouble < _nextRecoveryRead ||
                Time.realtimeSinceStartupAsDouble < _recoveryReadBackoffUntil) return;
            ReadRecoveryStorageAsync(_session, _roomGeneration);
        }

        private async void ReadRecoveryStorageAsync(ISession session, int generation)
        {
            _readingRecovery = true;
            RecoveryReadbackAttempts++;
            try
            {
                var stored = await session.AsHost().GetHostMigrationDataAsync(TimeSpan.FromSeconds(10));
                if (!_disposed && generation == _roomGeneration && _session == session && session.IsHost && stored?.Data != null)
                {
                    _handler?.OnRecoveryStorageReadback(stored.Data);
                    RecoveryStorageError = null;
                    _recoveryReadRateLimits = 0;
                    _recoveryReadBackoffUntil = 0;
                }
            }
            catch (Exception exception)
            {
                if (!_disposed && generation == _roomGeneration)
                {
                    var service = exception as SessionException;
                    RecoveryStorageError = (service == null ? "" : service.Error + ": ") + exception.Message;
                    if (service?.Error == SessionError.RateLimitExceeded)
                    {
                        _recoveryReadRateLimits = Math.Min(3, _recoveryReadRateLimits + 1);
                        var backoff = Math.Min(MAX_READBACK_BACKOFF_SECONDS,
                            RATE_LIMIT_BACKOFF_SECONDS * Math.Pow(2, _recoveryReadRateLimits - 1));
                        _recoveryReadBackoffUntil = Time.realtimeSinceStartupAsDouble + backoff;
                    }
                    Debug.LogWarning("Recovery storage readback could not confirm a checkpoint: " + RecoveryStorageError);
                }
            }
            finally
            {
                _readingRecovery = false;
                if (!_disposed && generation == _roomGeneration && _session == session)
                {
                    _nextRecoveryRead = Math.Max(_recoveryReadBackoffUntil,
                        Time.realtimeSinceStartupAsDouble + RECOVERY_READBACK_SECONDS);
                }
            }
        }
        #endregion

        #region Host step-down
        private void BeginStepDown(ISession session)
        {
            _steppingDown = true;
            _stepDownSession = session;
            _stepDownCode = session.Code;
            BeginHostWait("Connection lost. Handing the room to another player…");
            if (_hostWaitDeadline == 0)
            {
                _steppingDown = false;
                return;
            }
            CurrentAttempt?.Record("host_step_down", "started");
            StepDownAsync(session, _roomGeneration);
        }

        private bool IsSteppingDown(ISession session, int generation) => !_disposed && _steppingDown &&
            _session == session && generation == _roomGeneration && _hostWaitDeadline > 0 && !_hostWaitFailed;

        // Retries until the Lobby accepts the leave or the host-wait deadline runs FailHostWait.
        private async void StepDownAsync(ISession session, int generation)
        {
            try
            {
                while (IsSteppingDown(session, generation))
                {
                    var leave = session.LeaveAsync();
                    _stepDownLeave = leave;
                    try
                    {
                        await leave;
                        CompleteStepDown(session);
                        return;
                    }
                    catch (Exception exception)
                    {
                        if (!IsSteppingDown(session, generation)) return;
                        CurrentAttempt?.Record("host_step_down", "retry", detail: ConnectionAttempt.ExceptionDetail(exception));
                    }
                    await Task.Delay(TimeSpan.FromSeconds(STEP_DOWN_RETRY_SECONDS));
                }
            }
            catch (Exception exception)
            {
                if (!_disposed) Debug.LogWarning("Host step-down stopped: " + ConnectionAttempt.ExceptionDetail(exception), this);
            }
        }

        // The room was left already, so only local state is released. Mirrors ReleaseRoomAsync without a service call.
        private void CompleteStepDown(ISession session)
        {
            if (!_steppingDown || session == null || _session != session) return;
            var code = _stepDownCode;
            _roomGeneration++;
            ClearHostWait();
            _stepDownSession = null;
            _stepDownLeave = null;
            _stepDownCode = null;
            _voluntaryTransfer = false;
            _transferConfirmed = false;
            _roomAuthority = null;
            _verifiedIdentities.Clear();
            _pendingRemovals.Clear();
            _connected = false;
            _admitted = false;
            _clientAllocation = null;
            _session = null;
            session.RemovedFromSession -= OnRemovedFromSession;
            session.SessionHostChanged -= OnSessionHostChanged;
            session.SessionMigrated -= OnSessionMigrated;
            session.Network.MigrationFailed -= OnMigrationFailed;
            if (_networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            _busy = false;
            CurrentAttempt?.Record("host_step_down", "completed");
            Publish(ConnectionStatus.Disconnected, "You lost connection, so another player is now the host. Join again with code " +
                code + " to keep playing.");
        }

        // If a step-down leave is in flight for this session, its outcome decides whether another service call is needed.
        private async Task<bool> AwaitStepDownLeaveAsync(ISession session)
        {
            var leave = _stepDownLeave;
            if (leave == null || !ReferenceEquals(_stepDownSession, session)) return false;
            try
            {
                await leave;
                return true;
            }
            catch { return false; }
        }

        // Never delete a room other players are still in: leaving lets the Lobby elect a new host.
        private static Task LeaveOrDeleteRoomAsync(ISession session)
        {
            if (session.IsHost && session.PlayerCount <= 1) return session.AsHost().DeleteAsync();
            return session.LeaveAsync();
        }
        #endregion

        #region Recovery key
        // Session owns the room property. Bootstrap receives the key only after the service stored it.
        // A successor also keeps the key it restored with, so a later successor can still open storage
        // if this one fails before its first own capture.
        private async Task PersistRecoveryKeyAsync(ISession session, int generation, byte[] sealingKey = null)
        {
            var key = new byte[RECOVERY_KEY_BYTES];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(key);
            // From now on every property save of this host carries this pair (see SaveHostPropertiesAsync).
            _keySession = session;
            _keyText = Convert.ToBase64String(key);
            _sealingKeyText = sealingKey != null && sealingKey.Length == RECOVERY_KEY_BYTES ? Convert.ToBase64String(sealingKey) : null;
            var rateLimits = 0;
            while (IsRecoveryKeyOwner(session, generation))
            {
                var delay = RECOVERY_KEY_RETRY_SECONDS;
                try
                {
                    await SaveHostPropertiesAsync(session, null);
                    if (!IsRecoveryKeyOwner(session, generation)) return;
                    _handler?.OnRecoveryKeyReady(key);
                    CurrentAttempt?.Record("recovery_key", "stored");
                    return;
                }
                catch (Exception exception)
                {
                    if (!IsRecoveryKeyOwner(session, generation)) return;
                    var service = exception as SessionException;
                    if (service?.Error == SessionError.RateLimitExceeded)
                    {
                        rateLimits = Math.Min(3, rateLimits + 1);
                        delay = Math.Min(MAX_READBACK_BACKOFF_SECONDS, RATE_LIMIT_BACKOFF_SECONDS * Math.Pow(2, rateLimits - 1));
                    }
                    Debug.LogWarning("Recovery key could not be saved; checkpoints wait until it is. " +
                        ConnectionAttempt.ExceptionDetail(exception), this);
                }
                await Task.Delay(TimeSpan.FromSeconds(delay));
            }
        }

        // SavePropertiesAsync sends every cached property, not only changed ones. Two concurrent saves (for example the
        // new key and the room status right after a takeover) can therefore land in either order and put the previous
        // host's keys back, while this host seals checkpoints with its new key. The game's saves run one at a time, and
        // each one carries the key pair this host chose.
        private async Task SaveHostPropertiesAsync(ISession session, Action<IHostSession> change)
        {
            await _propertySave.WaitAsync();
            try
            {
                var host = session.AsHost();
                change?.Invoke(host);
                if (ReferenceEquals(_keySession, session) && _keyText != null)
                {
                    host.SetProperty(RECOVERY_KEY, new SessionProperty(_keyText, VisibilityPropertyOptions.Private));
                    if (_sealingKeyText != null)
                        host.SetProperty(RECOVERY_SEALING_KEY, new SessionProperty(_sealingKeyText, VisibilityPropertyOptions.Private));
                }
                await host.SavePropertiesAsync();
            }
            finally { _propertySave.Release(); }
        }

        private bool IsRecoveryKeyOwner(ISession session, int generation) =>
            !_disposed && _session == session && generation == _roomGeneration && session.IsHost;

        private static bool TryReadRecoveryKey(ISession session, string property, out byte[] key)
        {
            key = null;
            var text = ReadProperty(session?.Properties, property);
            if (string.IsNullOrEmpty(text)) return false;
            try { key = Convert.FromBase64String(text); }
            catch (FormatException) { key = null; return false; }
            return key.Length == RECOVERY_KEY_BYTES;
        }

        private async void RefreshForRecoveryKey(ISession session, int generation)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (_refreshingRecoveryKey || now < _nextRecoveryKeyRefresh) return;
            _refreshingRecoveryKey = true;
            _nextRecoveryKeyRefresh = now + RECOVERY_KEY_REFRESH_SECONDS;
            try { await session.RefreshAsync(); }
            catch (Exception exception)
            {
                if (!_disposed && _session == session && generation == _roomGeneration)
                    Debug.LogWarning("Room refresh for the recovery key failed: " + ConnectionAttempt.ExceptionDetail(exception), this);
            }
            finally { _refreshingRecoveryKey = false; }
        }
        #endregion

        #region Recovery upload watchdog
        // The SDK's upload loop reschedules only after a successful upload. If no Generate call is seen for
        // RECOVERY_UPLOAD_STALL_SECONDS, the game uploads itself for the rest of this room generation.
        private void TickRecoveryUploadWatchdog()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (_migrationData == null || _handler == null || !IsRecoveryHost)
            {
                _uploadWatchGeneration = -1;
                return;
            }
            if (_uploadWatchGeneration != _roomGeneration)
            {
                _uploadWatchGeneration = _roomGeneration;
                _uploadWatchCalls = _handler.RecoveryGenerateCalls;
                _uploadWatchSeenAt = now;
                _manualRecoveryUpload = false;
                _nextManualRecoveryUpload = 0;
                _recoveryUploadBackoffUntil = 0;
                _recoveryUploadRateLimits = 0;
                return;
            }
            // The SDK skips Generate (without failing) while alone or not connected, so those times don't count.
            var eligible = _session.PlayerCount >= 2 && _session.State == SessionState.Connected &&
                !IsMigrating && _hostWaitDeadline == 0;
            if (!_manualRecoveryUpload)
            {
                var calls = _handler.RecoveryGenerateCalls;
                if (calls != _uploadWatchCalls || !eligible || _busy)
                {
                    _uploadWatchCalls = calls;
                    _uploadWatchSeenAt = now;
                    return;
                }
                if (now - _uploadWatchSeenAt < RECOVERY_UPLOAD_STALL_SECONDS) return;
                _manualRecoveryUpload = true;
                Debug.LogWarning("Recovery uploads stopped (no checkpoint request for " +
                    RECOVERY_UPLOAD_STALL_SECONDS.ToString(CultureInfo.InvariantCulture) + " s). The game uploads checkpoints itself now.", this);
                CurrentAttempt?.Record("recovery_upload", "manual_mode");
            }
            // A transfer uploads its own final checkpoint.
            if (!eligible || _uploadingRecovery || _voluntaryTransfer || now < _nextManualRecoveryUpload ||
                now < _recoveryUploadBackoffUntil) return;
            UploadRecoveryDataAsync(_session, _roomGeneration);
        }

        private async void UploadRecoveryDataAsync(ISession session, int generation)
        {
            _uploadingRecovery = true;
            try
            {
                var bytes = _migrationData.Generate();
                // Never replace stored data with a placeholder.
                if (bytes == null || bytes.Length == 0 || _handler == null || _handler.IsRecoveryPlaceholder(bytes)) return;
                await session.AsHost().SetHostMigrationDataAsync(bytes, TimeSpan.FromSeconds(10));
                if (!_disposed && generation == _roomGeneration && _session == session)
                {
                    _recoveryUploadRateLimits = 0;
                    _recoveryUploadBackoffUntil = 0;
                }
            }
            catch (Exception exception)
            {
                if (!_disposed && generation == _roomGeneration && _session == session)
                {
                    var service = exception as SessionException;
                    RecoveryStorageError = (service == null ? "" : service.Error + ": ") + exception.Message;
                    if (service?.Error == SessionError.RateLimitExceeded)
                    {
                        _recoveryUploadRateLimits = Math.Min(3, _recoveryUploadRateLimits + 1);
                        var backoff = Math.Min(MAX_READBACK_BACKOFF_SECONDS,
                            RATE_LIMIT_BACKOFF_SECONDS * Math.Pow(2, _recoveryUploadRateLimits - 1));
                        _recoveryUploadBackoffUntil = Time.realtimeSinceStartupAsDouble + backoff;
                    }
                    Debug.LogWarning("Manual recovery upload failed: " + RecoveryStorageError, this);
                }
            }
            finally
            {
                _uploadingRecovery = false;
                if (!_disposed && generation == _roomGeneration && _session == session)
                    _nextManualRecoveryUpload = Math.Max(_recoveryUploadBackoffUntil,
                        Time.realtimeSinceStartupAsDouble + RECOVERY_UPLOAD_SECONDS);
            }
        }
        #endregion
    }
}


