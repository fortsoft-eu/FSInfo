/**
 * This is open-source software licensed under the terms of the MIT License.
 *
 * Copyright (c) 2022-2026 Petr Červinka - FortSoft <cervinka@fortsoft.eu>
 *
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in all
 * copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
 * SOFTWARE.
 **
 * Last modified for version 2.0.0.0
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace FortSoft.Tools {

    /// <summary>
    /// Stores search options and finds matching spans in a text buffer.
    /// </summary>
    public sealed class TextSearch {

        /// <summary>
        /// Represents the starting position and length of a match.
        /// </summary>
        public struct Match {

            /// <summary>
            /// Gets the zero-based character index where the match begins.
            /// </summary>
            public int Start { get; }

            /// <summary>
            /// Gets the number of characters in the match.
            /// </summary>
            public int Length { get; }

            /// <summary>
            /// Initializes a match from its start index and character length.
            /// </summary>
            /// <param name="start">The zero-based character index.</param>
            /// <param name="length">The number of characters in the span.</param>
            public Match(int start, int length) {
                Start = start;
                Length = length;
            }
        }

        /// <summary>
        /// Gets or sets the search query or regular expression pattern.
        /// </summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets whether the search distinguishes uppercase and lowercase.
        /// </summary>
        public bool MatchCase { get; set; }

        /// <summary>
        /// Gets or sets whether to select matches in reverse order.
        /// </summary>
        public bool Backward { get; set; }

        /// <summary>
        /// Gets or sets whether matches must lie on word boundaries.
        /// </summary>
        public bool WholeWords { get; set; }

        /// <summary>
        /// Gets or sets whether a match must start at the beginning of a line.
        /// </summary>
        public bool StartsWith { get; set; }

        /// <summary>
        /// Gets or sets whether a match must end at the end of a line.
        /// </summary>
        public bool EndsWith { get; set; }

        /// <summary>
        /// Gets or sets whether the query is interpreted as a regular expression.
        /// </summary>
        public bool RegularExpression { get; set; }

        /// <summary>
        /// Creates a separate instance with the same search settings.
        /// </summary>
        /// <returns>The copied search settings.</returns>
        public TextSearch Copy() {
            return (TextSearch)MemberwiseClone();
        }

        /// <summary>
        /// Returns the current search text.
        /// </summary>
        /// <returns>The text stored in the search settings.</returns>
        public override string ToString() {
            return Text;
        }

        /// <summary>
        /// Finds the spans that satisfy the query and its matching options.
        /// </summary>
        /// <param name="text">The text buffer to search.</param>
        /// <param name="options">The query and matching options.</param>
        /// <returns>The matching spans in search order, or an empty list when there are none.</returns>
        public static List<Match> Find(string text, TextSearch options) {
            List<Match> matches = new List<Match>();
            string query = options.Text;
            if (string.IsNullOrEmpty(query)) {
                return matches;
            }
            if (options.RegularExpression) {
                RegexOptions flags = RegexOptions.Multiline | RegexOptions.CultureInvariant;
                if (!options.MatchCase) {
                    flags |= RegexOptions.IgnoreCase;
                }
#if NET48
                Regex expression = new Regex(query, flags, TimeSpan.FromSeconds(2));
#else
                Regex expression = new Regex(query, flags);
#endif
                int offset = 0;
                while (offset <= text.Length) {
                    System.Text.RegularExpressions.Match match = expression.Match(text, offset);
                    if (!match.Success) {
                        break;
                    }
                    matches.Add(new Match(match.Index, match.Length));
                    offset = match.Index + match.Length;
                    if (match.Length == 0) {
                        if (offset == text.Length) {
                            break;
                        }
                        offset += char.IsSurrogatePair(text, offset) ? 2 : 1;
                    }
                }
                return matches;
            }
            StringComparison comparison = options.MatchCase
                ? StringComparison.Ordinal
                : StringComparison.OrdinalIgnoreCase;
            if (options.StartsWith || options.EndsWith) {
                int first = 0;
                while (first < text.Length) {
                    int last = first;
                    while (last < text.Length && text[last] != '\r' && text[last] != '\n') {
                        last++;
                    }
                    int suffix = last - query.Length;
                    bool prefix = options.StartsWith && query.Length <= last - first
                        && MatchesAt(text, query, first, comparison, options.WholeWords);
                    if (prefix) {
                        matches.Add(new Match(first, query.Length));
                    }
                    if (options.EndsWith && suffix >= first && (!prefix || suffix != first)
                            && MatchesAt(text, query, suffix, comparison, options.WholeWords)) {
                        matches.Add(new Match(suffix, query.Length));
                    }
                    first = last;
                    while (first < text.Length && (text[first] == '\r' || text[first] == '\n')) {
                        first++;
                    }
                }
            } else {
                int position = 0;
                while (position <= text.Length - query.Length) {
                    if (MatchesAt(text, query, position, comparison, options.WholeWords)) {
                        matches.Add(new Match(position, query.Length));
                        position += query.Length;
                    } else {
                        position++;
                    }
                }
            }
            return matches;
        }

        /// <summary>
        /// Chooses the next match around the current selection, wrapping at either end.
        /// </summary>
        /// <param name="matches">The nonempty collection of matches in document order.</param>
        /// <param name="start">The zero-based start of the current selection.</param>
        /// <param name="length">The length of the current selection.</param>
        /// <param name="backward">Whether to select a match in the reverse direction.</param>
        /// <param name="repeatEmpty">Whether to skip the previously selected zero-length match.</param>
        /// <param name="lastStart">The start position of the previously selected match.</param>
        /// <returns>The next eligible match, or the match at the wraparound end.</returns>
        public static Match Select(IList<Match> matches, int start, int length,
                bool backward, bool repeatEmpty, int lastStart) {
            int selected = backward ? matches.Count - 1 : 0;
            for (int step = 0; step < matches.Count; step++) {
                int index = backward ? matches.Count - 1 - step : step;
                Match match = matches[index];
                bool eligible = backward
                    ? match.Start + match.Length <= start
                    : match.Start >= start + length;
                if (eligible && !(repeatEmpty && match.Length == 0 && match.Start == lastStart)) {
                    selected = index;
                    break;
                }
            }
            return matches[selected];
        }

        /// <summary>
        /// Checks the literal match at the given offset and optionally enforces word boundaries.
        /// </summary>
        /// <param name="text">The text to display or process.</param>
        /// <param name="query">The literal search string.</param>
        /// <param name="start">The zero-based character index.</param>
        /// <param name="comparison">The string comparison used for the literal match.</param>
        /// <param name="wholeWords">Whether the literal match must satisfy word boundaries.</param>
        /// <returns>True if the query matches at the requested position.</returns>
        private static bool MatchesAt(string text, string query, int start,
                StringComparison comparison, bool wholeWords) {
            return string.Compare(text, start, query, 0, query.Length, comparison) == 0
                && (!wholeWords || (start == 0 || !IsWord(text, start - 1))
                    && (start + query.Length == text.Length || !IsWord(text, start + query.Length)));
        }

        /// <summary>
        /// Checks whether the character at the given index is part of a word.
        /// </summary>
        /// <param name="text">The text to display or process.</param>
        /// <param name="index">The position of the item or character to inspect.</param>
        /// <returns>True for a letter, digit, underscore, or combining mark.</returns>
        private static bool IsWord(string text, int index) {
            if (index > 0 && char.IsLowSurrogate(text[index]) && char.IsHighSurrogate(text[index - 1])) {
                index--;
            }
            UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(text, index);
            return text[index] == '_' || char.IsLetterOrDigit(text, index)
                || category == UnicodeCategory.NonSpacingMark
                || category == UnicodeCategory.SpacingCombiningMark
                || category == UnicodeCategory.EnclosingMark;
        }
    }
}
