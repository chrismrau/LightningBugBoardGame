using System;
using Firefly.Core.Cards;
using Firefly.Core.Map;

namespace Firefly.Core.State
{
    public enum WinPhase
    {
        Immediate,
        StartOfTurn,
        EndOfTurn
    }

    public sealed class WinResult
    {
        public string PlayerId { get; }
        public string PlayerName { get; }
        public string Reason { get; }

        public WinResult(string playerId, string playerName, string reason)
        {
            PlayerId = playerId;
            PlayerName = playerName;
            Reason = reason;
        }
    }

    /// <summary>
    /// Story Card victory (GF9 "Winning the Game"): the first player who meets
    /// the printed win condition wins immediately. Last-call / most-credits
    /// stories are evaluated only at EndOfTurn after the table has settled.
    /// </summary>
    public static class WinCheck
    {
        public static WinResult? Refresh(GameState game, WinPhase phase = WinPhase.Immediate)
        {
            if (game.GameOver)
                return Current(game);

            if (game.Scenario != null)
            {
                foreach (var player in game.Players)
                    ClaimAutoGoals(game, player);
            }

            var result = Evaluate(game, phase);
            if (result != null)
            {
                game.WinnerId = result.PlayerId;
                game.WinReason = result.Reason;
            }
            return result;
        }

        public static WinResult? Current(GameState game)
        {
            if (string.IsNullOrEmpty(game.WinnerId))
                return null;
            var player = game.GetPlayer(game.WinnerId);
            return new WinResult(player.Id, player.Name, game.WinReason ?? "Won.");
        }

        public static bool TryCompleteGoal(GameState game, PlayerState player, int number, out string? error)
        {
            error = null;
            var scenario = game.Scenario;
            if (scenario == null)
            {
                error = "No Story Card is in play.";
                return false;
            }
            var goal = scenario.Goal(number);
            if (goal == null)
            {
                error = $"Story Card has no Goal {number}.";
                return false;
            }
            if (player.CompletedGoals.Contains(number))
            {
                error = $"Goal {number} is already complete.";
                return false;
            }
            player.CompletedGoals.Add(number);
            // GF9 / Director's Cut Working Goals: "When you complete a Goal, take a Goal token
            // to mark your progress." Always grant — JSON grantsGoalToken was an oversight for
            // Workable rows (user 2026-09-27). Auto-claim goals still honor GrantsGoalToken.
            player.GoalTokens++;
            Refresh(game);
            return true;
        }

        /// <summary>
        /// Time's Not on Our Side: when Game Length Tokens run out and the Story Card is
        /// incomplete, "the player with the most credits wins."
        /// </summary>
        public static WinResult? ClaimMostCreditsTimeExpired(GameState game)
        {
            if (game.GameOver)
                return Current(game);
            var result = Richest(game, "most credits (time ran out)");
            if (result != null)
            {
                game.WinnerId = result.PlayerId;
                game.WinReason = result.Reason;
            }
            return result;
        }

        public static WinResult? Evaluate(GameState game, WinPhase phase)
        {
            var scenario = game.Scenario;
            if (scenario == null || string.IsNullOrWhiteSpace(scenario.WinType))
                return null;

            switch (scenario.WinType)
            {
                case "firstToCompleteGoal":
                    return FirstWhere(game, p => p.CompletedGoals.Contains(scenario.WinGoal),
                        $"completed Goal {scenario.WinGoal}");
                case "firstAtHavenWithCash":
                    return FirstWhere(game, p => p.Cash >= scenario.WinCash && AtHaven(p),
                        $"reached their Haven with ${scenario.WinCash}");
                case "firstSolidWithDistinctContacts":
                    return FirstWhere(game, p => ActiveAlertRules.CountedSolidCount(game, p) >= scenario.WinCount,
                        $"Solid with {scenario.WinCount} Contacts");
                case "endTurnWithCash":
                    if (phase != WinPhase.EndOfTurn)
                        return null;
                    return FirstWhere(game, p => p.Cash >= scenario.WinCash,
                        $"ended a turn with ${scenario.WinCash}");
                case "firstWithGoalTokens":
                    return FirstWhere(game, p => p.GoalTokens >= scenario.WinGoalTokens,
                        $"collected {scenario.WinGoalTokens} Goal tokens");
                case "firstWithGoalTokensAtStartOfTurn":
                    if (phase != WinPhase.StartOfTurn)
                        return null;
                    var current = game.CurrentPlayer;
                    if (current.GoalTokens >= scenario.WinGoalTokens)
                        return new WinResult(current.Id, current.Name, $"started a turn with {scenario.WinGoalTokens} Goal tokens");
                    return null;
                case "mostCreditsAfterSettlingJobs":
                case "mostCreditsAfterLastCall":
                case "mostCreditsAfterLastCallAndSettlingJobs":
                case "lastContactBonusTriggersLastCallThenMostCredits":
                case "mostCreditsWhenBankEmptyOrHalfAllMoney":
                    if (phase != WinPhase.EndOfTurn)
                        return null;
                    return Richest(game, "most credits");
                case "mostSolidThenHighestCrewValue":
                    if (phase != WinPhase.EndOfTurn)
                        return null;
                    return MostSolidThenCrewValue(game);
                case "deferredConsensus":
                    return null;
                case "selectedSoloGoalBeforeTimeExpires":
                    // Goal 3 can complete during play. Goals 1–2 wait for "End the game".
                    return SoloStoryRules.EvaluateSelectedGoal(
                        game,
                        gameEnd: game.SoloFinalTurnInProgress && phase == WinPhase.EndOfTurn);
                default:
                    return null;
            }
        }

