using System.Linq;
using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Awful Lonely in the Big Black printed Story Card.
    /// Setup: 20 Disgruntled Game Length Tokens.
    /// Solo Game Turn: each of the 4 Actions no more than once; Fly ends the turn
    /// and returns a Game Length Token; after 20 tokens, one final turn with no Fly.
    /// Winning: select one Goal before the game begins.
    /// </summary>
    public sealed class AwfulLonelyTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";

        [Fact]
        public void Catalog_parses_solo_timer_and_selectable_goals()
        {
            var card = ScenarioCatalog.LoadDefault().Get("scenario_awful-lonely-in-the-big-black");
            Assert.True(card.Solo);
            Assert.Equal(20, card.GameLengthTokenCount);
            Assert.Equal(4, card.BonusStartingCrewMaxCards);
            Assert.Equal(1000, card.BonusStartingCrewMaxTotalCost);
            Assert.Equal("selectedSoloGoalBeforeTimeExpires", card.WinType);
            Assert.Equal(3, card.SelectableGoals.Count);
            Assert.Equal("solidWithDistinctContacts", card.SelectableGoals[0].Type);
            Assert.Equal(5, card.SelectableGoals[0].Count);
            Assert.Equal("endWithCash", card.SelectableGoals[1].Type);
            Assert.Equal(15000, card.SelectableGoals[1].Cash);
            Assert.Equal("proceedPastMisbehave", card.SelectableGoals[2].Type);
            Assert.Equal(20, card.SelectableGoals[2].Count);
        }

        [Fact]
        public void Setup_starts_twenty_tokens_four_actions_and_waits_for_goal_pick()
        {
            var game = CreateAwful();
            Assert.Equal(20, game.GameLengthTokensRemaining);
            Assert.Equal(4, game.ActionsPerTurn);
            Assert.True(game.SoloFlyEndsTurn);
            Assert.False(game.GameLengthFinalRound);
            Assert.Null(game.SelectedSoloGoal);
            Assert.Equal(PendingChoiceKinds.SoloGoalPick, game.PendingChoice!.Kind);
            Assert.Null(WinCheck.Evaluate(game, WinPhase.Immediate));
        }

        [Fact]
        public void Interactive_setup_offers_bonus_crew_with_decline()
        {
            var game = GameSetup.Create(
                new[]
                {
                    new PlayerSeat("p1", "Mal", Persephone, shipId: "ship_serenity", leaderId: "leader_malcolm")
                },
                new GameSetupOptions
                {
                    ScenarioCardId = "scenario_awful-lonely-in-the-big-black",
                    DealStartingJobs = false,
                    InteractiveBonusStartingCrew = true,
                    Rng = new SystemRng(1)
                });

            Assert.Equal(PendingChoiceKinds.BonusStartingCrew, game.PendingChoice!.Kind);
            Assert.Contains(SoloStoryRules.DeclineOption, game.PendingChoice.Options!);
            Assert.True(
                SoloStoryRules.TryResumeBonusCrew(
                    game,
                    new ChoiceSubmission
                    {
                        Accepted = false,
                        SelectedOptionId = SoloStoryRules.DeclineOption
                    },
                    out var error),
                error);
            Assert.True(game.BonusStartingCrewResolved);
            Assert.Equal(1, game.CurrentPlayer.Roster.Count);
            Assert.Equal(PendingChoiceKinds.SoloGoalPick, game.PendingChoice!.Kind);
        }

        [Fact]
        public void Bonus_crew_select_hires_up_to_four_cards_totaling_one_thousand()
        {
            var game = GameSetup.Create(
                new[]
                {
                    new PlayerSeat("p1", "Mal", Persephone, shipId: "ship_serenity", leaderId: "leader_malcolm")
                },
                new GameSetupOptions
                {
                    ScenarioCardId = "scenario_awful-lonely-in-the-big-black",
                    DealStartingJobs = false,
                    InteractiveBonusStartingCrew = true,
                    Rng = new SystemRng(1)
                });

            var pick = SoloStoryRules.ListBonusCrewCandidates(game)
                .Where(c => c.Cost > 0 && c.Cost <= 1000)
                .OrderBy(c => c.Cost)
                .Take(1)
                .Select(c => c.Id)
                .ToList();
            Assert.NotEmpty(pick);
            var cash = game.CurrentPlayer.Cash;
            Assert.True(
                SoloStoryRules.TryResumeBonusCrew(
                    game,
                    new ChoiceSubmission { SelectedOptionId = pick[0], Values = pick },
                    out var error),
                error);
            Assert.Equal(2, game.CurrentPlayer.Roster.Count);
            Assert.Equal(cash, game.CurrentPlayer.Cash);
        }

        [Fact]
        public void Selecting_a_goal_opens_play()
        {
            var game = CreateAwful();
            Assert.True(
                SoloStoryRules.TryResumeGoalPick(
                    game,
                    new ChoiceSubmission { SelectedOptionId = "2" },
                    out var error),
                error);
            Assert.Equal(2, game.SelectedSoloGoal);
            Assert.Null(game.PendingChoice);
            Assert.True(game.CanTakeAction(TurnAction.Deal, out error), error);
        }

        [Fact]
        public void Four_distinct_actions_are_legal_and_a_repeat_is_not()
        {
            var game = Ready(goal: 2);
            Assert.True(game.TryConsumeAction(TurnAction.Deal, out var error), error);
            Assert.True(game.TryConsumeAction(TurnAction.Buy, out error), error);
            Assert.True(game.TryConsumeAction(TurnAction.Work, out error), error);
            Assert.True(game.TryConsumeAction(TurnAction.Crew, out error), error);
            Assert.False(game.CanTakeAction(TurnAction.Deal, out error));
            Assert.True(game.TurnComplete);
        }

        [Fact]
        public void Mosey_spends_a_token_and_ends_the_turn()
        {
            var game = Ready(goal: 2);
            Assert.True(game.TryConsumeAction(TurnAction.Buy, out var error), error);
            var fly = new FlyAction(new MovementEngine(game.Map));
            Assert.True(fly.TryMosey(game, "p1", Pelorum, out _, out error), error);

            Assert.Equal(Pelorum, game.CurrentPlayer.SectorId);
            Assert.Equal(19, game.GameLengthTokensRemaining);
            Assert.Equal(0, game.ActionsUsedThisTurn);
            Assert.False(game.ActionWasUsed(TurnAction.Fly));
            Assert.False(game.GameLengthFinalRound);
        }

        [Fact]
        public void Twentieth_fly_starts_the_final_turn_without_fly()
        {
            var game = Ready(goal: 2);
            game.GameLengthTokensRemaining = 1;
            var fly = new FlyAction(new MovementEngine(game.Map));
            Assert.True(fly.TryMosey(game, "p1", Pelorum, out _, out var error), error);

            Assert.Equal(0, game.GameLengthTokensRemaining);
            Assert.True(game.GameLengthFinalRound);
            Assert.True(game.SoloFinalTurnInProgress);
            Assert.False(game.CanTakeAction(TurnAction.Fly, out error));
            Assert.Contains("final turn", error, StringComparison.OrdinalIgnoreCase);
            Assert.True(game.CanTakeAction(TurnAction.Deal, out error), error);
            Assert.False(game.GameOver);
        }

        [Fact]
        public void Goal_two_wins_when_the_final_turn_ends_with_fifteen_thousand()
        {
            var game = Ready(goal: 2);
            game.CurrentPlayer.Cash = 15000;
            game.GameLengthTokensRemaining = 1;
            var fly = new FlyAction(new MovementEngine(game.Map));
            Assert.True(fly.TryMosey(game, "p1", Pelorum, out _, out var error), error);
            Assert.False(game.GameOver);

            game.EndTurn();
            Assert.True(game.GameOver);
            Assert.Equal("p1", game.WinnerId);
            Assert.Contains("Goal 2", game.WinReason);
            Assert.False(game.SoloDefeat);
        }

        [Fact]
        public void Goal_two_does_not_win_mid_game_just_for_holding_cash()
        {
            var game = Ready(goal: 2);
            game.CurrentPlayer.Cash = 20000;
            WinCheck.Refresh(game);
            Assert.False(game.GameOver);
            game.EndTurn();
            Assert.False(game.GameOver);
        }

        [Fact]
        public void Goal_one_wins_only_if_solid_with_five_when_the_game_ends()
        {
            var game = Ready(goal: 1);
            var player = game.CurrentPlayer;
            player.BecomeSolid("contact_harken");
            player.BecomeSolid("contact_badger");
            player.BecomeSolid("contact_amnon-duul");
            player.BecomeSolid("contact_patience");
            player.BecomeSolid("contact_niska");
            WinCheck.Refresh(game);
            Assert.False(game.GameOver);

            game.GameLengthTokensRemaining = 1;
            var fly = new FlyAction(new MovementEngine(game.Map));
            Assert.True(fly.TryMosey(game, "p1", Pelorum, out _, out var error), error);
            game.EndTurn();
            Assert.True(game.GameOver);
            Assert.Contains("Goal 1", game.WinReason);
        }

        [Fact]
        public void Goal_three_wins_on_the_twentieth_misbehave_proceed()
        {
            var game = Ready(goal: 3);
            game.MisbehaveCardsProceeded = 19;
            SoloStoryRules.NoteMisbehaveProceed(game);
            Assert.Equal(20, game.MisbehaveCardsProceeded);
            Assert.True(game.GameOver);
            Assert.Contains("Goal 3", game.WinReason);
        }

        [Fact]
        public void Final_turn_without_the_selected_goal_is_a_loss()
        {
            var game = Ready(goal: 2);
            game.CurrentPlayer.Cash = 3000;
            game.GameLengthTokensRemaining = 1;
            var fly = new FlyAction(new MovementEngine(game.Map));
            Assert.True(fly.TryMosey(game, "p1", Pelorum, out _, out var error), error);
            game.EndTurn();
            Assert.True(game.GameOver);
            Assert.True(game.SoloDefeat);
            Assert.Null(game.WinnerId);
            Assert.Contains("Time ran out", game.WinReason);
        }

        [Fact]
        public void Times_not_setup_still_discards_at_turn_start()
        {
            var game = GameSetup.Create(
                new[]
                {
                    new PlayerSeat("p1", "Mal", Persephone, shipId: "ship_serenity", leaderId: "leader_malcolm"),
                    new PlayerSeat("p2", "Zoe", "alliance-qin-shi-huang-r1-01", shipId: "ship_yun-qi", leaderId: "leader_zoe_jetwash")
                },
                new GameSetupOptions
                {
                    SetupCardId = "setup_times-not-on-our-side",
                    ScenarioCardId = "scenario_king-of-all-londinium",
                    DealStartingJobs = false
                });
            Assert.Equal(19, game.GameLengthTokensRemaining);
            Assert.False(game.SoloFlyEndsTurn);
        }

        private static GameState CreateAwful(int? goal = null)
        {
            return GameSetup.Create(
                new[]
                {
                    new PlayerSeat("p1", "Mal", Persephone, shipId: "ship_serenity", leaderId: "leader_malcolm")
                },
                new GameSetupOptions
                {
                    ScenarioCardId = "scenario_awful-lonely-in-the-big-black",
                    DealStartingJobs = false,
                    SoloGoalNumber = goal,
                    Rng = new SystemRng(1)
                });
        }

        private static GameState Ready(int goal) => CreateAwful(goal);
    }
}
