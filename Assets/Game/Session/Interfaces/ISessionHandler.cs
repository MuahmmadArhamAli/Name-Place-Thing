namespace NamePlaceThing.Session
{
    public interface ISessionHandler
    {
        long ConfirmedRecoveryRevision { get; }
        bool OnRestoreAuthority(string previousHost, long detectedAt);
        bool OnResumeAuthority(string previousHost, bool allowMissingPlayers);
        void OnRequestTransferReceipt();
        void OnRecoveryStorageLimit(int maximumBytes);
        void OnRecoveryStorageReadback(byte[] bytes);

        void OnPublicRoomsChanged(RoomSummary[] rooms, bool loading, string error);
        void OnRoomStatusPublished(string error);
        void OnSessionChanged(ConnectionStatus status, string message, string joinCode, bool isHost);
    }
}
