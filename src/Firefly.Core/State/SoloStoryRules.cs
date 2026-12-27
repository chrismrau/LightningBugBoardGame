using System;
using System.Collections.Generic;
using Firefly.Core.Cards;

namespace Firefly.Core.State
{
    /// <summary>
    /// Printed Awful Lonely in the Big Black Story Card (reference scan).
    /// Director's Cut p.54 Flying Solo "can" replace this Solo Game Turn; this
    /// kernel follows the Story Card itself.
    /// </summary>
    public static class SoloStoryRules
    {
        public const int SoloActionsPerTurn = 4;
        public const string WinType = "selectedSoloGoalBeforeTimeExpires";

        public const string GoalPickPrompt =
            "Before the Game begins, select one of the following Goals.";

        public static bool IsActive(GameState game) =>
            game.Scenario != null && IsActive(game.Scenario);

        public static bool IsActive(ScenarioCard scenario) =>
            scenario.Solo
            && string.Equals(scenario.WinType, WinType, StringComparison.Ordinal);

        public static void ApplySetup(GameState game, int? scriptedGoal)
        {
            var scenario = game.Scenario;
            if (scenario == null || !IsActive(scenario))
                return;

            // Card: "In the Solo game, a Turn consists of doing each of the 4 Actions
            // no more than once."
            game.ActionsPerTurn = SoloActionsPerTurn;
            game.SoloFlyEndsTurn = true;

            // Card: "Place a pile of exactly 20 Disgruntled Tokens to the side.
            // These tokens will be used as Game Length Tokens."
            if (scenario.GameLengthTokenCount is int tokens && tokens > 0)
            {
                game.GameLengthTokensRemaining = tokens;
                game.FirstPlayerIndex = game.CurrentPlayerIndex;
                game.GameLengthFinalRound = false;
            }

            if (scriptedGoal is int goal)
            {
                TrySelectGoal(game, game.CurrentPlayer.Id, goal, out _);
                return;
            }

            TrySuspendGoalPick(game, out _);
        }

        public static bool TrySuspendGoalPick(GameState game, out string? error)
        {
            error = null;
            if (!IsActive(game) || game.SelectedSoloGoal != null)
                return false;
            if (game.PendingChoice != null)
                return false;

            var scenario = game.Scenario!;
            var options = new List<string>();
            foreach (var goal in scenario.SelectableGoals)
                options.Add(goal.Number.ToString());

            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.SoloGoalPick,
                contextId: scenario.Id,
                options: options,
                prompt: GoalPickPrompt);
            return game.TrySetPendingChoice(pending, out error);
        }

