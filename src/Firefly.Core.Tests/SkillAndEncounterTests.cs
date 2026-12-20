using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    public class SkillAndEncounterTests
    {
        private const string Pelorum = "alliance-lux-r1-02";

        [Fact]
        public void Tech_8_keep_flying_on_success()
        {
            Assert.True(SkillCheck.TryParse("Tech 8 Breakdown; 1-7 Full Stop. 8+ Keep Flying.", out var check));
            Assert.Equal(Skill.Tech, check.Skill);
            Assert.Equal(8, check.Target);

            var player = new PlayerState("p1", "Mal", Pelorum) { TechBonus = 3 };
            var result = check.Resolve(player, ScriptedRng.FromDieFaces(5));
            Assert.Equal(5, result.Roll.Sum);
            Assert.Equal(3, result.SkillPoints);
            Assert.Equal(8, result.Total);
            Assert.True(result.Success);
            Assert.Equal(FlightOutcome.KeepFlying, SkillCheck.OutcomeFor("Tech 8 Breakdown; 1-7 Full Stop. 8+ Keep Flying.", true));
            Assert.Equal(FlightOutcome.FullStop, SkillCheck.OutcomeFor("Tech 8 Breakdown; 1-7 Full Stop. 8+ Keep Flying.", false));
        }

        [Fact]
        public void BandText_selects_printed_skill_result_by_total()
        {
            const string ghost = "Fight 7 Salvage Op; 1-6 Kill 2 Crew. Full Stop. 7+ Take $1000. Full Stop.";
            Assert.Equal("Kill 2 Crew. Full Stop", SkillCheck.BandText(ghost, 6));
            Assert.Equal("Take $1000. Full Stop", SkillCheck.BandText(ghost, 7));
            Assert.Equal("Lose 2 Fuel. Full Stop", SkillCheck.BandText(
                "Tech 5 Breakdown; 1-4 Lose 2 Fuel. Full Stop. 5+ Keep Flying.", 3));
            Assert.Equal("Keep Flying", SkillCheck.BandText(
                "Tech 5 Breakdown; 1-4 Lose 2 Fuel. Full Stop. 5+ Keep Flying.", 5));
        }

        [Fact]
        public void BandText_keeps_Nested_Skill_Tree_brackets_opaque()
        {
            // Director's Cut Kalidasa Nested Skill Tests — outer fail band is the whole [Fight …].
            const string talk =
                "Talk 8  1-7 [Fight 8  1-7 Kill 1 Crew. Warrant Issued. Full Stop.  8+ Evade.] 8+ Keep Flying.";
            var fail = SkillCheck.BandText(talk, 5);
            Assert.NotNull(fail);
            Assert.StartsWith("[Fight 8", fail);
            Assert.True(SkillCheck.IsNestedSkillTree(fail));
            Assert.Equal("Keep Flying", SkillCheck.BandText(talk, 8));

            var nested = SkillCheck.UnwrapNestedSkillTree(fail);
            Assert.Equal("Kill 1 Crew. Warrant Issued. Full Stop", SkillCheck.BandText(nested, 3));
            Assert.Equal("Evade", SkillCheck.BandText(nested, 8));
        }

        [Fact]
        public void Zero_skill_dice_cannot_meet_a_target()
        {
            var check = new SkillCheck(Skill.Talk, 6);
            var player = new PlayerState("p1", "Mal", Pelorum);
            var result = check.Resolve(player, ScriptedRng.FromDieFaces());
            Assert.Equal(1, result.Roll.Sum);
            Assert.Equal(0, result.SkillPoints);
            Assert.Equal(1, result.Total);
            Assert.False(result.Success);
        }

        [Fact]
        public void Conditional_nav_option_keep_flying_when_test_succeeds()
        {
            var (game, resolver, player) = GameWithQueuedDraws();
            player.TechBonus = 2;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_ifn-the-coil-busts-were-driftin"));
            resolver.DrawNext(game);

            Assert.True(NavSkillTestResolve.TryResolve(resolver, game, 0, out var resolution, out _, ScriptedRng.FromDieFaces(6, 6)));
            Assert.NotNull(resolution!.SkillCheck);
            Assert.True(resolution.SkillCheck!.Success);
            Assert.Equal(FlightOutcome.KeepFlying, resolution.Outcome);
            Assert.False(resolution.Stopped);
        }

        [Fact]
        public void Conditional_nav_option_full_stop_when_test_fails()
        {
            var (game, resolver, player) = GameWithQueuedDraws();
            player.TechBonus = 1;
            player.SectorId = "rim-blue-sun-r3-01";
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_ifn-the-coil-busts-were-driftin"));
            resolver.DrawNext(game);

            Assert.True(NavSkillTestResolve.TryResolve(resolver, game, 0, out var resolution, out _, ScriptedRng.FromDieFaces(1)));
            Assert.False(resolution!.SkillCheck!.Success);
            Assert.Equal(FlightOutcome.FullStop, resolution.Outcome);
            Assert.True(resolution.Stopped);
            Assert.Equal(Pelorum, player.SectorId);
        }

        [Fact]
        public void Cruiser_boarding_collects_fines_seizes_cargo_and_rolls_wanted()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var catalog = CrewCatalog.LoadDefault();
            var player = new PlayerState("p1", "Mal", Pelorum, cash: 2500)
            {
                Warrants = 2,
                Contraband = 3,
                Fugitives = 1
            };
            Assert.True(player.Roster.TryHire(catalog.Get("crew_jayne"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_zoe"), out _));
            var game = new GameState(map, new[] { player }, new MapTokens());
            game.PendingEncounter = TokenKind.AllianceCruiser;
            game.PendingEncounterSectorId = Pelorum;

            Assert.True(CruiserBoarding.TryResolve(game, ScriptedRng.FromDieFaces(1, 4), out var result, out _));
            Assert.Equal(2000, result!.FineAssessed);
            Assert.Equal(2000, result.FinePaid);
            Assert.Equal(500, player.Cash);
            Assert.Equal(0, player.Warrants);
            Assert.Equal(0, player.Contraband);
            Assert.Equal(0, player.Fugitives);
            Assert.Equal(1, result.WantedRemoved);
            Assert.Equal(1, player.WantedCrew);
            Assert.Null(game.PendingEncounter);
            Assert.Equal(Pelorum, game.Tokens.AllianceCruiserSectorId);
        }

        [Fact]
        public void Cruiser_fine_cannot_exceed_cash()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", Pelorum, cash: 400) { Warrants = 1 };
            var game = new GameState(map, new[] { player });
            game.PendingEncounter = TokenKind.AllianceCruiser;
            game.PendingEncounterSectorId = Pelorum;

            Assert.True(CruiserBoarding.TryResolve(game, ScriptedRng.FromDieFaces(), out var result, out _));
            Assert.Equal(1000, result!.FineAssessed);
            Assert.Equal(400, result.FinePaid);
            Assert.Equal(0, player.Cash);
            Assert.Equal(0, player.Warrants);
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) GameWithQueuedDraws()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", Pelorum);
            var game = new GameState(map, new[] { player }, decks: decks);
            game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
            return (game, new NavResolver(), player);
        }
    }
}
