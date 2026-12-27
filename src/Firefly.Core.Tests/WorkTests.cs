using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    public class WorkTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Harvest = "border-red-sun-r2-02";
        private const string Albion = "alliance-white-sun-r4-11";
        private const string Santo = "alliance-qin-shi-huang-r1-01";
        private const string Bazaar = "border-red-sun-r3-08";
        private const string Aphrodite = "border-murphy-r1-01";
        private const string StAlbans = "border-red-sun-r2-03";

        private const string Shipping = "job_amnon-duul_feeding-alliance-fat-cats";
        private const string Crime = "job_badger_badgers-11-casino-caper";
        private const string Smuggling = "job_amnon-duul_courting-aphrodite";
        private const string Immoral = "job_badger_send-them-to-the-ruttin-mines";
        private const string StAlbansCrime = "job_badger_withdraw-from-the-1st-bank-trust";

        private static GameState NewGame(string sectorId = Persephone)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", sectorId, cash: 0, fuel: 3);
            var game = new GameState(map, new[] { player });
            game.Jobs = JobCatalog.LoadDefault();
            game.Contacts = ContactCatalog.LoadDefault();
            game.ContactDecks = new ContactDecks(game.Jobs, new SystemRng(1));
            return game;
        }

        [Fact]
        public void Successful_pickup_makes_the_job_active()
        {
            var game = NewGame(Harvest);
            game.CurrentPlayer.JobHand.Add(Shipping);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Shipping, out var result, out var error), error);
            Assert.Equal(WorkKind.Pickup, result!.Kind);
            Assert.True(result.BecameActive);
            Assert.Empty(game.CurrentPlayer.JobHand);
            Assert.NotNull(game.CurrentPlayer.FindActive(Shipping));
            Assert.Equal(2, game.CurrentPlayer.Cargo);
        }

        [Fact]
        public void Fourth_job_cannot_start_when_three_are_active()
        {
            // GF9 p.14: up to 3 Active Jobs. Higgins Solid raises the limit separately.
            var game = NewGame(Santo);
            game.CurrentPlayer.ActiveJobs.Add(new ActiveJob("already_1"));
            game.CurrentPlayer.ActiveJobs.Add(new ActiveJob("already_2"));
            game.CurrentPlayer.ActiveJobs.Add(new ActiveJob("already_3"));
            game.CurrentPlayer.JobHand.Add(Crime);
            var work = new WorkAction();
            Assert.False(work.TryWork(game, "p1", Crime, out _, out var error));
            Assert.Contains("active job", error);
            Assert.Contains(Crime, game.CurrentPlayer.JobHand);
        }

        [Fact]
        public void Shipping_job_pays_on_dropoff()
        {
            var game = NewGame(Harvest);
            game.CurrentPlayer.JobHand.Add(Shipping);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Shipping, out _, out _));
            game.EndTurn();
            game.CurrentPlayer.SectorId = Albion;
            Assert.True(work.TryWork(game, "p1", Shipping, out var done, out var error), error);
            Assert.Equal(WorkKind.Complete, done!.Kind);
            Assert.Equal(1500, done.Pay);
            Assert.Equal(0, game.CurrentPlayer.Cargo);
            Assert.Null(game.CurrentPlayer.FindActive(Shipping));
            Assert.True(game.CurrentPlayer.IsSolidWith("contact_amnon-duul"));
        }

        [Fact]
        public void Job_at_St_Albans_can_start_on_border_red_sun_r2_03()
        {
            // Director's Cut map and printed Job cards spell the planet St. Albans.
            // Work matches Job location to the map planet on that sector.
            var game = NewGame(StAlbans);
            Assert.True(game.Map.TryGet(StAlbans, out var sector));
            Assert.Equal("St. Albans", sector.Planet);
            Assert.Equal("St. Albans", sector.DisplayName);
            Assert.True(game.Jobs!.TryGet(StAlbansCrime, out var job));
            Assert.Equal("St. Albans, Red Sun", job.PickupLocation);

            game.CurrentPlayer.JobHand.Add(StAlbansCrime);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", StAlbansCrime, out var start, out var error), error);
            Assert.True(start!.AwaitingMisbehave);
            Assert.True(start.BecameActive);
            Assert.DoesNotContain(StAlbansCrime, game.CurrentPlayer.JobHand);
            Assert.NotNull(game.CurrentPlayer.FindActive(StAlbansCrime));
        }

        [Fact]
        public void Work_at_the_wrong_planet_is_rejected()
        {
            var game = NewGame(Persephone);
            game.CurrentPlayer.JobHand.Add(Shipping);
            var work = new WorkAction();
            Assert.False(work.TryWork(game, "p1", Shipping, out _, out var error));
            Assert.Contains("Harvest", error);
            Assert.Contains(Shipping, game.CurrentPlayer.JobHand);
            Assert.Null(game.CurrentPlayer.FindActive(Shipping));
        }

        [Fact]
        public void Crime_job_completes_after_misbehave_while_active()
        {
            var game = NewGame(Santo);
            game.CurrentPlayer.JobHand.Add(Crime);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Crime, out var start, out var error), error);
            Assert.True(start!.AwaitingMisbehave);
            // FAQ 4.1 p.5: Active on first Work Action, before Misbehave resolves.
            Assert.True(start.BecameActive);
            Assert.DoesNotContain(Crime, game.CurrentPlayer.JobHand);
            Assert.NotNull(game.CurrentPlayer.FindActive(Crime));

            Assert.True(work.TryProceedMisbehave(game, "p1", true, out _, out _));
            Assert.True(work.TryProceedMisbehave(game, "p1", true, out _, out _));
            Assert.True(work.TryProceedMisbehave(game, "p1", true, out var done, out var last), last);
            Assert.Equal(WorkKind.Complete, done!.Kind);
            Assert.Equal(3500, done.Pay);
            Assert.DoesNotContain(Crime, game.CurrentPlayer.JobHand);
            Assert.Null(game.CurrentPlayer.FindActive(Crime));
            Assert.True(game.CurrentPlayer.IsSolidWith("contact_badger"));
        }

        [Fact]
        public void Botched_start_leaves_the_job_active()
        {
            // FAQ 4.1 p.5 Example 2: botched Misbehave — Job stays in Active Jobs area.
            var game = NewGame(Santo);
            game.CurrentPlayer.JobHand.Add(Crime);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Crime, out _, out _));
            Assert.True(work.TryProceedMisbehave(game, "p1", proceed: false, out _, out _));
            Assert.DoesNotContain(Crime, game.CurrentPlayer.JobHand);
            Assert.NotNull(game.CurrentPlayer.FindActive(Crime));
            Assert.Equal(0, game.CurrentPlayer.Cash);
            Assert.Equal(TurnAction.Work, game.LastAction);
        }

        [Fact]
        public void Botched_dropoff_leaves_the_job_active()
        {
            var game = NewGame(Bazaar);
            game.CurrentPlayer.JobHand.Add(Smuggling);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Smuggling, out _, out _));
            Assert.NotNull(game.CurrentPlayer.FindActive(Smuggling));
            game.EndTurn();

            game.CurrentPlayer.SectorId = Aphrodite;
            Assert.True(work.TryWork(game, "p1", Smuggling, out var start, out var error), error);
            Assert.True(start!.AwaitingMisbehave);
            Assert.True(work.TryProceedMisbehave(game, "p1", proceed: false, out _, out _));

            Assert.NotNull(game.CurrentPlayer.FindActive(Smuggling));
            Assert.Equal(2, game.CurrentPlayer.Contraband);
            Assert.Equal(0, game.CurrentPlayer.Cash);
            Assert.False(game.CurrentPlayer.IsSolidWith("contact_amnon-duul"));
        }

        [Fact]
        public void Smuggling_dropoff_requires_the_loaded_contraband()
        {
            var game = NewGame(Bazaar);
            game.CurrentPlayer.JobHand.Add(Smuggling);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Smuggling, out var pickup, out var error), error);
            Assert.True(pickup!.BecameActive);
            Assert.Equal(2, game.CurrentPlayer.Contraband);
            game.EndTurn();
            game.CurrentPlayer.SectorId = Aphrodite;
            game.CurrentPlayer.Contraband = 0;
            Assert.False(work.TryWork(game, "p1", Smuggling, out _, out var missing));
            Assert.Contains("goods", missing);
        }

        [Fact]
        public void Immoral_job_disgruntles_moral_crew_when_it_becomes_active()
        {
            var game = NewGame(Persephone);
            Assert.True(game.CurrentPlayer.Roster.TryHire(CrewCatalog.LoadDefault().FindByName("Kaylee")!, out _));
            game.CurrentPlayer.JobHand.Add(Immoral);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Immoral, out var start, out _));
            Assert.True(start!.AwaitingMisbehave);
            // FAQ 4.1 p.5: Active (and Immoral Disgruntle) on first Work Action.
            Assert.True(start.BecameActive);
            Assert.Equal(1, start.MoralDisgruntled);
            Assert.Equal(1, game.CurrentPlayer.Roster.DisgruntledCount);
            Assert.True(work.TryProceedMisbehave(game, "p1", true, out var picked, out var error), error);
            Assert.False(picked!.BecameActive);
            Assert.Equal(0, picked.MoralDisgruntled);
            Assert.Equal(1, game.CurrentPlayer.Roster.DisgruntledCount);
        }

        [Fact]
        public void Second_Work_on_the_same_turn_is_rejected()
        {
            var game = NewGame(Harvest);
            game.CurrentPlayer.JobHand.Add(Shipping);
            var work = new WorkAction();
            Assert.True(work.TryWork(game, "p1", Shipping, out _, out _));
            Assert.False(work.TryWork(game, "p1", Shipping, out _, out var error));
            Assert.Contains("already used this turn", error);
        }
    }
}
