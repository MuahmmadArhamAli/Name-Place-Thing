using System;
using System.Collections.Generic;
using System.Globalization;

namespace NamePlaceThing.Session
{
    // Who may take a seat in a room (request 14). A player who drops keeps a held seat for SEAT_HOLD_SECONDS; a held
    // seat counts as taken in the room list and against anyone who joins by code.
    public static class RoomCapacity
    {
        // The one wording for "this room has no free seat", shared by the host that refuses a joiner and the joiner
        // that reads the refusal (QA R4, R9, request 14).
        public const string FULL_REASON = "That room is full. Try again later.";
        // How long the host holds a dropped player's seat, and how long that player is offered Rejoin.
        public const int SEAT_HOLD_SECONDS = 120;

        public static bool IsFullReason(string reason) =>
            string.Equals(reason, FULL_REASON, StringComparison.Ordinal);

        // The SDK reports a full Lobby as SessionError.Unknown and keeps only the service's text ("... is full").
        public static bool IsFullServiceMessage(string message) =>
            !string.IsNullOrEmpty(message) && message.IndexOf("is full", StringComparison.OrdinalIgnoreCase) >= 0;

        // Held seats whose players are no longer room-service members. A held player who is still a member already
        // takes a service seat, so counting them again would hide a joinable room.
        public static int CountHeldOutside(IEnumerable<string> heldIdentities, Func<string, bool> isMember)
        {
            var count = 0;
            foreach (var identity in heldIdentities)
            {
                if (isMember(identity)) continue;
                count++;
            }
            return count;
        }

        // How many members joined past the cap once held seats are counted; the host removes that many outsiders.
        public static int CountExcessMembers(int members, int heldOutside, int maximumPlayers)
        {
            var taken = members + heldOutside;
            return Math.Max(0, taken - maximumPlayers);
        }

        // The public list shows a room only when a player could join it right now.
        public static bool IsListedJoinable(int players, int heldOutside, int maximumPlayers, bool locked, bool finished)
        {
            if (locked || finished) return false;
            var taken = players + heldOutside;
            return taken < maximumPlayers;
        }

        public static string FormatHeld(int heldOutside) => Math.Max(0, heldOutside).ToString(CultureInfo.InvariantCulture);

        // A missing or unreadable value (a room from before request 14) holds nothing.
        public static int ParseHeld(string text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var held)) return 0;
            return Math.Max(0, held);
        }
    }
}
