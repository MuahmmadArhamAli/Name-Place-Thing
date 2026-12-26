namespace NamePlaceThing.UI
{
    // Request 16 A: what the host's Players panel asks of its owner.
    public interface IPlayersPanelHandler
    {
        void KickPlayer(ulong clientId);
        void KickAwayPlayer(string playerKey);
        void OnPlayersPanelChanged();
    }
}
