using System;
using System.Collections.Generic;
using NamePlaceThing.Match;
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
                award.AvatarFace = project(award.AvatarFace);
                award.SelectedAnswer = project(award.SelectedAnswer);
            }

            foreach (var decision in Decisions)
            {
                decision.DisplayName = project(decision.DisplayName);
                decision.AvatarFace = project(decision.AvatarFace);
                decision.Text = project(decision.Text);
            }
        }

        public static CategoryScoreSnapshot Create(CategoryScoreResult score, LockedCategoryResult locked,
            IReadOnlyDictionary<string, string> keys, IReadOnlyDictionary<string, PlayerProfile> profiles)
        {
            if (score == null || locked == null || keys == null || profiles == null ||
                score.Round != locked.Round || score.CategoryId != locked.CategoryId) return null;
            var awards = score.Awards;
            var publicAwards = new CategoryAwardSnapshot[awards.Length];
            for (int i = 0; i < awards.Length; i++)
            {
                if (!TryPresentation(awards[i].Identity, keys, profiles, out string key, out PlayerProfile profile)) return null;
                publicAwards[i] = new CategoryAwardSnapshot { PlayerKey = key, DisplayName = profile.Name,
                    AvatarFace = profile.Face, AvatarColor = profile.Color,
                    SelectedAnswer = awards[i].SelectedAnswer, Points = awards[i].Points };
            }
            var answers = locked.Answers;
            var decisions = new CompletedAnswerSnapshot[answers.Length];
            for (int i = 0; i < answers.Length; i++)
            {
                var answer = answers[i];
                if (!TryPresentation(answer.AuthorIdentity, keys, profiles, out string key, out PlayerProfile profile)) return null;
                decisions[i] = new CompletedAnswerSnapshot { AnswerId = answer.AnswerId,
                    PlayerKey = key, DisplayName = profile.Name, AvatarFace = profile.Face, AvatarColor = profile.Color,
                    Text = answer.Text, IsValid = answer.IsValid,
                    InvalidVotes = answer.InvalidVotes, EligibleOthers = answer.EligibleOthers };
            }
            return new CategoryScoreSnapshot { Round = score.Round, CategoryId = score.CategoryId,
                Awards = publicAwards, Decisions = decisions };
        }

        private static bool TryPresentation(string identity, IReadOnlyDictionary<string, string> keys,
            IReadOnlyDictionary<string, PlayerProfile> profiles, out string key, out PlayerProfile profile)
        {
            key = null; profile = default;
            return identity != null && keys.TryGetValue(identity, out key) && profiles.TryGetValue(identity, out profile);
        }
        #endregion
    }
}
