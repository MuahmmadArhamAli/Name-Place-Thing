using System;
using System.Collections.Generic;

namespace NamePlaceThing.Match
{
    public sealed class LobbyRules
    {
        public LobbySettings CreateDefaults(int maximumPlayers)
        {
            var names = new[] { "Name", "Place", "Thing", "Animal", "Food", "Entertainment" };
            var settings = new LobbySettings { MaximumPlayers = maximumPlayers, Categories = new CategorySettings[names.Length] };
            for (var index = 0; index < names.Length; index++)
            {
                settings.Categories[index] = new CategorySettings { Id = Guid.NewGuid().ToString("N"), Name = names[index], Description = "", Examples = "" };
            }
            return settings;
        }

        #region Validation
        public bool TryValidate(LobbySettings proposed, LobbySettings accepted, out LobbySettings result, out string error)
        {
            result = null;
            error = "";
            if (proposed == null || proposed.MaximumPlayers < 2 || proposed.MaximumPlayers > 20 ||
                accepted != null && proposed.MaximumPlayers != accepted.MaximumPlayers)
                error = "Room capacity is fixed at creation and must be 2–20.";
            else if (proposed.Rounds < 1 || proposed.Rounds > 26) error = "Rounds must be 1–26.";
            else if (proposed.WritingSeconds < 10 || proposed.WritingSeconds > 600) error = "Writing time must be 10–600 seconds.";
            else if (proposed.ReviewSeconds < 10 || proposed.ReviewSeconds > 300) error = "Review time must be 10–300 seconds.";
            else if (proposed.TickTickSeconds < 5 || proposed.TickTickSeconds > 120) error = "Tick-tick time must be 5–120 seconds.";
            else if (proposed.Categories == null || proposed.Categories.Length < 3 || proposed.Categories.Length > 20)
                error = "Use 3–20 categories.";
            if (error.Length != 0) return false;

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var acceptedIds = new HashSet<string>(StringComparer.Ordinal);
            if (accepted?.Categories != null)
            {
                foreach (var category in accepted.Categories) acceptedIds.Add(category.Id);
            }
            var categories = new CategorySettings[proposed.Categories.Length];
            for (var index = 0; index < categories.Length; index++)
            {
                var category = proposed.Categories[index];
                if (category == null) { error = "Category is missing."; return false; }
                var name = (category.Name ?? "").Trim();
                var description = (category.Description ?? "").Trim();
                var examples = (category.Examples ?? "").Trim();
                if (name.Length == 0 || name.Length > 40 || !names.Add(name))
                { error = "Category names must be unique and contain 1–40 characters."; return false; }
                if (description.Length > 160 || examples.Length > 160)
                { error = "Category descriptions and examples allow at most 160 characters each."; return false; }
                var id = category.Id;
                if (string.IsNullOrEmpty(id) || !acceptedIds.Contains(id)) id = Guid.NewGuid().ToString("N");
                if (!ids.Add(id)) { error = "Category IDs must be unique."; return false; }
                categories[index] = new CategorySettings { Id = id, Name = name, Description = description, Examples = examples };
            }
            result = new LobbySettings
            {
                MaximumPlayers = proposed.MaximumPlayers, Rounds = proposed.Rounds,
                WritingSeconds = proposed.WritingSeconds, ReviewSeconds = proposed.ReviewSeconds,
                TickTickEnabled = proposed.TickTickEnabled, TickTickSeconds = proposed.TickTickSeconds,
                EditAfterDone = proposed.EditAfterDone, MaskVulgarWords = proposed.MaskVulgarWords, Categories = categories
            };
            return true;
        }

        public bool CanStart(LobbySnapshot snapshot)
        {
            if (snapshot.Phase != MatchPhase.Waiting || snapshot.Players.Length < 2 ||
                snapshot.Players.Length > snapshot.Settings.MaximumPlayers) return false;
            foreach (var player in snapshot.Players)
            {
                if (!player.IsReady) return false;
            }
            return TryValidate(snapshot.Settings, snapshot.Settings, out _, out _);
        }
        #endregion
    }
}
