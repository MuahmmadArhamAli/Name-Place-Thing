using NamePlaceThing.Answers;
using NamePlaceThing.Review;
namespace NamePlaceThing.Match
{
    public interface IMatchHandler
    {
        void OnDraftReceived(ulong sender, DraftChunk chunk);
        void OnDraftAcknowledged(DraftAcknowledgement acknowledgement);
        void OnWritingLocked(int round);
        void OnCategoryReviewLocked(LockedCategoryResult result);
        void OnReviewComplete(int round);
        void OnMatchChanged(LobbySnapshot snapshot);
        void OnLobbySnapshotReceived();
        void OnMatchError(string message);
        void OnSettingsRejected(string message);
        void OnSettingsAccepted();
        bool CanAdmitPlayer(ulong clientId);
        bool TryGetPlayerIdentity(ulong clientId, out string identity);
        void OnIdentityChallenge(string challenge);
        void OnIdentityProof(ulong clientId, string identity, string challenge);
        void OnIdentityVerificationTimedOut(bool challengeIssued);
        void OnPeerAdmission(bool admitted);
        void OnRemovalReason(string reason);
        void OnKickRequested(ulong clientId, string identity, string reason);
    }
}

