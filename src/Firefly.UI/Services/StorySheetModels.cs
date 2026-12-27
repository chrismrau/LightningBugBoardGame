using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// Story / Scenario sheet for the playspace. Goal text, completed flags, Goal Tokens,
/// and cash-to-win hints come from kernel <see cref="ScenarioCard"/> + <see cref="PlayerState"/>.
/// WinCheck stays the win authority; this view does not invent win rules.
/// GF9 Game Setup p.3 places the Story Card on the table (G); GF9 Winning p.16:
/// numbered Goals complete in order; completing a Goal takes a Goal token.
/// </summary>
public sealed class StorySheetView
{
    public required string ScenarioId { get; init; }
    public required string Name { get; init; }
    public required string? Duration { get; init; }
    public required string? Audience { get; init; }
    public required string WinText { get; init; }
    public required bool NumberedGoalsInOrder { get; init; }
    public required bool UsesGoalTokens { get; init; }
    public required string? GoalTokenUrl { get; init; }
    public required int GoalTokens { get; init; }
    public required int? GoalTokensToWin { get; init; }
    public required string? CashHint { get; init; }
    public required string? CompactCashHint { get; init; }
    public required int SeatCash { get; init; }
    public required string SeatName { get; init; }
    public required IReadOnlyList<StoryGoalView> Goals { get; init; }
    public required bool GoalsAreSelectable { get; init; }
    public required IReadOnlyList<StorySpecialRuleView> SpecialRules { get; init; }
    public required IReadOnlyList<StorySeatProgressView> SeatProgress { get; init; }
    public required int CompletedGoalCount { get; init; }
    public int? SelectedSoloGoal { get; init; }
    public int? GameLengthTokensRemaining { get; init; }
    public bool SoloFinalTurn { get; init; }
    public int MisbehaveCardsProceeded { get; init; }
    public string? TimerHint { get; init; }
    /// <summary>
    /// Printed travel/pay/arrive Goal finish (FAQ 4.1 p.7: no Work Action without a Skill Test).
    /// Null when the Story has no such open Goal.
    /// </summary>
    public StoryTravelPayFinishView? TravelPayFinish { get; init; }
}

public sealed record StoryTravelPayFinishView(
    int GoalNumber,
    string GoalName,
    string Label,
    bool Enabled,
    string? BlockReason);

public sealed record StoryGoalView(
    int Number,
    string Name,
    bool Completed,
    IReadOnlyList<string> Lines,
    int? CashNeed,
    int? PayNeed,
    int? GoalTokensNeed);

public sealed record StorySpecialRuleView(string Name, string Text);

public sealed record StorySeatProgressView(
    string PlayerId,
    string SeatName,
    int GoalTokens,
    IReadOnlyList<int> CompletedGoalNumbers,
    bool IsCurrent);

