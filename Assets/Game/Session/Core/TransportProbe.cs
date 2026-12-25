using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport.Relay;
using UnityEngine;

namespace NamePlaceThing.Session
{
    // Connection diagnostics: two-way 1 Hz probes, silence gaps, Relay status and receive volume, all with UTC stamps.
    // Runs only in the Editor and in development builds; release builds send no probes and log nothing.
    internal sealed class TransportProbe
    {
        private const string MESSAGE_NAME = "npt.transportProbe";
        private const double PROBE_INTERVAL_SECONDS = 1;
        private const double SILENCE_SECONDS = 2.5;
        private const double SUMMARY_SECONDS = 10;
        private const int BURST_BYTES_PER_SECOND = 16384;
        private readonly Dictionary<ulong, double> _lastHeard = new();
        private readonly HashSet<ulong> _silentPeers = new();
        private NetworkManager _networkManager;
        private UnityTransport _transport;
        private bool _enabled;
        private bool _registered;
        private uint _sequence;
        private double _nextProbe;
        private double _secondStart;
        private double _summaryStart;
        private long _secondBytes;
        private int _secondEvents;
        private long _summaryBytes;
        private long _summaryPeakBytes;
        private RelayConnectionStatus _relayStatus = RelayConnectionStatus.NotEstablished;

        public void Initialize(NetworkManager networkManager)
        {
            // Debug.isDebugBuild is true in the Editor and in development players.
            _enabled = Debug.isDebugBuild;
            _networkManager = networkManager;
            _transport = networkManager.NetworkConfig.NetworkTransport as UnityTransport;
        }

        #region Lifecycle
        public void Tick()
        {
            if (!_enabled) return;
            if (_networkManager == null || !_networkManager.IsListening || _networkManager.ShutdownInProgress)
            {
                if (_registered) Stop();
                return;
            }
            if (!_registered) Start();
            var now = Time.realtimeSinceStartupAsDouble;
            TrackRelayStatus();
            if (now >= _nextProbe)
            {
                _nextProbe = now + PROBE_INTERVAL_SECONDS;
                SendProbes();
            }
            TrackSilence(now);
            TrackVolume(now);
        }

        private void Start()
        {
            if (_networkManager.CustomMessagingManager == null) return;
            _networkManager.CustomMessagingManager.RegisterNamedMessageHandler(MESSAGE_NAME, OnProbeReceived);
            _registered = true;
            _lastHeard.Clear();
            _silentPeers.Clear();
            _relayStatus = RelayConnectionStatus.NotEstablished;
            var now = Time.realtimeSinceStartupAsDouble;
            _secondStart = now;
            _summaryStart = now;
            _secondBytes = 0;
            _secondEvents = 0;
            _summaryBytes = 0;
            _summaryPeakBytes = 0;
            Log("started", " relayServer=" + ReadRelayServer());
        }

        private void Stop()
        {
            _registered = false;
            Log("stopped", " silentPeers=" + _silentPeers.Count.ToString(CultureInfo.InvariantCulture));
            _lastHeard.Clear();
            _silentPeers.Clear();
        }
        #endregion

        #region Probes
        private void SendProbes()
        {
            _sequence++;
            var stamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            using var writer = new FastBufferWriter(16, Allocator.Temp);
            writer.WriteValueSafe(_sequence);
            writer.WriteValueSafe(stamp);
            var messaging = _networkManager.CustomMessagingManager;
            if (_networkManager.IsServer)
            {
                foreach (var clientId in _networkManager.ConnectedClientsIds)
                {
                    if (clientId == NetworkManager.ServerClientId) continue;
                    if (!_lastHeard.ContainsKey(clientId)) _lastHeard[clientId] = Time.realtimeSinceStartupAsDouble;
                    messaging.SendNamedMessage(MESSAGE_NAME, clientId, writer, NetworkDelivery.Reliable);
                }
                return;
            }
            if (!_networkManager.IsConnectedClient) return;
            if (!_lastHeard.ContainsKey(NetworkManager.ServerClientId))
                _lastHeard[NetworkManager.ServerClientId] = Time.realtimeSinceStartupAsDouble;
            messaging.SendNamedMessage(MESSAGE_NAME, NetworkManager.ServerClientId, writer, NetworkDelivery.Reliable);
        }