        public static void ClaimAutoGoals(GameState game, PlayerState player)
        {
            var scenario = game.Scenario;
            if (scenario == null)
                return;
            foreach (var goal in scenario.Goals)
            {
                if (player.CompletedGoals.Contains(goal.Number))
                    continue;
                if (!AutoMet(game, player, goal))
                    continue;
                player.CompletedGoals.Add(goal.Number);
                if (goal.GrantsGoalToken)
                    player.GoalTokens++;
            }
        }

        public static bool IsTravelPayGoal(ScenarioGoal goal)
        {
            if (goal == null)
                return false;
            return goal.Type == "travelPayAndWin"
                || goal.Type == "arriveWithGoalTokens"
                || goal.Type == "dealAndPay";
        }

        /// <summary>
        /// Printed travel / pay / arrive Goals have no Skill Test, so FAQ 4.1 p.7
        /// does not require a Work Action. First Time Goal 3: "The first player who
        /// travels to Ezra with two Goal Tokens and then pays the bank $6000 wins."
        /// Jail Break Goal 2 pays Badger; Goal 3 arrives at Three Hills with 2 tokens.
        /// Numbered Goals complete in order (Director's Cut p.25).
        /// </summary>
        public static bool CanFinishTravelPay(
            GameState game,
            string playerId,
            out ScenarioGoal? goal,
            out string? error)
        {
            goal = null;
            error = null;
            var player = game.GetPlayer(playerId);
            if (game.GameOver)
            {
                error = "The game is already over.";
                return false;
            }
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (game.HasPendingEvents)
            {
                error = "Finish the pending event before completing this Goal.";
                return false;
            }
            if (game.Scenario == null)
            {
                error = "No Story Card is in play.";
                return false;
            }

            // FAQ 4.1 p.7: non-Skill Goals complete once requirements are met.
            Refresh(game);

            ScenarioGoal? travelPay = null;
            foreach (var item in game.Scenario.Goals)
            {
                if (!IsTravelPayGoal(item) || player.CompletedGoals.Contains(item.Number))
                    continue;
                if (travelPay == null || item.Number < travelPay.Number)
                    travelPay = item;
            }
            if (travelPay == null)
            {
                error = "This Story Card has no travel/pay Goal to finish.";
                return false;
            }
            goal = travelPay;

            foreach (var prior in game.Scenario.Goals)
            {
                if (prior.Number >= travelPay.Number)
                    continue;
                if (!player.CompletedGoals.Contains(prior.Number))
                {
                    error = $"Must complete Goal {prior.Number} before Goal {travelPay.Number}.";
                    return false;
                }
            }
            if (!MeetsSolidGates(game, player, travelPay, out error))
                return false;
            if (!AtLocation(game.Map, player.SectorId, travelPay.Location))
            {
                error = $"Must be at {travelPay.Location}.";
                return false;
            }
            if (player.GoalTokens < travelPay.GoalTokens)
            {
                error = $"Need {travelPay.GoalTokens} Goal token(s).";
                return false;
            }
            if (player.Cash < travelPay.Pay)
            {
                error = $"Need ${travelPay.Pay}.";
                return false;
            }
            return true;
        }

