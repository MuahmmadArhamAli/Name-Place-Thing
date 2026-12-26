using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace NamePlaceThing.Match
{
    public sealed class LobbyRules
    {
        private static readonly Regex _tags = new("<[^<>]*>", RegexOptions.CultureInvariant);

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

        // Request 15 group C: the host picks the settings before the room exists. They are checked like any later
        // change; anything that would be refused falls back to the defaults.
        public LobbySettings CreateInitialSettings(int maximumPlayers, LobbySettings chosen)
        {
            var defaults = CreateDefaults(maximumPlayers);
            if (chosen == null) return defaults;

            var proposed = new LobbySettings
            {
                MaximumPlayers = maximumPlayers, Rounds = chosen.Rounds, WritingSeconds = chosen.WritingSeconds,
                WritingTimeInfinite = chosen.WritingTimeInfinite, ReviewSeconds = chosen.ReviewSeconds,
                TickTickEnabled = chosen.TickTickEnabled, TickTickSeconds = chosen.TickTickSeconds,
                MaskVulgarWords = chosen.MaskVulgarWords, Categories = chosen.Categories
            };
            bool valid = TryValidate(proposed, null, out var accepted, out _);
            return valid ? accepted : defaults;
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
            else if (!proposed.WritingTimeInfinite && (proposed.WritingSeconds < 10 || proposed.WritingSeconds > 600))
                error = "Writing time must be 10–600 seconds or infinite.";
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
                var name = StripMarkup(category.Name);
                var description = StripMarkup(category.Description);
                var examples = StripMarkup(category.Examples);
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
                WritingSeconds = Math.Clamp(proposed.WritingSeconds, 10, 600), WritingTimeInfinite = proposed.WritingTimeInfinite,
                ReviewSeconds = proposed.ReviewSeconds,
                TickTickEnabled = proposed.TickTickEnabled, TickTickSeconds = proposed.TickTickSeconds,
                MaskVulgarWords = proposed.MaskVulgarWords, Categories = categories
            };
            return true;
        }

        // Ready means "I accept these settings", so only an actual change clears it (QA M21).
        public static bool HaveSameSettings(LobbySettings first, LobbySettings second)
        {
            if (first == null || second == null) return first == second;
            if (first.MaximumPlayers != second.MaximumPlayers || first.Rounds != second.Rounds ||
                first.WritingSeconds != second.WritingSeconds || first.ReviewSeconds != second.ReviewSeconds ||
                first.TickTickEnabled != second.TickTickEnabled || first.TickTickSeconds != second.TickTickSeconds ||
                first.WritingTimeInfinite != second.WritingTimeInfinite || first.MaskVulgarWords != second.MaskVulgarWords) return false;
            var firstCategories = first.Categories ?? Array.Empty<CategorySettings>();
            var secondCategories = second.Categories ?? Array.Empty<CategorySettings>();
            if (firstCategories.Length != secondCategories.Length) return false;
            for (var index = 0; index < firstCategories.Length; index++)
            {
                var a = firstCategories[index];
                var b = secondCategories[index];
                if (a == null || b == null)
                {
                    if (a != b) return false;
                    continue;
                }
                if (a.Id != b.Id || a.Name != b.Name || a.Description != b.Description || a.Examples != b.Examples)
                    return false;
            }
            return true;
        }

        // Category text is shown in rich-text labels. Remove whole tags such as <b> or </color=red>, then any stray
        // bracket, line break or control character, as player names already do (QA Low 5).
        public static string StripMarkup(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var text = _tags.Replace(value, string.Empty);
            var builder = new StringBuilder(text.Length);
            foreach (var character in text)
            {
                if (character == '<' || character == '>' || char.IsControl(character) ||
                    character == '\u2028' || character == '\u2029') continue;
                builder.Append(character);
            }
            return builder.ToString().Trim();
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
