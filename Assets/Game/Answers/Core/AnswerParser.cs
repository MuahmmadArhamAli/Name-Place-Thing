using System;
using System.Collections.Generic;
using System.Text;
namespace NamePlaceThing.Answers
{
    public static class AnswerParser
    {
        public const int MAX_LINE_LENGTH = 256;
        public const int MAX_CHUNK_BYTES = 2048;
        public const int MAX_MESSAGE_BYTES = 4096;
        public const int REQUESTS_PER_SECOND = 10;
        public const double SEND_INTERVAL = 0.12;
        public const double DEBOUNCE_SECONDS = 0.35;
        #region Parsing
        public static bool TryParse(string text, string letter, out string[] answers, out string error)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].Trim();
                if (lines[index].Length > MAX_LINE_LENGTH)
                { answers = null; error = "Line " + (index + 1) + " exceeds 256 characters."; return false; }
                if (line.Length == 0) continue;
                if (string.IsNullOrEmpty(letter) || char.ToUpperInvariant(line[0]).ToString() != letter)
                { answers = null; error = "Line " + (index + 1) + " must begin with " + letter + "."; return false; }
                if (seen.Add(line)) result.Add(line);
            }
            answers = result.ToArray(); error = null; return true;
        }
        public static string Slice(string text, int offset)
        {
            var length = Math.Min(512, text.Length - offset);
            if (length > 0 && offset + length < text.Length && char.IsHighSurrogate(text[offset + length - 1])) length--;
            return text.Substring(offset, length);
        }
        #endregion
    }
}
