using NamePlaceThing.Answers;
using NamePlaceThing.Chat;
using NamePlaceThing.History;
using System;
using NamePlaceThing.Match;
using NamePlaceThing.Session;

namespace NamePlaceThing.Bootstrap
{
    public readonly struct BootstrapPresentation
    {
        public readonly DraftPresentation[] Drafts;
        public readonly double ServerTime;
        public readonly int RecoverySeconds;
        public readonly bool IsExpiredReturnCleaningUp;
        public readonly ConnectionStatus ConnectionStatus;
        public readonly string Message;
        public readonly string JoinCode;
        public readonly bool IsHost;
        public readonly bool IsPrivate;
        public readonly bool RoomsLoading;
        public readonly bool RoomsLoaded;
        public readonly bool RoomsRefreshFailed;
        public readonly string SettingsError;
        public readonly string MatchError;
        public readonly string ReviewError;
        public readonly bool ChatSending;
        public readonly string RejectedChatText;
        public readonly bool PublicationFailed;
        public readonly int ConnectedPlayerCount;
        public readonly int MaximumPlayers;
        public readonly MatchPhase Phase;
        public readonly LobbySnapshot Lobby;
        public readonly LobbySettings EditableSettings;
        public readonly ulong LocalClientId;
        public readonly RoomSummary[] Rooms;
        public readonly ChatMessage[] ChatMessages;
        public readonly string ChatError;
        public readonly int SelectedHistoryRound;
        public readonly HistoryRound HistoryDetail;
        public readonly bool HistoryLoading;
        public readonly string HistoryError;
        public readonly PlayerProfile LocalProfile;
        public readonly bool HasSavedProfile;
        // Request 14: the room this player dropped from, offered while its seat is held; 0 seconds hides it.
        public readonly string RejoinRoomName;
        public readonly int RejoinSeconds;
        // Request 16 A: this client has heard nothing from its host for a while (shown as a notice, play is untouched).
        public readonly bool HostSilent;

        public BootstrapPresentation(ConnectionStatus connectionStatus, string message, string joinCode,
            bool isHost, bool isPrivate, int maximumPlayers, bool roomsLoading, bool publicationFailed,
            LobbySnapshot lobby, ulong localClientId, RoomSummary[] rooms, DraftPresentation[] drafts = null, double serverTime = 0,
            ChatMessage[] chatMessages = null, string chatError = null, int selectedHistoryRound = 0,
            HistoryRound historyDetail = null, bool historyLoading = false, string historyError = null,
            LobbySettings editableSettings = null, int recoverySeconds = 0, bool isExpiredReturnCleaningUp = false,
            bool roomsLoaded = false, bool roomsRefreshFailed = false, string settingsError = null, string matchError = null,
            string reviewError = null, bool chatSending = false, string rejectedChatText = null,
            PlayerProfile localProfile = default, bool hasSavedProfile = false, string rejoinRoomName = null,
            int rejoinSeconds = 0, bool hostSilent = false)
        {
            Drafts = drafts ?? Array.Empty<DraftPresentation>();
            ServerTime = serverTime;
            RecoverySeconds = recoverySeconds;
            IsExpiredReturnCleaningUp = isExpiredReturnCleaningUp;
            ConnectionStatus = connectionStatus;
            Message = message;
            JoinCode = joinCode;
            IsHost = isHost;
            IsPrivate = isPrivate;
            MaximumPlayers = maximumPlayers;
            RoomsLoading = roomsLoading;
            RoomsLoaded = roomsLoaded;
            RoomsRefreshFailed = roomsRefreshFailed;
            SettingsError = settingsError;
            MatchError = matchError;
            ReviewError = reviewError;
            ChatSending = chatSending;
            RejectedChatText = rejectedChatText;
            PublicationFailed = publicationFailed;
            Lobby = lobby;
            EditableSettings = editableSettings;
            LocalClientId = localClientId;
            Rooms = rooms ?? Array.Empty<RoomSummary>();
            ChatMessages = chatMessages ?? Array.Empty<ChatMessage>();
            ChatError = chatError;
            SelectedHistoryRound = selectedHistoryRound;
            HistoryDetail = historyDetail;
            HistoryLoading = historyLoading;
            HistoryError = historyError;
            LocalProfile = localProfile;
            HasSavedProfile = hasSavedProfile;
            HostSilent = hostSilent;
            RejoinRoomName = rejoinRoomName ?? string.Empty;
            RejoinSeconds = rejoinSeconds;
            ConnectedPlayerCount = lobby?.Players.Length ?? 0;
            Phase = lobby?.Phase ?? MatchPhase.Waiting;
        }
    }
}

