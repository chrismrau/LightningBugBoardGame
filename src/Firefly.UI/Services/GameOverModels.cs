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
    string StoryName);

public static class GameOverBuilder
{
    public static GameOverView? From(GameState game)
    {
        var result = WinCheck.Current(game);
        if (result == null)
            return null;

        return new GameOverView(
            result.PlayerId,
            result.PlayerName,
            result.Reason,
            game.Scenario?.Name ?? "Story Card");
    }
}