        public static bool TryFinishTravelPay(GameState game, string playerId, out string? error)
        {
            if (!CanFinishTravelPay(game, playerId, out var goal, out error) || goal == null)
                return false;
            var player = game.GetPlayer(playerId);
            player.Cash -= goal.Pay;
            if (goal.ClearsWarrants)
                player.Warrants = 0;
            return TryCompleteGoal(game, player, goal.Number, out error);
        }

        private static bool MeetsSolidGates(
            GameState game,
            PlayerState player,
            ScenarioGoal goal,
            out string? error)
        {
            error = null;
            foreach (var name in goal.RequiresSolidWith)
            {
                if (ActiveAlertRules.CountsAsSolidWith(game, player, name))
                    continue;
                if (game.Contacts != null && game.Contacts.TryFindByName(name, out var contact)
                    && (ActiveAlertRules.CountsAsSolidWith(game, player, contact.Id)
                        || ActiveAlertRules.CountsAsSolidWith(game, player, contact.Name)))
                    continue;
                error = $"Must be Solid with {name}.";
                return false;
            }
            return true;
        }

        private static bool AutoMet(GameState game, PlayerState player, ScenarioGoal goal)
        {
            switch (goal.Type)
            {
                case "solidWithDistinctContacts":
                    return ActiveAlertRules.CountedSolidCount(game, player) >= Math.Max(1, goal.Count);
                case "cashAndGoalToken":
                    return player.Cash >= goal.Cash && player.GoalTokens >= Math.Max(1, goal.GoalTokens);
                case "cashGrantsGoalToken":
                    return player.Cash >= goal.Cash;
                case "solidWithContacts":
                    return IsSolidWithAll(game, player, goal);
                default:
                    return false;
            }
        }

        private static bool IsSolidWithAll(GameState game, PlayerState player, ScenarioGoal goal)
        {
            foreach (var name in goal.Contacts)
            {
                if (ActiveAlertRules.CountsAsSolidWith(game, player, name))
                    continue;
                if (game.Contacts != null && game.Contacts.TryFindByName(name, out var contact)
                    && ActiveAlertRules.CountsAsSolidWith(game, player, contact.Id))
                    continue;
                return false;
            }
            return goal.Contacts.Count > 0;
        }

        private static bool AtHaven(PlayerState player) =>
            !string.IsNullOrWhiteSpace(player.HavenSectorId)
            && string.Equals(player.SectorId, player.HavenSectorId, StringComparison.Ordinal);

        private static bool AtLocation(SectorMap map, string sectorId, string? location)
        {
            if (string.IsNullOrWhiteSpace(location))
                return true;
            return map.SatisfiesDestination(sectorId, location);
        }

        private static WinResult? FirstWhere(GameState game, Func<PlayerState, bool> pred, string reason)
        {
            foreach (var player in game.Players)
            {
                if (pred(player))
                    return new WinResult(player.Id, player.Name, reason);
            }
            return null;
        }

        private static WinResult? Richest(GameState game, string reason)
        {
            PlayerState? best = null;
            foreach (var player in game.Players)
            {
                if (best == null || player.Cash > best.Cash)
                    best = player;
            }
            return best == null ? null : new WinResult(best.Id, best.Name, reason);
        }

        private static WinResult? MostSolidThenCrewValue(GameState game)
        {
            PlayerState? best = null;
            var bestSolid = -1;
            foreach (var player in game.Players)
            {
                var solid = ActiveAlertRules.CountedSolidCount(game, player);
                if (best == null)
                {
                    best = player;
                    bestSolid = solid;
                    continue;
                }
                if (solid > bestSolid)
                {
                    best = player;
                    bestSolid = solid;
                }
                else if (solid == bestSolid && CrewValue(player) > CrewValue(best))
                {
                    best = player;
                    bestSolid = solid;
                }
            }
            return best == null ? null : new WinResult(best.Id, best.Name, "most Solid Contacts");
        }

        private static int CrewValue(PlayerState player)
        {
            var n = 0;
            foreach (var member in player.Roster.Members)
                n += Math.Max(0, member.Card.Cost);
            return n;
        }
    }
}
