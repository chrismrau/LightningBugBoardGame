using Firefly.Core.Abilities;
using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Director's Cut p.14 / GF9 p.5: "To make a Skill Test, roll a die and add all your
    /// available Skill Points of the appropriate type to your roll."
    /// FAQ 4.1 p.2: Gear must be carried. FAQ 4.1 p.1: River Gifted before each test.
    /// </summary>
    public class SkillTestPrintedRulesTests
    {
        private const string Pelorum = "alliance-lux-r1-02";
        private const string Reprogrammer = "gear_kaylees-reprogrammer";

        [Fact]
        public void Named_crew_adds_skill_points_to_a_single_d6()
        {
            var player = new PlayerState("p1", "Mal", Pelorum);
            Assert.True(player.Roster.TryHire(CrewCatalog.LoadDefault().Get("crew_kaylee"), out _));
            var check = new SkillCheck(Skill.Tech, 5);
            var result = check.Resolve(player, ScriptedRng.FromDieFaces(3));
            Assert.Equal(new[] { 3 }, result.Roll.Faces);
            Assert.Equal(3, result.SkillPoints);
            Assert.Equal(6, result.Total);
            Assert.True(result.Success);
        }

        [Fact]
        public void Leader_skills_count_on_a_skill_test()
        {
            var player = new PlayerState("p1", "Mal", Pelorum);
            Assert.True(player.Roster.TryHire(LeaderCatalog.LoadDefault().Get("leader_malcolm"), out _));
            var talk = new SkillCheck(Skill.Talk, 5);
            var result = talk.Resolve(player, ScriptedRng.FromDieFaces(4));
            Assert.Equal(1, result.SkillPoints);
            Assert.Equal(5, result.Total);
            Assert.True(result.Success);

            var fight = new SkillCheck(Skill.Fight, 6);
            var fightResult = fight.Resolve(player, ScriptedRng.FromDieFaces(4));
            Assert.Equal(2, fightResult.SkillPoints);
            Assert.Equal(6, fightResult.Total);
        }

        [Fact]
        public void Disgruntled_crew_still_add_skill_points()
        {
            var player = new PlayerState("p1", "Mal", Pelorum);
            Assert.True(player.Roster.TryHire(CrewCatalog.LoadDefault().Get("crew_kaylee"), out _));
            player.Roster.Disgruntle(player.Roster.Find("crew_kaylee")!);
            var result = new SkillCheck(Skill.Tech, 5).Resolve(player, ScriptedRng.FromDieFaces(2));
            Assert.Equal(3, result.SkillPoints);
            Assert.Equal(5, result.Total);
        }

        [Fact]
        public void Bribes_are_roll_plus_skill_plus_bribes()
        {
            // Director's Cut p.14: "(Roll+Skill+Bribes)".
            var player = new PlayerState("p1", "Mal", Pelorum, cash: 500) { TalkBonus = 1 };
            var check = new SkillCheck(Skill.Talk, 6, bribesAllowed: true);
            var result = check.Resolve(
                player,
                ScriptedRng.FromDieFaces(3),
                new SkillCheckChoice { BribeDollars = 200 });
            Assert.Equal(3, result.Roll.Sum);
            Assert.Equal(1, result.SkillPoints);
            Assert.Equal(2, result.BribeBonus);
            Assert.Equal(6, result.Total);
            Assert.True(result.Success);
        }

        [Fact]
        public void Firefly_face_counts_as_six_and_adds_heroics_bonus_roll()
        {
            // Director's Cut p.14: Firefly counts as 6 and grants a Bonus Roll.
            var player = new PlayerState("p1", "Mal", Pelorum) { FightBonus = 2 };
            var result = new SkillCheck(Skill.Fight, 8).Resolve(
                player, ScriptedRng.FromDieFaces(6, 3));
            Assert.Equal(new[] { 6, 3 }, result.Roll.Faces);
            Assert.Equal(11, result.Total);
            Assert.True(result.Success);
        }

        [Fact]
        public void Bester_skips_heroics_bonus_on_tech_tests()
        {
            var player = new PlayerState("p1", "Mal", Pelorum);
            Assert.True(player.Roster.TryHire(CrewCatalog.LoadDefault().Get("crew_bester"), out _));
            var result = new SkillCheck(Skill.Tech, 5).Resolve(
                player, ScriptedRng.FromDieFaces(6, 4));
            Assert.Equal(new[] { 6 }, result.Roll.Faces);
            Assert.Equal(1, result.SkillPoints);
            Assert.Equal(7, result.Total);
        }

        [Fact]
        public void Kosherized_excludes_carried_gear_fight_skill()
        {
            var game = GameWithGear();
            var player = game.CurrentPlayer;
            Assert.True(player.Roster.TryHire(game.Crew!.Get("crew_jayne"), out _));
            player.Gear.Add("gear_pistol");
            Assert.True(GearCarriage.TryAssign(game, player, "gear_pistol", "crew_jayne", out var error), error);

            var kosher = new SkillCheck(Skill.Fight, 6, kosherized: true);
            var kosherResult = kosher.Resolve(player, ScriptedRng.FromDieFaces(4), game: game);
            Assert.Equal(2, kosherResult.SkillPoints);

            var open = new SkillCheck(Skill.Fight, 6);
            var openResult = open.Resolve(player, ScriptedRng.FromDieFaces(4), game: game);
            Assert.True(openResult.SkillPoints > kosherResult.SkillPoints);
        }

        [Fact]
        public void Nav_kaylee_tech_is_d6_plus_three()
        {
            var (game, resolver, player) = NavGame();
            Assert.True(player.Roster.TryHire(CrewCatalog.LoadDefault().Get("crew_kaylee"), out _));
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_minor-technical-difficulty"));
            resolver.DrawNext(game);

            Assert.True(NavSkillTestResolve.TryResolve(
                resolver, game, 0, out var resolution, out var error,
                ScriptedRng.FromDieFaces(2),
                new NavResolveChoice
                {
                    SkillCheck = new SkillCheckChoice { AcceptReroll = false }
                }), error);
            Assert.Equal(new[] { 2 }, resolution!.SkillCheck!.Roll.Faces);
            Assert.Equal(3, resolution.SkillCheck.SkillPoints);
            Assert.Equal(5, resolution.SkillCheck.Total);
            Assert.True(resolution.SkillCheck.Success);
            Assert.Equal(FlightOutcome.KeepFlying, resolution.Outcome);
        }

        [Fact]
        public void Nav_onboard_reprogrammer_does_not_add_tech_carried_does()
        {
            // FAQ 4.1 p.2 Punctured Fuel Lines + Kaylee's Reprogrammer.
            var (game, resolver, player) = NavGame();
            game.Gear = GearIndex.LoadDefault();
            game.Crew = CrewCatalog.LoadDefault();
            Assert.True(player.Roster.TryHire(game.Crew.Get("crew_kaylee"), out _));
            player.Gear.Add(Reprogrammer);
            GearCarriage.RefreshSkillBonuses(game, player);

            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_punctured-fuel-lines"));
            resolver.DrawNext(game);
            Assert.True(NavSkillTestResolve.TryResolve(
                resolver, game, 0, out var onboard, out var onboardError,
                ScriptedRng.FromDieFaces(1),
                new NavResolveChoice
                {
                    SkillCheck = new SkillCheckChoice { AcceptReroll = false }
                }), onboardError);
            Assert.Equal(3, onboard!.SkillCheck!.SkillPoints);
            Assert.Equal(4, onboard.SkillCheck.Total);
            Assert.False(onboard.SkillCheck.Success);

            var (game2, resolver2, player2) = NavGame();
            game2.Gear = GearIndex.LoadDefault();
            game2.Crew = CrewCatalog.LoadDefault();
            Assert.True(player2.Roster.TryHire(game2.Crew.Get("crew_kaylee"), out _));
            player2.Gear.Add(Reprogrammer);
            Assert.True(GearCarriage.TryAssign(
                game2, player2, Reprogrammer, "crew_kaylee", out var assignError), assignError);
            game2.Decks!.Alliance.PlaceOnTop(game2.Decks.Catalog.Get("nav_punctured-fuel-lines"));
            resolver2.DrawNext(game2);
            Assert.True(NavSkillTestResolve.TryResolve(
                resolver2, game2, 0, out var carried, out var carriedError,
                ScriptedRng.FromDieFaces(1),
                new NavResolveChoice
                {
                    SkillCheck = new SkillCheckChoice { AcceptReroll = false }
                }), carriedError);
            Assert.Equal(5, carried!.SkillCheck!.SkillPoints);
            Assert.Equal(6, carried.SkillCheck.Total);
            Assert.True(carried.SkillCheck.Success);
        }

        [Fact]
        public void Nav_gifted_rolls_before_the_tech_test()
        {
            var (game, resolver, player) = NavGame();
            game.Crew = CrewCatalog.LoadDefault();
            Assert.True(player.Roster.TryHire(game.Crew.Get("crew_river-tam"), out _));
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_minor-technical-difficulty"));
            resolver.DrawNext(game);

            // Gifted 4 → Tech 2, then Tech die 3 → total 5 Keep Flying.
            Assert.True(NavSkillTestResolve.TryResolve(
                resolver, game, 0, out var resolution, out var error,
                ScriptedRng.FromDieFaces(4, 3)), error);
            Assert.Equal(2, resolution!.SkillCheck!.SkillPoints);
            Assert.Equal(5, resolution.SkillCheck.Total);
            Assert.Equal(FlightOutcome.KeepFlying, resolution.Outcome);
        }

        [Fact]
        public void Job_only_stitch_does_not_apply_on_nav_context()
        {
            // FAQ 4.1 p.7: Stitch may not be used on a Nav Card's Skill Test.
            var player = new PlayerState("p1", "Mal", Pelorum);
            Assert.True(player.Roster.TryHire(CrewCatalog.LoadDefault().Get("crew_stitch"), out _));
            var active = new ActiveJob("job_test");
            player.ActiveJobs.Add(active);
            var check = new SkillCheck(Skill.Talk, 5);
            Assert.False(SkillCheck.NeedsSkillSwitchChoice(
                player, check, new SkillCheckChoice(), active, AbilityContext.Flying));
            Assert.True(SkillCheck.NeedsSkillSwitchChoice(
                player, check, new SkillCheckChoice(), active, AbilityContext.Misbehaving));
        }

        private static GameState GameWithGear()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", Pelorum);
            var game = new GameState(map, new[] { player });
            game.Crew = CrewCatalog.LoadDefault();
            game.Gear = GearIndex.LoadDefault();
            return game;
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) NavGame()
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
