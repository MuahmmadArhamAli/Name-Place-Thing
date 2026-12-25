using System;
using System.Text;

namespace NamePlaceThing.Match
{
    public static class PlayerProfileRules
    {
        public const int NAME_MAX_LENGTH = 10;
        public const int FACE_MAX_LENGTH = 12;
        public const int COLOR_COUNT = 6;
        public const string DEFAULT_NAME = "Player";
        public const string DEFAULT_FACE = ":)";

        #region Profiles
        public static PlayerProfile CreateDefault()
        {
            return new PlayerProfile { Name = DEFAULT_NAME, Face = DEFAULT_FACE, Color = 0 };
        }

        public static PlayerProfile Sanitize(PlayerProfile profile)
        {
            return new PlayerProfile
            {
                Name = SanitizeText(profile.Name, NAME_MAX_LENGTH, DEFAULT_NAME, true),
                Face = SanitizeText(profile.Face, FACE_MAX_LENGTH, DEFAULT_FACE, false),
                Color = Math.Max(0, Math.Min(COLOR_COUNT - 1, profile.Color))
            };
        }

        private static string SanitizeText(string value, int maximumLength, string fallback, bool stripTagBrackets)
        {
            if (value == null) return fallback;
            var builder = new StringBuilder(value.Length);
            foreach (var character in value)
            {
                // Line separators are not control characters. Names are shown in rich-text labels, so their angle
                // brackets would open TMP tags; faces are only drawn by AvatarView with rich text off.
                var isLineBreak = char.IsControl(character) || character == '\u2028' || character == '\u2029';
                var isTagBracket = character == '<' || character == '>';
                if (isLineBreak || stripTagBrackets && isTagBracket) continue;
                builder.Append(character);
            }
            var text = builder.ToString().Trim();
            if (text.Length > maximumLength)
            {
                var length = maximumLength;
                if (char.IsHighSurrogate(text[length - 1])) length--;
                text = text.Substring(0, length).TrimEnd();
            }
            return text.Length == 0 ? fallback : text;
        }
        #endregion
    }
}
