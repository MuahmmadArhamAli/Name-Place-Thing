namespace NamePlaceThing.UI
{
    // Request 16 B: what the public room list asks of its owner.
    public interface IRoomListHandler
    {
        void JoinListedRoom(string roomId);
    }
}
