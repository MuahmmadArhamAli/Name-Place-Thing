using System;
using System.Globalization;

namespace NamePlaceThing.Session
{
    // The room this player was last seated in, kept on the device so a player who dropped, or whose app closed, can
    // press Rejoin while the host still holds the seat (request 14). Times are Unix seconds, so the record survives
    // an app restart.
    public readonly struct RejoinRecord
    {
        private const char SEPARATOR = '|';
        public readonly string RoomId;
        public readonly string RoomName;
        public readonly long LastConnectedAt;

        public RejoinRecord(string roomId, string roomName, long lastConnectedAt)
        {
            RoomId = roomId ?? string.Empty;
            RoomName = roomName ?? string.Empty;
            LastConnectedAt = lastConnectedAt;
        }

        public bool IsEmpty => string.IsNullOrEmpty(RoomId);

        // The host starts the hold when it notices the drop, which is never before the last moment this player was
        // connected, so the offer never outlasts the held seat.
        public int SecondsLeft(long now)
        {
            if (IsEmpty) return 0;
            var expiresAt = LastConnectedAt + RoomCapacity.SEAT_HOLD_SECONDS;
            return (int)Math.Max(0, expiresAt - now);
        }

        public string Format()
        {
            var time = LastConnectedAt.ToString(CultureInfo.InvariantCulture);
            return Uri.EscapeDataString(RoomId) + SEPARATOR + Uri.EscapeDataString(RoomName) + SEPARATOR + time;
        }

        public static bool TryParse(string text, out RejoinRecord record)
        {
            record = default;
            if (string.IsNullOrEmpty(text)) return false;
            var parts = text.Split(SEPARATOR);
            if (parts.Length != 3) return false;
            if (!long.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var lastConnectedAt)) return false;
            var roomId = Uri.UnescapeDataString(parts[0]);
            if (string.IsNullOrEmpty(roomId)) return false;
            var roomName = Uri.UnescapeDataString(parts[1]);
            record = new RejoinRecord(roomId, roomName, lastConnectedAt);
            return true;
        }
    }
}
