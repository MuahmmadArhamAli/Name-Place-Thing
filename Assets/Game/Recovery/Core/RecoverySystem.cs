using System.Collections.Generic;
using System.Security.Cryptography;
using System;
using System.Text;
using Newtonsoft.Json;
using Unity.Services.Multiplayer;

namespace NamePlaceThing.Recovery
{
    // Bootstrap owns this private checkpoint codec. Session owns storage and recipient authorization.
    public sealed class RecoverySystem : IMigrationDataHandler
    {
        public const int SCHEMA_VERSION = 1;
        // Freshness is checked when host loss is detected, independently of host readback timing.
        // The SDK may stop periodic uploads after a service error; this is a bounded recovery policy.
        public const long MAX_CHECKPOINT_AGE_MILLISECONDS = 15000;
        private readonly IRecoveryHandler _handler;
        private long _revision;
        private RecoveryCheckpoint _staged;
        private const int RECENT_CHECKPOINT_DIGESTS = 8;
        private readonly Dictionary<long, byte[]> _generatedDigests = new();
        private readonly Queue<long> _generatedDigestOrder = new();
        private byte[] _lastComplete;
        private byte[] _stagedBytes;
        private long _maximumObservedConfirmedAge;
        private static readonly JsonSerializerSettings _settings = new JsonSerializerSettings
        { TypeNameHandling = TypeNameHandling.None, MaxDepth = 128 };

        public long AuthorityEpoch { get; private set; } = 1;
        public long GeneratedRevision => _revision;
        public long ConfirmedRevision { get; private set; }
        public long ConfirmedCapturedUnixMilliseconds { get; private set; }
        public bool IsConfirmedCheckpointFresh => ConfirmedRevision > 0 && ConfirmedAgeMilliseconds <= MAX_CHECKPOINT_AGE_MILLISECONDS;
        public long MaximumObservedConfirmedAgeMilliseconds => _maximumObservedConfirmedAge;
        public long ConfirmedAgeMilliseconds
        {
            get
            {
                if (ConfirmedCapturedUnixMilliseconds == 0) return 0;
                var age = Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ConfirmedCapturedUnixMilliseconds);
                _maximumObservedConfirmedAge = Math.Max(_maximumObservedConfirmedAge, age);
                return age;
            }
        }
        public int LastPayloadBytes { get; private set; }
        public int MaximumPayloadBytes { get; set; }
        public string LastError { get; private set; }
        public bool HasStagedCheckpoint => _staged != null;

        public RecoverySystem(IRecoveryHandler handler) { _handler = handler; }

