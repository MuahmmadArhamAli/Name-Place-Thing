namespace NamePlaceThing.Session
{
    public interface ISessionHandler
    {
        void OnPublicRoomsChanged(RoomSummary[] rooms, bool loading, string error);
        void OnRoomStatusPublished(string error);
        void OnSessionChanged(ConnectionStatus status, string message, string joinCode, bool isHost);
    }
}
