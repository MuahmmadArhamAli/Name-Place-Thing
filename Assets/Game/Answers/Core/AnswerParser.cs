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
        // The server's answer to a draft sent before writing opened on the host (QA N9).
        public const string WRITING_NOT_STARTED = "Writing hasn't started yet.";
        public const double NOT_STARTED_RESEND_SECONDS = 0.5;
        #region Parsing
        // Only the first character is checked (request 13); the rest of a line may hold any character.
        public static bool TryParse(string text, string letter, out string[] answers, out string error)
        {
            var valid = ParseValidLines(text, letter, out error);
            answers = error == null ? valid : null;
            return error == null;
        }

        // Returns every valid line even when some lines are invalid. Error describes the first invalid line.
        public static string[] ParseValidLines(string text, string letter, out string error)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            error = null;
            var invalidCount = 0;
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].Trim();
                string lineError = null;
                if (lines[index].Length > MAX_LINE_LENGTH)
                    lineError = "Line " + (index + 1) + " exceeds 256 characters.";
                else if (line.Length == 0)
                    continue;
                else if (string.IsNullOrEmpty(letter) || char.ToUpperInvariant(line[0]).ToString() != letter)
                    lineError = "Line " + (index + 1) + " must begin with " + letter + ".";
                if (lineError != null)
                {
                    invalidCount++;
                    if (error == null) error = lineError;
                    continue;
                }
                if (seen.Add(line)) result.Add(line);
            }
            if (invalidCount > 1) error += " " + (invalidCount - 1) + " more line(s) also need fixing.";
            return result.ToArray();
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
