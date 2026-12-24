using UnityEngine;

namespace NamePlaceThing.Session
{
    // Keeps each player's RejoinRecord on the device (request 14). Keyed by player, because MPPM clones and other
    // accounts on one device share PlayerPrefs. The record's time is refreshed often but written to disk less often;
    // Unity also writes PlayerPrefs when the app quits or pauses.
    internal sealed class RejoinStore
    {
        private const string KEY_PREFIX = "Rejoin.";
        private const double FLUSH_SECONDS = 30;
        private string _identity;
        private RejoinRecord _record;
        private double _nextFlush;

        public RejoinRecord Load(string identity)
        {
            if (string.IsNullOrEmpty(identity)) return default;
            if (_identity == identity) return _record;
            _identity = identity;
            RejoinRecord.TryParse(PlayerPrefs.GetString(KEY_PREFIX + identity, string.Empty), out _record);
            _nextFlush = 0;
            return _record;
        }

        public void Save(string identity, RejoinRecord record, double now)
        {
            if (string.IsNullOrEmpty(identity)) return;
            var previous = Load(identity);
            _record = record;
            PlayerPrefs.SetString(KEY_PREFIX + identity, record.Format());
            // A new room is written at once; a time refresh waits for the next flush.
            if (previous.RoomId == record.RoomId && now < _nextFlush) return;
            _nextFlush = now + FLUSH_SECONDS;
            PlayerPrefs.Save();
        }

        public void Forget(string identity)
        {
            if (string.IsNullOrEmpty(identity)) return;
            _identity = identity;
            _record = default;
            PlayerPrefs.DeleteKey(KEY_PREFIX + identity);
            PlayerPrefs.Save();
        }

        public void Flush() { PlayerPrefs.Save(); }
    }
}
