using System;
using System.Collections.Generic;

namespace AnnoKR.Core.Ui
{
    /// <summary>Korean text may break only between words (CSS word-break: keep-all). WPF breaks between Hangul syllables,
    /// so the window lays text out word by word.</summary>
    public static class KeepAll
    {
        static readonly char[] Spaces = { ' ', '\t' };

        /// <summary>The words of one line, split on spaces only; punctuation stays with its word. null or blank gives none.</summary>
        public static IReadOnlyList<string> Words(string line) =>
            string.IsNullOrEmpty(line) ? new string[0] : line.Split(Spaces, StringSplitOptions.RemoveEmptyEntries);
    }
}
