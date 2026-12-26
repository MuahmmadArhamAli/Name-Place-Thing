using System;
using System.Collections.Generic;
using NamePlaceThing.Scoring;

namespace NamePlaceThing.History
{
    /// <summary>
    /// Request 16 C: the players of one past round, for its player chips: the round's leaderboard order, then anyone
    /// who only appears in a category result (by name and look from that result).
    /// </summary>
    public static class HistoryPlayers
    {
        public static List<ScoreRowSnapshot> Order(HistoryRound round)
        {
            var players = new List<ScoreRowSnapshot>();
            if (round == null) return players;
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var row in round.Standings ?? Array.Empty<ScoreRowSnapshot>())
                if (row != null && !string.IsNullOrEmpty(row.PlayerKey) && known.Add(row.PlayerKey)) players.Add(row);
            foreach (var category in round.Categories ?? Array.Empty<HistoryCategory>())
            {
                var result = category?.Result;
                if (result == null) continue;
                foreach (var award in result.Awards ?? Array.Empty<CategoryAwardSnapshot>())
                    if (award != null && !string.IsNullOrEmpty(award.PlayerKey) && known.Add(award.PlayerKey))
                        players.Add(new ScoreRowSnapshot { PlayerKey = award.PlayerKey, DisplayName = award.DisplayName,
                            AvatarFace = award.AvatarFace, AvatarColor = award.AvatarColor });
                foreach (var decision in result.Decisions ?? Array.Empty<CompletedAnswerSnapshot>())
                    if (decision != null && !string.IsNullOrEmpty(decision.PlayerKey) && known.Add(decision.PlayerKey))
                        players.Add(new ScoreRowSnapshot { PlayerKey = decision.PlayerKey, DisplayName = decision.DisplayName,
                            AvatarFace = decision.AvatarFace, AvatarColor = decision.AvatarColor });
            }
            return players;
        }
    }
}
