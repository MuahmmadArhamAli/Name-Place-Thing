using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Services.Multiplayer;

namespace NamePlaceThing.Recovery
{
    // Bootstrap owns this private checkpoint codec. Session owns storage, the recovery key property and recipient authorization.
    public sealed class RecoverySystem : IMigrationDataHandler
    {
        public const int SCHEMA_VERSION = 2;
        // Host-local diagnostics only: both times come from the capturing host's own clock.
        public const long MAX_CHECKPOINT_AGE_MILLISECONDS = 15000;
        // Takeover freshness, compared on the old host's server-time timeline.
        public const double MAX_CHECKPOINT_AGE_SECONDS = 15;
        private static readonly byte[] PLACEHOLDER = Encoding.UTF8.GetBytes(
            "{\"SchemaVersion\":" + SCHEMA_VERSION.ToString(CultureInfo.InvariantCulture) + ",\"Placeholder\":true}");
        private readonly IRecoveryHandler _handler;
        private long _revision;
        private RecoveryEnvelope _staged;
        private RecoveryCipher _cipher;
        private const int RECENT_CHECKPOINT_DIGESTS = 8;
        private readonly Dictionary<long, byte[]> _generatedDigests = new();
        private readonly Queue<long> _generatedDigestOrder = new();
        private byte[] _lastComplete;
        private byte[] _stagedBytes;
        private long _maximumObservedConfirmedAge;
        // DateParseHandling.None keeps date-like answer text as plain strings through the round trip.
        private static readonly JsonSerializerSettings _settings = new JsonSerializerSettings
        { TypeNameHandling = TypeNameHandling.None, MaxDepth = 128, DateParseHandling = DateParseHandling.None };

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
        // Set when a checkpoint was accepted without a freshness comparison.
        public string LastWarning { get; private set; }
        public bool HasStagedCheckpoint => _staged != null;
        // Every Generate call, including fallbacks. Session watches it to detect a dead SDK upload loop.
        public long GenerateCalls { get; private set; }
        public bool HasKey => _cipher != null;

        public RecoverySystem(IRecoveryHandler handler) { _handler = handler; }

        #region Recovery key
        // Only the current authority's key seals new checkpoints. No capture happens before a key is stored.
        public void SetKey(byte[] key) { _cipher = new RecoveryCipher(key); }

        public static bool IsPlaceholder(byte[] bytes) => bytes != null && EqualBytes(PLACEHOLDER, bytes);
        #endregion

        #region Capture and storage receipt
        // The SDK upload loop stops for good if this throws or returns empty data, so it never does either.
        public byte[] Generate()
        {
            GenerateCalls++;
            try { return Capture(); }
            catch (Exception exception)
            {
                LastError = "Recovery capture failed; the last complete checkpoint stays stored: " + exception.Message;
                return CopyLastComplete();
            }
        }

        private byte[] Capture()
        {
            var observedAge = ConfirmedAgeMilliseconds;
            if (!_handler.CanCaptureRecovery) return CopyLastComplete();
            if (_cipher == null)
            {
                LastError = "No recovery key is stored yet; the last complete checkpoint stays stored.";
                return CopyLastComplete();
            }
            var envelope = new RecoveryEnvelope { SchemaVersion = SCHEMA_VERSION,
                AuthorityEpoch = AuthorityEpoch, Revision = ++_revision,
                SourceHostIdentity = _handler.RecoverySourceIdentity, RoomId = _handler.RecoveryRoomId,
                CapturedUnixMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                CapturedServerTime = _handler.RecoveryServerTime };
            var state = _handler.CaptureRecoveryState();
            if (state == null) throw new InvalidOperationException("The captured recovery state was empty.");
            _cipher.Seal(envelope, Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(state, _settings)));
            var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(envelope, _settings));
            LastPayloadBytes = bytes.Length;
            if (MaximumPayloadBytes <= 0 || bytes.Length > MaximumPayloadBytes)
            {
                LastError = "Complete checkpoint exceeds or has not obtained the migration storage limit; last confirmed revision remains recoverable.";
                return CopyLastComplete();
            }
            LastError = null;
            _lastComplete = bytes;
            using (var sha256 = SHA256.Create()) _generatedDigests.Add(envelope.Revision, sha256.ComputeHash(bytes));
            _generatedDigestOrder.Enqueue(envelope.Revision);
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

        // Storage never holds anything valuable while _lastComplete is null: successors keep the staged bytes.
        private byte[] CopyLastComplete() => (byte[])(_lastComplete ?? PLACEHOLDER).Clone();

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
        // Staging needs no key: the SDK applies storage before the previous key may be visible.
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

        // The key that opened the last accepted checkpoint. Storage stays sealed with it until this authority captures.
        public byte[] OpenedKey { get; private set; }
        // The last restore failed only because no candidate key matched; a fresher read of the room's keys may fix it.
        public bool SealingKeyUnavailable { get; private set; }

