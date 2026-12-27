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
    /// Printed Wanted Men Story Card. Documents win over ScenarioCards.json.
    /// </summary>
    public sealed class WantedMenTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string SpaceBazaar = "border-red-sun-r3-08";
        private const string Silverhold = "border-heinlein-r1-02";
        private const string Harvest = "border-red-sun-r2-02";
        private const string Albion = "alliance-white-sun-r4-11";
        private const string Santo = "alliance-qin-shi-huang-r1-01";
        private const string Shipping = "job_amnon-duul_feeding-alliance-fat-cats";
        private const string Crime = "job_badger_badgers-11-casino-caper";

        [Fact]
        public void Catalog_parses_printed_Wanted_Men_setup_and_specials()
        {
            var card = ScenarioCatalog.LoadDefault().Get("scenario_wanted-men");
            Assert.Equal(1, card.StartingWarrants);
            Assert.True(card.StartingAlertCard);
            Assert.True(card.StartingLocationsNotInAllianceSpace);
            Assert.True(card.CrimePays);
            Assert.True(card.LegalJobDisgruntlesWantedCrew);
            Assert.True(card.CruiserContactRemovesHighestCostCrew);
            Assert.Equal("endTurnWithCash", card.WinType);
            Assert.Equal(20000, card.WinCash);
            Assert.Contains(
                card.SpecialRules,
                r => r.Text.Contains("+$1000 Credits per Warrant they currently have"));
        }

        [Fact]
        public void Headless_setup_rejects_Alliance_Space_start()
        {
            // "Players' starting locations may not be within Alliance Space."
            var ex = Assert.Throws<ArgumentException>(() =>
                GameSetup.Create(
                    new[] { new PlayerSeat("p1", "Mal", Persephone, shipId: "ship_serenity", leaderId: "leader_malcolm") },
                    new GameSetupOptions
                    {
                        ScenarioCardId = "scenario_wanted-men",
                        DealStartingJobs = false,
                        Rng = new SystemRng(7)
                    }));
            Assert.Contains("Alliance Space", ex.Message);
        }

        [Fact]
        public void Headless_setup_starts_outside_Alliance_with_warrant_and_alert()
        {
            var game = GameSetup.Create(
                new[] { new PlayerSeat("p1", "Mal", SpaceBazaar, shipId: "ship_serenity", leaderId: "leader_malcolm") },
                new GameSetupOptions
                {
                    ScenarioCardId = "scenario_wanted-men",
                    DealStartingJobs = false,
                    Rng = new SystemRng(7)
                });

            Assert.Equal(SpaceBazaar, game.CurrentPlayer.SectorId);
            Assert.Equal(1, game.CurrentPlayer.Warrants);
            Assert.NotNull(game.AllianceAlertDeck!.Active);
            Assert.True(game.CurrentPlayer.StartingLocationPlaced);
        }

        [Fact]
        public void Interactive_setup_asks_for_a_start_outside_Alliance_Space()
        {
            var game = GameSetup.Create(
                new[] { new PlayerSeat("p1", "Mal", SpaceBazaar, shipId: "ship_serenity", leaderId: "leader_malcolm") },
                new GameSetupOptions
                {
                    ScenarioCardId = "scenario_wanted-men",
                    DealStartingJobs = false,
                    InteractiveStartingLocationPick = true,
                    Rng = new SystemRng(7)
                });

            Assert.True(WantedMenRules.OwnsStartPick(game));
            Assert.DoesNotContain(Persephone, game.PendingChoice!.Options!);
            Assert.Contains(Silverhold, game.PendingChoice.Options!);

            Assert.False(WantedMenRules.TryResumeStartPick(
                game,
                new ChoiceSubmission { Value = Persephone, SelectedOptionId = Persephone },
                out var error));
            Assert.Contains("Alliance Space", error);

            Assert.True(WantedMenRules.TryResumeStartPick(
                game,
                new ChoiceSubmission { Value = Silverhold, SelectedOptionId = Silverhold },
                out var ok), ok);
            Assert.Equal(Silverhold, game.CurrentPlayer.SectorId);
            Assert.Equal(Silverhold, game.CurrentPlayer.HavenSectorId);
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void Crime_Pays_adds_1000_per_current_Warrant_on_Illegal_Job()
        {
            // "When a player completes an Illegal Job, they Get Paid +$1000 Credits
            // per Warrant they currently have."
            var game = WorkGame(Santo);
            game.CurrentPlayer.Warrants = 1;
            game.CurrentPlayer.JobHand.Add(Crime);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Crime, out _, out var error), error);
            Assert.True(work.TryProceedMisbehave(game, "p1", true, out _, out _));
            Assert.True(work.TryProceedMisbehave(game, "p1", true, out _, out _));
            Assert.True(work.TryProceedMisbehave(game, "p1", true, out var done, out var last), last);
            Assert.Equal(WorkKind.Complete, done!.Kind);
            Assert.Equal(4500, done.Pay);
            Assert.Equal(4500, game.CurrentPlayer.Cash);
        }

        [Fact]
        public void Crime_Pays_does_not_bonus_Legal_Jobs()
        {
            var game = WorkGame(Harvest);
            game.CurrentPlayer.Warrants = 2;
            game.CurrentPlayer.JobHand.Add(Shipping);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Shipping, out _, out _));
            game.EndTurn();
            game.CurrentPlayer.SectorId = Albion;
            Assert.True(work.TryWork(game, "p1", Shipping, out var done, out var error), error);
            Assert.Equal(1500, done!.Pay);
        }

        [Fact]
        public void Legal_Job_Disgruntles_Wanted_Crew_and_skips_the_Leader()
        {
            // "Any time a player completes a Legal Job, all their Wanted Crew receive a Disgruntled Token."
            // Director's Cut p.49: Leader does not take a Wanted Token.
            var game = WorkGame(Harvest);
            var crew = CrewCatalog.LoadDefault();
            var leaders = LeaderCatalog.LoadDefault();
            Assert.True(leaders.TryResolve("leader_malcolm", out var mal));
            Assert.True(game.CurrentPlayer.Roster.TryHire(mal, out _));
            game.CurrentPlayer.LeaderId = mal.Id;
            Assert.True(game.CurrentPlayer.Roster.TryHire(crew.Get("crew_jayne"), out _));
            game.CurrentPlayer.Roster.MarkWantedAllExceptLeader();

            game.CurrentPlayer.JobHand.Add(Shipping);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Shipping, out _, out _));
            game.EndTurn();
            game.CurrentPlayer.SectorId = Albion;
            Assert.True(work.TryWork(game, "p1", Shipping, out _, out var error), error);

            Assert.True(game.CurrentPlayer.Roster.Find("crew_jayne")!.Disgruntled);
            Assert.False(game.CurrentPlayer.Roster.Leader!.Disgruntled);
            Assert.False(game.CurrentPlayer.Roster.Leader.Wanted);
        }

        [Fact]
        public void Nabbed_removes_highest_cost_Crew_and_leaves_the_Leader()
        {
            // "When a player resolves Contact with the Alliance Cruiser, you must remove
            // your highest cost Crew member." Leaders cannot be dismissed (GF9 p.10).
            var game = EncounterGame();
            var crew = CrewCatalog.LoadDefault();
            var leaders = LeaderCatalog.LoadDefault();
            Assert.True(leaders.TryResolve("leader_malcolm", out var mal));
            Assert.True(game.CurrentPlayer.Roster.TryHire(mal, out _));
            game.CurrentPlayer.LeaderId = mal.Id;
            Assert.True(game.CurrentPlayer.Roster.TryHire(crew.Get("crew_jayne"), out _));
            Assert.True(game.CurrentPlayer.Roster.TryHire(crew.Get("crew_emma"), out _));

            Assert.True(CruiserBoarding.TryResolve(game, ScriptedRng.FromDieFaces(2), out var result, out var error), error);
            Assert.Equal("crew_jayne", result!.NabbedCrewId);
            Assert.Null(game.CurrentPlayer.Roster.Find("crew_jayne"));
            Assert.NotNull(game.CurrentPlayer.Roster.Find("crew_emma"));
            Assert.NotNull(game.CurrentPlayer.Roster.Leader);
            Assert.Contains("crew_jayne", game.RemovedFromPlay);
        }

        [Fact]
        public void Nabbed_cost_tie_asks_which_Crew_to_remove()
        {
            var game = EncounterGame();
            var crew = CrewCatalog.LoadDefault();
            Assert.True(game.CurrentPlayer.Roster.TryHire(crew.Get("crew_jayne"), out _));
            Assert.True(game.CurrentPlayer.Roster.TryHire(crew.Get("crew_zoe"), out _));

            Assert.False(CruiserBoarding.TryResolve(game, ScriptedRng.FromDieFaces(2, 2), out _, out var error));
            Assert.Equal(WantedMenRules.NabbedPrompt, error);
            Assert.True(WantedMenRules.OwnsNabbedPending(game));
            Assert.Equal(2, game.PendingChoice!.Options!.Count);

            Assert.True(WantedMenRules.TryResumeNabbed(
                game,
                new ChoiceSubmission { SelectedOptionId = "crew_zoe" },
                out var resume), resume);
            Assert.Null(game.CurrentPlayer.Roster.Find("crew_zoe"));
            Assert.NotNull(game.CurrentPlayer.Roster.Find("crew_jayne"));
        }

        [Fact]
        public void Nabbed_with_only_the_Leader_removes_nobody()
        {
            var game = EncounterGame();
            var leaders = LeaderCatalog.LoadDefault();
            Assert.True(leaders.TryResolve("leader_malcolm", out var mal));
            Assert.True(game.CurrentPlayer.Roster.TryHire(mal, out _));
            game.CurrentPlayer.LeaderId = mal.Id;

            Assert.True(CruiserBoarding.TryResolve(game, ScriptedRng.FromDieFaces(), out var result, out var error), error);
            Assert.Null(result!.NabbedCrewId);
            Assert.NotNull(game.CurrentPlayer.Roster.Leader);
            Assert.Null(game.PendingChoice);
        }

        private static GameState WorkGame(string sectorId)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", sectorId, cash: 0, fuel: 3);
            var game = new GameState(map, new[] { player })
            {
                Scenario = ScenarioCatalog.LoadDefault().Get("scenario_wanted-men"),
                Jobs = JobCatalog.LoadDefault(),
                Contacts = ContactCatalog.LoadDefault()
            };
            game.ContactDecks = new ContactDecks(game.Jobs, new SystemRng(1));
            return game;
        }

        private static GameState EncounterGame()
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", SpaceBazaar, cash: 3000);
            var game = new GameState(map, new[] { player }, new MapTokens())
            {
                Scenario = ScenarioCatalog.LoadDefault().Get("scenario_wanted-men")
            };
            game.PendingEncounter = TokenKind.AllianceCruiser;
            game.PendingEncounterSectorId = SpaceBazaar;
            return game;
        }
    }
}
