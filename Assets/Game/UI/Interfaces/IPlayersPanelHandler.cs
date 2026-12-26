namespace NamePlaceThing.UI
{
    public interface IMatchKickListHandler
    {
        void KickPlayer(ulong clientId);
        void KickAwayPlayer(string playerKey);
        void OnKickListChanged();
    }
}