        // Opens the staged checkpoint with whichever stored key sealed it, then checks freshness on that host's timeline.
        // Candidates are the current authority key and the key it restored with, since storage may still hold that one.
        public bool TryCopyFreshStagedCheckpoint(IReadOnlyList<byte[]> candidateKeys, RecoveryAnchor anchor,
            out RecoveryCheckpoint checkpoint)
        {
            checkpoint = null;
            LastWarning = null;
            OpenedKey = null;
            SealingKeyUnavailable = false;
            if (_staged == null)
            {
                LastError = "No complete recovery checkpoint was downloaded.";
                return false;
            }
            var previousKey = FindSealingKey(candidateKeys, _staged.KeyId);
            if (previousKey == null)
            {
                SealingKeyUnavailable = true;
                LastError = "The recovery key that sealed this checkpoint is unavailable (checkpoint epoch " +
                    _staged.AuthorityEpoch.ToString(CultureInfo.InvariantCulture) + " revision " +
                    _staged.Revision.ToString(CultureInfo.InvariantCulture) + " key " + _staged.KeyId +
                    "; candidate keys " + DescribeKeys(candidateKeys) + ").";
                return false;
            }
            if (!new RecoveryCipher(previousKey).TryOpen(_staged, out var plaintext, out var error))
            {
                LastError = error;
                return false;
            }
            if (!IsFresh(_staged, anchor)) return false;
            JObject state;
            try { state = JsonConvert.DeserializeObject<JObject>(Encoding.UTF8.GetString(plaintext), _settings); }
            catch (Exception exception)
            {
                LastError = "The recovery state could not be read: " + exception.Message;
                return false;
            }
            if (state == null)
            {
                LastError = "The recovery state was empty.";
                return false;
            }
            checkpoint = new RecoveryCheckpoint { SchemaVersion = _staged.SchemaVersion,
                AuthorityEpoch = _staged.AuthorityEpoch, Revision = _staged.Revision,
                SourceHostIdentity = _staged.SourceHostIdentity, RoomId = _staged.RoomId,
                CapturedUnixMilliseconds = _staged.CapturedUnixMilliseconds,
                CapturedServerTime = _staged.CapturedServerTime, State = state };
            OpenedKey = (byte[])previousKey.Clone();
            return true;
        }

        private static string DescribeKeys(IReadOnlyList<byte[]> candidateKeys)
        {
            if (candidateKeys == null || candidateKeys.Count == 0) return "none";
            var ids = new List<string>();
            foreach (var key in candidateKeys)
            {
                if (key == null || key.Length != RecoveryCipher.KEY_BYTES) ids.Add("invalid");
                else ids.Add(RecoveryCipher.ComputeKeyId(key));
            }
            return string.Join(",", ids);
        }

        private static byte[] FindSealingKey(IReadOnlyList<byte[]> candidateKeys, string keyId)
        {
            if (candidateKeys == null) return null;
            foreach (var key in candidateKeys)
            {
                if (key == null || key.Length != RecoveryCipher.KEY_BYTES) continue;
                if (RecoveryCipher.ComputeKeyId(key) == keyId) return key;
            }
            return null;
        }

        // Both times are the old host's server time: the capture time, and the newest host time this player received.
        private bool IsFresh(RecoveryEnvelope staged, RecoveryAnchor anchor)
        {
            if (!anchor.IsSet || anchor.AuthorityEpoch < staged.AuthorityEpoch)
            {
                LastWarning = "Checkpoint freshness could not be checked: no host state from authority epoch " +
                    staged.AuthorityEpoch.ToString(CultureInfo.InvariantCulture) + " was received. Accepted by epoch and source only.";
                return true;
            }
            if (anchor.AuthorityEpoch > staged.AuthorityEpoch)
            {
                LastError = "A newer host authority was already seen; the recovery checkpoint is stale.";
                return false;
            }
            var age = anchor.ServerTime - staged.CapturedServerTime;
            if (double.IsNaN(age) || double.IsInfinity(age) || age > MAX_CHECKPOINT_AGE_SECONDS)
            {
                LastError = "The recovery checkpoint was " + age.ToString("F1", CultureInfo.InvariantCulture) +
                    " s older than the last host state this player received; takeover must stop.";
                return false;
            }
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
            // The new authority stores a new key before it captures, so a former host can't read later checkpoints.
            _cipher = null;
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
            _cipher = null;
            OpenedKey = null;
            _maximumObservedConfirmedAge = 0;
            MaximumPayloadBytes = 0;
            LastError = null;
            LastWarning = null;
        }

        // Validates the readable header only. Placeholders mean "no checkpoint" and are not errors.
        private bool TryDecode(byte[] bytes, out RecoveryEnvelope checkpoint)
        {
            checkpoint = null;
            if (IsPlaceholder(bytes)) return false;
            try
            {
                if (bytes == null || bytes.Length == 0 || MaximumPayloadBytes > 0 && bytes.Length > MaximumPayloadBytes)
                    throw new ArgumentException("Empty or oversized checkpoint.");
                checkpoint = JsonConvert.DeserializeObject<RecoveryEnvelope>(Encoding.UTF8.GetString(bytes), _settings);
                if (checkpoint != null && checkpoint.Placeholder)
                {
                    checkpoint = null;
                    return false;
                }
                if (checkpoint == null || checkpoint.SchemaVersion != SCHEMA_VERSION || checkpoint.AuthorityEpoch < 1 ||
                    checkpoint.Revision < 1 || string.IsNullOrEmpty(checkpoint.SourceHostIdentity) ||
                    checkpoint.RoomId != _handler.RecoveryRoomId)
                    throw new ArgumentException("Unknown schema, wrong room, or incomplete checkpoint.");
                if (string.IsNullOrEmpty(checkpoint.KeyId) || string.IsNullOrEmpty(checkpoint.Iv) ||
                    string.IsNullOrEmpty(checkpoint.Cipher) || string.IsNullOrEmpty(checkpoint.Mac))
                    throw new ArgumentException("The checkpoint is not sealed.");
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
