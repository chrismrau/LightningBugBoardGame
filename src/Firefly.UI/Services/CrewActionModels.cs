using Firefly.Core.Abilities;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>Hotseat Crew-action chrome (Morale Booster / Love Bot).</summary>
public enum CrewUiMode
{
    None,
    PickTarget
}

/// <summary>One Disgruntled crew the printed Action may clear.</summary>
public sealed record CrewClearTargetView(
    string CrewId,
    string Name,
    bool IsLeader);

public sealed record CrewChromeView(
    CrewUiMode Mode,
    IReadOnlyList<CrewClearTargetView> Targets,
    string? StatusHint,
    string? BlockReason);

/// <summary>
/// Crew Action legality and target list. Kernel owns Morale Booster / Love Bot rules;
/// this builder only mirrors those gates for chrome.
/// Emma / Helen / Lucy: “You may use an Action on your turn to remove Disgruntled
/// from a Crew other than Emma/Helen/Lucy.” Love Bot: “You may use an Action on
/// your turn to Remove Disgruntled from a Crew.”
/// Hiring Crew stays a Buy Action (Director’s Cut p.15 / p.18).
/// </summary>
public static class CrewChromeBuilder
{
    public static CrewChromeView Idle() =>
        new(CrewUiMode.None, Array.Empty<CrewClearTargetView>(), null, null);

    public static (bool Ok, string? Reason) Legality(GameState game, bool navFaceUpBlocking = false)
    {
        if (navFaceUpBlocking)
            return (false, "Resolve the face-up Nav card before taking another action.");
        if (!game.CanTakeAction(TurnAction.Crew, out var actionError))
            return (false, actionError);

        var player = game.CurrentPlayer;
        if (!AbilityDispatcher.CanClearDisgruntledAction(game, player))
        {
            return (false,
                "Need Emma, Helen, Lucy, or a carried Love Bot to use an Action to remove Disgruntled.");
        }

        var legal = AbilityDispatcher.LegalMoraleBoosterTargets(game, player);
        if (legal.Count == 0)
            return (false, "No Disgruntled crew can be cleared.");

        return (true, null);
    }

    public static CrewChromeView Build(GameState game)
    {
        var (ok, reason) = Legality(game);
        var player = game.CurrentPlayer;
        var targets = new List<CrewClearTargetView>();
        if (ok)
        {
            foreach (var id in AbilityDispatcher.LegalMoraleBoosterTargets(game, player))
            {
                var member = player.Roster.Find(id);
                if (member == null)
                    continue;
                targets.Add(new CrewClearTargetView(member.Id, member.Name, member.IsLeader));
            }
        }

        var hint = ok
            ? "You may use an Action to remove Disgruntled from a Crew. Confirm a target; cancel does not spend the Action."
            : reason;

        return new CrewChromeView(
            CrewUiMode.PickTarget,
            targets,
            hint,
            ok ? null : reason);
    }
}
