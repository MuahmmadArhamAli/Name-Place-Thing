namespace NamePlaceThing.Session
{
    // What a player who left the room involuntarily is told, and how a kick is told apart from a drop.
    public static class RemovalMessage
    {
        public const string KICKED = "You were removed by the host and cannot rejoin this room.";
        // The host's answer to a kicked player who tries to join again.
        public const string BANNED = "The host removed you from this room.";
        // The host announces a kick before it asks the room service to remove the player, because the service's
        // removal stops this client's network before any later message arrives. A notice this old is stale.
        public const double KICK_NOTICE_SECONDS = 60;
        // The room service removes a member about 140 s after losing it. A removal this soon after this client's own
        // connection trouble is that, unless the host announced a kick.
        public const double SERVICE_REMOVAL_WINDOW_SECONDS = 200;

        public static bool IsKickNoticeActive(double secondsSinceNotice) =>
            secondsSinceNotice >= 0 && secondsSinceNotice <= KICK_NOTICE_SECONDS;

        // A kick always wins over the "dropped" reading (request 14, follow-up "kick shown as a drop").
        public static string ForServiceRemoval(bool kickNotice, double secondsSinceTrouble, string roomCode)
        {
            if (kickNotice) return KICKED;
            if (string.IsNullOrEmpty(roomCode) || secondsSinceTrouble > SERVICE_REMOVAL_WINDOW_SECONDS) return BANNED;
            return "The room dropped you after a long connection loss. Join again with code " + roomCode + " to keep playing.";
        }

        public static bool IsKickOrBan(string message) => message == KICKED || message == BANNED;
    }
}
