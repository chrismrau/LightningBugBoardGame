using System.Collections.Generic;
using System.Linq;
using Firefly.Core.Cards;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Standard Game Set Up step 6 / Story startingJobs / FAQ 4.1 p.4.
    /// </summary>
    public sealed class StartingJobsDiscardTests
    {
        private const string Persephone = "alliance-lux-r1-01";

        [Fact]
        public void Scenario_catalog_parses_First_Time_and_Wanted_Men_starting_jobs()
        {
            var catalog = ScenarioCatalog.LoadDefault();
            var first = catalog.Get("scenario_first-time-in-the-captains-chair").StartingJobs;
            Assert.NotNull(first);
            Assert.Equal(new[] { "Harken", "Amnon Duul" }, first!.Contacts);

            var wanted = catalog.Get("scenario_wanted-men").StartingJobs;
            Assert.NotNull(wanted);
            Assert.Equal(StartingJobsPlan.ModeFromContactsOnly, wanted!.Mode);
            Assert.Equal(
                new[] { "Patience", "Badger", "Niska", "Mr. Universe", "Fanty and Mingo" },
                wanted.Contacts);

            Assert.Null(catalog.Get("scenario_king-of-all-londinium").StartingJobs);
            Assert.Null(catalog.Get("scenario_awful-lonely-in-the-big-black").StartingJobs);
        }

        [Fact]
        public void Interactive_standard_deal_keeps_five_jobs_until_the_player_discards()
        {
            var game = CreateInteractive("scenario_king-of-all-londinium");
            var player = game.CurrentPlayer;

            Assert.Equal(5, player.JobHand.Count);
            Assert.Equal(PendingChoiceKinds.StartingJobDiscard, game.PendingChoice?.Kind);
            Assert.NotNull(game.DeferredSetup);
            Assert.All(game.SupplyDecks!.Markets, m => Assert.Equal(0, m.Discard.Count));

            var keep = player.JobHand.Take(3).ToList();
            var discarded = player.JobHand.Skip(3).ToList();
            Assert.True(StartingJobsRules.TryResume(
                game,
                new ChoiceSubmission { Values = keep },
                out var error), error);

            Assert.Equal(keep, player.JobHand);
            Assert.Null(game.PendingChoice);
            Assert.Null(game.DeferredSetup);
            Assert.All(game.SupplyDecks.Markets, m => Assert.Equal(3, m.Discard.Count));
            foreach (var id in discarded)
            {
                Assert.True(game.Jobs!.TryGet(id, out var job));
                Assert.True(game.ContactDecks!.TryGet(job.ContactName, out var deck));
                Assert.Contains(deck.DiscardPile, c => c.Id == id);
            }
        }

        [Fact]
        public void First_Time_deals_only_Harken_and_Amnon_Duul()
        {
            // "When taking Starting Jobs, only take a Job from Harken and Amnon Duul.
            // These Jobs may be discarded, as normal."
            var game = CreateInteractive("scenario_first-time-in-the-captains-chair");
            var player = game.CurrentPlayer;
            Assert.Equal(2, player.JobHand.Count);
            Assert.All(player.JobHand, id =>
            {
                Assert.True(game.Jobs!.TryGet(id, out var job));
                Assert.True(
                    ContactNames.EqualsName(job.ContactName, "Harken")
                    || ContactNames.EqualsName(job.ContactName, "Amnon Duul"));
            });
            Assert.Equal(PendingChoiceKinds.StartingJobDiscard, game.PendingChoice?.Kind);

            Assert.True(StartingJobsRules.TryResume(
                game,
                new ChoiceSubmission { Values = player.JobHand.ToList() },
                out var error), error);
            Assert.Equal(2, player.JobHand.Count);
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void Wanted_Men_deals_only_printed_Contacts()
        {
            // "Starting Jobs may only be drawn from Patience, Badger, Niska,
            // Mr. Universe and Fanty & Mingo."
            var game = CreateInteractive("scenario_wanted-men");
            var player = game.CurrentPlayer;
            Assert.Equal(5, player.JobHand.Count);
            var allowed = new[] { "Patience", "Badger", "Niska", "Mr. Universe", "Fanty & Mingo" };
            Assert.All(player.JobHand, id =>
            {
                Assert.True(game.Jobs!.TryGet(id, out var job));
                Assert.Contains(allowed, name => ContactNames.EqualsName(name, job.ContactName));
            });
        }

        [Fact]
        public void Player_may_discard_all_starting_Jobs()
        {
            // Standard Game Set Up: "Players may discard any, or all, of these Starting Jobs."
            var game = CreateInteractive("scenario_king-of-all-londinium");
            Assert.True(StartingJobsRules.TryResume(
                game,
                new ChoiceSubmission { Values = new List<string>() },
                out var error), error);
            Assert.Empty(game.CurrentPlayer.JobHand);
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void Keeping_more_than_three_is_rejected()
        {
            var game = CreateInteractive("scenario_king-of-all-londinium");
            var keep = game.CurrentPlayer.JobHand.Take(4).ToList();
            Assert.False(StartingJobsRules.TryResume(
                game,
                new ChoiceSubmission { Values = keep },
                out var error));
            Assert.Contains("at most 3", error);
            Assert.Equal(PendingChoiceKinds.StartingJobDiscard, game.PendingChoice?.Kind);
            Assert.Equal(5, game.CurrentPlayer.JobHand.Count);
        }

        [Fact]
        public void Two_seats_discard_in_seat_order_before_priming()
        {
            var game = GameSetup.Create(
                new[]
                {
                    new PlayerSeat("p1", "Mal", Persephone, shipId: "ship_serenity", leaderId: "leader_malcolm"),
                    new PlayerSeat("p2", "Zoe", "alliance-qin-shi-huang-r1-01", shipId: "ship_yun-qi", leaderId: "leader_zoe_jetwash")
                },
                new GameSetupOptions
                {
                    ScenarioCardId = "scenario_king-of-all-londinium",
                    InteractiveStartingJobDiscard = true,
                    Rng = new SystemRng(9)
                });

            Assert.Equal("p1", game.PendingChoice?.PlayerId);
            var p1Keep = game.GetPlayer("p1").JobHand.Take(3).ToList();
            Assert.True(StartingJobsRules.TryResume(
                game, new ChoiceSubmission { Values = p1Keep }, out var e1), e1);
            Assert.Equal("p2", game.PendingChoice?.PlayerId);
            Assert.NotNull(game.DeferredSetup);

            var p2Keep = game.GetPlayer("p2").JobHand.Take(2).ToList();
            Assert.True(StartingJobsRules.TryResume(
                game, new ChoiceSubmission { Values = p2Keep }, out var e2), e2);
            Assert.Null(game.PendingChoice);
            Assert.Equal(3, game.GetPlayer("p1").JobHand.Count);
            Assert.Equal(2, game.GetPlayer("p2").JobHand.Count);
            Assert.All(game.SupplyDecks!.Markets, m => Assert.Equal(3, m.Discard.Count));
        }

        private const string SpaceBazaar = "border-red-sun-r3-08";

        private static GameState CreateInteractive(string scenarioId) =>
            GameSetup.Create(
                new[]
                {
                    new PlayerSeat(
                        "p1",
                        "Mal",
                        string.Equals(scenarioId, "scenario_wanted-men", StringComparison.Ordinal)
                            ? SpaceBazaar
                            : Persephone,
                        shipId: "ship_serenity",
                        leaderId: "leader_malcolm")
                },
                new GameSetupOptions
                {
                    ScenarioCardId = scenarioId,
                    InteractiveStartingJobDiscard = true,
                    Rng = new SystemRng(4)
                });
    }
}