public static class StorySheetBuilder
{
    public static StorySheetView From(GameState game)
    {
        var player = game.CurrentPlayer;
        var scenario = game.Scenario;
        if (scenario == null)
        {
            return Empty(player);
        }

        // FAQ 4.1 p.7: non-Skill Goals take a token once requirements are met.
        WinCheck.Refresh(game);
        player = game.CurrentPlayer;

        var goalsAreSelectable = scenario.Goals.Count == 0 && scenario.SelectableGoals.Count > 0;
        var sourceGoals = scenario.Goals.Count > 0 ? scenario.Goals : scenario.SelectableGoals;
        IReadOnlyList<ScenarioGoal> cashGoals = sourceGoals;
        if (goalsAreSelectable)
        {
            cashGoals = game.SelectedSoloGoal is int selected
                ? sourceGoals.Where(g => g.Number == selected).ToList()
                : Array.Empty<ScenarioGoal>();
        }
        var usesTokens = UsesGoalTokens(scenario);
        var goals = sourceGoals
            .Select(g => ToGoal(player, g, goalsAreSelectable, game.SelectedSoloGoal))
            .ToList();

        var seats = game.Players
            .Select(p => new StorySeatProgressView(
                p.Id,
                p.Name,
                p.GoalTokens,
                p.CompletedGoals.OrderBy(n => n).ToList(),
                p.Id == player.Id))
            .ToList();

        return new StorySheetView
        {
            ScenarioId = scenario.Id,
            Name = scenario.Name,
            Duration = scenario.Duration,
            Audience = scenario.Audience,
            WinText = WinText(scenario),
            NumberedGoalsInOrder = scenario.Goals.Count > 1,
            UsesGoalTokens = usesTokens,
            GoalTokenUrl = usesTokens ? TokenArtUrls.Goal : null,
            GoalTokens = player.GoalTokens,
            GoalTokensToWin = WinGoalTokens(scenario),
            CashHint = CashHint(scenario, player, cashGoals),
            CompactCashHint = CompactCashHint(scenario, cashGoals),
            SeatCash = player.Cash,
            SeatName = player.Name,
            Goals = goals,
            GoalsAreSelectable = goalsAreSelectable,
            SpecialRules = scenario.SpecialRules
                .Select(r => new StorySpecialRuleView(r.Name, r.Text))
                .ToList(),
            SeatProgress = seats,
            CompletedGoalCount = goalsAreSelectable
                ? (game.SelectedSoloGoal != null
                    && player.CompletedGoals.Contains(game.SelectedSoloGoal.Value) ? 1 : 0)
                : goals.Count(g => g.Completed),
            SelectedSoloGoal = game.SelectedSoloGoal,
            GameLengthTokensRemaining = game.SoloFlyEndsTurn ? game.GameLengthTokensRemaining : null,
            SoloFinalTurn = game.SoloFinalTurnInProgress,
            MisbehaveCardsProceeded = game.MisbehaveCardsProceeded,
            TimerHint = TimerHint(game),
            TravelPayFinish = TravelPayFinish(game, player, scenario)
        };
    }

    public static bool UsesGoalTokens(ScenarioCard scenario)
    {
        if (scenario.WinGoalTokens > 0)
            return true;
        if (string.Equals(scenario.WinType, "firstWithGoalTokens", StringComparison.Ordinal)
            || string.Equals(scenario.WinType, "firstWithGoalTokensAtStartOfTurn", StringComparison.Ordinal))
            return true;
        foreach (var goal in scenario.Goals.Concat(scenario.SelectableGoals))
        {
            if (goal.GrantsGoalToken || goal.GoalTokens > 0)
                return true;
        }
        // GF9 Winning p.16 Working Goals: numbered Story Goals take a Goal token
        // to mark progress (sample card is The King of All Londinium).
        return scenario.Goals.Count > 0;
    }

    public static string WinText(ScenarioCard scenario)
    {
        var type = scenario.WinType ?? "";
        return type switch
        {
            "firstToCompleteGoal" =>
                $"The first player to complete Goal {scenario.WinGoal} wins.",
            "firstAtHavenWithCash" =>
                $"The first player at their Haven with ${scenario.WinCash:N0} wins.",
            "firstSolidWithDistinctContacts" =>
                $"The first player Solid with {scenario.WinCount} Contacts wins.",
            "endTurnWithCash" =>
                OptionalCashSuffix(
                    $"The first player to end their turn with ${scenario.WinCash:N0} wins.",
                    scenario.WinOptionalCash),
            "firstWithGoalTokens" =>
                $"The first player to collect {scenario.WinGoalTokens} Goal Tokens wins.",
            "firstWithGoalTokensAtStartOfTurn" =>
                $"The first player to start a turn with {scenario.WinGoalTokens} Goal Tokens wins.",
            "mostCreditsAfterSettlingJobs" =>
                "After incomplete Jobs are settled, the player with the most credits wins.",
            "mostCreditsAfterLastCall" =>
                "After Last Call, the player with the most credits wins.",
            "mostCreditsAfterLastCallAndSettlingJobs" =>
                "After Last Call and settling incomplete Jobs, the player with the most credits wins.",
            "lastContactBonusTriggersLastCallThenMostCredits" =>
                "When the last Contact bonus is taken, Last Call begins; the player with the most credits wins.",
            "mostCreditsWhenBankEmptyOrHalfAllMoney" =>
                "The game ends when the bank is empty. A player with more than half of all money may claim victory.",
            "mostSolidThenHighestCrewValue" =>
                "The player with the most Solid Contacts wins; total crew cost breaks ties.",
            "deferredConsensus" =>
                "This Story is resolved by table consensus.",
            "selectedSoloGoalBeforeTimeExpires" =>
                "Before the Game begins, select one Goal. Complete it before time expires.",
            _ => string.IsNullOrWhiteSpace(type)
                ? "The Story Card details how to win."
                : type
        };
    }

