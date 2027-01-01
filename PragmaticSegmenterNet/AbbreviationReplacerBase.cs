namespace PragmaticSegmenterNet
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Text.RegularExpressions;

    internal class AbbreviationReplacerBase : IAbbreviationReplacer
    {
        // Patterns are built from the abbreviation and sentence starter lists, so there are far more of them than the
        // 15 that the static Regex methods cache, but not an unbounded number.
        private static readonly ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex> RegexCache =
            new ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex>();

        protected readonly ILanguage Language;

        public AbbreviationReplacerBase(ILanguage language)
        {
            Language = language;
        }

        public virtual string Replace(string text)
        {
            text = Language.PossessiveAbbreviationRule.Apply(text);
            text = Language.KommanditgesellschaftRule.Apply(text);
            text = Language.SingleLetterAbbreviationRules.Apply(text);

            text = SearchForAbbreviations(text);
            text = ReplaceMultiPeriodAbbreviations(text);
            text = Language.AmPmRules.Apply(text);
            text = ReplaceAbbreviationAsSentenceBoundary(text);

            return text;
        }

        protected virtual string SearchForAbbreviations(string text)
        {
            var original = text;

            for (var i = 0; i < Language.Abbreviations.Count; i++)
            {
                var abbreviation = Language.Abbreviations[i];

                if (original.IndexOf(abbreviation, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                var escapedAbbreviation = Regex.Escape(abbreviation);

                var matches = GetRegex(@"(?:^|\s|\r|\n)" + escapedAbbreviation, RegexOptions.IgnoreCase).Matches(original);

                if (matches.Count == 0)
                {
                    continue;
                }

                MatchCollection characterArray = null;
                var canReplace = new Dictionary<string, bool>();
                var replaced = new HashSet<(string Match, bool Upper)>();

                for (var j = 0; j < matches.Count; j++)
                {
                    var match = matches[j];

                    // A replacement applies to the whole text, so scan only for matches that can change it: those with a
                    // period after the abbreviation somewhere, once per distinct match and case of the next character.
                    if (!canReplace.TryGetValue(match.Value, out var precedesPeriod))
                    {
                        precedesPeriod = CanPrecedePeriod(original, match.Value.Trim());
                        canReplace.Add(match.Value, precedesPeriod);
                    }

                    if (!precedesPeriod)
                    {
                        continue;
                    }

                    characterArray = characterArray ?? GetRegex($"(?<={escapedAbbreviation} ).{{1}}").Matches(original);

                    if (!replaced.Add((match.Value, IsNextCharacterUpper(j, characterArray))))
                    {
                        continue;
                    }

                    text = ScanForReplacements(text, j, match, characterArray);
                }
            }

            return text;
        }

        protected virtual string ScanForReplacements(string text, int index, Match match, MatchCollection characterArray)
        {
            var prepositiveAbbreviations = Language.PrepositiveAbbreviations;
            var numberAbbreviations = Language.NumberAbbreviations;

            var matchValue = match.Value.Trim();
            var isPrepositiveAbbreviation = IsInList(matchValue, prepositiveAbbreviations);

            var upper = IsNextCharacterUpper(index, characterArray);

            if (!upper || isPrepositiveAbbreviation)
            {
                if (isPrepositiveAbbreviation)
                {
                    return ReplacePrepositiveAbbreviation(text, matchValue);
                }

                if (IsInList(matchValue, numberAbbreviations))
                {
                    return ReplacePreNumberAbbreviation(text, matchValue);
                }

                return ReplacePeriodInAbbreviation(text, matchValue);
            }

            return text;
        }

        protected virtual string ReplacePrepositiveAbbreviation(string text, string abbreviation)
        {
            text = GetRegex($"(?<=\\s{abbreviation})\\.(?=\\s)|(?<=^{abbreviation})\\.(?=\\s)").Replace(text, Constants.ReplacedSymbol);
            text = GetRegex($"(?<=\\s{abbreviation})\\.(?=:\\d+)|(?<=^{abbreviation})\\.(?=:\\d+)").Replace(text, Constants.ReplacedSymbol);
            return text;
        }

        protected virtual string ReplacePreNumberAbbreviation(string text, string abbreviation)
        {
            text = GetRegex($"(?<=\\s{abbreviation})\\.(?=\\s\\d)|(?<=^{abbreviation})\\.(?=\\s\\d)").Replace(text, Constants.ReplacedSymbol);
            text = GetRegex($"(?<=\\s{abbreviation})\\.(?=\\s+\\()|(?<=^{abbreviation})\\.(?=\\s+\\()").Replace(text, Constants.ReplacedSymbol);

            return text;
        }

        protected virtual string ReplacePeriodInAbbreviation(string text, string abbreviation)
        {
            text = GetRegex($"(?<=\\s{abbreviation})\\.(?=((\\.|\\:|-|\\?)|(\\s([a-z]|I\\s|I'm|I'll|\\d|\\(|\\[))))|(?<=^{abbreviation})\\.(?=((\\.|\\:|\\?)|(\\s([a-z]|I\\s|I'm|I'll|\\d|\\[))))").Replace(text, Constants.ReplacedSymbol);

            text = GetRegex($"(?<=\\s{abbreviation})\\.(?=,)|(?<=^{abbreviation})\\.(?=,)").Replace(text, Constants.ReplacedSymbol);

            return text;
        }

        protected virtual string ReplaceMultiPeriodAbbreviations(string text)
        {
            var matches = Language.MultiPeriodAbbreviationRegex.Matches(text);

            foreach (Match match in matches)
            {
                text = text.Replace(match.Value, match.Value.Replace('.', '∯'));
            }

            return text;
        }

        protected virtual string ReplaceAbbreviationAsSentenceBoundary(string text)
        {
            if (text.IndexOf('∯') < 0)
            {
                return text;
            }

            foreach (var word in Language.SentenceStarters)
            {
                var escaped = Regex.Escape(word);

                text = GetRegex($"(U∯S|U\\.S|U∯K|E∯U|E\\.U|U∯S∯A|U\\.S\\.A|I|i.v|I.V)∯(?=\\s{escaped}\\s)").Replace(text, "$1.");
            }

            return text;
        }

        private static Regex GetRegex(string pattern, RegexOptions options = RegexOptions.None) =>
            RegexCache.GetOrAdd((pattern, options), key => new Regex(key.Pattern, key.Options));

        /// <summary>
        /// Whether the abbreviation is directly followed by a period anywhere in the text. Abbreviations that contain a
        /// period themselves are used unescaped in the replacement patterns, where it matches any character, so for
        /// those the answer is always true.
        /// </summary>
        private static bool CanPrecedePeriod(string text, string abbreviation) =>
            Regex.Escape(abbreviation) != abbreviation || text.Contains(abbreviation + ".");

        private static bool IsNextCharacterUpper(int index, MatchCollection characterArray) =>
            index < characterArray.Count && HasRubyUpper(characterArray[index].Value);

        private static bool IsInList(string text, IReadOnlyList<string> list)
        {
            for (var i = 0; i < list.Count; i++)
            {
                var val = list[i];

                if (string.Equals(val, text, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasRubyUpper(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                if (char.IsUpper(s[i]))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
