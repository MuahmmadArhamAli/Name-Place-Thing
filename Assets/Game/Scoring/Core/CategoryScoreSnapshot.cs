using System;
using System.Collections.Generic;
using NamePlaceThing.Review;
namespace NamePlaceThing.Scoring
{
    [Serializable]
    public sealed class CategoryScoreSnapshot
    {
        public int Round;
        public string CategoryId;
        public CategoryAwardSnapshot[] Awards = Array.Empty<CategoryAwardSnapshot>();
        public CompletedAnswerSnapshot[] Decisions = Array.Empty<CompletedAnswerSnapshot>();

        #region Presentation
        public void ProjectDisplayText(Func<string, string> project)
        {
            foreach (var award in Awards)
            {
                award.DisplayName = project(award.DisplayName);
                award.SelectedAnswer = project(award.SelectedAnswer);
            }

            foreach (var decision in Decisions)
            {
                decision.DisplayName = project(decision.DisplayName);
                decision.Text = project(decision.Text);
            }
        }

        public static CategoryScoreSnapshot Create(CategoryScoreResult score, LockedCategoryResult locked,
            IReadOnlyDictionary<string, string> keys, IReadOnlyDictionary<string, string> labels)
        {
            if (score == null || locked == null || keys == null || labels == null ||
                score.Round != locked.Round || score.CategoryId != locked.CategoryId) return null;
            var awards = score.Awards;
            var publicAwards = new CategoryAwardSnapshot[awards.Length];
            for (int i = 0; i < awards.Length; i++)
            {
                if (!TryPresentation(awards[i].Identity, keys, labels, out string key, out string label)) return null;
                publicAwards[i] = new CategoryAwardSnapshot { PlayerKey = key, DisplayName = label,
                    SelectedAnswer = awards[i].SelectedAnswer, Points = awards[i].Points };
            }
            var answers = locked.Answers;
            var decisions = new CompletedAnswerSnapshot[answers.Length];
            for (int i = 0; i < answers.Length; i++)
            {
                var answer = answers[i];
                if (!TryPresentation(answer.AuthorIdentity, keys, labels, out string key, out string label)) return null;
                decisions[i] = new CompletedAnswerSnapshot { AnswerId = answer.AnswerId,
                    PlayerKey = key, DisplayName = label, Text = answer.Text, IsValid = answer.IsValid };
            }
            return new CategoryScoreSnapshot { Round = score.Round, CategoryId = score.CategoryId,
                Awards = publicAwards, Decisions = decisions };
        }

        private static bool TryPresentation(string identity, IReadOnlyDictionary<string, string> keys,
            IReadOnlyDictionary<string, string> labels, out string key, out string label)
        {
            key = null; label = null;
            return identity != null && keys.TryGetValue(identity, out key) && labels.TryGetValue(identity, out label);
        }
        #endregion
    }
}
