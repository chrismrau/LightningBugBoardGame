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
    /// GF9 / Director's Cut Full Burn: adjacent hop → Nav → remaining −1;
    /// Fuel at initiate; early stop without full allotment.
    /// </summary>
    public class FullBurnHopTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";
        private const string WhiteSun = "alliance-white-sun-r3-02";

        private static (GameState Game, FlyAction Fly, PlayerState Player) NewGame(
            int fuel = 3,
            int driveRange = 5,
            bool requiresFuel = true)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState(
                "p1",
                "Mal",
                Persephone,
                fuel: fuel,
                fullBurnRequiresFuel: requiresFuel)
            {
                DriveRange = driveRange
            };
            var game = new GameState(map, new[] { player });
            var fly = new FlyAction(new MovementEngine(map));
            return (game, fly, player);
        }

        [Fact]
        public void Start_spends_one_fuel_sets_remaining_and_offers_hop_choice()
        {
            var (game, fly, player) = NewGame(driveRange: 4);
            Assert.True(fly.TryStartFullBurn(game, "p1", out var error), error);
            Assert.Equal(2, player.Fuel);
            Assert.Equal(4, game.FullBurnRangeRemaining);
            Assert.Equal(0, game.FullBurnHopsEnteredThisAction);
            Assert.Equal(TurnAction.Fly, game.LastAction);
            Assert.Equal(Persephone, player.SectorId);
            Assert.NotNull(game.PendingChoice);
            Assert.Equal(PendingChoiceKinds.SectorDestination, game.PendingChoice!.Kind);
            Assert.Equal(SectorDestinationContexts.FullBurnHop, game.PendingChoice.ContextId);
            Assert.Contains(Pelorum, game.PendingChoice.Options!);
        }

        [Fact]
        public void Hop_enters_adjacent_decrements_range_and_queues_Nav()
        {
            var (game, fly, player) = NewGame(driveRange: 5);
            Assert.True(fly.TryStartFullBurn(game, "p1", out _), "start");
            Assert.True(
                fly.TryFullBurnHop(game, "p1", Pelorum, out var result, out var error),
                error);
            Assert.Equal(Pelorum, player.SectorId);
            Assert.Equal(4, game.FullBurnRangeRemaining);
            Assert.Equal(1, game.FullBurnHopsEnteredThisAction);
            Assert.Single(game.PendingNavDraws);
            Assert.Equal(Pelorum, game.PendingNavDraws[0].SectorId);
            Assert.False(result!.StoppedForEncounter);
            // Nav pending blocks the next-hop PendingChoice until resolved.
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void Fuel_spent_only_at_start_not_per_hop()
        {
            var (game, fly, player) = NewGame(fuel: 2, driveRange: 3);
            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out var error), error);
            Assert.Equal(1, player.Fuel);
            // Clear Nav queue to allow second hop without resolving cards.
            game.PendingNavDraws.Clear();
            Assert.True(fly.TryFullBurnHop(game, "p1", WhiteSun, out _, out error), error);
            Assert.Equal(1, player.Fuel);
            Assert.Equal(1, game.FullBurnRangeRemaining);
            Assert.Equal(2, game.FullBurnHopsEnteredThisAction);
        }

        [Fact]
        public void Early_stop_clears_remaining_without_more_hops()
        {
            var (game, fly, player) = NewGame(driveRange: 5);
            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out _), "hop");
            game.PendingNavDraws.Clear();
            Assert.True(FlyAction.TryOfferFullBurnHopChoice(game, out _), "offer");
            Assert.NotNull(game.PendingChoice);
            Assert.Equal(4, game.FullBurnRangeRemaining);

            Assert.True(fly.TryStopFullBurn(game, "p1", out var error), error);
            Assert.Equal(0, game.FullBurnRangeRemaining);
            Assert.Null(game.PendingChoice);
            Assert.Equal(Pelorum, player.SectorId);
        }

        [Fact]
        public void Early_stop_rejects_before_first_hop()
        {
            var (game, fly, _) = NewGame(driveRange: 3);
            Assert.True(fly.TryStartFullBurn(game, "p1", out _), "start");
            Assert.False(fly.TryStopFullBurn(game, "p1", out var error));
            Assert.Contains("at least one Sector", error);
            Assert.Equal(3, game.FullBurnRangeRemaining);
        }

        [Fact]
        public void Multi_hop_picks_are_player_chosen_not_auto_path()
        {
            var (game, fly, player) = NewGame(driveRange: 5);
            // First hop to Pelorum (adjacent).
            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out _), "hop1");
            game.PendingNavDraws.Clear();
            // Second hop back toward Persephone — legal adjacent, not a shortest auto-path.
            Assert.True(fly.TryFullBurnHop(game, "p1", Persephone, out _, out var error), error);
            Assert.Equal(Persephone, player.SectorId);
            Assert.Equal(3, game.FullBurnRangeRemaining);
        }

        [Fact]
        public void KeepFlying_Nav_offers_next_hop_PendingChoice()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(42));
            decks.Alliance.PlaceOnTop(decks.Catalog.Get("nav_the-big-black"));

            var player = new PlayerState("p1", "Mal", Persephone, fuel: 3)
            {
                DriveRange = 5
            };
            var game = new GameState(map, new[] { player }, decks: decks);
            var fly = new FlyAction(new MovementEngine(map));
            var nav = new NavResolver();

            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out var hopErr), hopErr);
            Assert.Single(game.PendingNavDraws);
            nav.DrawNext(game);
            Assert.True(NavSkillTestResolve.TryResolve(nav, game, 0, out var resolution, out var resolveErr), resolveErr);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(4, game.FullBurnRangeRemaining);
            Assert.NotNull(game.PendingChoice);
            Assert.Equal(SectorDestinationContexts.FullBurnHop, game.PendingChoice!.ContextId);
        }

        [Fact]
        public void FullStop_Nav_clears_remaining_range()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(1));
            decks.Alliance.PlaceOnTop(decks.Catalog.Get("nav_alliance-cruiser"));

            var player = new PlayerState("p1", "Mal", Persephone, fuel: 3)
            {
                DriveRange = 5
            };
            var game = new GameState(map, new[] { player }, decks: decks);
            var fly = new FlyAction(new MovementEngine(map));
            var nav = new NavResolver();

            Assert.True(fly.TryFullBurnHop(game, "p1", Pelorum, out _, out _), "hop");
            nav.DrawNext(game);
            Assert.True(NavSkillTestResolve.TryResolve(nav, game, 0, out var resolution, out var err), err);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.Equal(0, game.FullBurnRangeRemaining);
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void Batch_TryFullBurn_still_spends_one_fuel_and_queues_navs()
        {
            var (game, fly, player) = NewGame();
            Assert.True(fly.TryFullBurnTo(game, "p1", Pelorum, out var result, out var error), error);
            Assert.Equal(2, player.Fuel);
            Assert.Equal(Pelorum, player.SectorId);
            Assert.Single(game.PendingNavDraws);
            Assert.Equal(0, game.FullBurnRangeRemaining);
            Assert.Equal(1, result!.Plan.NavCardsToDraw);
        }
    }
}
