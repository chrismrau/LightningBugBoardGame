using System.Collections.Generic;
using System.Linq;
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
    /// Slice A — Evade PendingChoice: unset EvadeToSectorId suspends with legal adjacent Options;
    /// resume writes EvadeToSectorId and re-enters resolve. Thin hooks that pre-set the sector skip suspend.
    /// GF9: "Evade — Move your ship to an adjacent Sector. Do not draw an additional Nav Card."
    /// </summary>
    public class NavEvadePendingChoiceTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";
        private const string CutterStart = "border-space-r2-06";
        private const string CutterAdjacent = "border-space-r2-05";

        [Fact]
        public void Evade_unset_destination_suspends_SectorDestination_with_legal_Options()
        {
            var (game, resolver, player) = GameWithQueuedDraws(2);
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_customs-inspection"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 1, out _, out var error));
            Assert.Contains("Evade", error);
            Assert.Equal(PendingChoiceKinds.SectorDestination, game.PendingChoice!.Kind);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice.ContextId);
            Assert.Equal(player.Id, game.PendingChoice.PlayerId);
            Assert.NotNull(game.PendingChoice.Options);
            Assert.Contains(Persephone, game.PendingChoice.Options!);
            Assert.Equal(Pelorum, player.SectorId);
            Assert.NotNull(resolver.FaceUp);
            Assert.Single(game.PendingNavDraws); // DrawNext already consumed one of two.
        }

        [Fact]
        public void Evade_resume_moves_adjacent_and_clears_pending_Nav_draws()
        {
            var (game, resolver, player) = GameWithQueuedDraws(2);
            player.Fuel = 2;
            player.Warrants = 0;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_customs-inspection"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 1, out _, out _));
            Assert.True(
                resolver.TryResumeSectorDestination(
                    game,
                    new ChoiceSubmission { SelectedOptionId = Persephone },
                    out var resolution,
                    out var error),
                error);
            Assert.Null(game.PendingChoice);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.True(resolution.Stopped);
            Assert.Equal(Persephone, player.SectorId);
            Assert.Empty(game.PendingNavDraws);
            Assert.Equal(1, player.Warrants);
            Assert.Equal(1, player.Fuel);
        }

        [Fact]
        public void Evade_illegal_sector_rejected_before_clearing_PendingChoice()
        {
            var (game, resolver, _) = GameWithQueuedDraws(1);
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_customs-inspection"));
            resolver.DrawNext(game);
            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 1, out _, out _));

            Assert.False(
                resolver.TryResumeSectorDestination(
                    game,
                    new ChoiceSubmission { Value = "rim-blue-sun-r3-01" },
                    out _,
                    out var error));
            Assert.Contains("not legal", error);
            Assert.NotNull(game.PendingChoice);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice!.ContextId);
        }

        [Fact]
        public void Evade_thin_hook_skips_suspend()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_customs-inspection"));
            resolver.DrawNext(game);

            Assert.True(
                NavSkillTestResolve.TryResolve(resolver, 
                    game,
                    1,
                    out var resolution,
                    out var error,
                    choice: new NavResolveChoice { EvadeToSectorId = Persephone }),
                error);
            Assert.Null(game.PendingChoice);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.Equal(Persephone, player.SectorId);
        }

        [Fact]
        public void Nested_Fight_success_Evade_suspends_then_resumes()
        {
            var (game, resolver, player) = GameWithQueuedDraws(2);
            player.TalkBonus = 1;
            player.FightBonus = 8;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_alliance-interrogation"));
            resolver.DrawNext(game);

            Assert.False(
                NavSkillTestResolve.TryResolve(resolver, 
                    game,
                    1,
                    out _,
                    out var error,
                    ScriptedRng.FromDieFaces(1, 6)));
            Assert.Contains("Evade", error);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice!.ContextId);
            Assert.Contains(Persephone, game.PendingChoice.Options!);
            // Same skill test still pending Evade — strip stays until the move ends.
            Assert.NotNull(resolver.LastSkillCheck);
            Assert.Equal(Skill.Fight, resolver.LastSkillCheck!.Check.Skill);
            Assert.False(string.IsNullOrWhiteSpace(resolver.LastSkillBandText));

            Assert.True(
                resolver.TryResumeSectorDestination(
                    game,
                    new ChoiceSubmission { Value = Persephone },
                    out var resolution,
                    out var resumeError,
                    ScriptedRng.FromDieFaces(1, 6)),
                resumeError);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.True(resolution.SkillCheck!.Success);
            Assert.Equal(Skill.Fight, resolution.SkillCheck.Check.Skill);
            Assert.Equal(Persephone, player.SectorId);
            Assert.Empty(game.PendingNavDraws);
            Assert.Null(resolver.LastSkillCheck);
            Assert.Null(resolver.LastSkillBandText);
        }

        [Fact]
        public void Reaver_Contact_Nav_Evade_suspends_then_resumes()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var catalog = CrewCatalog.LoadDefault();
            var player = new PlayerState("p1", "Mal", CutterStart, fuel: 2)
            {
                Passengers = 0,
                FightBonus = 8
            };
            Assert.True(player.Roster.TryHire(catalog.Get("crew_jayne"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_zoe"), out _));
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { "rim-blue-sun-r3-01" });
            var game = new GameState(map, new[] { player }, tokens, decks);
            game.PendingNavDraws.Add(new PendingNavDraw(CutterStart, NavRegion.Border));
            game.PendingNavDraws.Add(new PendingNavDraw(CutterStart, NavRegion.Border));
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-cutter"));

            var resolver = new NavResolver();
            resolver.DrawNext(game);
            Assert.False(
                NavSkillTestResolve.TryResolve(resolver, 
                    game,
                    0,
                    out _,
                    out var error,
                    ScriptedRng.FromDieFaces(6),
                    choice: new NavResolveChoice
                    {
                        SkillCheck = new SkillCheckChoice { AcceptReroll = false },
                        Kill = new KillChoice { VictimCrewIds = new List<string> { "crew_zoe" } }
                    }));
            Assert.Contains("Evade", error);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice!.ContextId);
            Assert.Contains(CutterAdjacent, game.PendingChoice.Options!);
            // Cutter move rolled back while waiting for Evade pick.
            Assert.Equal("rim-blue-sun-r3-01", game.Tokens.ReaverCutterSectorIds[0]);

            Assert.True(
                resolver.TryResumeSectorDestination(
                    game,
                    new ChoiceSubmission { SelectedOptionId = CutterAdjacent },
                    out var resolution,
                    out var resumeError,
                    ScriptedRng.FromDieFaces(6)),
                resumeError);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.NotNull(resolution.ReaverContact);
            Assert.Equal(CutterStart, game.Tokens.ReaverCutterSectorIds[0]);
            Assert.Equal(CutterAdjacent, player.SectorId);
            Assert.Empty(game.PendingNavDraws);
        }

        [Fact]
        public void EDS_Nav_ignore_Cutter_Evade_suspends_then_resumes()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", CutterAdjacent, fuel: 2);
            player.ShipUpgrades.Add(ElectronicDefenseSuiteAction.CardId);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { "rim-kalidasa-r4-14" });
            var game = new GameState(map, new[] { player }, tokens, decks);
            game.PendingNavDraws.Add(new PendingNavDraw(CutterAdjacent, NavRegion.Border));
            game.Decks!.Border.PlaceOnTop(game.Decks.Catalog.Get("nav_reaver-cutter"));

            var resolver = new NavResolver();
            resolver.DrawNext(game);
            Assert.False(
                NavSkillTestResolve.TryResolve(resolver, 
                    game,
                    0,
                    out _,
                    out var error,
                    choice: new NavResolveChoice { IgnoreReaverCutterWithEds = true }));
            Assert.Contains("Evade", error);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice!.ContextId);
            Assert.Contains(CutterStart, game.PendingChoice.Options!);

            Assert.True(
                resolver.TryResumeSectorDestination(
                    game,
                    new ChoiceSubmission { Value = CutterStart },
                    out var resolution,
                    out var resumeError),
                resumeError);
            Assert.Equal(FlightOutcome.Evade, resolution!.Outcome);
            Assert.Equal(CutterStart, player.SectorId);
            Assert.Equal(1, player.Fuel);
            Assert.Empty(game.PendingNavDraws);
        }

        [Fact]
        public void EDS_Contact_Evade_unset_suspends_with_evade_eds_Context()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", CutterStart, fuel: 2);
            player.ShipUpgrades.Add(ElectronicDefenseSuiteAction.CardId);
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart });
            var game = new GameState(map, new[] { player }, tokens);
            game.PendingEncounter = TokenKind.ReaverCutter;
            game.PendingEncounterSectorId = CutterStart;

            Assert.False(ElectronicDefenseSuiteAction.TryEvadeContact(game, "p1", null, out var error));
            Assert.Contains("Evade", error);
            Assert.Equal(PendingChoiceKinds.SectorDestination, game.PendingChoice!.Kind);
            Assert.Equal(SectorDestinationContexts.EvadeEds, game.PendingChoice.ContextId);
            Assert.Contains(CutterAdjacent, game.PendingChoice.Options!);

            Assert.True(
                ElectronicDefenseSuiteAction.TryResumeEvadeContact(
                    game,
                    new ChoiceSubmission { SelectedOptionId = CutterAdjacent },
                    out var resumeError),
                resumeError);
            Assert.Null(game.PendingChoice);
            Assert.Null(game.PendingEncounter);
            Assert.Equal(CutterAdjacent, player.SectorId);
            Assert.Equal(1, player.Fuel);
        }

        [Fact]
        public void Reaver_Contact_encounter_Evade_unset_suspends_then_resumes()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var catalog = CrewCatalog.LoadDefault();
            var tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart });
            var player = new PlayerState("p1", "Mal", CutterStart) { FightBonus = 8 };
            Assert.True(player.Roster.TryHire(catalog.Get("crew_jayne"), out _));
            Assert.True(player.Roster.TryHire(catalog.Get("crew_zoe"), out _));
            var game = new GameState(map, new[] { player }, tokens);
            game.PendingEncounter = TokenKind.ReaverCutter;
            game.PendingEncounterSectorId = CutterStart;

            Assert.False(
                ReaverContact.TryResolve(
                    game,
                    ScriptedRng.FromDieFaces(6),
                    evadeToSectorId: null,
                    out _,
                    out var error,
                    new KillChoice { VictimCrewIds = new List<string> { "crew_zoe" } }));
            Assert.Contains("Evade", error);
            Assert.Equal(SectorDestinationContexts.Evade, game.PendingChoice!.ContextId);

            Assert.True(
                ReaverContact.TryResumeEvade(
                    game,
                    new ChoiceSubmission { Value = CutterAdjacent },
                    ScriptedRng.FromDieFaces(6),
                    out var result,
                    out var resumeError,
                    new KillChoice { VictimCrewIds = new List<string> { "crew_zoe" } }),
                resumeError);
            Assert.Null(game.PendingChoice);
            Assert.Null(game.PendingEncounter);
            Assert.Equal(CutterAdjacent, result!.EvadedToSectorId);
            Assert.Equal(CutterAdjacent, player.SectorId);
        }

        [Fact]
        public void Goal_Evade_ContextId_uses_evade_goal_prefix()
        {
            Assert.Equal("evade:goal-2", SectorDestinationContexts.EvadeGoal(2));
            Assert.True(SectorDestinationContexts.IsEvade("evade"));
            Assert.True(SectorDestinationContexts.IsEvade("evade:eds"));
            Assert.True(SectorDestinationContexts.IsEvade("evade:goal-1"));
            Assert.False(SectorDestinationContexts.IsEvade("goal-evade:1"));
            Assert.True(SectorDestinationContexts.TryParseEvadeGoal("evade:goal-3", out var n));
            Assert.Equal(3, n);
        }

        [Fact]
        public void LegalDestinations_matches_FlightEvade_CanMove()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", Pelorum);
            var game = new GameState(map, new[] { player });
            var legal = FlightEvade.LegalDestinations(game, player);
            Assert.NotEmpty(legal);
            Assert.Contains(Persephone, legal);
            foreach (var id in legal)
                Assert.True(FlightEvade.CanMove(game, player, id, out _));
            foreach (var neighbor in game.Map.Neighbors(Pelorum))
            {
                if (!legal.Contains(neighbor))
                    Assert.False(FlightEvade.CanMove(game, player, neighbor, out _));
            }
        }

        private static (GameState Game, NavResolver Resolver, PlayerState Player) GameWithQueuedDraws(int draws)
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