    private static StorySheetView Empty(PlayerState player) =>
        new()
        {
            ScenarioId = "",
            Name = "No Story Card",
            Duration = null,
            Audience = null,
            WinText = "No Story Card is in play.",
            NumberedGoalsInOrder = false,
            UsesGoalTokens = false,
            GoalTokenUrl = null,
            GoalTokens = player.GoalTokens,
            GoalTokensToWin = null,
            CashHint = null,
            CompactCashHint = null,
            SeatCash = player.Cash,
            SeatName = player.Name,
            Goals = Array.Empty<StoryGoalView>(),
            GoalsAreSelectable = false,
            SpecialRules = Array.Empty<StorySpecialRuleView>(),
            SeatProgress = Array.Empty<StorySeatProgressView>(),
            CompletedGoalCount = 0,
            SelectedSoloGoal = null,
            GameLengthTokensRemaining = null,
            SoloFinalTurn = false,
            MisbehaveCardsProceeded = 0,
            TimerHint = null,
            TravelPayFinish = null
        };

    private static StoryTravelPayFinishView? TravelPayFinish(
        GameState game,
        PlayerState player,
        ScenarioCard scenario)
    {
        ScenarioGoal? travelPay = null;
        foreach (var goal in scenario.Goals)
        {
            if (!WinCheck.IsTravelPayGoal(goal) || player.CompletedGoals.Contains(goal.Number))
                continue;
            if (travelPay == null || goal.Number < travelPay.Number)
                travelPay = goal;
        }
        if (travelPay == null)
            return null;

        var enabled = WinCheck.CanFinishTravelPay(game, player.Id, out _, out var error);
        return new StoryTravelPayFinishView(
            travelPay.Number,
            travelPay.Name,
            FinishLabel(travelPay),
            enabled,
            enabled ? null : error);
    }

    private static string FinishLabel(ScenarioGoal goal)
    {
        if (goal.Type == "arriveWithGoalTokens")
            return $"Complete Goal {goal.Number}: {goal.Name}";
        if (goal.Pay > 0)
            return $"Pay the bank ${goal.Pay:N0}";
        return $"Complete Goal {goal.Number}: {goal.Name}";
    }

    private static StoryGoalView ToGoal(
        PlayerState player,
        ScenarioGoal goal,
        bool selectable,
        int? selectedSoloGoal)
    {
        var lines = GoalLines(goal);
        var completed = player.CompletedGoals.Contains(goal.Number);
        if (selectable && selectedSoloGoal is int selected && selected != goal.Number)
            completed = false;
        return new StoryGoalView(
            goal.Number,
            goal.Name,
            completed,
            lines,
            goal.Cash > 0 ? goal.Cash : null,
            goal.Pay > 0 ? goal.Pay : null,
            goal.GoalTokens > 0 ? goal.GoalTokens : null);
    }

    private static string? TimerHint(GameState game)
    {
        if (!game.SoloFlyEndsTurn)
            return null;
        if (game.SoloFinalTurnInProgress)
            return "Final turn — no Fly.";
        if (game.GameLengthTokensRemaining is int remaining)
            return remaining == 1
                ? "1 Game Length Token left."
                : $"{remaining} Game Length Tokens left.";
        return null;
    }

    private static List<string> GoalLines(ScenarioGoal goal)
    {
        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(goal.Location))
        {
            lines.Add(string.IsNullOrWhiteSpace(goal.System)
                ? goal.Location!
                : $"{goal.Location}, {goal.System}");
        }

        if (goal.RequiresSolidWith.Count > 0)
            lines.Add("Must be Solid with " + JoinNames(goal.RequiresSolidWith) + ".");

