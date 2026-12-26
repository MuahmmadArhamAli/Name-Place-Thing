namespace NamePlaceThing.Session
{
    /// <summary>
    /// Request 16 A: when a client treats its host as silent, and when a host whose app was paused (Android background
    /// or lock screen) hands the room to another player instead of carrying on as host.
    /// </summary>
    public static class HostHandoverRules
    {
        // The host's NGO sends a time sync to every client about once a second, on top of state changes, so this long
        // with nothing from it is far beyond ordinary mobile jitter. Silence only shows a notice: the link itself is
        // left alone, because the Lobby's election, not this client, decides when another player takes over.
        public const double HOST_SILENCE_SECONDS = 10;

        // NGO 2.x sends this reason to every client when a host shuts down on purpose (NetworkManager.ProcessServerShutdown).
        // A host that leaves never ends the room for the others, so this is a host loss to recover from, not a removal.
        public const string HOST_SHUTDOWN_REASON = "Disconnected due to host shutting down.";

        public static bool IsHostShutdown(string disconnectReason)
        {
            return disconnectReason == HOST_SHUTDOWN_REASON;
        }

        /// <summary>True once the host has sent nothing for HOST_SILENCE_SECONDS.</summary>
        public static bool IsHostSilent(double secondsSinceHostData)
        {
            return secondsSinceHostData >= HOST_SILENCE_SECONDS;
        }

        /// <summary>
        /// A host that was paused at least as long as the clients' transport timeout has lost every client: they have
        /// started waiting for a new host. Carrying on would leave them waiting for an election that never comes while
        /// this host is back, so it leaves the room (the Lobby then elects at once) and rejoins as a player.
        /// </summary>
        public static bool ShouldHandOverAfterPause(double pausedSeconds, double clientTimeoutSeconds, bool isRoomHost,
            bool othersInRoom)
        {
            return isRoomHost && othersInRoom && clientTimeoutSeconds > 0 && pausedSeconds >= clientTimeoutSeconds;
        }
    }
}
