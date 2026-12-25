using NamePlaceThing.Recovery;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using NamePlaceThing.Review;

namespace NamePlaceThing.Scoring
{
    // Server-owned. Only a locked review result may enter this system.
    public sealed class ScoringSystem
    {
        private readonly Dictionary<string, CategoryScoreResult> _completed = new Dictionary<string, CategoryScoreResult>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _totals = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<int, Dictionary<string, int>> _roundTotals = new Dictionary<int, Dictionary<string, int>>();

        #region Awards and standings
        public CategoryScoreResult ScoreLockedCategory(LockedCategoryResult locked, IEnumerable<string> originalParticipantIdentities)
        {
            if (locked == null) throw new ArgumentNullException(nameof(locked));
            if (originalParticipantIdentities == null) throw new ArgumentNullException(nameof(originalParticipantIdentities));
            if (locked.Round <= 0 || string.IsNullOrEmpty(locked.CategoryId)) throw new ArgumentException("Invalid locked category.");
            string key = CategoryKey(locked.Round, locked.CategoryId);
            if (_completed.TryGetValue(key, out var existing)) return existing;

            var identities = new List<string>();
            var identitySet = new HashSet<string>(StringComparer.Ordinal);
            foreach (string identity in originalParticipantIdentities)
            {
                if (string.IsNullOrEmpty(identity)) throw new ArgumentException("Participant identity is empty.");
                if (!identitySet.Add(identity)) throw new ArgumentException("Duplicate participant identity.");
                identities.Add(identity);
            }
            if (identities.Count > 20) throw new ArgumentException("At most 20 original participants are supported.");
            identities.Sort(StringComparer.Ordinal);

            // Each player's set maps a case-insensitive word to that player's own spelling of it (QA Low 8).
            var choiceSets = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string identity in identities) choiceSets.Add(identity, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
            foreach (LockedReviewAnswer answer in locked.Answers)
            {
                if (!answer.IsValid || !choiceSets.TryGetValue(answer.AuthorIdentity ?? string.Empty, out var choices)) continue;
                string normalized = answer.Text?.Trim();
                if (string.IsNullOrEmpty(normalized)) continue;
                // A player with several spellings of one word keeps the ordinal-smallest, so input order never matters.
                if (!choices.TryGetValue(normalized, out string ownPrior) || StringComparer.Ordinal.Compare(normalized, ownPrior) < 0)
                    choices[normalized] = normalized;
                if (!canonical.TryGetValue(normalized, out string prior) || StringComparer.Ordinal.Compare(normalized, prior) < 0)
                    canonical[normalized] = normalized;
            }
            var words = new List<string>(canonical.Values);
            words.Sort(CompareAnswers);
            var wordIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < words.Count; i++) wordIndex.Add(words[i], i);

            var playerChoices = new int[identities.Count][];
            for (int i = 0; i < identities.Count; i++)
            {
                var playerWords = new List<int>();
                foreach (string choice in choiceSets[identities[i]].Keys) playerWords.Add(wordIndex[choice]);
                playerWords.Sort();
                playerChoices[i] = playerWords.ToArray();
            }
            int[] selected = AnswerSelectionOptimizer.Select(playerChoices, words.Count);
            var counts = new int[words.Count];
            foreach (int word in selected) if (word >= 0) counts[word]++;
            var awards = new CategoryAward[identities.Count];
            for (int i = 0; i < identities.Count; i++)
            {
                int word = selected[i];
                int points = word < 0 ? 0 : counts[word] == 1 ? 10 : 5;
                string spelling = string.Empty;
                if (word >= 0) spelling = choiceSets[identities[i]][words[word]];
                awards[i] = new CategoryAward(identities[i], spelling, points);
            }
            return new CategoryScoreResult(locked.Round, locked.CategoryId, awards);
        }

        // Points count only once the owner has published the category result.
        public bool CommitCategory(CategoryScoreResult result)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            string key = CategoryKey(result.Round, result.CategoryId);
            if (_completed.ContainsKey(key)) return false;
            _completed.Add(key, result);
            if (!_roundTotals.TryGetValue(result.Round, out var round))
            { round = new Dictionary<string, int>(StringComparer.Ordinal); _roundTotals.Add(result.Round, round); }
            foreach (CategoryAward award in result.Awards)
            {
                round.TryGetValue(award.Identity, out int oldRound);
                round[award.Identity] = oldRound + award.Points;
                _totals.TryGetValue(award.Identity, out int oldTotal);
                _totals[award.Identity] = oldTotal + award.Points;
            }
            return true;
        }

        public bool IsCategoryCommitted(int round, string categoryId) => _completed.ContainsKey(CategoryKey(round, categoryId));

        private static string CategoryKey(int round, string categoryId) =>
            round.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + categoryId;

        public ScoreRow[] GetStandings(int round)
        {
            _roundTotals.TryGetValue(round, out var current);
            var rows = new List<ScoreRow>();
            foreach (var pair in _totals)
            {
                int roundPoints = 0;
                current?.TryGetValue(pair.Key, out roundPoints);
                rows.Add(new ScoreRow(pair.Key, roundPoints, pair.Value, 0));
            }
            rows.Sort((a, b) =>
            {
                int byPoints = b.TotalPoints.CompareTo(a.TotalPoints);
                return byPoints != 0 ? byPoints : StringComparer.Ordinal.Compare(a.Identity, b.Identity);
            });
            var ranked = new ScoreRow[rows.Count];
            int rank = 0;
            for (int i = 0; i < rows.Count; i++)
            {
                if (i == 0 || rows[i].TotalPoints != rows[i - 1].TotalPoints) rank = i + 1;
                ranked[i] = new ScoreRow(rows[i].Identity, rows[i].RoundPoints, rows[i].TotalPoints, rank);
            }
            return ranked;
        }

        private static int CompareAnswers(string a, string b)
        {
            int folded = StringComparer.OrdinalIgnoreCase.Compare(a, b);
            return folded != 0 ? folded : StringComparer.Ordinal.Compare(a, b);
        }
        #endregion

        #region Private recovery
        public JObject ExportRecovery()
        {
            return RecoveryJson.Capture(new { Completed = _completed, Totals = _totals, RoundTotals = _roundTotals });
        }
        public static ScoringSystem ImportRecovery(JObject state)
        {
            var result = new ScoringSystem();
            RecoveryJson.Replace(result._completed, RecoveryJson.Read<Dictionary<string, CategoryScoreResult>>(state, "Completed"));
            RecoveryJson.Replace(result._totals, RecoveryJson.Read<Dictionary<string, int>>(state, "Totals"));
            RecoveryJson.Replace(result._roundTotals, RecoveryJson.Read<Dictionary<int, Dictionary<string, int>>>(state, "RoundTotals"));
            return result;
        }
        #endregion

    }
}
