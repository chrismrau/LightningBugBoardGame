using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Firefly.Core.Cards
{
    public sealed class NavCatalog
    {
        private readonly Dictionary<string, NavCard> _byId;

        public IReadOnlyDictionary<string, NavCard> Cards => _byId;

        public NavCatalog(IEnumerable<NavCard> cards)
        {
            _byId = cards.ToDictionary(c => c.Id, StringComparer.Ordinal);
        }

        public NavCard Get(string id) => _byId[id];

        public static NavCatalog LoadFromFile(string path)
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var file = JsonSerializer.Deserialize<NavFile>(File.ReadAllText(path), options)
                ?? throw new InvalidDataException("NavCards.json did not deserialize.");

            var cards = new List<NavCard>();
            foreach (var dto in file.NavCards ?? new List<NavCardDto>())
            {
                var opts = new List<NavOption>();
                foreach (var option in dto.Options ?? new List<NavOptionDto>())
                    opts.Add(ParseOption(option));
                cards.Add(new NavCard(dto.Id, dto.Name, dto.Type ?? "", dto.IsReshuffle, opts));
            }

            return new NavCatalog(cards);
        }

        /// <summary>
        /// Builds regional Nav decks from expansion copy counts.
        /// Defaults keep the combined 60/60/60 decks used by existing kernel tests.
        /// Game setup passes the expansions actually in play.
        /// Director's Cut p.4: core is two 40-card decks. p.43: Kalidasa adds 20 Alliance
        /// and 20 Border cards. p.6: Blue Sun 30 Rim cards, Kalidasa 31 Rim cards;
        /// p.43: both expansions combine Rim to 60 and keep one Reaver Cutter.
        /// </summary>
        public static NavDecks BuildDecks(
            string navCardsPath,
            IRng? rng = null,
            bool useBlueSun = true,
            bool useKalidasa = true)
        {
            var catalog = LoadFromFile(navCardsPath);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var file = JsonSerializer.Deserialize<NavFile>(File.ReadAllText(navCardsPath), options)
                ?? throw new InvalidDataException("NavCards.json did not deserialize.");

            var alliance = new List<NavCard>();
            var border = new List<NavCard>();
            var rim = new List<NavCard>();

            foreach (var dto in file.NavCards ?? new List<NavCardDto>())
            {
                var card = catalog.Get(dto.Id);
                var counts = dto.Counts ?? new NavCountsDto();
                RegionalCopies(dto.Id, counts, useBlueSun, useKalidasa, out var a, out var b, out var r);
                AddCopies(alliance, card, a);
                AddCopies(border, card, b);
                AddCopies(rim, card, r);
            }

            rng ??= new SystemRng();
            return new NavDecks(
                new NavDeck(alliance, rng),
                new NavDeck(border, rng),
                new NavDeck(rim, rng),
                catalog);
        }

        private static NavOption ParseOption(NavOptionDto option)
        {
            var details = option.Details ?? "";
            return new NavOption(
                option.Name,
                details,
                NavCard.ParseOutcome(details),
                ParseSkillCheck(option.SkillCheck),
                ParseBands(option.Bands),
                ParseEffects(option.Effects));
        }

        private static MisbehaveSkillCheckSpec? ParseSkillCheck(SkillCheckDto? dto)
        {
            if (dto == null)
                return null;
            if (string.IsNullOrWhiteSpace(dto.Skill))
                throw new InvalidDataException("Nav option skillCheck.skill is required.");
            var label = dto.Skill.Trim();
            Skill skill;
            if (label.Equals("Negotiate", StringComparison.OrdinalIgnoreCase))
                skill = Skill.Talk;
            else if (!Enum.TryParse(label, true, out skill))
                throw new InvalidDataException($"Unknown Nav skillCheck.skill '{dto.Skill}'.");
            var bribes = dto.Bribes == true && skill == Skill.Talk;
            return new MisbehaveSkillCheckSpec(skill, dto.Target, dto.Kosherized == true, bribes);
        }

        private static List<NavBand>? ParseBands(List<BandDto>? dtos)
        {
            if (dtos == null || dtos.Count == 0)
                return null;
            var bands = new List<NavBand>(dtos.Count);
            foreach (var dto in dtos)
            {
                int min;
                int? max;
                if (dto.Min != null)
                {
                    min = dto.Min.Value;
                    max = dto.Max;
                }
                else if (!string.IsNullOrWhiteSpace(dto.Range))
                {
                    ParseRange(dto.Range!, out min, out max);
                }
                else
                    throw new InvalidDataException("Nav band requires min or range.");
                bands.Add(new NavBand(min, max, dto.Text, ParseEffects(dto.Effects)));
            }
            return bands;
        }

        private static void ParseRange(string range, out int min, out int? max)
        {
            range = range.Trim();
            var plus = range.IndexOf('+');
            if (plus >= 0)
            {
                min = int.Parse(range.Substring(0, plus).Trim());
                max = null;
                return;
            }
            var dash = range.IndexOf('-');
            if (dash < 0)
                throw new InvalidDataException($"Invalid Nav band range '{range}'.");
            min = int.Parse(range.Substring(0, dash).Trim());
            max = int.Parse(range.Substring(dash + 1).Trim());
        }

        private static List<NavEffect>? ParseEffects(List<EffectDto>? dtos)
        {
            if (dtos == null || dtos.Count == 0)
                return null;
            var effects = new List<NavEffect>(dtos.Count);
            foreach (var dto in dtos)
            {
                if (string.IsNullOrWhiteSpace(dto.Type))
                    throw new InvalidDataException("Nav effect.type is required.");
                var count = dto.Count ?? dto.Amount ?? 0;
                if (CardEffectParsing.TryParseType(dto.Type, out var type))
                {
                    if (type == CardEffectType.LoadUpTo)
                    {
                        if (!CardEffectParsing.TryParseLoadKind(dto.Kind, out var kind))
                            throw new InvalidDataException(
                                "loadUpTo requires kind (Cargo / Contraband / Parts / Fuel).");
                        effects.Add(NavEffect.Of(
                            new CardEffect(CardEffectType.LoadUpTo, count > 0 ? count : 1, kind)));
                        continue;
                    }
                    if (dto.UpTo == true
                        && CardEffectParsing.TryLoadKindFromExactType(type, out var promotedKind))
                    {
                        effects.Add(NavEffect.Of(
                            new CardEffect(
                                CardEffectType.LoadUpTo, count > 0 ? count : 1, promotedKind)));
                        continue;
                    }
                    effects.Add(NavEffect.Of(type, count));
                    continue;
                }
                if (!TryParseLocalEffectType(dto.Type, out var local))
                    throw new InvalidDataException($"Unknown Nav effect.type '{dto.Type}'.");
                if (count <= 0)
                    throw new InvalidDataException($"{dto.Type} requires count/amount > 0.");
                effects.Add(NavEffect.Of(local, count));
            }
            return effects;
        }

        private static bool TryParseLocalEffectType(string raw, out NavLocalEffectType type)
        {
            var key = CardEffectParsing.Normalize(raw);
            foreach (NavLocalEffectType candidate in Enum.GetValues(typeof(NavLocalEffectType)))
            {
                if (candidate.ToString().Equals(key, StringComparison.OrdinalIgnoreCase))
                {
                    type = candidate;
                    return true;
                }
            }
            type = default;
            return false;
        }

        private static void AddCopies(List<NavCard> pile, NavCard card, int count)
        {
            for (var i = 0; i < count; i++)
                pile.Add(card);
        }

        /// <summary>
        /// Regional copies for the expansions in play. Combined alliance/border/rim
        /// counts in JSON are the both-expansions totals; mixed cards are split using
        /// those totals plus the per-expansion copy counts.
        /// </summary>
        internal static void RegionalCopies(
            string id,
            int core,
            int blueSun,
            int kalidasa,
            int alliance,
            int border,
            int rim,
            bool useBlueSun,
            bool useKalidasa,
            out int allianceCopies,
            out int borderCopies,
            out int rimCopies)
        {
            allianceCopies = 0;
            borderCopies = 0;
            rimCopies = 0;

            // Mixed cards appear in more than one expansion; JSON dest counts are
            // the both-on totals, so reconstruct the printed splits.
            if (id == "nav_cruiser-patrol")
            {
                allianceCopies = core + (useKalidasa ? kalidasa : 0);
                return;
            }

            if (id == "nav_reaver-cutter")
            {
                // Core Border reshuffle stays. Rim gets one Cutter when either Rim
                // expansion is on; both-on still keeps a single reshuffle (DC p.43).
                borderCopies = core;
                rimCopies = (useBlueSun || useKalidasa) ? 1 : 0;
                return;
            }

            if (id == "nav_reavers-on-the-hunt")
            {
                // Combined: border 7 = core 5 + Kalidasa 2; rim 8 = Kalidasa 2 + Blue Sun 6.
                borderCopies = core + (useKalidasa ? 2 : 0);
                rimCopies = (useKalidasa ? 2 : 0) + (useBlueSun ? blueSun : 0);
                return;
            }

            if (id == "nav_the-big-black")
            {
                // Combined: alliance 27 = core 25 + Kalidasa 2; border 21 = core 18 + Kalidasa 3;
                // rim 20 = Kalidasa 10 + Blue Sun 10.
                allianceCopies = 25 + (useKalidasa ? 2 : 0);
                borderCopies = 18 + (useKalidasa ? 3 : 0);
                rimCopies = (useKalidasa ? 10 : 0) + (useBlueSun ? 10 : 0);
                return;
            }

            var sources = (core > 0 ? 1 : 0) + (blueSun > 0 ? 1 : 0) + (kalidasa > 0 ? 1 : 0);
            if (sources > 1)
            {
                throw new InvalidDataException(
                    $"Nav card '{id}' has mixed expansion copies without a regional split.");
            }

            var include = (core > 0)
                || (useBlueSun && blueSun > 0)
                || (useKalidasa && kalidasa > 0);
            if (!include)
                return;

            allianceCopies = alliance;
            borderCopies = border;
            rimCopies = rim;
        }

        private static void RegionalCopies(
            string id,
            NavCountsDto counts,
            bool useBlueSun,
            bool useKalidasa,
            out int allianceCopies,
            out int borderCopies,
            out int rimCopies) =>
            RegionalCopies(
                id,
                counts.Core,
                counts.BlueSun,
                counts.Kalidasa,
                counts.Alliance,
                counts.Border,
                counts.Rim,
                useBlueSun,
                useKalidasa,
                out allianceCopies,
                out borderCopies,
                out rimCopies);

        private sealed class NavFile
        {
            public List<NavCardDto>? NavCards { get; set; }
        }

        private sealed class NavCardDto
        {
            public string Id { get; set; } = "";
            public string Name { get; set; } = "";
            public string? Type { get; set; }
            public bool IsReshuffle { get; set; }
            public List<NavOptionDto>? Options { get; set; }
            public NavCountsDto? Counts { get; set; }
        }

        private sealed class NavOptionDto
        {
            public string? Name { get; set; }
            public string? Details { get; set; }
            public SkillCheckDto? SkillCheck { get; set; }
            public List<BandDto>? Bands { get; set; }
            public List<EffectDto>? Effects { get; set; }
        }

        private sealed class SkillCheckDto
        {
            public string Skill { get; set; } = "";
            public int Target { get; set; }
            public bool? Kosherized { get; set; }
            public bool? Bribes { get; set; }
        }

        private sealed class BandDto
        {
            public int? Min { get; set; }
            public int? Max { get; set; }
            public string? Range { get; set; }
            public string? Text { get; set; }
            public List<EffectDto>? Effects { get; set; }
        }

        private sealed class EffectDto
        {
            public string Type { get; set; } = "";
            public int? Count { get; set; }
            public int? Amount { get; set; }
            public bool? UpTo { get; set; }
            public string? Kind { get; set; }
        }

        private sealed class NavCountsDto
        {
            public int Core { get; set; }
            public int BlueSun { get; set; }
            public int Kalidasa { get; set; }
            public int Alliance { get; set; }
            public int Border { get; set; }
            public int Rim { get; set; }
        }
    }
}
