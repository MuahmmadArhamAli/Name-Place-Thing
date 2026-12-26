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
        // The game uploads every checkpoint itself (see the checkpoint storage region). The SDK's own loop throws an
        // uncaught exception and stops after one failed upload, so it is given an interval it never reaches. The SDK
        // still downloads and applies the stored checkpoint on a new host.
        private static readonly TimeSpan SDK_UPLOAD_INTERVAL = TimeSpan.FromDays(1);
        private static readonly TimeSpan SDK_DATA_TIMEOUT = TimeSpan.FromSeconds(10);
        // A voluntary transfer stores the paused match itself; the service's answer to that upload is the receipt.
        private const double TRANSFER_CONFIRMATION_SECONDS = 15;
        // Clients wait longer than the host's budget, so a failed transfer's cancel always reaches them first.
        private const double TRANSFER_CLIENT_WAIT_SECONDS = TRANSFER_CONFIRMATION_SECONDS + 10;
        // An upload that started before the pause is allowed this long to finish before the transfer uploads.
        private const double TRANSFER_UPLOAD_SETTLE_SECONDS = 11;
        private const int TRANSFER_UPLOAD_FIRST_RETRY_MS = 1000;
        // Request 16 A: how long a leaving host may spend storing its last checkpoint (the player is already on the menu).
        private const double LEAVING_CHECKPOINT_SECONDS = 2.5;
        private const double LEAVING_CHECKPOINT_RETRY_SECONDS = 0.8;
        private const double RATE_LIMIT_BACKOFF_SECONDS = 30;
        private const double MAX_RATE_LIMIT_BACKOFF_SECONDS = 120;
        // Identity admission must finish inside the host's 20-second challenge: 1 s, 2 s and 4 s waits plus up to 50% jitter.
        private const int ADMISSION_RETRY_ATTEMPTS = 4;
        private const int ADMISSION_FIRST_RETRY_MS = 1000;
        private readonly System.Random _retryJitter = new System.Random();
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
        // A client's own outage: the host holds its seat this long, so the client keeps trying to return that long.
        private const int CLIENT_RETURN_SECONDS = RoomCapacity.SEAT_HOLD_SECONDS;
        private const int CLIENT_RETURN_RETRY_MS = 2000;
        // Request 14: the host publishes how many held seats are outside the room service, so the public list counts
        // them, and removes an outsider who joins past the cap at once instead of at NGO admission (replaces the R4
        // back-off).
        private const string HELD_KEY = "nptHeld";
        // Members only: who the held seats belong to, so a returning player never counts its own seat against itself.
        private const string HELD_IDS_KEY = "nptHeldIds";
        private const double HELD_SEATS_CHECK_SECONDS = 1;
        private const double CAPACITY_REFUSAL_SECONDS = 30;
        // An outsider gets this long to see the room is full and leave by itself, which tells its player why. Removed
        // sooner, the SDK's own join fails with a generic Lobby-events error and retries (seen live).
        private const int OUTSIDER_GRACE_MS = 3000;
        private readonly HashSet<string> _heldIdentities = new(StringComparer.Ordinal);
        private readonly Dictionary<string, double> _capacityRefusals = new(StringComparer.Ordinal);
        private string _publishedHeld;
        private string _heldToPublish;
        private bool _savingHeld;
        private bool _removingOutsiders;
        private double _nextHeldSeatsCheck;
        // Request 14: the room this player was last seated in, for the Rejoin button.
        private const double REJOIN_SAVE_SECONDS = 5;
        private readonly RejoinStore _rejoinStore = new RejoinStore();
        private double _nextRejoinSave;
        // False once the match reached its final standings: nothing is held after that, so nothing is offered.
        private bool _rejoinAllowed = true;
        // Set while the Rejoin button's join runs, and when a join found the room already full of held seats.
        private bool _rejoining;
        private bool _joinOverCapacity;
        private string _returningRoomId;
        // When the host last announced that it is kicking this player; see RemovalMessage.
        private double _kickNoticeAt = double.NegativeInfinity;
        // After a long stall the host may already have dropped this client while its Relay link still looks fine;
        // the room's host-drop record says so long before the transport times out (QA R5).
        private const double STALL_CHECK_SECONDS = 8;
        private const int STALL_CHECK_POLL_MS = 1500;
        private bool _checkingStall;
        private bool _stallDropConfirmed;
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
        // Game-owned checkpoint storage; see TickCheckpointUploads.
        private const double STORAGE_INFO_EXPIRY_MARGIN_SECONDS = 60;
        private const double STORAGE_INFO_RETRY_SECONDS = 3;
        private const double PLACEHOLDER_RETRY_SECONDS = 1;
        private const double STORAGE_INFO_REFRESH_SECONDS = 60;
        private DateTime _storageInfoRefreshAt;
        private int _uploadGeneration = -1;
        private bool _uploadingRecovery;
        private bool _uploadRequested;
        private double _nextRecoveryUpload;
        private double _recoveryUploadBackoffUntil;
        private int _recoveryUploadRateLimits;
        private Unity.Services.Lobbies.Models.MigrationDataInfo _storageInfo;
        private int _storageInfoGeneration = -1;
        private bool _checkingHostRole;
        // Host-loss discriminator: the host records which members it dropped, so a member that timed out on a live host
        // can tell that the outage was its own, even with no other member to ask.
        private const string HOST_DROPS_KEY = "nptHostDrops";
        private const long HOST_DROP_MAX_AGE_SECONDS = 90;
        private const int HOST_DROP_MAX_ENTRIES = 20;
        private const long HOST_DROP_CLOCK_SLACK_SECONDS = 5;
        private readonly Dictionary<string, long> _hostDrops = new(StringComparer.Ordinal);
        private long _admittedUnixSeconds;
        private bool _savingHostDrops;
        private bool _hostDropsDirty;
        // A join that reaches the room while its host is changing gets a few retries before it reports a failure.
        private const int HANDOVER_JOIN_ATTEMPTS = 3;
        private const int HANDOVER_JOIN_RETRY_MS = 3000;
        private bool _lastJoinRetryable;
        private bool _refreshingRooms;
        private const double ROOM_QUERY_TIMEOUT_SECONDS = 15;
        private const double NGO_SHUTDOWN_WAIT_SECONDS = 5;
        private bool _connectionCancelledByLeave;
        // Bumped by every Leave, so a join retry waiting between attempts sees that the player gave up.
        private int _leaveRequests;
        private CancellationTokenSource _recoveryCancellation;
        private double _pausedAt = -1;
        private const double FRAME_STALL_SECONDS = 10;
        private double _connectionTroubleAt = double.NegativeInfinity;
        private double _lastFrameAt = -1;
        // A host whose network dropped leaves the room so the Lobby elects another host.
        private const double STEP_DOWN_RETRY_SECONDS = 2;
        private bool _steppingDown;
        private ISession _stepDownSession;
        private Task _stepDownLeave;
        private string _stepDownCode;
        // Request 16 A: a client notices a silent host (Android pauses a backgrounded or locked host's whole app, so
        // nothing tells the clients); a former host that stepped down comes back as a player by itself.
        private double _lastHostDataAt = -1;
        private bool _hostSilent;
        private const double AUTO_REJOIN_SECONDS = 60;
        private const int AUTO_REJOIN_RETRY_MS = 4000;
        private const double DEFAULT_CLIENT_TIMEOUT_SECONDS = 30;
        public bool IsHostSilent => _hostSilent;
        public string RoomName => _session?.Name ?? string.Empty;
        public bool IsPrivate => _session?.IsPrivate ?? false;
        public int MaximumPlayers => _session?.MaxPlayers ?? 0;
        public int RoomGeneration => _roomGeneration;
        public int RecoverySecondsRemaining => Math.Max(0, (int)Math.Ceiling(
            Math.Max(_recoveryDeadline, _hostWaitDeadline) - Time.realtimeSinceStartupAsDouble));
        public bool IsExpiredReturnCleaningUp => _expiredReturnCleanup;
        // Empty until the services are initialized and signed in; also read before that, by the Rejoin offer.
        public string LocalPlayerIdentity =>
            UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn
                ? AuthenticationService.Instance.PlayerId : string.Empty;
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
            options.SessionProperties[HELD_KEY] = new SessionProperty(RoomCapacity.FormatHeld(0), VisibilityPropertyOptions.Public);
            options.WithRelayNetwork();
            if (_migrationData != null)
                options.WithHostMigration(_migrationData, SDK_UPLOAD_INTERVAL, SDK_DATA_TIMEOUT);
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
            code = code.Trim().ToUpperInvariant();
            await JoinWithHandoverRetryAsync(code, null);
        }

        // A join that reaches the room while its host is handing over finds no NGO host to connect to yet. That room
        // exists, so the join is retried a few times instead of reporting "room not found".
        private async Task JoinWithHandoverRetryAsync(string code, string roomId)
        {
            var leaveRequests = _leaveRequests;
            for (var attempt = 1; ; attempt++)
            {
                _lastJoinRetryable = attempt < HANDOVER_JOIN_ATTEMPTS;
                await ConnectAsync(null, code, roomId);
                var retry = _lastJoinRetryable && _session == null && !_disposed && !_connectionCancelledByLeave;
                _lastJoinRetryable = false;
                if (!retry) return;
                CurrentAttempt?.Record("attempt", "handover_retry", detail: " attempt=" + attempt.ToString(CultureInfo.InvariantCulture));
                Publish(ConnectionStatus.Connecting, "Couldn't reach the room yet. Joining again…");
                await Task.Delay(HANDOVER_JOIN_RETRY_MS);
                if (_disposed || _busy || _session != null || _connectionCancelledByLeave || leaveRequests != _leaveRequests)
                {
                    if (leaveRequests != _leaveRequests) Publish(ConnectionStatus.Entry, "Create a room, browse public rooms, or enter a private code.");
                    return;
                }
            }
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
            await JoinWithHandoverRetryAsync(null, roomId);
        }

        // Request 14: the dropped player's way back while the host still holds the seat. Identity and points come
        // back at admission (request 13), as for any return.
        public async Task RejoinAsync()
        {
            if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return;
            if (!TryGetRejoinRecord(out var record)) return;
            _rejoining = true;
            try { await JoinWithHandoverRetryAsync(null, record.RoomId); }
            finally { _rejoining = false; }
        }

        // Has its own flag, so Host and Join stay available while the list loads.
        public async Task RefreshPublicRoomsAsync()
        {
            if (_refreshingRooms || _busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return;
            _refreshingRooms = true;
            _handler?.OnPublicRoomsChanged(_rooms, true, string.Empty);
            try
            {
                var initialization = EnsureServicesAsync();
                await AwaitWithTimeoutAsync(initialization, ROOM_QUERY_TIMEOUT_SECONDS);
                if (_disposed) return;
                var options = new QuerySessionsOptions { Count = 25 };
                options.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, GAME_VALUE, FilterOperation.Equal));
                var query = MultiplayerService.Instance.QuerySessionsAsync(options);
                await AwaitWithTimeoutAsync(query, ROOM_QUERY_TIMEOUT_SECONDS);
                var results = await query;
                if (_disposed) return;
                var rooms = new List<RoomSummary>();
                // The dropped player rejoins through its own button; its room is not offered here (request 14).
                TryGetRejoinRecord(out var rejoin);
                foreach (var result in results.Sessions)
                {
                    if (!rejoin.IsEmpty && result.Id == rejoin.RoomId) continue;
                    var status = ReadProperty(result.Properties, STATUS_KEY);
                    var ongoing = status == nameof(RoomListingStatus.Ongoing);
                    var finished = status == nameof(RoomListingStatus.Finished);
                    int.TryParse(ReadProperty(result.Properties, ROUND_KEY), NumberStyles.Integer, CultureInfo.InvariantCulture, out var round);
                    var players = result.MaxPlayers - result.AvailableSlots;
                    var held = RoomCapacity.ParseHeld(ReadProperty(result.Properties, HELD_KEY));
                    // Request 14: only rooms a player can join right now are listed; held seats count as taken.
                    if (!RoomCapacity.IsListedJoinable(players, held, result.MaxPlayers, result.IsLocked, finished)) continue;
                    rooms.Add(new RoomSummary(result.Id, result.Name, players, result.MaxPlayers, ongoing,
                        ongoing ? Math.Max(1, round) : 0, true, false));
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
            finally { _refreshingRooms = false; }
        }

        private static async Task AwaitWithTimeoutAsync(Task task, double seconds)
        {
            var timeout = Task.Delay(TimeSpan.FromSeconds(seconds));
            var finished = await Task.WhenAny(task, timeout);
            if (finished == timeout) throw new TimeoutException("The request took too long.");
            await task;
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
            var retryableJoin = _lastJoinRetryable;
            _lastJoinRetryable = false;
            if (previousAllocationId == null) _connectionCancelledByLeave = false;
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
                // A previous room's NetworkManager may still be shutting down; starting a new one now would fail.
                var shutdownDeadline = Time.realtimeSinceStartupAsDouble + NGO_SHUTDOWN_WAIT_SECONDS;
                while (_networkManager.ShutdownInProgress && Time.realtimeSinceStartupAsDouble < shutdownDeadline)
                {
                    await Task.Yield();
                    if (_disposed || generation != _roomGeneration) return null;
                }
                _bannedIdentities.Clear();
                _verifiedIdentities.Clear();
                _pendingRemovals.Clear();
                _removalReason = null;
                _kickNoticeAt = double.NegativeInfinity;
                _joinOverCapacity = false;
                _rejoinAllowed = true;
                var networkOptions = new NetworkOptions { RelayProtocol = RELAY_PROTOCOL };
                if (options != null) options.WithNetworkOptions(networkOptions);
                var joinOptions = new JoinSessionOptions();
                if (_migrationData != null)
                    joinOptions.WithHostMigration(_migrationData, SDK_UPLOAD_INTERVAL, SDK_DATA_TIMEOUT);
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
                ISession created;
                if (options != null) created = await MultiplayerService.Instance.CreateSessionAsync(options, cancellation.Token);
                else if (roomId != null) created = await MultiplayerService.Instance.JoinSessionByIdAsync(roomId, joinOptions, cancellation.Token);
                else created = await MultiplayerService.Instance.JoinSessionByCodeAsync(code, joinOptions, cancellation.Token);
                if (_disposed || generation != _roomGeneration)
                {
                    // A release ran meanwhile and never saw this room, so leave it here or it stays orphaned.
                    await DiscardStaleSessionAsync(created, attempt);
                    return null;
                }
                _session = created;
                cancellation.Token.ThrowIfCancellationRequested();
                // Request 14: the host would remove this joiner at once; say so now instead of waiting for NGO.
                if (options == null && !isRecovery && IsJoinOverCapacity(created))
                {
                    _joinOverCapacity = true;
                    attempt.Record("held_seats", "joined_over_capacity");
                    throw new InvalidOperationException(RoomCapacity.FULL_REASON);
                }
                _clientAllocation = options == null ? GetClientAllocation() : null;
                // The storage limit is read by the checkpoint uploader, which retries until it succeeds.
                if (options != null && _migrationData != null) _ = PersistRecoveryKeyAsync(_session, generation);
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
                _session.PlayerJoined += OnSessionMembersChanged;
                _session.PlayerHasLeft += OnSessionMembersChanged;
                _roomAuthority = _session.Host;
                _session.SessionHostChanged += OnSessionHostChanged;
                _session.SessionMigrated += OnSessionMigrated;
                _session.Network.MigrationFailed += OnMigrationFailed;
                _connected = _networkManager.IsConnectedClient;
                stage = "ngo_connection";
                stageStartedAt = attempt.ElapsedMs;
                // Joined the room but no NGO host answered: typically the room is handing over to a new host.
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
                        var refusedRoom = _session?.Id;
                        if (RemovalMessage.IsKickOrBan(rejection)) ForgetRejoin(refusedRoom);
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
                // A room that no longer exists can't be rejoined.
                if (roomId != null && exception is SessionException { Error: SessionError.SessionNotFound or SessionError.SessionDeleted })
                    ForgetRejoin(roomId);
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
                if (_connectionCancelledByLeave)
                {
                    Publish(ConnectionStatus.Entry, "Create a room, browse public rooms, or enter a private code.");
                    return null;
                }
                // The room exists but its host isn't reachable yet: it is changing hosts.
                var roomFull = options == null && (_joinOverCapacity || IsRoomFullFailure(exception) ||
                    IsRemovedWhileJoining(exception));
                var hostUnreachable = !roomFull && options == null && (stage == "ngo_connection" || IsHostNetworkUnreachable(exception));
                var transientJoinFailure = !roomFull && options == null && IsLobbyEventsFailure(exception);
                if ((hostUnreachable || transientJoinFailure) && retryableJoin)
                {
                    _lastJoinRetryable = true;
                    return null;
                }
                Publish(ConnectionStatus.Error, roomFull ? RoomCapacity.FULL_REASON :
                    DescribeConnectFailure(exception, options != null, roomId != null, hostUnreachable, transientJoinFailure));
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

        // The SDK joined the room but could not start or connect NGO to its host: typical while the host changes.
        private static bool IsHostNetworkUnreachable(Exception exception) =>
            exception is SessionException { Error: SessionError.NetworkSetupFailed } ||
            exception is SessionException { Error: SessionError.NetworkManagerStartFailed };

        // The SDK's Lobby events connection can fail once (code 23000) and pass on retry. It reaches the game only as
        // SessionError.Unknown with the service message, the same error as a malformed code, so the message decides.
        // QA R9: a full room is SessionError.Unknown too; only the service's text tells it apart from a bad code.
        private static bool IsRoomFullFailure(Exception exception) =>
            exception is SessionException { Error: SessionError.Unknown } sessionException &&
            RoomCapacity.IsFullServiceMessage(sessionException.Message);

        // Request 14: the host removes a joiner that took a held seat. When the SDK's join is still running then, it
        // fails with NotInLobby; nothing else removes a player that is still joining.
        private static bool IsRemovedWhileJoining(Exception exception) =>
            exception is SessionException { Error: SessionError.NotInLobby };

        private static bool IsLobbyEventsFailure(Exception exception) =>
            exception is SessionException { Error: SessionError.Unknown } sessionException &&
            sessionException.Message.IndexOf("for events", StringComparison.OrdinalIgnoreCase) >= 0;

        private static string DescribeConnectFailure(Exception exception, bool hosting, bool byRoomId, bool hostUnreachable,
            bool transientJoinFailure)
        {
            if (exception is SessionException { Error: SessionError.SessionConflict })
                return "You're still listed in that room from before. Wait a moment and try again.";
            if (hosting)
            {
                if (exception is OperationCanceledException) return "Creating the room took too long. Please try again.";
                return "Couldn't create the room. Check your internet and try again.";
            }
            if (hostUnreachable) return "That room is changing hosts right now. Try joining again in a few seconds.";
            if (transientJoinFailure) return "Couldn't reach that room right now. Try joining again in a few seconds.";
            if (byRoomId) return "Couldn't join that room. It may be full — tap Refresh and pick another.";
            return "Couldn't find that room. Check the code and try again.";
        }

        // Leaves a room that was created or joined after this attempt was released. Never touches the current room.
        private async Task DiscardStaleSessionAsync(ISession session, ConnectionAttempt attempt)
        {
            if (session == null) return;
            try { await LeaveOrDeleteRoomAsync(session); }
            catch (Exception exception)
            {
                attempt?.Record("cleanup_service", "stale_room_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
            }
            if (_session == null && _networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
        }

        public bool ConfirmAdmission()
        {
            if (!_connected || !_networkManager.IsConnectedClient ||
                (_recoveryDeadline > 0 && Time.realtimeSinceStartupAsDouble >= _recoveryDeadline)) return false;
            if (_admitted) return true;
            if (_migrationReady && _hostWaitDeadline > Time.realtimeSinceStartupAsDouble)
            {
                _admitted = true;
                _admittedUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                CurrentAttempt?.Record("host_migration", "snapshot_admitted");
                _roomAuthority = _session.Host;
                ClearHostWait();
                return true;
            }
            if (_connectionCancellation?.IsCancellationRequested != false || _admission?.TrySetResult(null) != true)
                return false;
            _admitted = true;
            _admittedUnixSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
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

        private static bool IsRoomOrMembershipGone(Exception exception)
        {
            if (exception is SessionException session)
                return session.Error == SessionError.SessionNotFound || session.Error == SessionError.SessionDeleted;
            if (exception is Unity.Services.Lobbies.LobbyServiceException lobby) return IsMissingMembership(lobby);
            return false;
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
            // This player is back: an older drop record must not make it misread a later host crash as its own outage.
            if (_hostDrops.Remove(identity))
            {
                _hostDropsDirty = true;
                SaveHostDropsAsync(_session, _roomGeneration);
            }
            return true;
        }

        public void SetRemovalReason(string reason) { _removalReason = reason; }

        public bool IsIdentityBanned(string identity) => !string.IsNullOrEmpty(identity) && _bannedIdentities.Contains(identity);

        // Server-only state for the protected room recovery snapshot.
        // A kick whose service removal is still in flight is exported as a ban too, so a successor host finishes it.
        public string[] CopyKickBans()
        {
            if (!_networkManager.IsServer) return Array.Empty<string>();
            var banned = new HashSet<string>(_bannedIdentities, StringComparer.Ordinal);
            banned.UnionWith(_pendingRemovals);
            var identities = new string[banned.Count];
            banned.CopyTo(identities);
            Array.Sort(identities, StringComparer.Ordinal);
            return identities;
        }

        // Restored bans can name players the previous host never managed to remove from the room service.
        private async Task RemoveBannedMembersAsync(ISession session, int generation)
        {
            var members = new List<string>();
            foreach (var player in session.Players)
                if (IsIdentityBanned(player.Id) && player.Id != LocalPlayerIdentity) members.Add(player.Id);
            foreach (var identity in members)
            {
                if (_disposed || _session != session || generation != _roomGeneration || !session.IsHost) return;
                try
                {
                    await session.AsHost().RemovePlayerAsync(identity);
                    CurrentAttempt?.Record("member_removal", "restored_ban_enforced");
                }
                catch (Exception exception)
                {
                    CurrentAttempt?.Record("member_removal", "restored_ban_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                }
            }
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
            // The checkpoint carries pending removals as bans (Low 11), so it is refreshed whenever that set changes.
            if (_pendingRemovals.Add(identity)) RequestCheckpointUpload();
            var generation = _roomGeneration;
            var session = _session;
            try
            {
                await session.AsHost().RemovePlayerAsync(identity);
                if (_session != session || generation != _roomGeneration) return false;
                _bannedIdentities.Add(identity);
                _pendingRemovals.Remove(identity);
                RequestCheckpointUpload();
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
            // A kick that finally failed leaves the player unaffected; a crash right now must not restore it as a ban.
            if (_session == session && generation == _roomGeneration && _pendingRemovals.Remove(identity))
                RequestCheckpointUpload();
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
            // Handing the room over is a voluntary leave (request 14).
            ForgetRejoin(session.Id);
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
                // The room was released meanwhile; whoever released it owns the busy flag and the message.
                if (_disposed || _session != session) return false;
                if (!session.IsHost)
                {
                    // The service applied a host change although the request reported a failure (M11). The successor
                    // restores from the paused checkpoint; finish the transfer as if the save had succeeded.
                    CurrentAttempt?.Record("host_transfer", "host_changed_despite_error",
                        detail: ConnectionAttempt.ExceptionDetail(exception));
                    _transferConfirmed = _handler.ConfirmedRecoveryRevision > revision;
                    if (!_transferConfirmed)
                    {
                        // No paused checkpoint was stored, so nobody can restore this match. Stop waiting.
                        _voluntaryTransfer = false;
                        FailHostWait("The host changed before the match was saved.");
                        return false;
                    }
                    _hostWaitDeadline = Time.realtimeSinceStartupAsDouble + RECOVERY_SECONDS;
                    return true;
                }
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
            var settleUntil = Math.Min(deadline, Time.realtimeSinceStartupAsDouble + TRANSFER_UPLOAD_SETTLE_SECONDS);
            // An upload generated before the pause could otherwise land after this one and store older data.
            while (IsTransferCurrent(session) && Time.realtimeSinceStartupAsDouble < settleUntil && _uploadingRecovery)
                await Task.Yield();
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
                    await UploadCheckpointAsync(session, _roomGeneration, bytes, Math.Min(10, remaining));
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

        private byte[] CaptureLeavingCheckpoint()
        {
            if (_migrationData == null) return null;
            try
            {
                var bytes = _migrationData.Generate();
                return bytes == null || bytes.Length == 0 || _handler.IsRecoveryPlaceholder(bytes) ? null : bytes;
            }
            catch (Exception exception)
            {
                CurrentAttempt?.Record("host_leave", "checkpoint_capture_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                return null;
            }
        }

        // Best effort: an upload that fails or runs out of time leaves the previous checkpoint (at most a few seconds old).
        private async Task StoreLeavingCheckpointAsync(ISession session, byte[] bytes)
        {
            var until = Time.realtimeSinceStartupAsDouble + LEAVING_CHECKPOINT_SECONDS;
            try
            {
                // An upload already in flight is older; let it land first so it cannot overwrite this one.
                while (_uploadingRecovery && _session == session && Time.realtimeSinceStartupAsDouble < until)
                    await Task.Yield();
                var remaining = until - Time.realtimeSinceStartupAsDouble;
                if (_session != session || remaining < 0.5) return;
                try { await UploadCheckpointAsync(session, _roomGeneration, bytes, remaining); }
                catch (Exception exception) when (IsRateLimited(exception) &&
                    until - Time.realtimeSinceStartupAsDouble > LEAVING_CHECKPOINT_RETRY_SECONDS + 0.5)
                {
                    // The regular uploads share the room's rate limit; one short retry usually lands.
                    CurrentAttempt?.Record("host_leave", "checkpoint_rate_limited");
                    await Task.Delay(TimeSpan.FromSeconds(LEAVING_CHECKPOINT_RETRY_SECONDS));
                    await UploadCheckpointAsync(session, _roomGeneration, bytes, until - Time.realtimeSinceStartupAsDouble);
                }
                CurrentAttempt?.Record("host_leave", "checkpoint_stored", detail: FormattableString.Invariant(
                    $" bytes={bytes.Length} ms={(LEAVING_CHECKPOINT_SECONDS - (until - Time.realtimeSinceStartupAsDouble)) * 1000:F0}"));
            }
            catch (Exception exception)
            {
                CurrentAttempt?.Record("host_leave", "checkpoint_skipped", detail: ConnectionAttempt.ExceptionDetail(exception));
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
            _leaveRequests++;
            // Leaving on purpose gives up the seat: no Rejoin button for this room (request 14).
            ForgetRejoin(_session?.Id ?? _returningRoomId);
            if (_expiredReturnCleanup)
            {
                _leftExpiredReturn = true;
                Publish(ConnectionStatus.Entry, "Just a moment — finishing up your last game.");
                return;
            }
            if (_busy)
            {
                CancelBusyOperationForLeave();
                return;
            }
            _busy = true;
            _connected = false;
            CurrentAttempt?.Record("disconnect", "requested", detail: " source=leave");
            // Request 16 A: the leaving player is already on the menu (Leaving shows no overlay). A host stores one last
            // checkpoint for whoever the Lobby elects next, within a short budget, then leaves; the remaining players
            // restore from it in the background, as for a host that dropped.
            var session = _session;
            var handingOver = session != null && IsRecoveryHost && HasOtherMembers(session, session.Host);
            // Captured before Leaving is published: the owner clears its match state on Leaving.
            var leavingCheckpoint = handingOver ? CaptureLeavingCheckpoint() : null;
            // No more regular uploads: they would capture the state the owner is about to clear.
            _admitted = false;
            Publish(ConnectionStatus.Leaving, "Leaving session...");
            if (leavingCheckpoint != null) await StoreLeavingCheckpointAsync(session, leavingCheckpoint);
            var error = await ReleaseSessionAsync();
            _busy = false;
            Publish(ConnectionStatus.Entry, error == null ? "Host or enter a join code." : "You left the room.");
        }

        // Leave during a join or a return attempt cancels that attempt; its own cleanup then shows the entry screen.
        // A host transfer in progress is not cancelled: it ends by leaving the room anyway.
        private void CancelBusyOperationForLeave()
        {
            if (_voluntaryTransfer || _steppingDown) return;
            if (_recoveryCancellation != null)
            {
                _connectionCancelledByLeave = true;
                _leftExpiredReturn = true;
                CurrentAttempt?.Record("disconnect", "requested", detail: " source=leave_during_return");
                Publish(ConnectionStatus.Leaving, "Leaving session...");
                _recoveryCancellation.Cancel();
                return;
            }
            if (_connectionCancellation == null) return;
            _connectionCancelledByLeave = true;
            CurrentAttempt?.Record("disconnect", "requested", detail: " source=leave_during_connect");
            Publish(ConnectionStatus.Leaving, "Leaving session...");
            _connectionCancellation.Cancel();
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
            _hostDrops.Clear();
            ClearHeldSeats();
            _storageInfo = null;
            _connected = false;
            _admitted = false;
            _clientAllocation = null;
            var session = _session;
            _session = null;
            if (_recoveryDeadline > 0 && _networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            if (session != null)
            {
                session.RemovedFromSession -= OnRemovedFromSession;
                session.PlayerJoined -= OnSessionMembersChanged;
                session.PlayerHasLeft -= OnSessionMembersChanged;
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
            if (eventType == NetworkEvent.Data)
            {
                _transportProbe.RecordReceived(payload.Count);
                if (!_networkManager.IsServer) _lastHostDataAt = Time.realtimeSinceStartupAsDouble;
            }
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
            // A connection replaced by the same player's new one is not a drop: that player is still here.
            if (_verifiedIdentities.Remove(clientId, out var droppedIdentity) && _networkManager.IsServer &&
                !FindVerifiedConnection(droppedIdentity).HasValue)
                RecordHostDrop(droppedIdentity);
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
            ClearHeldSeats();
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
            if (_hostWaitDeadline > 0)
            {
                ForgetRejoin(_session?.Id);
                FailHostWait("The room ended before a host could restore the match.");
            }
            else if (_connected) HandleDisconnect("session_removed");
            // HandleDisconnect is probing the room; make sure it ends with the removal, not a wait or a rejoin.
            else if (_probingHostLoss && string.IsNullOrEmpty(_removalReason))
                _removalReason = "The host removed you from the room.";
        }

        private void MarkConnectionTrouble(string cause)
        {
            _connectionTroubleAt = Time.realtimeSinceStartupAsDouble;
            CurrentAttempt?.Record("connection_trouble", "marked", detail: " cause=" + cause);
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
            }
            if (!_handler.OnResumeAuthority(_roomAuthority, now >= _hostWaitDeadline - 3)) return;
            _roomAuthority = _session.Host;
            ClearHostWait();
            // Rotate: the former host must not be able to read this authority's checkpoints.
            if (_migrationData != null) _ = PersistRecoveryKeyAsync(_session, _roomGeneration, _handler.RestoredRecoveryKey);
            _ = RemoveBannedMembersAsync(_session, _roomGeneration);
        }

        private async void HandleDisconnect(string source)
        {
            var attempt = CurrentAttempt;
            attempt?.Record("disconnect", "observed", detail: " source=" + source);
            attempt?.SetOutcome("disconnected");
            if (source != "session_removed") MarkConnectionTrouble(source);
            var networkReason = _networkManager.DisconnectReason;
            // NGO returns a server-supplied reason in preference to its generated transport diagnostic.
            // Request 16 A: a host that left shut its network down with NGO's own reason; that hands the room over.
            var hostShutdown = HostHandoverRules.IsHostShutdown(networkReason);
            var serverReason = !string.IsNullOrEmpty(networkReason) && !hostShutdown &&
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
            // A kick the host announced decides the outcome when the room service removed this player or stopped its
            // network without a transport failure, whichever reaches this client first (request 14, follow-up "kick
            // shown as a drop"). A real drop or a host crash in the same moment keeps its normal handling.
            var cleanStop = networkStopped && !transportTimeout && !relayAllocationInvalid && !_transportFailed;
            if (IsKickNoticeActive() && string.IsNullOrEmpty(_removalReason) &&
                (source == "session_removed" || serverReason || cleanStop))
            {
                _removalReason = RemovalMessage.KICKED;
                attempt?.Record("kick_notice", "applied", detail: " source=" + source);
            }
            if (!string.IsNullOrEmpty(_removalReason) && RemovalMessage.IsKickOrBan(_removalReason)) ForgetRejoin(session?.Id);
            if (networkStopped && (_voluntaryTransfer || _hostWaitDeadline > 0)) return;
            if (networkStopped && _admitted && session != null && session.IsHost)
            {
                BeginStepDown(session);
                return;
            }
            // A stop this client made after the host recorded dropping it is its own outage, whatever event NGO kept.
            var ownDrop = _stallDropConfirmed && networkStopped;
            _stallDropConfirmed = false;
            var hostTransportLost = !ownDrop && (_networkManager.DisconnectEvent == NetworkTransport.DisconnectEvents.ClosedByRemote ||
                relayAllocationInvalid || hostShutdown);
            // A host that closed this connection with a reason (identity timeout, duplicate login) is still there:
            // show its reason instead of waiting for a new host (Low 18).
            if (networkStopped && _admitted && session != null && !session.IsHost && string.IsNullOrEmpty(_removalReason) &&
                !serverReason && (hostTransportLost || IsMigrating && !ownDrop))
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
                if (!string.IsNullOrEmpty(_removalReason))
                    _admission.TrySetResult(_removalReason);
                else if (serverReason)
                    _admission.TrySetResult(networkReason);
                // Before admission the host removes a joiner that took a held seat (request 14).
                else if (source == "session_removed")
                    _admission.TrySetResult(session != null && IsJoinOverCapacity(session) ? RoomCapacity.FULL_REASON :
                        "The room removed this player. Head back to the menu to play again.");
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
                reason = DescribeServiceRemoval(session);
            if (string.IsNullOrEmpty(reason) && attempt?.IsRecovery == true) reason = RECOVERY_FAILED_MESSAGE;
            if (string.IsNullOrEmpty(reason)) reason = "Lost connection to the game.";
            Publish(ConnectionStatus.Disconnected, reason);
            await ReleaseSessionAsync();
            _busy = false;
        }

        // A removal soon after this client's own connection trouble is the room service dropping it, not a kick,
        // unless the host announced a kick.
        private string DescribeServiceRemoval(ISession session)
        {
            var sinceTrouble = Time.realtimeSinceStartupAsDouble - _connectionTroubleAt;
            var message = RemovalMessage.ForServiceRemoval(IsKickNoticeActive(), sinceTrouble, session?.Code);
            if (RemovalMessage.IsKickOrBan(message)) ForgetRejoin(session?.Id);
            return message;
        }

        private bool IsKickNoticeActive() =>
            RemovalMessage.IsKickNoticeActive(Time.realtimeSinceStartupAsDouble - _kickNoticeAt);

        // The host announced (pending) or withdrew (a failed kick) this player's removal.
        public void SetKickNotice(bool pending)
        {
            if (_disposed || _session == null || _session.IsHost) return;
            _kickNoticeAt = pending ? Time.realtimeSinceStartupAsDouble : double.NegativeInfinity;
            CurrentAttempt?.Record("kick_notice", pending ? "received" : "withdrawn");
            if (pending) ForgetRejoin(_session.Id);
        }

        // Decides whether the host is gone or this client lost its own link. Evidence, strongest first:
        // - the Lobby already elected another host: gone;
        // - the host recorded that it dropped this client (nptHostDrops): the host is alive, the outage was ours;
        // - another member reported losing the same host recently: gone;
        // - the room service answered but the host recorded no drop within the check window: gone. This also covers
        //   two-player rooms, where no other member can report.
        // If the room service never answers, the outage is ours.
        private async Task<bool> ConfirmHostLossWithPeersAsync(ISession session, string host)
        {
            var hasPeers = HasOtherMembers(session, host);
            if (hasPeers)
            {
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
            }
            var reachedService = hasPeers;
            var until = Time.realtimeSinceStartupAsDouble + HOST_LOSS_CONFIRM_SECONDS;
            while (!_disposed && _session == session && _hostWaitDeadline == 0)
            {
                if (session.Host != host) return true;
                if (reachedService && HostDroppedThisPlayer(session))
                {
                    CurrentAttempt?.Record("host_loss", "host_recorded_drop");
                    return false;
                }
                if (hasPeers && PeerReportedHostLoss(session, host)) return true;
                if (Time.realtimeSinceStartupAsDouble >= until)
                {
                    if (reachedService) CurrentAttempt?.Record("host_loss", "no_drop_recorded", detail: " peers=" + hasPeers);
                    return reachedService;
                }
                await Task.Delay(HOST_LOSS_POLL_MS);
                if (_disposed || _session != session) return false;
                try
                {
                    await session.RefreshAsync();
                    reachedService = true;
                }
                catch (Exception exception)
                {
                    CurrentAttempt?.Record("host_loss", "refresh_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                }
            }
            return false;
        }

        // The host's record of members it dropped, newer than this client's own admission to the room.
        private bool HostDroppedThisPlayer(ISession session)
        {
            var text = ReadProperty(session.Properties, HOST_DROPS_KEY);
            if (string.IsNullOrEmpty(text)) return false;
            var me = LocalPlayerIdentity;
            foreach (var entry in text.Split(';'))
            {
                var parts = entry.Split('|');
                if (parts.Length != 2 || parts[0] != me) continue;
                if (!long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var droppedAt)) continue;
                if (droppedAt >= _admittedUnixSeconds - HOST_DROP_CLOCK_SLACK_SECONDS) return true;
            }
            return false;
        }

        // Host only: remember that a verified member's connection was lost, and publish it for HostDroppedThisPlayer.
        private void RecordHostDrop(string identity)
        {
            var session = _session;
            if (session == null || !session.IsHost || !_admitted || _hostWaitDeadline > 0 || string.IsNullOrEmpty(identity)) return;
            // A host whose own server is stopping drops everyone at once; those are not member outages.
            if (_steppingDown || _networkManager.ShutdownInProgress || !_networkManager.IsListening) return;
            // Nor are drops seen as this host wakes from its own stall, before its frame loop has run again.
            var sinceLastFrame = Time.realtimeSinceStartupAsDouble - _lastFrameAt;
            if (_lastFrameAt >= 0 && sinceLastFrame > FRAME_STALL_SECONDS) return;
            if (HasInvalidRelayAllocation()) return;
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _hostDrops[identity] = now;
            var expired = new List<string>();
            foreach (var drop in _hostDrops)
                if (now - drop.Value > HOST_DROP_MAX_AGE_SECONDS) expired.Add(drop.Key);
            foreach (var key in expired) _hostDrops.Remove(key);
            while (_hostDrops.Count > HOST_DROP_MAX_ENTRIES)
            {
                string oldest = null;
                foreach (var drop in _hostDrops)
                    if (oldest == null || drop.Value < _hostDrops[oldest]) oldest = drop.Key;
                _hostDrops.Remove(oldest);
            }
            _hostDropsDirty = true;
            SaveHostDropsAsync(session, _roomGeneration);
        }

        private async void SaveHostDropsAsync(ISession session, int generation)
        {
            if (_savingHostDrops) return;
            _savingHostDrops = true;
            try
            {
                while (_hostDropsDirty && !_disposed && _session == session && generation == _roomGeneration && session.IsHost)
                {
                    _hostDropsDirty = false;
                    var entries = new List<string>();
                    foreach (var drop in _hostDrops)
                        entries.Add(drop.Key + "|" + drop.Value.ToString(CultureInfo.InvariantCulture));
                    var text = string.Join(";", entries);
                    try
                    {
                        await SaveHostPropertiesAsync(session, host =>
                            host.SetProperty(HOST_DROPS_KEY, new SessionProperty(text, VisibilityPropertyOptions.Member)));
                        CurrentAttempt?.Record("host_drops", "saved", detail: " entries=" + entries.Count.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Exception exception)
                    {
                        CurrentAttempt?.Record("host_drops", "save_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                        if (IsRateLimited(exception))
                        {
                            _hostDropsDirty = true;
                            await Task.Delay(TimeSpan.FromSeconds(2));
                        }
                    }
                }
            }
            finally { _savingHostDrops = false; }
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
            _returningRoomId = roomId;
            var secondsLeft = Math.Max(0, _recoveryDeadline - Time.realtimeSinceStartupAsDouble);
            using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(secondsLeft));
            _recoveryCancellation = grace;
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
            _recoveryCancellation = null;
            _returningRoomId = null;
            if (_disposed) return;
            if (failure == "That room has closed." || RemovalMessage.IsKickOrBan(failure)) ForgetRejoin(roomId);
            if (failure != null)
            {
                var leftByUser = _connectionCancelledByLeave;
                _expiredReturnCleanup = expired && !recovery.IsCompleted;
                interrupted.Record("relay_recovery", "ended_without_admission", detail: FormattableString.Invariant(
                    $" sinceDetectionMs={(Time.realtimeSinceStartupAsDouble - detectedAt) * 1000:F1} leftByUser={leftByUser}"));
                if (leftByUser && !_expiredReturnCleanup)
                {
                    _leftExpiredReturn = false;
                    _connectionCancelledByLeave = false;
                    Publish(ConnectionStatus.Entry, "Create a room, browse public rooms, or enter a private code.");
                }
                else
                {
                    var message = _expiredReturnCleanup
                        ? leftByUser ? "Just a moment — finishing up your last game." : "Couldn't get you back in time. Head back to the menu."
                        : failure;
                    Publish(leftByUser ? ConnectionStatus.Entry : ConnectionStatus.Disconnected, message);
                }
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

        #region Held seats
        // Host only. Match reports every identity whose seat it holds (a live return slot, not admitted).
        public void UpdateHeldSeats(IReadOnlyCollection<string> identities)
        {
            _heldIdentities.Clear();
            if (identities != null)
                foreach (var identity in identities)
                    if (!string.IsNullOrEmpty(identity)) _heldIdentities.Add(identity);
            CurrentAttempt?.Record("held_seats", "updated", detail: " held=" + _heldIdentities.Count.ToString(CultureInfo.InvariantCulture));
            EvaluateHeldSeats();
        }

        // A joiner removed because held seats left no room for it; its failed verification then reads "full".
        public bool WasRefusedForCapacity(string identity)
        {
            if (string.IsNullOrEmpty(identity) || !_capacityRefusals.TryGetValue(identity, out var refusedAt)) return false;
            return Time.realtimeSinceStartupAsDouble - refusedAt <= CAPACITY_REFUSAL_SECONDS;
        }

        private bool IsHeldSeat(string identity) => !string.IsNullOrEmpty(identity) && _heldIdentities.Contains(identity);

        private void ClearHeldSeats()
        {
            _heldIdentities.Clear();
            _capacityRefusals.Clear();
            _publishedHeld = null;
            _heldToPublish = null;
        }

        // A joiner whose own seat is held is a returning player, never one too many. The host removes an outsider
        // within about a second, often before the SDK hands the joined room back; this player then no longer counts
        // among the members, so it is added back to tell whether its join went over the cap.
        private bool IsJoinOverCapacity(ISession session)
        {
            var identity = LocalPlayerIdentity;
            var heldIds = ReadProperty(session.Properties, HELD_IDS_KEY);
            if (!string.IsNullOrEmpty(heldIds) && Array.IndexOf(heldIds.Split(','), identity) >= 0) return false;
            var held = RoomCapacity.ParseHeld(ReadProperty(session.Properties, HELD_KEY));
            var member = session.HasPlayer(identity);
            var members = member ? session.PlayerCount : session.PlayerCount + 1;
            var overCapacity = RoomCapacity.CountExcessMembers(members, held, session.MaxPlayers) > 0;
            CurrentAttempt?.Record("held_seats", "join_checked", detail: FormattableString.Invariant(
                $" members={members} held={held} max={session.MaxPlayers} member={member} overCapacity={overCapacity}"));
            return overCapacity;
        }

        private void OnSessionMembersChanged(string playerId) { EvaluateHeldSeats(); }

        private void TickHeldSeats()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextHeldSeatsCheck) return;
            _nextHeldSeatsCheck = now + HELD_SEATS_CHECK_SECONDS;
            EvaluateHeldSeats();
        }

        private bool CanManageSeats(ISession session) =>
            !_disposed && session != null && session == _session && session.IsHost && _networkManager.IsServer &&
            _admitted && _hostWaitDeadline == 0 && !_voluntaryTransfer && !IsMigrating;

        // Publishes the held seats outside the room service for the list, and removes outsiders past the cap.
        private void EvaluateHeldSeats()
        {
            var session = _session;
            if (!CanManageSeats(session)) return;
            var outside = RoomCapacity.CountHeldOutside(_heldIdentities, IsSessionMember);
            var ids = new List<string>(_heldIdentities);
            ids.Sort(StringComparer.Ordinal);
            var publication = RoomCapacity.FormatHeld(outside) + "|" + string.Join(",", ids);
            if (publication != _publishedHeld)
            {
                _heldToPublish = publication;
                SaveHeldSeatsAsync(session, _roomGeneration);
            }
            var excess = RoomCapacity.CountExcessMembers(session.PlayerCount, outside, session.MaxPlayers);
            if (excess > 0) RemoveOutsidersAsync(session, _roomGeneration);
        }

        private async void SaveHeldSeatsAsync(ISession session, int generation)
        {
            if (_savingHeld) return;
            _savingHeld = true;
            try
            {
                while (CanManageSeats(session) && generation == _roomGeneration && _heldToPublish != _publishedHeld)
                {
                    var publication = _heldToPublish;
                    var separator = publication.IndexOf('|');
                    var count = publication.Substring(0, separator);
                    var ids = publication.Substring(separator + 1);
                    try
                    {
                        await SaveHostPropertiesAsync(session, host =>
                        {
                            host.SetProperty(HELD_KEY, new SessionProperty(count, VisibilityPropertyOptions.Public));
                            host.SetProperty(HELD_IDS_KEY, new SessionProperty(ids, VisibilityPropertyOptions.Member));
                        });
                        if (_session != session || generation != _roomGeneration) return;
                        _publishedHeld = publication;
                        CurrentAttempt?.Record("held_seats", "published", detail: " outside=" + count +
                            " held=" + _heldIdentities.Count.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Exception exception)
                    {
                        CurrentAttempt?.Record("held_seats", "publish_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                        await Task.Delay(TimeSpan.FromSeconds(2));
                    }
                }
            }
            finally { _savingHeld = false; }
        }

        // The newest members that are neither admitted, held nor the host are the outsiders who took a held seat.
        // An outsider already on NGO is refused at identity verification, which no longer finds it in the room.
        private async void RemoveOutsidersAsync(ISession session, int generation)
        {
            if (_removingOutsiders) return;
            _removingOutsiders = true;
            try
            {
                await Task.Delay(OUTSIDER_GRACE_MS);
                if (!CanManageSeats(session) || generation != _roomGeneration) return;
                var outside = RoomCapacity.CountHeldOutside(_heldIdentities, IsSessionMember);
                var excess = RoomCapacity.CountExcessMembers(session.PlayerCount, outside, session.MaxPlayers);
                if (excess <= 0)
                {
                    CurrentAttempt?.Record("held_seats", "outsider_left_by_itself");
                    return;
                }
                var candidates = new List<IReadOnlyPlayer>();
                foreach (var player in session.Players)
                {
                    if (player.Id == LocalPlayerIdentity || IsHeldSeat(player.Id) || FindVerifiedConnection(player.Id).HasValue ||
                        _pendingRemovals.Contains(player.Id)) continue;
                    candidates.Add(player);
                }
                candidates.Sort((first, second) => second.Joined.CompareTo(first.Joined));
                var count = Math.Min(excess, candidates.Count);
                for (var index = 0; index < count; index++)
                {
                    if (!CanManageSeats(session) || generation != _roomGeneration) return;
                    var identity = candidates[index].Id;
                    _capacityRefusals[identity] = Time.realtimeSinceStartupAsDouble;
                    try
                    {
                        // Not a kick: no ban, so the player can join once a seat opens.
                        await session.AsHost().RemovePlayerAsync(identity);
                        CurrentAttempt?.Record("held_seats", "outsider_removed", detail: " excess=" + excess.ToString(CultureInfo.InvariantCulture));
                    }
                    catch (Exception exception)
                    {
                        CurrentAttempt?.Record("held_seats", "outsider_removal_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                    }
                }
            }
            finally { _removingOutsiders = false; }
        }
        #endregion

        #region Rejoin record
        // Shown on the main screen while the seat in this player's last room is still held (request 14).
        public bool TryGetRejoinOffer(out string roomName, out int secondsLeft)
        {
            roomName = string.Empty;
            secondsLeft = 0;
            if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup || _session != null || _disposed) return false;
            if (!TryGetRejoinRecord(out var record)) return false;
            roomName = record.RoomName;
            secondsLeft = record.SecondsLeft(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            return secondsLeft > 0;
        }

        private bool TryGetRejoinRecord(out RejoinRecord record)
        {
            record = _rejoinStore.Load(LocalPlayerIdentity);
            if (record.SecondsLeft(DateTimeOffset.UtcNow.ToUnixTimeSeconds()) > 0) return true;
            record = default;
            return false;
        }

        // Bootstrap reports the match phase: after the final standings nothing is held, so nothing is offered.
        public void SetRejoinAllowed(bool allowed)
        {
            if (_rejoinAllowed == allowed) return;
            _rejoinAllowed = allowed;
            if (!allowed) ForgetRejoin(_session?.Id);
        }

        // While seated, the record's time is kept current, so after a drop or a closed app it says when the player
        // was last connected. A host wait counts as seated; a host stepping down has lost its connection.
        private void TickRejoinRecord()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (now < _nextRejoinSave) return;
            var session = _session;
            var seated = _admitted && _connected && !_busy || _hostWaitDeadline > 0 && !_steppingDown;
            if (session == null || !seated || !_rejoinAllowed || _voluntaryTransfer || IsKickNoticeActive()) return;
            var identity = LocalPlayerIdentity;
            if (string.IsNullOrEmpty(identity)) return;
            _nextRejoinSave = now + REJOIN_SAVE_SECONDS;
            var record = new RejoinRecord(session.Id, session.Name, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            _rejoinStore.Save(identity, record, now);
        }

        // A voluntary leave, a kick or a closed room: no Rejoin for that room.
        private void ForgetRejoin(string roomId)
        {
            var identity = LocalPlayerIdentity;
            if (string.IsNullOrEmpty(roomId) || _rejoinStore.Load(identity).RoomId != roomId) return;
            _rejoinStore.Forget(identity);
            _nextRejoinSave = 0;
            CurrentAttempt?.Record("rejoin", "forgotten");
        }
        #endregion

        #region Presentation
        private void Publish(ConnectionStatus status, string message)
        {
            if (_disposed) return;
            _handler?.OnSessionChanged(status, message, _session?.Code ?? string.Empty, _session != null && _session.IsHost && _networkManager.IsServer);
        }
        #endregion
        #region Frame updates
        private void Update()
        {
            TickFrameStall();
            _transportProbe.Tick();
            TickHostWait();
            TickHostSilence();
            TickCheckpointUploads();
            TickHeldSeats();
            TickRejoinRecord();
        }

        // A long gap between frames (a hang, a debugger, a suspended process) lets the room service lose this client.
        private void TickFrameStall()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var stalled = _lastFrameAt >= 0 && now - _lastFrameAt > FRAME_STALL_SECONDS;
            _lastFrameAt = now;
            if (!stalled || _session == null) return;
            MarkConnectionTrouble("frame_stall");
            if (!_session.IsHost && _admitted && _connected && !_checkingStall) _ = CheckStallOutcomeAsync(_session, _roomGeneration);
        }

        // QA R5: the host drops a silent client after about 30 s, but a client that wakes from a longer stall keeps a
        // valid Relay link and would sit on a stale room until its own transport timeout. If the host has recorded
        // dropping this client, end the stale connection now so the normal return starts at once.
        private async Task CheckStallOutcomeAsync(ISession session, int generation)
        {
            _checkingStall = true;
            var attempt = CurrentAttempt;
            attempt?.Record("stall_check", "started");
            try
            {
                var until = Time.realtimeSinceStartupAsDouble + STALL_CHECK_SECONDS;
                while (!_disposed && _session == session && generation == _roomGeneration && _connected && _admitted &&
                    Time.realtimeSinceStartupAsDouble < until)
                {
                    try { await session.RefreshAsync(); }
                    catch (Exception exception)
                    {
                        attempt?.Record("stall_check", "refresh_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
                    }
                    if (_disposed || _session != session || generation != _roomGeneration || !_connected || !_admitted) return;
                    if (HostDroppedThisPlayer(session))
                    {
                        attempt?.Record("stall_check", "host_recorded_drop");
                        // Treated like a transport failure, so the disconnect starts the Relay return.
                        _transportFailed = true;
                        _transportFailureAt = Time.realtimeSinceStartupAsDouble;
                        _stallDropConfirmed = true;
                        _networkManager.Shutdown();
                        return;
                    }
                    await Task.Delay(STALL_CHECK_POLL_MS);
                }
                attempt?.Record("stall_check", "no_drop_recorded");
            }
            finally { _checkingStall = false; }
        }

        // Android pauses the whole game loop. A host that resumes after a long pause is handled by the normal
        // host-loss and step-down paths; before pausing, it tries to store a fresh checkpoint for a successor.
        private void OnApplicationPause(bool paused)
        {
            var now = Time.realtimeSinceStartupAsDouble;
            if (paused)
            {
                _pausedAt = now;
                _rejoinStore.Flush();
                CurrentAttempt?.Record("application", "paused", detail: " host=" + IsRecoveryHost);
                if (_session != null) MarkConnectionTrouble("application_paused");
                if (IsRecoveryHost) RequestCheckpointUpload();
                TickCheckpointUploads();
                return;
            }
            if (_pausedAt < 0) return;
            var pausedSeconds = now - _pausedAt;
            _pausedAt = -1;
            // Nothing could arrive while paused; the silence clock restarts from the resume.
            _lastHostDataAt = now;
            CurrentAttempt?.Record("application", "resumed", detail: FormattableString.Invariant($" pausedSeconds={pausedSeconds:F1}"));
            HandOverAfterPause(pausedSeconds);
        }

        // Request 16 A: after a pause as long as the clients' transport timeout, every client has dropped this host and
        // waits for a new one. The Lobby still lists this host, so no election would come: leave, and rejoin as a player.
        private void HandOverAfterPause(double pausedSeconds)
        {
            var session = _session;
            var clientTimeout = _transport is UnityTransport transport && transport.DisconnectTimeoutMS > 0
                ? transport.DisconnectTimeoutMS / 1000.0 : DEFAULT_CLIENT_TIMEOUT_SECONDS;
            var eligible = session != null && IsRecoveryHost && _hostWaitDeadline == 0 && !_voluntaryTransfer && !_busy;
            if (!HostHandoverRules.ShouldHandOverAfterPause(pausedSeconds, clientTimeout, eligible,
                    eligible && HasOtherMembers(session, session.Host))) return;
            CurrentAttempt?.Record("host_step_down", "after_pause",
                detail: FormattableString.Invariant($" pausedSeconds={pausedSeconds:F1} clientTimeout={clientTimeout:F0}"));
            BeginStepDown(session, "You were away, so the room is passing to another player…");
        }

        private void TickHostSilence()
        {
            var session = _session;
            var watching = session != null && !session.IsHost && _admitted && _connected && !_busy &&
                _hostWaitDeadline == 0 && _pausedAt < 0 && _networkManager.IsConnectedClient;
            var now = Time.realtimeSinceStartupAsDouble;
            if (!watching || _lastHostDataAt < 0) _lastHostDataAt = now;
            var silent = watching && HostHandoverRules.IsHostSilent(now - _lastHostDataAt);
            if (silent == _hostSilent) return;
            _hostSilent = silent;
            CurrentAttempt?.Record("host_silence", silent ? "started" : "ended",
                detail: FormattableString.Invariant($" quietSeconds={now - _lastHostDataAt:F1}"));
        }
        #endregion

        #region Host step-down
        private void BeginStepDown(ISession session, string message = "Connection lost. Handing the room to another player…")
        {
            _steppingDown = true;
            _stepDownSession = session;
            _stepDownCode = session.Code;
            BeginHostWait(message);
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
                        // The room was deleted, or this player was already removed: there is nothing left to leave.
                        if (IsRoomOrMembershipGone(exception))
                        {
                            CurrentAttempt?.Record("host_step_down", "room_already_gone", detail: ConnectionAttempt.ExceptionDetail(exception));
                            CompleteStepDown(session);
                            return;
                        }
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
            ClearHeldSeats();
            session.RemovedFromSession -= OnRemovedFromSession;
            session.PlayerJoined -= OnSessionMembersChanged;
            session.PlayerHasLeft -= OnSessionMembersChanged;
            session.SessionHostChanged -= OnSessionHostChanged;
            session.SessionMigrated -= OnSessionMigrated;
            session.Network.MigrationFailed -= OnMigrationFailed;
            if (_networkManager != null && _networkManager.IsListening) _networkManager.Shutdown();
            _busy = false;
            CurrentAttempt?.Record("host_step_down", "completed");
            if (TryGetRejoinRecord(out _))
            {
                Publish(ConnectionStatus.Disconnected, "Another player is the host now. Rejoining you as a player…");
                RejoinAfterStepDown();
                return;
            }
            Publish(ConnectionStatus.Disconnected, "You lost connection, so another player is now the host. Join again with code " +
                code + " to keep playing.");
        }

        // Request 16 A: the former host returns as a normal player (identity and points come back at admission, as
        // for any rejoin) while its seat is held. The Lobby first elects a successor, which then restores the match,
        // so the first try waits a moment and failures are retried. Leave (which forgets the seat) stops it.
        private async void RejoinAfterStepDown()
        {
            var leaveRequests = _leaveRequests;
            var until = Time.realtimeSinceStartupAsDouble + AUTO_REJOIN_SECONDS;
            while (!_disposed && _session == null && leaveRequests == _leaveRequests &&
                Time.realtimeSinceStartupAsDouble < until)
            {
                await Task.Delay(AUTO_REJOIN_RETRY_MS);
                if (_disposed || _session != null || leaveRequests != _leaveRequests || !TryGetRejoinRecord(out _)) return;
                if (_busy || _recoveryDeadline > 0 || _expiredReturnCleanup) continue;
                Debug.Log("[Session] Former host rejoining as a player.", this);
                await RejoinAsync();
            }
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
                    // Checkpoints can be sealed from now on; store one without waiting for the next interval.
                    RequestCheckpointUpload();
                    return;
                }
                catch (Exception exception)
                {
                    if (!IsRecoveryKeyOwner(session, generation)) return;
                    var service = exception as SessionException;
                    if (service?.Error == SessionError.RateLimitExceeded)
                    {
                        rateLimits = Math.Min(3, rateLimits + 1);
                        delay = Math.Min(MAX_RATE_LIMIT_BACKOFF_SECONDS, RATE_LIMIT_BACKOFF_SECONDS * Math.Pow(2, rateLimits - 1));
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

        #region Checkpoint storage
        // The game stores every checkpoint itself through the Lobby migration-data API, from the first admission on.
        // The SDK's own upload loop is never reached (SDK_UPLOAD_INTERVAL): it threw an uncaught "Upload migration data
        // failed" on every new host (N6) and then stopped for good. The storage address and size limit are fetched here
        // too, and refetched after any failure, so one failed read never stops checkpoints (M14). Re-reading the address
        // once a minute also tells a host that the room service no longer treats it as the host (Low 19).
        public void RequestCheckpointUpload()
        {
            _uploadRequested = true;
            _nextRecoveryUpload = 0;
        }

        private void TickCheckpointUploads()
        {
            if (_migrationData == null || _handler == null || !IsRecoveryHost)
            {
                _uploadGeneration = -1;
                return;
            }
            var now = Time.realtimeSinceStartupAsDouble;
            if (_uploadGeneration != _roomGeneration)
            {
                _uploadGeneration = _roomGeneration;
                _recoveryUploadBackoffUntil = 0;
                _recoveryUploadRateLimits = 0;
                _nextRecoveryUpload = 0;
            }
            // A transfer uploads its own final checkpoint; a host wait or a migration means this host may not own storage.
            if (_uploadingRecovery || _voluntaryTransfer || _hostWaitDeadline > 0 || IsMigrating) return;
            // The SDK also skips storage while alone: there is nobody to hand the match to.
            if (_session.PlayerCount < 2 || _session.State != SessionState.Connected) return;
            if (now < _nextRecoveryUpload || now < _recoveryUploadBackoffUntil) return;
            UploadRecoveryDataAsync(_session, _roomGeneration);
        }

        private bool IsUploadCurrent(ISession session, int generation) =>
            !_disposed && _session == session && generation == _roomGeneration && session.IsHost;

        private async void UploadRecoveryDataAsync(ISession session, int generation)
        {
            _uploadingRecovery = true;
            // A request made after this point (for example a new admission) needs another upload once this one ends.
            _uploadRequested = false;
            var retrySeconds = RECOVERY_UPLOAD_SECONDS;
            try
            {
                // The size limit must be known before capture, or Generate keeps the last complete checkpoint.
                await EnsureStorageInfoAsync(session, generation);
                if (!IsUploadCurrent(session, generation)) return;
                var bytes = _migrationData.Generate();
                // A placeholder means no recovery key or no complete capture yet. Never replace stored data with it.
                if (bytes == null || bytes.Length == 0 || _handler.IsRecoveryPlaceholder(bytes))
                {
                    retrySeconds = PLACEHOLDER_RETRY_SECONDS;
                    return;
                }
                await UploadCheckpointAsync(session, generation, bytes, 10);
                if (!IsUploadCurrent(session, generation)) return;
                // The service accepted these bytes: that is the storage receipt.
                _handler.OnRecoveryStorageReadback(bytes);
                RecoveryStorageError = null;
                _recoveryUploadRateLimits = 0;
                _recoveryUploadBackoffUntil = 0;
            }
            catch (Exception exception)
            {
                if (!IsUploadCurrent(session, generation)) return;
                RecoveryStorageError = DescribeStorageError(exception);
                if (IsRateLimited(exception))
                {
                    _recoveryUploadRateLimits = Math.Min(3, _recoveryUploadRateLimits + 1);
                    var backoff = Math.Min(MAX_RATE_LIMIT_BACKOFF_SECONDS,
                        RATE_LIMIT_BACKOFF_SECONDS * Math.Pow(2, _recoveryUploadRateLimits - 1));
                    _recoveryUploadBackoffUntil = Time.realtimeSinceStartupAsDouble + backoff;
                }
                else retrySeconds = STORAGE_INFO_RETRY_SECONDS;
                if (IsNotRoomHost(exception)) CheckHostRoleAsync(session, generation);
                CurrentAttempt?.Record("recovery_upload", "failed", detail: " error=" + RecoveryStorageError.Replace(' ', '_'));
                Debug.LogWarning("Recovery checkpoint upload failed; retrying: " + RecoveryStorageError, this);
            }
            finally
            {
                _uploadingRecovery = false;
                if (!_disposed && generation == _roomGeneration && _session == session)
                {
                    var nextUpload = Time.realtimeSinceStartupAsDouble + retrySeconds;
                    if (_uploadRequested) nextUpload = 0;
                    _nextRecoveryUpload = Math.Max(_recoveryUploadBackoffUntil, nextUpload);
                }
            }
        }

        // Every checkpoint upload, including the transfer's, goes through here.
        private async Task UploadCheckpointAsync(ISession session, int generation, byte[] bytes, double timeoutSeconds)
        {
            await EnsureStorageInfoAsync(session, generation);
            var info = _storageInfo;
            if (info == null) throw new InvalidOperationException("Checkpoint storage is unavailable.");
            var options = new Unity.Services.Lobbies.Models.LobbyUploadMigrationDataOptions
            { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
            try
            {
                await Unity.Services.Lobbies.LobbyService.Instance.UploadMigrationDataAsync(info, bytes, options);
            }
            catch (Exception exception) when (!IsRateLimited(exception))
            {
                // The signed storage address may have expired or been replaced; the next upload fetches a fresh one.
                if (ReferenceEquals(_storageInfo, info)) _storageInfo = null;
                throw;
            }
        }

        private async Task EnsureStorageInfoAsync(ISession session, int generation)
        {
            var now = DateTime.UtcNow;
            var info = _storageInfo;
            if (info != null && _storageInfoGeneration == generation && now < _storageInfoRefreshAt &&
                info.Expires > now.AddSeconds(STORAGE_INFO_EXPIRY_MARGIN_SECONDS)) return;
            var fetched = await Unity.Services.Lobbies.LobbyService.Instance.GetMigrationDataInfoAsync(session.Id);
            if (!IsUploadCurrent(session, generation)) throw new OperationCanceledException("The room changed during the storage read.");
            _storageInfo = fetched;
            _storageInfoGeneration = generation;
            _storageInfoRefreshAt = DateTime.UtcNow.AddSeconds(STORAGE_INFO_REFRESH_SECONDS);
            _handler.OnRecoveryStorageLimit(fetched.MaxSize);
        }

        private static string DescribeStorageError(Exception exception)
        {
            if (exception is Unity.Services.Lobbies.LobbyServiceException lobby)
                return lobby.Reason + " (" + lobby.ErrorCode.ToString(CultureInfo.InvariantCulture) + "): " + lobby.Message;
            if (exception is SessionException service) return service.Error + ": " + service.Message;
            return exception.GetType().Name + ": " + exception.Message;
        }

        private static bool IsNotRoomHost(Exception exception) =>
            exception is Unity.Services.Lobbies.LobbyServiceException lobby &&
            lobby.Reason == Unity.Services.Lobbies.LobbyExceptionReason.Forbidden;

        // The room service refused this host's storage access. If it elected another host that this host never heard
        // about (for example while its Lobby connection was down but Relay kept running), stop running the match here.
        private async void CheckHostRoleAsync(ISession session, int generation)
        {
            if (_checkingHostRole) return;
            _checkingHostRole = true;
            try
            {
                await session.RefreshAsync();
                // Let a host-change event from the refresh run first: it starts the normal migration.
                await Task.Delay(TimeSpan.FromSeconds(1));
                if (_disposed || _session != session || generation != _roomGeneration) return;
                if (session.IsHost || !_networkManager.IsServer || _hostWaitDeadline > 0 || _voluntaryTransfer) return;
                CurrentAttempt?.Record("host_role", "lost", detail: " source=storage_forbidden");
                BeginStepDown(session);
            }
            catch (Exception exception)
            {
                CurrentAttempt?.Record("host_role", "check_failed", detail: ConnectionAttempt.ExceptionDetail(exception));
            }
            finally { _checkingHostRole = false; }
        }
        #endregion
    }
}