        #region Capture and storage receipt
        public byte[] Generate()
        {
            var observedAge = ConfirmedAgeMilliseconds;
            if (!_handler.CanCaptureRecovery) return CopyLastComplete();
            var checkpoint = new RecoveryCheckpoint { SchemaVersion = SCHEMA_VERSION,
                AuthorityEpoch = AuthorityEpoch, Revision = ++_revision,
                SourceHostIdentity = _handler.RecoverySourceIdentity, RoomId = _handler.RecoveryRoomId,
                CapturedUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                State = _handler.CaptureRecoveryState() };
            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(checkpoint, _settings));
            LastPayloadBytes = bytes.Length;
            if (MaximumPayloadBytes <= 0 || bytes.Length > MaximumPayloadBytes)
            {
                LastError = "Complete checkpoint exceeds or has not obtained the migration storage limit; last confirmed revision remains recoverable.";
                return CopyLastComplete();
            }
            LastError = null;
            _lastComplete = bytes;
            using (var sha256 = SHA256.Create()) _generatedDigests.Add(checkpoint.Revision, sha256.ComputeHash(bytes));
            _generatedDigestOrder.Enqueue(checkpoint.Revision);
            while (_generatedDigestOrder.Count > RECENT_CHECKPOINT_DIGESTS)
                _generatedDigests.Remove(_generatedDigestOrder.Dequeue());
            return (byte[])bytes.Clone();
        }

        private static bool EqualBytes(byte[] expected, byte[] actual)
        {
            if (expected.Length != actual.Length) return false;
            for (var index = 0; index < expected.Length; index++)
                if (expected[index] != actual[index]) return false;
            return true;
        }

        private byte[] CopyLastComplete() => _lastComplete == null ? Array.Empty<byte>() : (byte[])_lastComplete.Clone();

        // Readback proves storage receipt. Generate alone is never an acknowledgement.
        public bool ConfirmStored(byte[] bytes)
        {
            var observedAge = ConfirmedAgeMilliseconds;
            if (bytes == null || !TryDecode(bytes, out var checkpoint) || checkpoint.AuthorityEpoch != AuthorityEpoch ||
                checkpoint.SourceHostIdentity != _handler.RecoverySourceIdentity || checkpoint.Revision > _revision ||
                checkpoint.Revision <= ConfirmedRevision ||
                !_generatedDigests.TryGetValue(checkpoint.Revision, out var expectedDigest)) return false;
            // A slower readback can return a completed revision after the next Generate call.
            // Retain bounded content digests, not additional canonical payload copies.
            using (var sha256 = SHA256.Create())
                if (!EqualBytes(expectedDigest, sha256.ComputeHash(bytes))) return false;
            ConfirmedRevision = checkpoint.Revision;
            ConfirmedCapturedUnixMilliseconds = checkpoint.CapturedUnixMilliseconds;
            return true;
        }
        #endregion

        #region Successor staging
        public void Apply(byte[] migrationData)
        {
            if (!TryDecode(migrationData, out var checkpoint)) return;
            if (checkpoint.AuthorityEpoch < AuthorityEpoch ||
                _staged != null && (checkpoint.AuthorityEpoch < _staged.AuthorityEpoch ||
                checkpoint.AuthorityEpoch == _staged.AuthorityEpoch && checkpoint.Revision <= _staged.Revision))
            { LastError = "Stale recovery authority or revision."; return; }
            _staged = checkpoint;
            _stagedBytes = (byte[])migrationData.Clone();
        }

        public RecoveryCheckpoint CopyStagedCheckpoint()
        {
            if (_staged == null) return null;
            return JsonConvert.DeserializeObject<RecoveryCheckpoint>(JsonConvert.SerializeObject(_staged, _settings), _settings);
        }

        // Compare to trusted detection time, not the end of the host-wait grace period.
        // Task 4 must retain that time and show a recovery failure when this gate rejects state.
        public bool TryCopyFreshStagedCheckpoint(long hostLossDetectedUnixMilliseconds, out RecoveryCheckpoint checkpoint)
        {
            checkpoint = null;
            if (_staged == null)
            {
                LastError = "No complete recovery checkpoint was downloaded.";
                return false;
            }
            var age = hostLossDetectedUnixMilliseconds - _staged.CapturedUnixMilliseconds;
            if (hostLossDetectedUnixMilliseconds <= 0 || age < 0 || age > MAX_CHECKPOINT_AGE_MILLISECONDS)
            {
                LastError = "The recovery checkpoint was not fresh at host-loss detection; takeover must stop.";
                return false;
            }
            checkpoint = CopyStagedCheckpoint();
            return true;
        }

        public bool AcceptSuccessorAuthority(long epoch)
        {
            if (_staged == null || epoch != _staged.AuthorityEpoch + 1 || epoch <= AuthorityEpoch) return false;
            AuthorityEpoch = epoch;
            _revision = 0;
            _generatedDigests.Clear();
            _generatedDigestOrder.Clear();
            ConfirmedRevision = 0;
            ConfirmedCapturedUnixMilliseconds = 0;
            _lastComplete = _stagedBytes;
            return true;
        }

        public void Reset()
        {
            AuthorityEpoch = 1;
            _revision = 0;
            _generatedDigests.Clear();
            _generatedDigestOrder.Clear();
            ConfirmedRevision = 0;
            ConfirmedCapturedUnixMilliseconds = 0;
            _staged = null;
            _stagedBytes = null;
            _lastComplete = null;
            _maximumObservedConfirmedAge = 0;
            MaximumPayloadBytes = 0;
            LastError = null;
        }

        private bool TryDecode(byte[] bytes, out RecoveryCheckpoint checkpoint)
        {
            checkpoint = null;
            try
            {
                if (bytes == null || bytes.Length == 0 || MaximumPayloadBytes > 0 && bytes.Length > MaximumPayloadBytes)
                    throw new ArgumentException("Empty or oversized checkpoint.");
                checkpoint = JsonConvert.DeserializeObject<RecoveryCheckpoint>(Encoding.UTF8.GetString(bytes), _settings);
                if (checkpoint == null || checkpoint.SchemaVersion != SCHEMA_VERSION || checkpoint.AuthorityEpoch < 1 ||
                    checkpoint.Revision < 1 || string.IsNullOrEmpty(checkpoint.SourceHostIdentity) || checkpoint.State == null ||
                    checkpoint.RoomId != _handler.RecoveryRoomId)
                    throw new ArgumentException("Unknown schema, wrong room, or incomplete checkpoint.");
                return true;
            }
            catch (Exception exception)
            {
                LastError = exception.Message;
                checkpoint = null;
                return false;
            }
        }
        #endregion
    }
}
