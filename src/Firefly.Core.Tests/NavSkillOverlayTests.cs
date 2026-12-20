using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Lock 3 — remaining Nav skill options migrated to structured skillCheck / bands.
    /// Printed <c>details</c> stay durable; prose <see cref="SkillCheck.TryParse"/> remains fallback.
    /// GF9 p.6 / Director's Cut p.14: Skill Tests list results under the target.
    /// Director's Cut Kalidasa Nested Skill Tests: outer fail may trigger a second Fight Test.
    /// </summary>
    public class NavSkillOverlayTests
    {
        private static readonly Regex BandStarter = new Regex(
            @"(\d+)\s*(?:-\s*(\d+)|\+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        [Fact]
        public void Every_printed_skill_option_has_overlay_matching_details()
        {
            var catalog = NavCatalog.LoadFromFile(GameData.NavCardsPath);
            var skillOptions = 0;
            foreach (var card in catalog.Cards.Values)
            {
                for (var i = 0; i < card.Options.Count; i++)
                {
                    var option = card.Options[i];
                    var parsed = SkillCheck.TryParse(option.Details, out var check);
                    if (!parsed)
                    {
                        Assert.Null(option.SkillCheck);
                        Assert.False(option.HasStructuredBands);
                        continue;
                    }

                    skillOptions++;
                    Assert.NotNull(option.SkillCheck);
                    Assert.True(option.HasStructuredBands, $"{card.Id}[{i}] missing bands");
                    Assert.Equal(check.Skill, option.SkillCheck!.Skill);
                    Assert.Equal(check.Target, option.SkillCheck.Target);
                    Assert.Equal(check.Kosherized, option.SkillCheck.Kosherized);
                    Assert.Equal(check.BribesAllowed, option.SkillCheck.BribesAllowed);

                    var printed = EnumeratePrintedBands(option.Details);
                    Assert.Equal(printed.Count, option.Bands.Count);
                    for (var b = 0; b < printed.Count; b++)
                    {
                        Assert.Equal(printed[b].Min, option.Bands[b].Min);
                        Assert.Equal(printed[b].Max, option.Bands[b].Max);
                        Assert.Equal(
                            NormalizeBandText(printed[b].Text),
                            NormalizeBandText(option.Bands[b].Text));
                    }

                    for (var total = 1; total <= 20; total++)
                    {
                        var prose = SkillCheck.BandText(option.Details, total);
                        var band = NavBand.Pick(option.Bands, total);
                        if (prose == null)
                        {
                            Assert.Null(band);
                            continue;
                        }

                        Assert.NotNull(band);
                        Assert.Equal(NormalizeBandText(prose), NormalizeBandText(band!.Text));
                    }
                }
            }

            Assert.Equal(32, skillOptions);
        }

        [Fact]
        public void Nested_Fight_fail_bands_stay_bracketed_skill_trees()
        {
            var catalog = NavCatalog.LoadFromFile(GameData.NavCardsPath);
            AssertNestedFail(
                catalog, "nav_alliance-interrogation", 1, 7, evadeOnNestedSuccess: true);
            AssertNestedFail(
                catalog, "nav_badgers-boys", 1, 9, evadeOnNestedSuccess: true);
            AssertNestedFail(
                catalog, "nav_failure-to-communicate", 1, 6, evadeOnNestedSuccess: true);
            AssertNestedFail(
                catalog, "nav_niskas-neer-do-wells", 1, 9, evadeOnNestedSuccess: true);
            AssertNestedFail(
                catalog, "nav_patiences-posse", 1, 6, evadeOnNestedSuccess: false);
        }

        [Fact]
        public void Flight_outcome_words_remain_in_printed_details()
        {
            var catalog = NavCatalog.LoadFromFile(GameData.NavCardsPath);

            var coil = catalog.Get("nav_ifn-the-coil-busts-were-driftin").Options[0];
            Assert.Contains("Keep Flying", coil.Details);
            Assert.Contains("Full Stop", coil.Details);
            Assert.Equal("Keep Flying", NavBand.Pick(coil.Bands, 8)!.Text);

            var interrogation = catalog.Get("nav_alliance-interrogation").Options[1];
            Assert.Contains("Keep Flying", interrogation.Details);
            Assert.Contains("Evade", interrogation.Details);
            Assert.Contains("Full Stop", interrogation.Details);

            var patience = catalog.Get("nav_patiences-posse").Options[1];
            Assert.Contains("Keep Flying", patience.Details);
            Assert.DoesNotContain("Evade", patience.Details);
            var nested = SkillCheck.UnwrapNestedSkillTree(
                NavBand.Pick(patience.Bands, 3)!.Text);
            Assert.Equal("Full Stop", SkillCheck.BandText(nested, 8));

            var cutter = catalog.Get("nav_reaver-cutter").Options[0];
            Assert.Contains("Evade", cutter.Details);
            Assert.Contains("Fight 8", cutter.Details);
        }

        [Fact]
        public void Prose_parser_still_reads_overlayed_details()
        {
            var catalog = NavCatalog.LoadFromFile(GameData.NavCardsPath);
            var option = catalog.Get("nav_minor-technical-difficulty").Options[0];
            Assert.NotNull(option.SkillCheck);
            Assert.True(SkillCheck.TryParse(option.Details, out var parsed));
            Assert.Equal(Skill.Tech, parsed.Skill);
            Assert.Equal(5, parsed.Target);
            Assert.Equal("Full Stop", SkillCheck.BandText(option.Details, 3));
            Assert.Equal("Keep Flying", SkillCheck.BandText(option.Details, 5));
        }

        private static void AssertNestedFail(
            NavCatalog catalog,
            string cardId,
            int optionIndex,
            int failTotal,
            bool evadeOnNestedSuccess)
        {
            var option = catalog.Get(cardId).Options[optionIndex];
            Assert.NotNull(option.SkillCheck);
            Assert.Equal(Skill.Talk, option.SkillCheck!.Skill);
            var fail = NavBand.Pick(option.Bands, failTotal);
            Assert.NotNull(fail);
            Assert.True(SkillCheck.IsNestedSkillTree(fail!.Text), cardId);
            Assert.StartsWith("[Fight 8", fail.Text);
            var nested = SkillCheck.UnwrapNestedSkillTree(fail.Text);
            Assert.True(SkillCheck.TryParse(nested, out var fight));
            Assert.Equal(Skill.Fight, fight.Skill);
            Assert.Equal(8, fight.Target);
            var nestedSuccess = SkillCheck.BandText(nested, 8);
            if (evadeOnNestedSuccess)
                Assert.Equal("Evade", nestedSuccess);
            else
                Assert.Equal("Full Stop", nestedSuccess);
            var success = NavBand.Pick(option.Bands, option.SkillCheck.Target);
            Assert.NotNull(success);
            Assert.Contains("Keep Flying", success!.Text);
        }

        private static List<(int Min, int? Max, string Text)> EnumeratePrintedBands(string details)
        {
            var starts = new List<(int Index, int Length, int Min, int? Max)>();
            foreach (Match match in BandStarter.Matches(details))
            {
                if (BracketDepthAt(details, match.Index) != 0)
                    continue;
                var min = int.Parse(match.Groups[1].Value);
                int? max = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : null;
                starts.Add((match.Index, match.Length, min, max));
            }

            var bands = new List<(int Min, int? Max, string Text)>();
            for (var i = 0; i < starts.Count; i++)
            {
                var start = starts[i];
                var contentStart = start.Index + start.Length;
                while (contentStart < details.Length
                       && (details[contentStart] == ' '
                           || details[contentStart] == '\t'
                           || details[contentStart] == ':'
                           || details[contentStart] == ';'
                           || details[contentStart] == ','))
                    contentStart++;
                var contentEnd = i + 1 < starts.Count ? starts[i + 1].Index : details.Length;
                var text = details.Substring(contentStart, contentEnd - contentStart).Trim().TrimEnd('.');
                bands.Add((start.Min, start.Max, text));
            }

            return bands;
        }

        private static int BracketDepthAt(string text, int index)
        {
            var depth = 0;
            for (var i = 0; i < index && i < text.Length; i++)
            {
                if (text[i] == '[')
                    depth++;
                else if (text[i] == ']' && depth > 0)
                    depth--;
            }

            return depth;
        }

        private static string NormalizeBandText(string? text)
        {
            var value = (text ?? "").Trim();
            value = Regex.Replace(value, @"^\d+\s*(?:-\s*\d+|\+)\s*", "");
            value = Regex.Replace(value, @"\s+", " ");
            return value.Trim().TrimEnd('.');
        }
    }
}
