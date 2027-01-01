// =============================================================================
// OSWTools — Functions/Valentines/ValentineHeartText.cs           ★ NEW FILE
//
// WILL IT FIT ON A HEART?
//
// The approved heart page breaks a message into stacked lines ("BE / MINE") and
// silently drops anything after line 4. Finding that out live on stream would be
// bad, so every message is checked here first.
//
// Lines() below is a word-for-word copy of the page's wrapMessage(). The two
// must stay the same: if one changes, change the other.
//
// WHY 20 / 3 / 9
//   Text shrinks to fit the heart, so more lines or longer words mean smaller
//   letters. At these limits, letters stay about 25 pixels tall on a 1080p
//   stream, which still survives video compression.
// =============================================================================

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OSWTools.Functions.Valentines
{
    public static class ValentineHeartText
    {
        public const int MaxCharacters = 20;
        public const int MaxLines      = 3;
        public const int MaxWordLength = 9;
        private const int JoinUpTo     = 6;    // short words share a line up to this length

        /// <summary>Capitals and single spaces, the way the heart prints it.</summary>
        public static string Clean(string text)
        {
            return Regex.Replace(text ?? "", @"\s+", " ").Trim().ToUpperInvariant();
        }

        /// <summary>The lines as they'll appear on the heart.</summary>
        public static List<string> Lines(string text)
        {
            var lines = new List<string>();
            foreach (string word in Clean(text).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int last = lines.Count - 1;
                if (last >= 0 && (lines[last] + " " + word).Length <= JoinUpTo) lines[last] += " " + word;
                else lines.Add(word);
            }
            return lines;
        }

        /// <summary>
        /// "" when the message fits. Otherwise the reason, in words that can go
        /// straight into the settings window.
        /// </summary>
        public static string Problem(string text)
        {
            string t = Clean(text);
            if (t.Length == 0) return "It's empty.";
            if (t.Length > MaxCharacters) return "It has " + t.Length + " characters. The most that fits is " + MaxCharacters + ".";

            string longWord = t.Split(' ').FirstOrDefault(w => w.Length > MaxWordLength);
            if (longWord != null) return "\"" + longWord + "\" is too long. A single word can have " + MaxWordLength + " letters.";

            int lines = Lines(t).Count;
            if (lines > MaxLines) return "It needs " + lines + " lines. The heart has room for " + MaxLines + ".";

            // The stamp font has no emoji, so they'd come out in a different style.
            if (t.Any(char.IsSurrogate)) return "Emoji can't be stamped on a heart.";
            return "";
        }
    }
}
