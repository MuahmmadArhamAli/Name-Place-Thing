# Request 13: answer characters, rejoin identity and host choice

Decisions made after the 2026-12-23 QA retest. They replace the earlier rules named below.

- **Answer characters (QA M2).** An answer only has to begin with the round letter. The rest of the line may contain any characters, including digits and symbols. The game does not reject such answers; the other players decide whether they count by voting them invalid in review. This replaces "only A–Z is supported" for the rest of the answer. The round letter itself is still drawn from A–Z.
- **Rejoin identity (QA M4).** A player who rejoins the room, after a dropped connection of any length or after leaving voluntarily, gets back their identity and points. This replaces the 20-second limit in request 10. A kicked player is still banned from rejoining.
- **Former host.** A former host who returns after another player has taken over also gets back their identity and points, and rejoins as a regular player. This settles the open question from request 9 and replaces "new player identity and no restored points" for former hosts. One player must appear only once in the standings.
- **Successor choice (QA N4, M15, Low 14).** When the host crashes or drops, the new host is whichever player Unity's Lobby service picks. The game does not need to choose the longest-present player. When the host leaves voluntarily, the game may still pick the longest-present player.
