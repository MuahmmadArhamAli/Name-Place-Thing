namespace NamePlaceThing.Match
{
    internal static class LobbyDisplayProjection
    {
        #region Display projection
        // Receives a detached snapshot. The server retains canonical settings and round results.
        public static void ApplyMask(LobbySnapshot snapshot)
        {
            foreach (var category in snapshot.Settings.Categories)
            {
                category.Name = VulgarWordMask.Apply(category.Name);
                category.Description = VulgarWordMask.Apply(category.Description);
                category.Examples = VulgarWordMask.Apply(category.Examples);
            }

            foreach (var player in snapshot.Players)
            {
                player.DisplayName = VulgarWordMask.Apply(player.DisplayName);
                player.AvatarFace = VulgarWordMask.Apply(player.AvatarFace);
            }

            if (snapshot.AwayPlayers != null)
                foreach (var player in snapshot.AwayPlayers)
                {
                    player.DisplayName = VulgarWordMask.Apply(player.DisplayName);
                    player.AvatarFace = VulgarWordMask.Apply(player.AvatarFace);
                }

            if (snapshot.Review != null)
            {
                foreach (var answer in snapshot.Review.Answers)
                {
                    answer.AuthorDisplayName = VulgarWordMask.Apply(answer.AuthorDisplayName);
                    answer.AuthorAvatarFace = VulgarWordMask.Apply(answer.AuthorAvatarFace);
                    answer.Text = VulgarWordMask.Apply(answer.Text);
                }
            }

            foreach (var category in snapshot.CompletedCategories)
                category.ProjectDisplayText(VulgarWordMask.Apply);

            foreach (var row in snapshot.Standings)
            {
                row.DisplayName = VulgarWordMask.Apply(row.DisplayName);
                row.AvatarFace = VulgarWordMask.Apply(row.AvatarFace);
            }
        }
        #endregion
    }
}
