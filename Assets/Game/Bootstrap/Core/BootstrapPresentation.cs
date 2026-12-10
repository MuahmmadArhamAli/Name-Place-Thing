using NamePlaceThing.Answers;
using System;
using NamePlaceThing.Match;
using NamePlaceThing.Session;

namespace NamePlaceThing.Bootstrap
{
    public readonly struct BootstrapPresentation
    {
        public readonly DraftPresentation[] Drafts;
        public readonly double ServerTime;
        public readonly ConnectionStatus ConnectionStatus;
        public readonly string Message;
        public readonly string JoinCode;
        public readonly bool IsHost;
        public readonly bool IsPrivate;
        public readonly bool RoomsLoading;
        public readonly bool PublicationFailed;
        public readonly int ConnectedPlayerCount;
        public readonly int MaximumPlayers;
        public readonly MatchPhase Phase;
        public readonly LobbySnapshot Lobby;
        public readonly ulong LocalClientId;
        public readonly RoomSummary[] Rooms;

        public BootstrapPresentation(ConnectionStatus connectionStatus, string message, string joinCode,
            bool isHost, bool isPrivate, int maximumPlayers, bool roomsLoading, bool publicationFailed,
            LobbySnapshot lobby, ulong localClientId, RoomSummary[] rooms, DraftPresentation[] drafts = null, double serverTime = 0)
        {
            Drafts = drafts ?? Array.Empty<DraftPresentation>();
            ServerTime = serverTime;
            ConnectionStatus = connectionStatus;
            Message = message;
            JoinCode = joinCode;
            IsHost = isHost;
            IsPrivate = isPrivate;
            MaximumPlayers = maximumPlayers;
            RoomsLoading = roomsLoading;
            PublicationFailed = publicationFailed;
            Lobby = lobby;
            LocalClientId = localClientId;
            Rooms = rooms ?? Array.Empty<RoomSummary>();
            ConnectedPlayerCount = lobby?.Players.Length ?? 0;
            Phase = lobby?.Phase ?? MatchPhase.Waiting;
        }
    }
}

