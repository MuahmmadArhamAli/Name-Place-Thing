using System;
using System.Text.RegularExpressions;

namespace NamePlaceThing.Match
{
    internal static class VulgarWordMask
    {
        // Project-owned English seed dictionary: each stem with the inflections and compounds people actually type.
        // A match must be a whole word, so harmless words that merely contain a stem ("shitake", "Shiite", "class",
        // "passage") stay intact. The ASCII lookarounds let an optional suffix backtrack to the whole-word form;
        // Apply then repeats the boundary check with Unicode letters and surrogate pairs.
        private static readonly Regex _terms = new(
            @"(?<![a-z0-9])(?:" +
            @"(?:mother)?fuck(?:s|ed|er|ers|ing|in|in'|face|faces|head|heads|wit|wits|off|offs|up|ups|tard|tards|ery)?" +
            @"|(?:bull|horse|dog|chicken)?shit(?:s|ty|tier|tiest|ter|ters|ted|ting|head|heads|hole|holes|face|faces|show|shows|load|loads|e|ey)?" +
            @"|bitch(?:es|ed|ing|in|y|ier|iest)?" +
            @"|ass(?:hole|holes|hat|hats|wipe|wipes)" +
            @")(?![a-z0-9])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        #region Display projection
        // Display only: callers keep the canonical text for validation, uniqueness and first-letter checks.
        public static string Apply(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return _terms.Replace(text, match =>
            {
                var start = match.Index;
                var end = start + match.Length;
                var previous = start - 1;
                if (previous > 0 && char.IsSurrogatePair(text, previous - 1)) previous--;
                if (previous >= 0 && char.IsLetterOrDigit(text, previous)) return match.Value;
                if (end < text.Length && char.IsLetterOrDigit(text, end)) return match.Value;
                return "****";
            });
        }
        #endregion
    }
}
