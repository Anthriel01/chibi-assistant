using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Chibi
{
    /// <summary>
    /// Details of a wake-word detection inside a Vosk partial or final result.
    /// </summary>
    internal struct WakeMatch
    {
        public bool Matched;
        public bool HasEndTime;
        public double EndSeconds;
        public string TrailingText;
    }

    /// <summary>
    /// Turkish-aware wake-word normalization, detection, and prefix stripping.
    /// Default wake word is "Mavi".
    /// </summary>
    internal static class WakeWordMatcher
    {
        public const string DefaultWakeWord = "Mavi";
        private static readonly CultureInfo TurkishCulture = new CultureInfo("tr-TR");

        public static string NormalizeDisplayWakeWord(string wakeWord)
        {
            string trimmed = (wakeWord ?? string.Empty).Trim();
            return trimmed.Length > 0 ? trimmed : DefaultWakeWord;
        }

        public static string[] Tokenize(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return new string[0];

            string lower = text.ToLower(TurkishCulture);
            List<string> tokens = new List<string>();
            StringBuilder current = new StringBuilder();

            for (int i = 0; i < lower.Length; i++)
            {
                char ch = lower[i];
                if (char.IsLetterOrDigit(ch))
                {
                    current.Append(ch);
                }
                else if (current.Length > 0)
                {
                    tokens.Add(current.ToString());
                    current.Length = 0;
                }
            }

            if (current.Length > 0)
                tokens.Add(current.ToString());

            return tokens.ToArray();
        }

        public static WakeMatch Match(VoskDecodedResult decoded, string wakeWord)
        {
            WakeMatch empty = new WakeMatch();
            if (decoded == null)
                return empty;

            string[] target = Tokenize(NormalizeDisplayWakeWord(wakeWord));
            if (target.Length == 0)
                return empty;

            // Prefer timed word list when available so we know the exact sample offset after the wake word.
            if (decoded.Words != null && decoded.Words.Count >= target.Length)
            {
                List<string> normWords = new List<string>(decoded.Words.Count);
                for (int i = 0; i < decoded.Words.Count; i++)
                {
                    string[] pieces = Tokenize(decoded.Words[i].Word);
                    normWords.Add(pieces.Length > 0 ? pieces[0] : string.Empty);
                }

                int idx = FindSubsequence(normWords, target);
                if (idx >= 0)
                {
                    int endIdx = idx + target.Length - 1;
                    WakeMatch hit = new WakeMatch();
                    hit.Matched = true;
                    hit.HasEndTime = decoded.Words[endIdx].End > 0.0;
                    hit.EndSeconds = decoded.Words[endIdx].End;
                    hit.TrailingText = JoinWordsAfter(decoded.Words, endIdx + 1);
                    return hit;
                }
            }

            // Fallback to plain text tokens when partial_result has no timed word list.
            string[] textTokens = Tokenize(decoded.Text);
            if (textTokens.Length >= target.Length)
            {
                int idx = FindSubsequence(textTokens, target);
                if (idx >= 0)
                {
                    WakeMatch hit = new WakeMatch();
                    hit.Matched = true;
                    hit.HasEndTime = false;
                    hit.EndSeconds = 0.0;
                    hit.TrailingText = JoinTokensAfter(textTokens, idx + target.Length);
                    return hit;
                }
            }

            return empty;
        }

        public static string StripLeadingWakeWord(string text, string wakeWord)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            string[] target = Tokenize(NormalizeDisplayWakeWord(wakeWord));
            if (target.Length == 0)
                return text.Trim();

            string trimmed = text.Trim();
            int cursor = 0;
            int matched = 0;

            while (cursor < trimmed.Length && matched < target.Length)
            {
                while (cursor < trimmed.Length && !char.IsLetterOrDigit(trimmed[cursor]))
                    cursor++;

                int wordStart = cursor;
                while (cursor < trimmed.Length && char.IsLetterOrDigit(trimmed[cursor]))
                    cursor++;

                if (cursor == wordStart)
                    break;

                string token = trimmed.Substring(wordStart, cursor - wordStart).ToLower(TurkishCulture);
                if (token != target[matched])
                    return trimmed;

                matched++;
            }

            if (matched != target.Length)
                return trimmed;

            while (cursor < trimmed.Length && !char.IsLetterOrDigit(trimmed[cursor]))
                cursor++;

            return cursor < trimmed.Length ? trimmed.Substring(cursor).Trim() : string.Empty;
        }

        private static int FindSubsequence(IList<string> haystack, string[] needle)
        {
            int limit = haystack.Count - needle.Length;
            for (int i = 0; i <= limit; i++)
            {
                bool all = true;
                for (int j = 0; j < needle.Length; j++)
                {
                    if (!string.Equals(haystack[i + j], needle[j], StringComparison.Ordinal))
                    {
                        all = false;
                        break;
                    }
                }
                if (all)
                    return i;
            }
            return -1;
        }

        private static string JoinWordsAfter(List<VoskWordTiming> words, int startIndex)
        {
            if (startIndex >= words.Count)
                return string.Empty;
            StringBuilder sb = new StringBuilder();
            for (int i = startIndex; i < words.Count; i++)
            {
                if (sb.Length > 0)
                    sb.Append(' ');
                sb.Append(words[i].Word);
            }
            return sb.ToString().Trim();
        }

        private static string JoinTokensAfter(string[] tokens, int startIndex)
        {
            if (startIndex >= tokens.Length)
                return string.Empty;
            StringBuilder sb = new StringBuilder();
            for (int i = startIndex; i < tokens.Length; i++)
            {
                if (sb.Length > 0)
                    sb.Append(' ');
                sb.Append(tokens[i]);
            }
            return sb.ToString().Trim();
        }
    }
}