        private void OnProbeReceived(ulong senderId, FastBufferReader reader)
        {
            reader.ReadValueSafe(out uint sequence);
            reader.ReadValueSafe(out long sentAt);
            var now = Time.realtimeSinceStartupAsDouble;
            if (_silentPeers.Remove(senderId) && _lastHeard.TryGetValue(senderId, out var lastHeard))
            {
                var gapMs = (now - lastHeard) * 1000;
                var ageMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - sentAt;
                Log("silence_ended", FormattableString.Invariant(
                    $" peer={senderId} gapMs={gapMs:F0} probeSeq={sequence} probeAgeMs={ageMs}"));
            }
            _lastHeard[senderId] = now;
        }

        private void TrackSilence(double now)
        {
            var silent = new List<ulong>();
            foreach (var heard in _lastHeard)
            {
                if (_silentPeers.Contains(heard.Key)) continue;
                if (now - heard.Value >= SILENCE_SECONDS) silent.Add(heard.Key);
            }
            foreach (var peer in silent)
            {
                _silentPeers.Add(peer);
                var lastHeardUtc = DateTime.UtcNow.AddSeconds(_lastHeard[peer] - now).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
                Log("silence_started", $" peer={peer} lastHeardUtc={lastHeardUtc} connected={IsPeerConnected(peer)}");
            }
        }

        private bool IsPeerConnected(ulong peer)
        {
            if (_networkManager.IsServer) return _networkManager.ConnectedClients.ContainsKey(peer);
            return _networkManager.IsConnectedClient;
        }

        public void ForgetPeer(ulong clientId)
        {
            if (!_enabled) return;
            if (_silentPeers.Remove(clientId) || _lastHeard.ContainsKey(clientId))
                Log("peer_removed", " peer=" + clientId.ToString(CultureInfo.InvariantCulture));
            _lastHeard.Remove(clientId);
        }
        #endregion

        #region Relay and volume
        private void TrackRelayStatus()
        {
            if (_transport == null) return;
            ref var driver = ref _transport.GetNetworkDriver();
            if (!driver.IsCreated) return;
            var status = driver.GetRelayConnectionStatus();
            if (status == _relayStatus) return;
            Log("relay_status", $" from={_relayStatus} to={status}");
            _relayStatus = status;
        }

        private string ReadRelayServer()
        {
            if (_transport == null) return "none";
            ref var driver = ref _transport.GetNetworkDriver();
            if (!driver.IsCreated) return "none";
            var settings = driver.CurrentSettings;
            if (!settings.TryGet<RelayNetworkParameter>(out var relay)) return "none";
            var server = relay.ServerData;
            return server.Endpoint.ToString() + " secure=" + server.IsSecure + " webSockets=" + server.IsWebSocket;
        }

        public void RecordReceived(int bytes)
        {
            if (!_enabled) return;
            _secondBytes += bytes;
            _secondEvents++;
        }

        private void TrackVolume(double now)
        {
            if (now - _secondStart >= 1)
            {
                if (_secondBytes >= BURST_BYTES_PER_SECOND)
                    Log("receive_burst", FormattableString.Invariant($" bytes={_secondBytes} events={_secondEvents}"));
                _summaryBytes += _secondBytes;
                _summaryPeakBytes = Math.Max(_summaryPeakBytes, _secondBytes);
                _secondBytes = 0;
                _secondEvents = 0;
                _secondStart = now;
            }
            if (now - _summaryStart < SUMMARY_SECONDS) return;
            var seconds = now - _summaryStart;
            var detail = FormattableString.Invariant(
                $" receivedBytesPerSecond={_summaryBytes / seconds:F0} peakBytesPerSecond={_summaryPeakBytes} peers={_lastHeard.Count} silent={_silentPeers.Count}");
            if (_networkManager.IsServer && _transport != null)
            {
                foreach (var clientId in _networkManager.ConnectedClientsIds)
                {
                    if (clientId == NetworkManager.ServerClientId) continue;
                    detail += " rtt" + clientId.ToString(CultureInfo.InvariantCulture) + "=" +
                        _transport.GetCurrentRtt(clientId).ToString(CultureInfo.InvariantCulture);
                }
            }
            else if (_transport != null)
                detail += " rtt=" + _transport.GetCurrentRtt(NetworkManager.ServerClientId).ToString(CultureInfo.InvariantCulture);
            Log("summary", detail);
            _summaryStart = now;
            _summaryBytes = 0;
            _summaryPeakBytes = 0;
        }
        #endregion

        #region Logging
        private void Log(string status, string detail)
        {
            var role = _networkManager.IsServer ? "host" : "client";
            var utc = DateTime.UtcNow.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
            Debug.Log($"TransportProbe utc={utc} role={role} localId={_networkManager.LocalClientId} event={status}{detail}");
        }
        #endregion
    }
}
