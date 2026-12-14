using System;
using System.Text.RegularExpressions;

namespace NamePlaceThing.Match
{
    internal static class VulgarWordMask
    {
        // Project-owned English seed dictionary. Order longer terms before their prefixes.
        private static readonly Regex _terms = new("fucking|fuck|bullshit|shit|bitch|asshole",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        #region Display projection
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
