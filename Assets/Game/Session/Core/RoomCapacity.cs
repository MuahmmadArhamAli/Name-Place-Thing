using System;

namespace NamePlaceThing.Session
{
    // The one wording for "this room has no free seat", shared by the host that refuses a joiner and the joiner
    // that reads the refusal (QA R4, R9).
    public static class RoomCapacity
    {
        public const string FULL_REASON = "This room is full right now. Try again later.";

        public static bool IsFullReason(string reason) =>
            string.Equals(reason, FULL_REASON, StringComparison.Ordinal);

        // The SDK reports a full Lobby as SessionError.Unknown and keeps only the service's text ("... is full").
        public static bool IsFullServiceMessage(string message) =>
            !string.IsNullOrEmpty(message) && message.IndexOf("is full", StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
