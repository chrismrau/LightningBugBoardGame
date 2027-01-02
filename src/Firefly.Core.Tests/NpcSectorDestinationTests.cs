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
    /// NPC Alliance/Reaver SectorDestination Options for map-click + confirm (FF-36).
    /// FAQ 4.1 p.12: Reaver Ships may never move into Alliance Space, for any reason.
    /// GF9 p.8: Cruiser Patrol — player to the right moves the Cruiser 1 Sector within Alliance Space.
    /// </summary>
    public class NpcSectorDestinationTests
    {
        private const string Londinium = "alliance-white-sun-r1-02";
        private const string Bernadette = "alliance-white-sun-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";
        private const string Santo = "alliance-qin-shi-huang-r1-01";
        private const string Persephone = "alliance-lux-r1-01";
        // Border sector used in ReaverTests for Hunt adjacency.
        private const string CutterStart = "border-space-r2-06";
        private const string CutterAdjacent = "border-space-r2-05";

        [Fact]
        public void Cruiser_Patrol_suspend_fills_legal_Alliance_Options()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var p1 = new PlayerState("p1", "Mal", Pelorum, fuel: 3);
            var p2 = new PlayerState("p2", "Zoe", Santo);
            var game = new GameState(map, new[] { p1, p2 })
            {
                Decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(1)),
                Tokens = MapTokens.None.WithAllianceCruiser(Londinium)
            };
            game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
            game.Decks.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_cruiser-patrol"));

            var resolver = new NavResolver();
            resolver.DrawNext(game);
            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.NotNull(game.PendingChoice);
            Assert.Equal(SectorDestinationContexts.CruiserPatrol, game.PendingChoice!.ContextId);
            Assert.NotNull(game.PendingChoice.Options);
            Assert.Contains(Bernadette, game.PendingChoice.Options!);
            Assert.DoesNotContain(Persephone, game.PendingChoice.Options!);
            Assert.All(
                game.PendingChoice.Options!,
                id => Assert.Equal(NavRegion.Alliance, game.Map.Get(id).NavRegion));
        }

        [Fact]
        public void Alliance_Entanglements_Wild_Gosling_Options_exclude_Firefly_sectors()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var p1 = new PlayerState("p1", "Mal", Pelorum, fuel: 3);
            var game = new GameState(map, new[] { p1 })
            {
                Decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(1)),
                Tokens = MapTokens.None.WithAllianceCruiser(Londinium)
            };
            game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
            game.Decks.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_alliance-entanglements"));

            var resolver = new NavResolver();
            resolver.DrawNext(game);
            // Option 0 = Wild Gosling Chase (not occupied by a Firefly).
            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.Equal(SectorDestinationContexts.AllianceEntanglements, game.PendingChoice!.ContextId);
            Assert.NotNull(game.PendingChoice.Options);
            Assert.DoesNotContain(Pelorum, game.PendingChoice.Options!);
            Assert.Contains(Bernadette, game.PendingChoice.Options!);
        }

        [Fact]
        public void Reavers_Dead_Ahead_suspend_fills_adjacent_not_Firefly_Options()
        {
            // FAQ 4.1 p.13: adjacent to current location, not occupied by a Firefly.
            // Reavers may never enter Alliance Space.
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var p1 = new PlayerState("p1", "Mal", CutterStart, fuel: 3);
            var game = new GameState(map, new[] { p1 })
            {
                Decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(1)),
                Tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacent })
            };
            game.PendingNavDraws.Add(new PendingNavDraw(CutterStart, NavRegion.Border));
            game.Decks.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-dead-ahead"));

            var resolver = new NavResolver();
            resolver.DrawNext(game);
            Assert.False(resolver.TryResolve(game, 0, out _, out var error), error);
            Assert.Equal(SectorDestinationContexts.ReaverCutter, game.PendingChoice!.ContextId);
            Assert.Equal("p1", game.PendingChoice.PlayerId);
            Assert.NotNull(game.PendingChoice.Options);
            Assert.Contains(CutterAdjacent, game.PendingChoice.Options!);
            Assert.DoesNotContain(CutterStart, game.PendingChoice.Options!);
            Assert.DoesNotContain(Persephone, game.PendingChoice.Options!);
            Assert.All(
                game.PendingChoice.Options!,
                id =>
                {
                    Assert.Contains(id, map.Neighbors(CutterStart));
                    Assert.NotEqual(NavRegion.Alliance, game.Map.Get(id).NavRegion);
                });
        }

        [Fact]
        public void Reavers_on_the_Hunt_suspend_fills_adjacent_Border_Rim_Options()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            // Place cutter so Hunt has at least one legal adjacent Border/Rim hop.
            if (!map.TryGet(CutterStart, out _) || !map.TryGet(CutterAdjacent, out _))
                return; // map id drift — covered by ReaverTests scripted path

            var p1 = new PlayerState("p1", "Mal", Persephone, fuel: 3);
            var p2 = new PlayerState("p2", "Zoe", Santo);
            var game = new GameState(map, new[] { p1, p2 })
            {
                Decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(1)),
                Tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart })
            };
            game.PendingNavDraws.Add(new PendingNavDraw(CutterStart, NavRegion.Border));
            game.Decks.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-on-the-hunt"));

            var resolver = new NavResolver();
            resolver.DrawNext(game);
            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.Equal(SectorDestinationContexts.ReaverCutter, game.PendingChoice!.ContextId);
            Assert.Equal("p2", game.PendingChoice.PlayerId);
            Assert.NotNull(game.PendingChoice.Options);
            Assert.Contains(CutterAdjacent, game.PendingChoice.Options!);
            Assert.DoesNotContain(Persephone, game.PendingChoice.Options!);
            Assert.All(
                game.PendingChoice.Options!,
                id =>
                {
                    var region = game.Map.Get(id).NavRegion;
                    Assert.True(region is NavRegion.Border or NavRegion.Rim);
                });
        }

        [Fact]
        public void EligibleCruiserPatrol_matches_Apply_distance_gate()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var game = new GameState(map, new[] { new PlayerState("p1", "Mal", Persephone) })
            {
                Tokens = MapTokens.None.WithAllianceCruiser(Londinium)
            };
            var eligible = NavResolver.EligibleCruiserPatrolDestinations(game);
            Assert.Contains(Bernadette, eligible);
            Assert.DoesNotContain(Londinium, eligible);
            Assert.DoesNotContain(Persephone, eligible);
        }
    }
}
