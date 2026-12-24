using NamePlaceThing.Match;
using NamePlaceThing.Session;

namespace NamePlaceThing.Bootstrap
{
    // Maps the authoritative match phase to the public room-list status the host publishes (QA M7).
    public static class RoomStatusPublication
    {
        // False while the room is the waiting lobby: it is created as Waiting and never returns there.
        public static bool TryDescribe(MatchPhase phase, int currentRound, out RoomListingStatus status, out int round)
        {
            status = RoomListingStatus.Waiting;
            round = 0;
            if (phase == MatchPhase.Waiting) return false;
            if (phase == MatchPhase.FinalStandings)
            {
                status = RoomListingStatus.Finished;
                return true;
            }
            if (currentRound < 1 || currentRound > 26) return false;
            status = RoomListingStatus.Ongoing;
            round = currentRound;
            return true;
        }

        public static string Key(RoomListingStatus status, int round) => status + ":" + round;
    }
}
