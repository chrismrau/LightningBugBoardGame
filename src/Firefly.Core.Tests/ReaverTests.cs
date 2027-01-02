using System.Collections.Generic;
using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    public class ReaverTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";
        private const string CutterStart = "border-space-r2-06";
        private const string CutterAdjacent = "border-space-r2-05";
        private const string CutterAdjacentAlt = "border-space-r2-07";
        private const string BorderNearAlliance = "border-space-r1-04";
        private const string Aesir = "border-himinbjorg-r1-01";
        private const string Beaumonde = "rim-kalidasa-r4-14";
        private const string RimNearBeaumonde = "rim-space-r1-07";

        [Fact]
        public void Mosey_and_FullBurn_reject_entering_cutter_sector()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var engine = new MovementEngine(map);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { Pelorum });

            Assert.False(engine.TryMosey(Persephone, Pelorum, tokens, out _, out var moseyError));
            Assert.Contains("Reaver Cutter", moseyError);

            Assert.False(engine.TryFullBurnTo(Persephone, Pelorum, driveRange: 5, tokens, out _, out var burnError));
            Assert.Contains("Reaver Cutter", burnError);
        }

        [Fact]
        public void Fly_rejects_FullBurn_into_cutter_occupied_sector()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { Pelorum });
            var player = new PlayerState("p1", "Mal", Persephone, fuel: 3);
            var game = new GameState(map, new[] { player }, tokens);
            var fly = new FlyAction(new MovementEngine(map));

            Assert.False(fly.TryFullBurnTo(game, "p1", Pelorum, out _, out var error));
            Assert.Contains("Reaver Cutter", error);
            Assert.Equal(Persephone, player.SectorId);
            Assert.False(game.ActionTaken);
        }

        [Fact]
        public void Start_of_turn_queues_Reaver_Contact_when_sharing_cutter_sector()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart });
            var p1 = new PlayerState("p1", "Mal", Persephone);
            var p2 = new PlayerState("p2", "Zoe", CutterStart);
            var game = new GameState(map, new[] { p1, p2 }, tokens);

            game.EndTurn();
            Assert.Equal("p2", game.CurrentPlayer.Id);
            Assert.Equal(TokenKind.ReaverCutter, game.PendingEncounter);
            Assert.Equal(CutterStart, game.PendingEncounterSectorId);
            Assert.True(game.HasPendingEvents);
            Assert.False(game.CanTakeAction(TurnAction.Fly, out var error));
            Assert.Contains("pending", error);
        }

        [Fact]
        public void Reaver_Contact_kills_passengers_fails_fight_kills_two_crew_and_evades()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var catalog = CrewCatalog.LoadDefault();
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart });
            var player = new PlayerState("p1", "Mal", CutterStart)
            {
                Passengers = 2,
                Fugitives = 1,
                FightBonus = 0
            };
            Assert.True(player.Roster.TryHire(catalog.Get("crew_jayne"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_zoe"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_wash"), out _));
            var game = new GameState(map, new[] { player }, tokens);
            game.PendingEncounter = TokenKind.ReaverCutter;
            game.PendingEncounterSectorId = CutterStart;
            game.PendingNavDraws.Add(new PendingNavDraw(CutterStart, NavRegion.Border));

            // Fight 0 dice → sum 0 → fail → kill 2
            Assert.True(ReaverContact.TryResolve(
                game,
                ScriptedRng.FromDieFaces(),
                CutterAdjacent,
                out var result,
                out var error,
                new KillChoice
                {
                    VictimCrewIds = new List<string> { "crew_wash", "crew_zoe" }
                }), error);
            Assert.Equal(2, result!.PassengersKilled);
            Assert.Equal(1, result.FugitivesKilled);
            Assert.False(result.Fight.Success);
            Assert.Equal(2, result.CrewKilled);
            Assert.Equal(0, player.Passengers);
            Assert.Equal(0, player.Fugitives);
            Assert.Equal(1, player.Roster.Count);
            Assert.Equal(CutterAdjacent, player.SectorId);
            Assert.Null(game.PendingEncounter);
            Assert.Empty(game.PendingNavDraws);
        }

        [Fact]
        public void Reaver_Contact_successful_fight_kills_one_crew()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var catalog = CrewCatalog.LoadDefault();
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart });
            var player = new PlayerState("p1", "Mal", CutterStart) { FightBonus = 2 };
            Assert.True(player.Roster.TryHire(catalog.Get("crew_jayne"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_zoe"), out _));
            var game = new GameState(map, new[] { player }, tokens);
            game.PendingEncounter = TokenKind.ReaverCutter;
            game.PendingEncounterSectorId = CutterStart;

            Assert.True(ReaverContact.TryResolve(
                game,
                ScriptedRng.FromDieFaces(6, 6),
                CutterAdjacent,
                out var result,
                out _,
                new KillChoice { VictimCrewIds = new List<string> { "crew_zoe" } }));
            Assert.True(result!.Fight.Success);
            Assert.Equal(1, result.CrewKilled);
            Assert.Equal(1, player.Roster.Count);
            Assert.Equal(CutterAdjacent, player.SectorId);
        }

        [Fact]
        public void Reaver_Cutter_Nav_moves_cutter_resolves_Contact_and_Evades()
        {
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 2);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-cutter"));
            player.Passengers = 1;
            player.Fugitives = 1;
            player.FightBonus = 0;
            var catalog = CrewCatalog.LoadDefault();
            Assert.True(player.Roster.TryHire(catalog.Get("crew_jayne"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_zoe"), out _));

            resolver.DrawNext(game);
            var choice = new NavResolveChoice
            {
                EvadeToSectorId = CutterAdjacent,
                SkillCheck = new SkillCheckChoice { AcceptReroll = false }
            };
            Assert.True(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out var resolution,
                out var error,
                ScriptedRng.FromDieFaces(),
                choice), error);

            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.True(resolution.Stopped);
            Assert.NotNull(resolution.ReaverContact);
            Assert.Equal(CutterStart, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterAdjacent, player.SectorId);
            Assert.Equal(0, player.Passengers);
            Assert.Equal(0, player.Fugitives);
            Assert.Empty(game.PendingNavDraws);
            Assert.Null(game.PendingEncounter);
        }

        [Fact]
        public void Reaver_Cutter_Crazy_Ivan_moves_cutter_spends_fuel_and_Evades_without_Contact()
        {
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 2);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-cutter"));
            player.Fuel = 3;
            var catalog = CrewCatalog.LoadDefault();
            Assert.True(player.Roster.TryHire(catalog.Get("crew_wash"), out _)); // Pilot
            Assert.True(player.Roster.TryHire(catalog.Get("crew_kaylee"), out _)); // Mechanic
            var crewBefore = player.Roster.Count;

            resolver.DrawNext(game);
            var choice = new NavResolveChoice { EvadeToSectorId = CutterAdjacent };
            Assert.True(NavSkillTestResolve.TryResolve(resolver, game, 1, out var resolution, out var error, choice: choice), error);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.Null(resolution.ReaverContact);
            Assert.Equal(2, player.Fuel);
            Assert.Equal(crewBefore, player.Roster.Count);
            Assert.Equal(CutterStart, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterAdjacent, player.SectorId);
            Assert.Empty(game.PendingNavDraws);
        }

        [Fact]
        public void Reavers_on_the_Hunt_moves_cutter_adjacent_without_Contact()
        {
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 1);
            // Place cutter next door; Hunt moves it onto the player sector — no Contact yet.
            game.Tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacent });
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-on-the-hunt"));

            var choice = new NavResolveChoice { ReaverCutterToSectorId = CutterStart };
            Assert.True(NavSkillTestResolve.TryAutoResolve(resolver, game, out var resolution, out var error, choice: choice), error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.False(resolution.Stopped);
            Assert.Null(resolution.ReaverContact);
            Assert.Null(game.PendingEncounter);
            Assert.Equal(CutterStart, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterStart, player.SectorId);
        }

        [Fact]
        public void Reavers_on_the_Hunt_rejects_destination_more_than_one_Sector_away()
        {
            var (game, resolver, _) = BorderGameWithCutter(queuedDraws: 1);
            game.Tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacent });
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-on-the-hunt"));
            resolver.DrawNext(game);

            // CutterAdjacentAlt is two hops from CutterAdjacent via CutterStart.
            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var error,
                choice: new NavResolveChoice { ReaverCutterToSectorId = CutterAdjacentAlt }));
            Assert.Contains("1 Sector", error);
            Assert.Equal(CutterAdjacent, game.Tokens.ReaverCutterSectorIds[0]);
        }

        [Fact]
        public void Reavers_on_the_Hunt_rejects_Alliance_destination()
        {
            var (game, resolver, player) = BorderGameNearAlliance();
            game.Tokens = new MapTokens(reaverCutterSectorIds: new[] { BorderNearAlliance });
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-on-the-hunt"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var error,
                choice: new NavResolveChoice { ReaverCutterToSectorId = Persephone }));
            Assert.Contains("Alliance", error);
            Assert.Equal(BorderNearAlliance, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(BorderNearAlliance, player.SectorId);
        }

        [Fact]
        public void Reavers_Dead_Ahead_Keep_Flying_without_dest_asks_for_adjacent_sector()
        {
            // FAQ 4.1 p.13: "The player to your right must move a Reaver Ship to a Sector
            // adjacent to your current location, not occupied by a Firefly. Keep Flying."
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 1);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-dead-ahead"));
            resolver.DrawNext(game);

            Assert.False(resolver.TryResolve(game, 0, out _, out var error));
            Assert.DoesNotContain("Firefly", error ?? "");
            Assert.NotNull(game.PendingChoice);
            Assert.Equal(PendingChoiceKinds.SectorDestination, game.PendingChoice!.Kind);
            Assert.Equal(SectorDestinationContexts.ReaverCutter, game.PendingChoice.ContextId);
            Assert.Equal("p1", game.PendingChoice.PlayerId);
            Assert.NotNull(game.PendingChoice.Options);
            Assert.Contains(CutterAdjacent, game.PendingChoice.Options!);
            Assert.DoesNotContain(CutterStart, game.PendingChoice.Options!);
            Assert.Equal(CutterAdjacentAlt, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterStart, player.SectorId);
            Assert.Equal("Reavers Dead Ahead!", resolver.FaceUp!.Card.Name);
        }

        [Fact]
        public void Reavers_Dead_Ahead_moves_to_adjacent_Border_Sector_not_Firefly()
        {
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 1);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-dead-ahead"));

            var choice = new NavResolveChoice { ReaverCutterToSectorId = CutterAdjacent };
            Assert.True(NavSkillTestResolve.TryAutoResolve(resolver, game, out var resolution, out var error, choice: choice), error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Null(resolution.ReaverContact);
            Assert.Equal(CutterAdjacent, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterStart, player.SectorId);
        }

        [Fact]
        public void Reavers_Dead_Ahead_rejects_non_adjacent_and_Firefly_occupied()
        {
            var (game, resolver, _) = BorderGameWithCutter(queuedDraws: 1);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-dead-ahead"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var farError,
                choice: new NavResolveChoice { ReaverCutterToSectorId = Aesir }));
            Assert.Contains("adjacent", farError);

            // Player's own draw sector is occupied by a Firefly.
            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var fireflyError,
                choice: new NavResolveChoice { ReaverCutterToSectorId = CutterStart }));
            Assert.Contains("Firefly", fireflyError);
        }

        [Fact]
        public void Reaver_Bait_current_location_still_moves_Cutter_onto_drawer()
        {
            // Printed Bait option: "You must move a Reaver Ship to your current location."
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 1);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-bait"));
            resolver.DrawNext(game);

            var choice = new NavResolveChoice { EvadeToSectorId = CutterAdjacent };
            Assert.True(
                NavSkillTestResolve.TryResolve(resolver, game, 1, out var resolution, out var error, choice: choice),
                error);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.Equal(CutterStart, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterAdjacent, player.SectorId);
        }

        [Fact]
        public void Reavers_Dead_Ahead_rejects_Alliance_even_when_adjacent()
        {
            // FAQ 4.1 p.12: Reaver Ships may never move into Alliance Space, for any reason.
            var (game, resolver, _) = BorderGameNearAlliance();
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-dead-ahead"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var error,
                choice: new NavResolveChoice { ReaverCutterToSectorId = Persephone }));
            Assert.Contains("Alliance", error);
        }

        [Fact]
        public void Reavers_in_Orbit_moves_to_Planetary_Border_or_Rim_not_Firefly()
        {
            var (game, resolver, player) = RimGameWithCutter(queuedDraws: 1);
            game.Decks!.Rim.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-in-orbit"));

            var choice = new NavResolveChoice { ReaverCutterToSectorId = Beaumonde };
            Assert.True(NavSkillTestResolve.TryAutoResolve(resolver, game, out var resolution, out var error, choice: choice), error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Null(resolution.ReaverContact);
            Assert.Equal(Beaumonde, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(RimNearBeaumonde, player.SectorId);
        }

        [Fact]
        public void Reavers_in_Orbit_rejects_non_Planetary_and_Firefly_occupied()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", RimNearBeaumonde, fuel: 3);
            var other = new PlayerState("p2", "Zoe", Aesir);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacentAlt });
            var game = new GameState(map, new[] { player, other }, tokens, decks);
            game.PendingNavDraws.Add(new PendingNavDraw(RimNearBeaumonde, NavRegion.Rim));
            var resolver = new NavResolver();
            game.Decks!.Rim.PlaceOnTop(game.Decks.Catalog.Get("nav_reavers-in-orbit"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var spaceError,
                choice: new NavResolveChoice { ReaverCutterToSectorId = CutterStart }));
            Assert.Contains("Planetary", spaceError);

            // Another Firefly sits on Aesir (Border planetary).
            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var fireflyError,
                choice: new NavResolveChoice { ReaverCutterToSectorId = Aesir }));
            Assert.Contains("Firefly", fireflyError);
        }

        [Fact]
        public void Reaver_Bait_Decoy_moves_to_Border_Sector_not_Firefly()
        {
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 1);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-bait"));
            resolver.DrawNext(game);

            Assert.True(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out var resolution,
                out var error,
                choice: new NavResolveChoice { ReaverCutterToSectorId = Aesir }), error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(Aesir, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterStart, player.SectorId);
        }

        [Fact]
        public void Reaver_Bait_Decoy_rejects_Rim_and_Firefly_occupied_Border()
        {
            var (game, resolver, _) = BorderGameWithCutter(queuedDraws: 1);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-bait"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var rimError,
                choice: new NavResolveChoice { ReaverCutterToSectorId = Beaumonde }));
            Assert.Contains("Border", rimError);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out var fireflyError,
                choice: new NavResolveChoice { ReaverCutterToSectorId = CutterStart }));
            Assert.Contains("Firefly", fireflyError);
        }

        [Fact]
        public void Evade_Nav_outcome_moves_adjacent_and_clears_remaining_draws()
        {
            var (game, resolver, player) = BorderGameWithCutter(queuedDraws: 2);
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-bait"));
            resolver.DrawNext(game);
            var choice = new NavResolveChoice
            {
                EvadeToSectorId = CutterAdjacent,
                ReaverCutterToSectorId = CutterStart
            };
            Assert.True(NavSkillTestResolve.TryResolve(resolver, game, 1, out var resolution, out var error, choice: choice), error);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.True(resolution.Stopped);
            Assert.Null(resolution.ReaverContact);
            Assert.Equal(CutterAdjacent, player.SectorId);
            Assert.Equal(CutterStart, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Empty(game.PendingNavDraws);
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) BorderGameWithCutter(int queuedDraws)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", CutterStart, fuel: 3);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacentAlt });
            var game = new GameState(map, new[] { player }, tokens, decks);
            for (var i = 0; i < queuedDraws; i++)
                game.PendingNavDraws.Add(new PendingNavDraw(CutterStart, NavRegion.Border));
            return (game, new NavResolver(), player);
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) BorderGameNearAlliance()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", BorderNearAlliance, fuel: 3);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacentAlt });
            var game = new GameState(map, new[] { player }, tokens, decks);
            game.PendingNavDraws.Add(new PendingNavDraw(BorderNearAlliance, NavRegion.Border));
            return (game, new NavResolver(), player);
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) RimGameWithCutter(int queuedDraws)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", RimNearBeaumonde, fuel: 3);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterAdjacentAlt });
            var game = new GameState(map, new[] { player }, tokens, decks);
            for (var i = 0; i < queuedDraws; i++)
                game.PendingNavDraws.Add(new PendingNavDraw(RimNearBeaumonde, NavRegion.Rim));
            return (game, new NavResolver(), player);
        }
    }
}
