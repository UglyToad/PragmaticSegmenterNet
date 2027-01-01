namespace PragmaticSegmenterNet.Tests.Unit
{
    using System;
    using System.Linq;
    using System.Text.RegularExpressions;
    using Xunit;

    public class AbbreviationReplacerTests
    {
        /// <summary>
        /// The abbreviation search without its shortcuts: replaces over the whole text for every match.
        /// </summary>
        private class ExhaustiveReplacer : AbbreviationReplacerBase
        {
            public ExhaustiveReplacer(ILanguage language) : base(language)
            {
            }

            protected override string SearchForAbbreviations(string text)
            {
                var original = text;
                foreach (var abbreviation in Language.Abbreviations)
                {
                    var escaped = Regex.Escape(abbreviation);
                    var matches = Regex.Matches(original, @"(?:^|\s|\r|\n)" + escaped, RegexOptions.IgnoreCase);
                    var characters = Regex.Matches(original, $"(?<={escaped} ).{{1}}");
                    for (var i = 0; i < matches.Count; i++)
                    {
                        text = ScanForReplacements(text, i, matches[i], characters);
                    }
                }

                return text;
            }
        }

        [Fact]
        public void SearchGivesSameResultAsReplacingForEveryMatch()
        {
            var language = LanguageProvider.Get(Language.English);
            var exhaustive = new ExhaustiveReplacer(language);
            var random = new Random(1);
            string[] fillers = { "the", "The", "I", "I'm", "no", "No", "5", "(see", "word", "U.S", "p.m", "pam", "phxd", "a", "x.y" };
            string[] endings = { "", "", ".", ".", "..", ".,", ".:", ".?", "?" };
            var changed = 0;

            for (var n = 0; n < 200; n++)
            {
                // few distinct words per text, so that abbreviations repeat with different case and following text
                var words = fillers.Concat(Enumerable.Range(0, 8).Select(_ =>
                {
                    var abbreviation = language.Abbreviations[random.Next(language.Abbreviations.Count)];
                    return random.Next(2) == 0 ? abbreviation : char.ToUpperInvariant(abbreviation[0]) + abbreviation.Substring(1);
                })).ToArray();
                var text = string.Join(" ", Enumerable.Range(0, 60)
                    .Select(_ => words[random.Next(words.Length)] + endings[random.Next(endings.Length)]));

                var expected = exhaustive.Replace(text);

                Assert.Equal(expected, language.AbbreviationReplacer.Replace(text));
                changed += expected == text ? 0 : 1;
            }

            Assert.True(changed > 100, "The generated texts should exercise replacements.");
        }
    }
}
