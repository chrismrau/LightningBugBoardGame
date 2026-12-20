using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// After a Nav Skill Test, show the roll and wait for the player to confirm the printed
    /// result before applying it (including Full Burn hops).
    /// GF9 p.6 / Director's Cut p.14: "Compare your total to the results of the Skill Test."
    /// GF9 p.7: "Every option results in either Keep Flying, Full Stop or Evade."
    /// </summary>
    public class NavSkillResultConfirmTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";

        [Fact]
        public void FullBurn_hop_skill_shows_roll_and_waits_for_FullStop_confirm()
        {
            var (game, fly, resolver, player) = HopGame();
            player.TechBonus = 1;
            player.Fuel = 4;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_minor-technical-difficulty"));

            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out var hopErr), hopErr);
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(
                game, 0, out _, out var error, ScriptedRng.FromDieFaces(1)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.Contains(NavSkillResultOptions.FullStop, game.PendingChoice.Options!);
            Assert.Contains("failed", error, System.StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Full Stop", error);
            Assert.NotNull(resolver.LastSkillCheck);
            Assert.Equal(new[] { 1 }, resolver.LastSkillCheck!.Roll.Faces);
            Assert.Equal(1, resolver.LastSkillCheck.Total);
            Assert.False(string.IsNullOrWhiteSpace(resolver.LastSkillBandText));
            Assert.NotNull(resolver.FaceUp);
            Assert.Equal(3, player.Fuel); // Full Burn initiate spent 1 Fuel
            Assert.Equal(4, game.FullBurnRangeRemaining);

            Assert.True(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.FullStop },
                out var resolution,
                out var resumeError), resumeError);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.Equal(0, game.FullBurnRangeRemaining);
            Assert.Null(resolver.FaceUp);
            Assert.Null(resolver.LastSkillCheck);
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void FullBurn_hop_skill_success_confirm_KeepFlying_offers_next_hop()
        {
            var (game, fly, resolver, player) = HopGame();
            player.TechBonus = 5;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_minor-technical-difficulty"));

            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out var hopErr), hopErr);
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(
                game, 0, out _, out _, ScriptedRng.FromDieFaces(5, 5, 5, 5, 5)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.Contains(NavSkillResultOptions.KeepFlying, game.PendingChoice.Options!);
            Assert.NotNull(resolver.LastSkillCheck);
            Assert.True(resolver.LastSkillCheck!.Success);
            Assert.NotEqual(SectorDestinationContexts.FullBurnHop, game.PendingChoice.ContextId);

            Assert.True(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.KeepFlying },
                out var resolution,
                out var resumeError), resumeError);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(SectorDestinationContexts.FullBurnHop, game.PendingChoice!.ContextId);
            Assert.Null(resolver.LastSkillCheck);
        }

        [Fact]
        public void Failed_Punctured_Fuel_Lines_does_not_lose_fuel_until_confirm()
        {
            var (game, resolver, player) = QueuedAlliance();
            player.TechBonus = 1;
            player.Fuel = 4;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_punctured-fuel-lines"));
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(
                game, 0, out _, out var error, ScriptedRng.FromDieFaces(2)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.Contains("Lose 2 Fuel", error);
            Assert.Equal(4, player.Fuel);
            Assert.NotNull(resolver.LastSkillCheck);

            Assert.True(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = game.PendingChoice.Options![0] },
                out var resolution,
                out var resumeError), resumeError);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.Equal(2, resolution.FuelLost);
            Assert.Equal(2, player.Fuel);
            Assert.Null(resolver.LastSkillCheck);
        }

        [Fact]
        public void Bribe_then_roll_still_waits_for_result_confirm()
        {
            var (game, fly, resolver, player) = HopGame();
            player.Cash = 400;
            player.TalkBonus = 1;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_badgers-boys"));

            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out var hopErr), hopErr);
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(
                game, 1, out _, out var bribeError, ScriptedRng.FromDieFaces(6)));
            Assert.Contains("Bribes", bribeError);
            Assert.Equal(PendingChoiceKinds.BribeAmount, game.PendingChoice!.Kind);
            Assert.Null(resolver.LastSkillCheck);

            Assert.False(resolver.TryResumeBribeAmount(
                game,
                new ChoiceSubmission { Amount = 400 },
                out _,
                out var rollError,
                ScriptedRng.FromDieFaces(6)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.NotNull(resolver.LastSkillCheck);
            Assert.Equal(400, resolver.LastSkillCheck!.BribeDollarsPaid);
            Assert.Contains("Keep Flying", rollError);

            Assert.True(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.KeepFlying },
                out var resolution,
                out var resumeError), resumeError);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(0, player.Cash);
        }

        [Fact]
        public void Kaylee_reroll_keep_then_confirms_result()
        {
            var (game, resolver, player) = QueuedAlliance();
            var crew = CrewCatalog.LoadDefault();
            Assert.True(player.Roster.TryHire(crew.Get("crew_kaylee"), out _));
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_minor-technical-difficulty"));
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(
                game, 0, out _, out _, ScriptedRng.FromDieFaces(1, 1, 1)));
            Assert.Equal(PendingChoiceKinds.SkillReroll, game.PendingChoice!.Kind);
            Assert.NotNull(resolver.LastSkillCheck);

            Assert.False(resolver.TryResumeSkillReroll(
                game,
                new ChoiceSubmission { SelectedOptionId = SkillRerollOptions.Keep },
                out _,
                out _,
                ScriptedRng.FromDieFaces(6, 6, 6)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.Equal(new[] { 1, 1, 1 }, resolver.LastSkillCheck!.Roll.Faces);
            Assert.NotNull(resolver.FaceUp);

            Assert.True(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.FullStop },
                out var resolution,
                out var error), error);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.Null(resolver.LastSkillCheck);
        }

        [Fact]
        public void Nested_Fight_waits_for_outer_confirm_then_nested_confirm_then_Evade()
        {
            var (game, resolver, player) = QueuedAlliance(draws: 2);
            player.TalkBonus = 1;
            player.FightBonus = 8;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_alliance-interrogation"));
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(
                game, 1, out _, out var outerError, ScriptedRng.FromDieFaces(1, 6)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.Contains(NavSkillResultOptions.NestedSkillTest, game.PendingChoice.Options!);
            Assert.Equal(Skill.Talk, resolver.LastSkillCheck!.Check.Skill);
            Assert.Contains("Fight 8", outerError);

            Assert.False(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.NestedSkillTest },
                out _,
                out var nestedError,
                ScriptedRng.FromDieFaces(1, 6)));
            Assert.Equal(PendingChoiceKinds.NavSkillResult, game.PendingChoice!.Kind);
            Assert.Contains(NavSkillResultOptions.Evade, game.PendingChoice.Options!);
            Assert.Equal(Skill.Fight, resolver.LastSkillCheck!.Check.Skill);
            Assert.Contains("Evade", nestedError);

            Assert.False(resolver.TryResumeSkillResult(
                game,
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.Evade },
                out _,
                out var evadeError,
                ScriptedRng.FromDieFaces(1, 6)));
            Assert.Contains("Evade", evadeError);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice!.ContextId);
            Assert.NotNull(resolver.LastSkillCheck);

            Assert.True(resolver.TryResumeSectorDestination(
                game,
                new ChoiceSubmission { Value = Persephone },
                out var resolution,
                out var resumeError), resumeError);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.Equal(Persephone, player.SectorId);
            Assert.Null(resolver.LastSkillCheck);
        }

        private static (GameState Game, FlyAction Fly, NavResolver Resolver, PlayerState Player) HopGame()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(42));
            var player = new PlayerState("p1", "Mal", Persephone, fuel: 4)
            {
                DriveRange = 5
            };
            var game = new GameState(map, new[] { player }, decks: decks);
            return (game, new FlyAction(new MovementEngine(map)), new NavResolver(), player);
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) QueuedAlliance(int draws = 1)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", Pelorum);
            var game = new GameState(map, new[] { player }, decks: decks);
            for (var i = 0; i < draws; i++)
                game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
            return (game, new NavResolver(), player);
        }
    }
}
