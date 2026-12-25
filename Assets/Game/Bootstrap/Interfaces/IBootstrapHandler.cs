using NamePlaceThing.Match;

namespace NamePlaceThing.Bootstrap
{
    public interface IBootstrapHandler
    {
        void Host(string roomName, bool isPrivate, int maximumPlayers, LobbySettings settings);
        void Join(string code);
        void RefreshRooms();
        void JoinRoom(string roomId);
        void Rejoin();
        void Leave();
        void SetReady(bool ready);
        void UpdateSettings(LobbySettings settings);
        void StartMatch();
        void EditAnswer(string categoryId, string text);
        void RetryAnswer(string categoryId);
        void SetWritingDone(bool done);
        void SetEndVote(bool yes);
        void SetInvalidVote(int round, string categoryId, string answerId, bool invalid);
        void SetReviewDone(int round, string categoryId, bool done);
        void Kick(ulong clientId);
        void KickAway(string playerKey);
        void SendChat(string text);
        void LoadEarlierChat(long beforeSequence);
        void ClearChatFeedback();
        void LoadHistoryRound(int round);
        void RetryPublication();
        void SetProfile(PlayerProfile profile);
    }
}
