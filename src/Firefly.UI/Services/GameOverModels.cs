using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// Game-over chrome from kernel <see cref="GameState.WinnerId"/> / <see cref="GameState.WinReason"/>.
/// Printed Story Cards: the first player who meets the win condition wins the game
/// (GF9 Winning p.16; Director's Cut p.25).
/// </summary>
public sealed record GameOverView(
    string WinnerId,
    string WinnerName,
    string Reason,
    string StoryName,
    bool Won = true);

public static class GameOverBuilder
{
    public static GameOverView? From(GameState game)
    {
        var result = WinCheck.Current(game);
        if (result != null)
        {
            return new GameOverView(
                result.PlayerId,
                result.PlayerName,
                result.Reason,
                game.Scenario?.Name ?? "Story Card");
        }

        if (!game.SoloDefeat)
            return null;

        var player = game.CurrentPlayer;
        return new GameOverView(
            player.Id,
            player.Name,
            game.WinReason ?? SoloStoryRules.DefeatReason(game),
            game.Scenario?.Name ?? "Story Card",
            Won: false);
    }
}
