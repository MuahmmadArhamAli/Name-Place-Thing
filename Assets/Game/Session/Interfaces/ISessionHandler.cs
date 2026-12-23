using System.Collections.Generic;
namespace NamePlaceThing.Session
{
    public interface ISessionHandler
    {
        long ConfirmedRecoveryRevision { get; }
        // Increases on every migration-data Generate call, from the SDK loop or the game's own uploads.
        long RecoveryGenerateCalls { get; }
        bool IsRecoveryPlaceholder(byte[] bytes);
        // The current authority's recovery key is saved as a private room property; checkpoints may now be sealed with it.
        void OnRecoveryKeyReady(byte[] key);
        // Candidates: the current private key and the key the current authority restored with.
        bool OnRestoreAuthority(string previousHost, IReadOnlyList<byte[]> recoveryKeys);
        // The last restore failed only because none of the given keys sealed the checkpoint.
        bool RecoveryKeyUnavailable { get; }
        // The key that opened the restored checkpoint; storage stays sealed with it until the next capture.
        byte[] RestoredRecoveryKey { get; }
        bool OnResumeAuthority(string previousHost, bool allowMissingPlayers);
        void OnRequestTransferReceipt();
        void OnRecoveryStorageLimit(int maximumBytes);
        void OnRecoveryStorageReadback(byte[] bytes);

        void OnPublicRoomsChanged(RoomSummary[] rooms, bool loading, string error);
        void OnRoomStatusPublished(string error);
        void OnSessionChanged(ConnectionStatus status, string message, string joinCode, bool isHost);
    }
}