        public static bool TryResumeGoalPick(
            GameState game,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.SoloGoalPick,
                    StringComparison.Ordinal))
            {
                error = "No solo Goal pick is pending.";
                return false;
            }

            var raw = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(raw) && submission.Values != null && submission.Values.Count > 0)
                raw = submission.Values[0];
            if (!int.TryParse(raw, out var number))
            {
                error = "Select one printed Goal.";
                return false;
            }

            var playerId = game.PendingChoice.PlayerId;
            if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                return false;
            return TrySelectGoal(game, playerId, number, out error);
        }

        public static bool TrySelectGoal(
            GameState game,
            string playerId,
            int number,
            out string? error)
        {
            error = null;
            if (!IsActive(game) || game.Scenario == null)
            {
                error = "This Story Card has no selectable solo Goal.";
                return false;
            }
            if (!string.Equals(game.CurrentPlayer.Id, playerId, StringComparison.Ordinal))
            {
                error = "Only the solo captain selects the Goal.";
                return false;
            }
            if (game.SelectedSoloGoal != null)
            {
                error = "A solo Goal is already selected.";
                return false;
            }

            ScenarioGoal? match = null;
            foreach (var goal in game.Scenario.SelectableGoals)
            {
                if (goal.Number == number)
                {
                    match = goal;
                    break;
                }
            }
            if (match == null)
            {
                error = $"Story Card has no Goal {number}.";
                return false;
            }

            game.SelectedSoloGoal = number;
            WinCheck.Refresh(game);
            return true;
        }

        /// <summary>
        /// Card Goal 3: "Successfully Proceed past 20 or more Misbehave cards.
        /// Set aside Misbehave Cards you Proceed past to track progress."
        /// </summary>
        public static void NoteMisbehaveProceed(GameState game)
        {
            if (!IsActive(game) || game.GameOver)
                return;
            game.MisbehaveCardsProceeded++;
            WinCheck.Refresh(game);
        }

        public static bool CanTakeFly(GameState game, out string? error)
        {
            error = null;
            if (!game.SoloFlyEndsTurn)
                return true;
            if (game.SelectedSoloGoal == null && game.PendingChoice != null
                && string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.SoloGoalPick,
                    StringComparison.Ordinal))
            {
                error = GoalPickPrompt;
                return false;
            }
            // Card: "You may not take a Fly Action on your final turn."
            if (game.GameLengthFinalRound)
            {
                error = "You may not take a Fly Action on your final turn.";
                return false;
            }
            return true;
        }

        /// <summary>
        /// Card: "Whenever you take a Fly Action your turn is over and a new turn begins.
        /// Every time you take a Fly Action you must return a Game Length Token to the bank.
        /// When all 20 Game Length Tokens are gone you may take one final turn."
        /// </summary>
        public static void AfterTableSettled(GameState game)
        {
            if (!game.SoloFlyEndsTurn || game.GameOver)
                return;
            if (!game.ActionWasUsed(TurnAction.Fly))
                return;
            if (game.HasPendingEvents)
                return;
            if (game.FullBurnRangeRemaining > 0)
                return;
            if (game.SoloFlyTokenSpentThisTurn)
                return;

            game.SoloFlyTokenSpentThisTurn = true;
            if (game.GameLengthTokensRemaining is int remaining && remaining > 0)
            {
                game.GameLengthTokensRemaining = remaining - 1;
                if (game.GameLengthTokensRemaining == 0)
                    game.GameLengthFinalRound = true;
            }

            game.EndTurn();
        }

        /// <summary>
        /// Goals 1–2: "End the game Solid with 5 different Contacts" /
        /// "End the game with $15,000 or more". Evaluated when the final turn ends.
        /// Goal 3 is a running Proceed count and may win earlier.
        /// </summary>
        public static void FinishIfFinalTurnEnded(GameState game)
        {
            if (!IsActive(game) || game.GameOver)
                return;
            if (!game.SoloFinalTurnInProgress)
                return;

            var result = EvaluateSelectedGoal(game, gameEnd: true);
            if (result != null)
            {
                game.WinnerId = result.PlayerId;
                game.WinReason = result.Reason;
                return;
            }

            game.SoloDefeat = true;
            game.WinReason = DefeatReason(game);
        }

        public static WinResult? EvaluateSelectedGoal(GameState game, bool gameEnd)
        {
            if (!IsActive(game) || game.Scenario == null || game.SelectedSoloGoal is not int number)
                return null;

            ScenarioGoal? goal = null;
            foreach (var item in game.Scenario.SelectableGoals)
            {
                if (item.Number == number)
                {
                    goal = item;
                    break;
                }
            }
            if (goal == null)
                return null;

            var player = game.CurrentPlayer;
            if (!GoalMet(game, player, goal, gameEnd))
                return null;

            player.CompletedGoals.Add(goal.Number);
            return new WinResult(
                player.Id,
                player.Name,
                $"completed Goal {goal.Number}: {goal.Name}");
        }

        public static bool GoalMet(
            GameState game,
            PlayerState player,
            ScenarioGoal goal,
            bool gameEnd)
        {
            switch (goal.Type)
            {
                case "solidWithDistinctContacts":
                    // "End the game Solid with 5 different Contacts"
                    return gameEnd
                        && ActiveAlertRules.CountedSolidCount(game, player) >= Math.Max(1, goal.Count);
                case "endWithCash":
                    // "End the game with $15,000 or more"
                    return gameEnd && player.Cash >= goal.Cash;
                case "proceedPastMisbehave":
                    // "Successfully Proceed past 20 or more Misbehave cards."
                    return game.MisbehaveCardsProceeded >= Math.Max(1, goal.Count);
                default:
                    return false;
            }
        }

        public static string DefeatReason(GameState game)
        {
            var goal = SelectedGoal(game);
            if (goal == null)
                return "Time ran out before a Goal was completed.";
            return $"Time ran out before Goal {goal.Number}: {goal.Name}.";
        }

        public static ScenarioGoal? SelectedGoal(GameState game)
        {
            if (game.Scenario == null || game.SelectedSoloGoal is not int number)
                return null;
            foreach (var goal in game.Scenario.SelectableGoals)
            {
                if (goal.Number == number)
                    return goal;
            }
            return null;
        }
    }
}
