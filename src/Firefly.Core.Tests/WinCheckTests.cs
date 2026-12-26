using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    public class WinCheckTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Ezra = "border-georgia-r1-02";

        private static GameState Story(string scenarioId, string sectorId = Persephone, int cash = 3000)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", sectorId, cash: cash);
            var game = new GameState(map, new[] { player })
            {
                Scenario = ScenarioCatalog.LoadDefault().Get(scenarioId),
                Contacts = ContactCatalog.LoadDefault()
            };
            return game;
        }

        [Fact]
        public void First_time_captain_parses_three_goals_and_firstToCompleteGoal()
        {
            var card = ScenarioCatalog.LoadDefault().Get("scenario_first-time-in-the-captains-chair");
            Assert.Equal("firstToCompleteGoal", card.WinType);
            Assert.Equal(3, card.WinGoal);
            Assert.Equal(3, card.Goals.Count);
            Assert.Equal("solidWithDistinctContacts", card.Goal(1)!.Type);
            Assert.Equal("travelPayAndWin", card.Goal(3)!.Type);
        }

        [Fact]
        public void Two_solids_claim_makin_friends_and_a_goal_token()
        {
            var game = Story("scenario_first-time-in-the-captains-chair");
            var player = game.CurrentPlayer;
            player.BecomeSolid("contact_harken");
            player.BecomeSolid("contact_amnon-duul");
            WinCheck.Refresh(game);
            Assert.Contains(1, player.CompletedGoals);
            Assert.Equal(1, player.GoalTokens);
            Assert.False(game.GameOver);
        }

        [Fact]
        public void Six_thousand_and_a_token_claim_seein_daylight()
        {
            var game = Story("scenario_first-time-in-the-captains-chair", cash: 6000);
            var player = game.CurrentPlayer;
            player.BecomeSolid("a");
            player.BecomeSolid("b");
            WinCheck.Refresh(game);
            Assert.Contains(1, player.CompletedGoals);
            Assert.Contains(2, player.CompletedGoals);
            Assert.Equal(2, player.GoalTokens);
            Assert.False(game.GameOver);
        }

        [Fact]
        public void Paying_niska_at_ezra_wins_first_time_captain()
        {
            var game = Story("scenario_first-time-in-the-captains-chair", sectorId: Ezra, cash: 12000);
            var player = game.CurrentPlayer;
            player.BecomeSolid("a");
            player.BecomeSolid("b");
            WinCheck.Refresh(game);
            Assert.Equal(2, player.GoalTokens);
            Assert.True(WinCheck.TryFinishTravelPay(game, "p1", out var error), error);
            Assert.True(game.GameOver);
            Assert.Equal("p1", game.WinnerId);
            Assert.Equal(6000, player.Cash);
            Assert.Contains(3, player.CompletedGoals);
        }

        [Fact]
        public void First_time_travel_pay_claims_prior_goals_then_pays_without_a_work_action()
        {
            // First Time Goal 3: travel to Ezra with two Goal Tokens and pay the bank $6000.
            // FAQ 4.1 p.7: no Skill Test, so no Work Action.
            var game = Story("scenario_first-time-in-the-captains-chair", sectorId: Ezra, cash: 12000);
            var player = game.CurrentPlayer;
            player.BecomeSolid("a");
            player.BecomeSolid("b");
            Assert.True(WinCheck.TryFinishTravelPay(game, "p1", out var error), error);
            Assert.True(game.GameOver);
            Assert.Equal(6000, player.Cash);
            Assert.Contains(1, player.CompletedGoals);
            Assert.Contains(2, player.CompletedGoals);
            Assert.Contains(3, player.CompletedGoals);
        }

        [Fact]
        public void First_time_cannot_pay_niska_away_from_ezra()
        {
            var game = Story("scenario_first-time-in-the-captains-chair", cash: 12000);
            var player = game.CurrentPlayer;
            player.BecomeSolid("a");
            player.BecomeSolid("b");
            Assert.False(WinCheck.TryFinishTravelPay(game, "p1", out var error));
            Assert.Contains("Ezra", error);
            Assert.False(game.GameOver);
            Assert.Equal(12000, player.Cash);
        }

        [Fact]
        public void Jail_break_goal_two_pays_badger_and_clears_warrants()
        {
            // Jail Break Goal 2: Solid with Badger, Persephone, pay $5000, clear Warrants.
            var game = Story("scenario_jail-break", cash: 8000);
            var player = game.CurrentPlayer;
            Assert.True(WinCheck.TryCompleteGoal(game, player, 1, out var completeErr), completeErr);
            player.Warrants = 2;
            player.BecomeSolid("contact_badger");
            Assert.True(ScenarioCatalog.LoadDefault().Get("scenario_jail-break").Goal(2)!.ClearsWarrants);
            Assert.True(WinCheck.TryFinishTravelPay(game, "p1", out var error), error);
            Assert.Contains(2, player.CompletedGoals);
            Assert.Equal(3000, player.Cash);
            Assert.Equal(0, player.Warrants);
            Assert.False(game.GameOver);
        }

        [Fact]
        public void Jail_break_goal_two_requires_solid_with_badger()
        {
            var game = Story("scenario_jail-break", cash: 8000);
            var player = game.CurrentPlayer;
            Assert.True(WinCheck.TryCompleteGoal(game, player, 1, out var completeErr), completeErr);
            Assert.False(WinCheck.TryFinishTravelPay(game, "p1", out var error));
            Assert.Contains("Badger", error);
            Assert.DoesNotContain(2, player.CompletedGoals);
        }

        [Fact]
        public void Jail_break_goal_three_arrives_at_three_hills_with_two_tokens()
        {
            var game = Story("scenario_jail-break", sectorId: "border-georgia-r3-07", cash: 3000);
            var player = game.CurrentPlayer;
            Assert.True(WinCheck.TryCompleteGoal(game, player, 1, out var g1), g1);
            player.BecomeSolid("contact_badger");
            player.SectorId = Persephone;
            player.Cash = 8000;
            Assert.True(WinCheck.TryFinishTravelPay(game, "p1", out var payErr), payErr);
            player.SectorId = "border-georgia-r3-07";
            Assert.True(WinCheck.TryFinishTravelPay(game, "p1", out var arriveErr), arriveErr);
            Assert.True(game.GameOver);
            Assert.Contains(3, player.CompletedGoals);
        }

        [Fact]
        public void Any_port_wins_at_haven_with_twelve_thousand()
        {
            var game = Story("scenario_any-port-in-a-storm", cash: 12000);
            var result = WinCheck.Refresh(game);
            Assert.NotNull(result);
            Assert.Equal("p1", result!.PlayerId);
        }

        [Fact]
        public void Any_port_does_not_win_away_from_chosen_haven()
        {
            var game = Story("scenario_any-port-in-a-storm", cash: 12000);
            game.CurrentPlayer.HavenSectorId = "alliance-qin-shi-huang-r1-01"; // Santo
            // Still at Persephone (start) — not Haven.
            Assert.Null(WinCheck.Refresh(game));
            game.CurrentPlayer.SectorId = "alliance-qin-shi-huang-r1-01";
            Assert.NotNull(WinCheck.Refresh(game));
        }

        [Fact]
        public void Down_and_out_needs_five_solids()
        {
            var game = Story("scenario_down-and-out");
            var player = game.CurrentPlayer;
            player.BecomeSolid("1");
            player.BecomeSolid("2");
            player.BecomeSolid("3");
            player.BecomeSolid("4");
            Assert.Null(WinCheck.Refresh(game));
            player.BecomeSolid("5");
            Assert.NotNull(WinCheck.Refresh(game));
        }

        [Fact]
        public void Wanted_men_checks_cash_at_end_of_turn()
        {
            var game = Story("scenario_wanted-men", cash: 20000);
            Assert.Null(WinCheck.Refresh(game, WinPhase.Immediate));
            game.EndTurn();
            Assert.True(game.GameOver);
        }

        [Fact]
        public void Where_the_wind_takes_us_wins_on_three_tokens()
        {
            var game = Story("scenario_where-the-wind-takes-us");
            game.CurrentPlayer.GoalTokens = 3;
            Assert.NotNull(WinCheck.Refresh(game));
        }

        [Fact]
        public void First_time_win_freezes_actions_and_end_turn()
        {
            // First Time Goal 3: "The first player who travels to Ezra with two Goal Tokens
            // and then pays the bank $6000 wins the game."
            var game = Story("scenario_first-time-in-the-captains-chair", sectorId: Ezra, cash: 12000);
            var player = game.CurrentPlayer;
            player.BecomeSolid("a");
            player.BecomeSolid("b");
            Assert.True(WinCheck.TryFinishTravelPay(game, "p1", out var error), error);
            Assert.True(game.GameOver);
            Assert.Equal("p1", game.WinnerId);

            Assert.False(game.CanTakeAction(TurnAction.Fly, out var flyErr));
            Assert.Equal("The game is over.", flyErr);
            Assert.False(game.CanTakeAction(TurnAction.Deal, out _));
            Assert.False(game.CanTakeAction(TurnAction.Work, out _));
            Assert.False(game.CanTakeAction(TurnAction.Buy, out _));

            var seat = game.CurrentPlayerIndex;
            var cash = player.Cash;
            game.EndTurn();
            Assert.Equal(seat, game.CurrentPlayerIndex);
            Assert.Equal("p1", game.WinnerId);
            Assert.Equal(cash, player.Cash);
        }

        [Fact]
        public void King_goal_three_win_freezes_further_play()
        {
            // King Goal 3: "The first player to steal the crown wins the game."
            var game = Story("scenario_king-of-all-londinium");
            var player = game.CurrentPlayer;
            Assert.True(WinCheck.TryCompleteGoal(game, player, 1, out var g1), g1);
            Assert.True(WinCheck.TryCompleteGoal(game, player, 2, out var g2), g2);
            Assert.True(WinCheck.TryCompleteGoal(game, player, 3, out var g3), g3);
            Assert.True(game.GameOver);
            Assert.Equal("p1", game.WinnerId);
            Assert.Contains("Goal 3", game.WinReason);
            Assert.False(game.CanTakeAction(TurnAction.Fly, out var err));
            Assert.Equal("The game is over.", err);
        }
    }
}