        switch (goal.Type)
        {
            case "solidWithDistinctContacts":
                lines.Add($"Be Solid with {Math.Max(1, goal.Count)} different Contacts.");
                break;
            case "cashAndGoalToken":
                lines.Add($"Have ${goal.Cash:N0} and {Math.Max(1, goal.GoalTokens)} Goal Token"
                    + (Math.Max(1, goal.GoalTokens) == 1 ? "." : "s."));
                break;
            case "cashGrantsGoalToken":
                lines.Add($"Have ${goal.Cash:N0}.");
                break;
            case "solidWithContacts":
                lines.Add("Be Solid with " + JoinNames(goal.Contacts) + ".");
                break;
            case "travelPayAndWin":
                lines.Add($"Travel here with {goal.GoalTokens} Goal Tokens and pay the bank ${goal.Pay:N0}.");
                break;
            case "dealAndPay":
                lines.Add($"Pay the bank ${goal.Pay:N0}.");
                break;
            case "arriveWithGoalTokens":
                lines.Add($"Arrive here with {goal.GoalTokens} Goal Tokens.");
                break;
            case "endWithCash":
                lines.Add($"End the game with ${goal.Cash:N0} or more.");
                break;
            case "proceedPastMisbehave":
                lines.Add($"Successfully Proceed past {goal.Count} or more Misbehave cards.");
                break;
        }

        if (goal.Misbehave > 0)
            lines.Add($"Misbehave {goal.Misbehave}.");

        if (goal.Boarding != null)
        {
            var boardSkill = goal.Boarding.Skill is { } bs ? $" {SkillLabel(bs)}" : "";
            lines.Add($"Boarding{boardSkill}: {goal.Boarding.BotchedRange} Botched, {goal.Boarding.SuccessRange} success.");
        }

        if (goal.Skill is { } skill && goal.Target > 0)
            lines.Add($"{SkillLabel(skill)} {goal.Target}.");

        if (goal.Bands.Count > 0)
        {
            foreach (var band in goal.Bands)
                lines.Add($"{band.Range}: {band.Text}");
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(goal.Fail))
                lines.Add(goal.Fail!);
            if (!string.IsNullOrWhiteSpace(goal.Success))
                lines.Add(goal.Success!);
        }

        if (goal.GrantsGoalToken)
            lines.Add("After completing this Goal, take a Goal Token.");

        return lines;
    }

    private static string? CashHint(ScenarioCard scenario, PlayerState player, IReadOnlyList<ScenarioGoal> goals)
    {
        var parts = new List<string>();
        if (scenario.WinCash > 0)
        {
            var need = scenario.WinCash;
            parts.Add(player.Cash >= need
                ? $"Cash to win: ${need:N0} (you have ${player.Cash:N0})."
                : $"Cash to win: ${need:N0}. You have ${player.Cash:N0}.");
            if (scenario.WinOptionalCash > need)
                parts.Add($"Optional: ${scenario.WinOptionalCash:N0}.");
        }

        foreach (var goal in goals)
        {
            if (goal.Cash > 0 && goal.Cash != scenario.WinCash)
                parts.Add($"Goal {goal.Number} needs ${goal.Cash:N0}.");
            if (goal.Pay > 0)
                parts.Add($"Goal {goal.Number} pays the bank ${goal.Pay:N0}.");
        }

        return parts.Count == 0 ? null : string.Join(" ", parts);
    }

    private static string? CompactCashHint(ScenarioCard scenario, IReadOnlyList<ScenarioGoal> goals)
    {
        if (scenario.WinCash > 0)
            return $"${scenario.WinCash:N0}";
        foreach (var goal in goals)
        {
            if (goal.Cash > 0)
                return $"Goal {goal.Number}: ${goal.Cash:N0}";
            if (goal.Pay > 0)
                return $"Goal {goal.Number}: pay ${goal.Pay:N0}";
        }
        return null;
    }

    private static int? WinGoalTokens(ScenarioCard scenario) =>
        scenario.WinGoalTokens > 0 ? scenario.WinGoalTokens : null;

    private static string OptionalCashSuffix(string text, int optionalCash) =>
        optionalCash > 0 ? $"{text} Optional: ${optionalCash:N0}." : text;

    private static string JoinNames(IReadOnlyList<string> names) =>
        names.Count switch
        {
            0 => "",
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            _ => string.Join(", ", names.Take(names.Count - 1)) + ", and " + names[^1]
        };

    private static string SkillLabel(Skill skill) => skill switch
    {
        Skill.Talk => "Talk",
        Skill.Tech => "Tech",
        Skill.Fight => "Fight",
        _ => skill.ToString()
    };
}
