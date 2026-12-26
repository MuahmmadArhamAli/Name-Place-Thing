using System;
using System.Collections.Generic;
using NamePlaceThing.Match;

namespace NamePlaceThing.Scoring
{
    /// <summary>
    /// Request 16 C: the "score so far" during review. Each player's points before this round plus what the
    /// categories scored so far gave them, ranked. Built from the same published category results that the round's
    /// history keeps, so the strip and Past rounds always agree.
    /// </summary>
    public static class RunningScores
    {
        public static ScoreRowSnapshot[] Build(LobbySnapshot lobby)
        {
            if (lobby == null) return Array.Empty<ScoreRowSnapshot>();
            var rows = new Dictionary<string, ScoreRowSnapshot>(StringComparer.Ordinal);
            var order = new List<string>();
            bool published = lobby.StandingsRound > 0 && lobby.StandingsRound == lobby.CurrentRound;
            bool earlier = lobby.StandingsRound > 0 && lobby.StandingsRound < lobby.CurrentRound;
            foreach (var standing in lobby.Standings ?? Array.Empty<ScoreRowSnapshot>())
            {
                if (standing == null || string.IsNullOrEmpty(standing.PlayerKey) || (!published && !earlier)) continue;
                var row = Add(rows, order, standing.PlayerKey, standing.DisplayName, standing.AvatarFace, standing.AvatarColor);
                // Once the round is published the standings already hold this round; split it back out.
                row.TotalPoints = standing.TotalPoints;
                row.RoundPoints = published ? standing.RoundPoints : 0;
            }
            if (!published)
                foreach (var category in lobby.CompletedCategories ?? Array.Empty<CategoryScoreSnapshot>())
                {
                    if (category?.Awards == null || category.Round != lobby.CurrentRound) continue;
                    foreach (var award in category.Awards)
                    {
                        if (award == null || string.IsNullOrEmpty(award.PlayerKey)) continue;
                        var row = Add(rows, order, award.PlayerKey, award.DisplayName, award.AvatarFace, award.AvatarColor);
                        row.RoundPoints += award.Points;
                        row.TotalPoints += award.Points;
                    }
                }
            foreach (var player in lobby.Players ?? Array.Empty<LobbyPlayer>())
            {
                if (player == null || string.IsNullOrEmpty(player.PlayerKey)) continue;
                var row = Add(rows, order, player.PlayerKey, player.DisplayName, player.AvatarFace, player.AvatarColor);
                // The roster has the newest name and look.
                row.DisplayName = player.DisplayName;
                row.AvatarFace = player.AvatarFace;
                row.AvatarColor = player.AvatarColor;
            }

            var result = new List<ScoreRowSnapshot>(order.Count);
            foreach (var key in order) result.Add(rows[key]);
            // Stable: ties keep the order players were first met in (standings order, then scoring order).
            var ranked = new List<ScoreRowSnapshot>(result.Count);
            for (int i = 0; i < result.Count; i++) ranked.Add(result[i]);
            ranked.Sort((left, right) =>
            {
                int byTotal = right.TotalPoints.CompareTo(left.TotalPoints);
                return byTotal != 0 ? byTotal : result.IndexOf(left).CompareTo(result.IndexOf(right));
            });
            for (int i = 0; i < ranked.Count; i++)
                ranked[i].Rank = i > 0 && ranked[i].TotalPoints == ranked[i - 1].TotalPoints ? ranked[i - 1].Rank : i + 1;
            return ranked.ToArray();
        }

        private static ScoreRowSnapshot Add(Dictionary<string, ScoreRowSnapshot> rows, List<string> order, string key,
            string name, string face, int color)
        {
            if (rows.TryGetValue(key, out var row)) return row;
            row = new ScoreRowSnapshot { PlayerKey = key, DisplayName = name, AvatarFace = face, AvatarColor = color };
            rows.Add(key, row);
            order.Add(key);
            return row;
        }
    }
}
