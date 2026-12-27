using System;
using System.Collections.Generic;
using System.Linq;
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

        public const string BonusCrewPrompt =
            "In addition to selecting your Leader, you may also select up to 4 Crew cards from any deck - up to a total value of $1000.";

        public const string DeclineOption = "decline";

        public static bool IsActive(GameState game) =>
            game.Scenario != null && IsActive(game.Scenario);

        public static bool IsActive(ScenarioCard scenario) =>
            scenario.Solo
            && string.Equals(scenario.WinType, WinType, StringComparison.Ordinal);

        public static void ApplySetup(
            GameState game,
            int? scriptedGoal,
            bool interactiveBonusCrew = false,
            IList<string>? scriptedBonusCrewIds = null)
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

            if (!game.BonusStartingCrewResolved)
            {
                if (scriptedBonusCrewIds != null)
                {
                    TryTakeBonusCrew(game, scriptedBonusCrewIds, out _);
                }
                else if (interactiveBonusCrew)
                {
                    TrySuspendBonusCrew(game, out _);
                    return;
                }
                else
                {
                    // Headless / kernel tests: printed "may" defaults to Decline.
                    game.BonusStartingCrewResolved = true;
                }
            }

            if (scriptedGoal is int goal)
            {
                TrySelectGoal(game, game.CurrentPlayer.Id, goal, out _);
                return;
            }

            TrySuspendGoalPick(game, out _);
        }

        public static bool TrySuspendBonusCrew(GameState game, out string? error)
        {
            error = null;
            if (!IsActive(game) || game.BonusStartingCrewResolved)
                return false;
            if (game.PendingChoice != null)
                return false;

            var options = new List<string> { DeclineOption };
            foreach (var card in ListBonusCrewCandidates(game))
                options.Add(card.Id);

            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.BonusStartingCrew,
                contextId: game.Scenario!.Id,
                options: options,
                prompt: BonusCrewPrompt);
            return game.TrySetPendingChoice(pending, out error);
        }

        public static bool TryResumeBonusCrew(
            GameState game,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.BonusStartingCrew,
                    StringComparison.Ordinal))
            {
                error = "No bonus starting Crew choice is pending.";
                return false;
            }

            var playerId = game.PendingChoice.PlayerId;
            var decline = submission.Accepted == false
                || string.Equals(submission.SelectedOptionId, DeclineOption, StringComparison.OrdinalIgnoreCase)
                || (submission.Values == null || submission.Values.Count == 0)
                    && string.IsNullOrWhiteSpace(submission.Value);
            if (!decline && submission.Values != null && submission.Values.Count == 1
                && string.Equals(submission.Values[0], DeclineOption, StringComparison.OrdinalIgnoreCase))
                decline = true;

            if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                return false;

            if (decline)
            {
                game.BonusStartingCrewResolved = true;
            }
            else
            {
                var ids = submission.Values ?? Array.Empty<string>();
                if (ids.Count == 0 && !string.IsNullOrWhiteSpace(submission.Value))
                    ids = new[] { submission.Value! };
                if (!TryTakeBonusCrew(game, ids, out error))
                    return false;
            }

            if (game.SelectedSoloGoal == null)
                TrySuspendGoalPick(game, out _);
            return true;
        }

        public static IReadOnlyList<SupplyCard> ListBonusCrewCandidates(GameState game)
        {
            var list = new List<SupplyCard>();
            if (game.SupplyDecks == null)
                return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var market in game.SupplyDecks.Markets)
            {
                foreach (var card in market.Deck.Concat(market.Discard))
                {
                    if (card.Kind != SupplyKind.Crew)
                        continue;
                    if (!seen.Add(card.Id))
                        continue;
                    list.Add(card);
                }
            }
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        public static bool TryTakeBonusCrew(
            GameState game,
            IList<string> cardIds,
            out string? error)
        {
            error = null;
            var scenario = game.Scenario;
            if (scenario == null || !IsActive(scenario))
            {
                error = "Bonus starting Crew is not part of this Story.";
                return false;
            }
            if (game.BonusStartingCrewResolved)
            {
                error = "Bonus starting Crew was already resolved.";
                return false;
            }

            var maxCards = scenario.BonusStartingCrewMaxCards > 0 ? scenario.BonusStartingCrewMaxCards : 4;
            var maxCost = scenario.BonusStartingCrewMaxTotalCost > 0 ? scenario.BonusStartingCrewMaxTotalCost : 1000;
            if (cardIds.Count > maxCards)
            {
                error = $"Select at most {maxCards} Crew cards.";
                return false;
            }

            var player = game.CurrentPlayer;
            var chosen = new List<SupplyCard>();
            var total = 0;
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in cardIds)
            {
                if (string.IsNullOrWhiteSpace(id) || !used.Add(id))
                {
                    error = "Each bonus Crew card may be selected once.";
                    return false;
                }
                if (!TryFindSupplyCrew(game, id, out var card) || card == null)
                {
                    error = $"Crew '{id}' is not in any Supply deck.";
                    return false;
                }
                total += Math.Max(0, card.Cost);
                chosen.Add(card);
            }
            if (total > maxCost)
            {
                error = $"Bonus starting Crew total value cannot exceed ${maxCost}.";
                return false;
            }
            if (player.Roster.Count + chosen.Count > player.Roster.MaxCrew)
            {
                error = $"Roster is full ({player.Roster.MaxCrew}).";
                return false;
            }

            foreach (var card in chosen)
            {
                if (!TryTakeSupplyCrew(game, card.Id, out var taken) || taken == null)
                {
                    error = $"Could not take Crew '{card.Id}' from Supply.";
                    return false;
                }
                if (!BuyActionGive(game, player, taken, out error))
                    return false;
            }

            game.BonusStartingCrewResolved = true;
            return true;
        }

        private static bool BuyActionGive(
            GameState game,
            PlayerState player,
            SupplyCard card,
            out string? error)
        {
            return Firefly.Core.Actions.BuyAction.TryGiveSupply(
                game, player, card, player.SectorId, out error);
        }

        private static bool TryFindSupplyCrew(GameState game, string cardId, out SupplyCard? card)
        {
            card = null;
            if (game.SupplyDecks == null)
                return false;
            foreach (var market in game.SupplyDecks.Markets)
            {
                foreach (var existing in market.Deck.Concat(market.Discard))
                {
                    if (existing.Kind == SupplyKind.Crew
                        && string.Equals(existing.Id, cardId, StringComparison.OrdinalIgnoreCase))
                    {
                        card = existing;
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool TryTakeSupplyCrew(GameState game, string cardId, out SupplyCard? card)
        {
            card = null;
            if (game.SupplyDecks == null)
                return false;
            foreach (var market in game.SupplyDecks.Markets)
            {
                if (market.TryTakeFromDeckOrDiscard(cardId, out var taken)
                    && taken.Kind == SupplyKind.Crew)
                {
                    card = taken;
                    return true;
                }
            }
            return false;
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
            if (game.GameLengthFinalRound || game.SoloFinalTurnInProgress)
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
