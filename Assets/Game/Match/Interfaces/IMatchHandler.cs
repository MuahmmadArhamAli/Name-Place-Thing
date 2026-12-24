using NamePlaceThing.Answers;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using NamePlaceThing.Review;
namespace NamePlaceThing.Match
{
    public interface IMatchHandler
    {
        bool IsStartingRecoveredAuthority { get; }
        void OnHostTransferStarting();
        void OnHostTransferCancelled();
        void OnTransferReceipt(long epoch);
        void OnPlayerDeparted(string identity);
        void OnDraftReceived(ulong sender, DraftChunk chunk);
        void OnDraftAcknowledged(DraftAcknowledgement acknowledgement);
        void OnWritingLocked(int round);
        void OnCategoryReviewLocked(LockedCategoryResult result);
        void OnReviewComplete(int round);
        void OnMatchChanged(LobbySnapshot snapshot, LobbySettings editableSettings = null);
        void OnLobbySnapshotReceived();
        void OnChatReceived(ChatMessage[] messages);
        void OnChatError(string message);
        void OnChatSendCompleted(uint request, string error);
        void OnReviewRejected(int round, string categoryId, string message);
        void OnHistoryRoundReceived(int round, HistoryRound detail, string error);
        void OnMatchError(string message);
        void OnSettingsRejected(string message);
        void OnSettingsAccepted();
        bool TryGetPlayerIdentity(ulong clientId, out string identity);
        void OnIdentityChallenge(string challenge);
        void OnIdentityProof(ulong clientId, string identity, string challenge);
        void OnIdentityVerificationTimedOut(bool challengeIssued);
        void OnPeerAdmission(ulong clientId, bool admitted);
        void OnRemovalReason(string reason);
        void OnKickRequested(ulong clientId, string identity, string reason);
        void OnAwayKickRequested(string serviceIdentity, string identity);
        bool IsRoomMember(string serviceIdentity);
    }
}

