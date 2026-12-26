namespace NamePlaceThing.UI
{
    /// <summary>Request 16 A: the second line of a Players panel row: points so far and connection state.</summary>
    public static class PlayerRowText
    {
        public const string KICK_LABEL = "Kick";
        public const string CONFIRM_LABEL = "Sure?";

        public static string Describe(int points, bool isHost, bool away)
        {
            string score = points == 1 ? "1 pt" : points + " pts";
            string state = away ? "Reconnecting…" : isHost ? "Host" : "Connected";
            return score + "  ·  " + state;
        }

        public static string KickLabel(bool armed)
        {
            return armed ? CONFIRM_LABEL : KICK_LABEL;
        }
    }
}
