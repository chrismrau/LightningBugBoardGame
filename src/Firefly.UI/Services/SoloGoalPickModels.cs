using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.UI.Services;

public sealed class SoloGoalPickView
{
    public required string PlayerName { get; init; }
    public required string Prompt { get; init; }
    public required IReadOnlyList<SoloGoalPickOptionView> Goals { get; init; }
}

public sealed record SoloGoalPickOptionView(
    int Number,
    string Name,
    IReadOnlyList<string> Lines);

public static class SoloGoalPickBuilder
{
    public static SoloGoalPickView? From(GameState game)
    {
        if (game.GameOver
            || game.PendingChoice == null
            || !string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.SoloGoalPick,
                StringComparison.Ordinal)
            || game.Scenario == null)
        {
            return null;
        }

        var sheet = StorySheetBuilder.From(game);
        var goals = sheet.Goals
            .Select(g => new SoloGoalPickOptionView(g.Number, g.Name, g.Lines))
            .ToList();
        return new SoloGoalPickView
        {
            PlayerName = game.CurrentPlayer.Name,
            Prompt = game.PendingChoice.Prompt ?? SoloStoryRules.GoalPickPrompt,
            Goals = goals
        };
    }
}
