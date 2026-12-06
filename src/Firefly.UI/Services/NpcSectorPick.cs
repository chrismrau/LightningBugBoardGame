using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// Map-click + confirm for Alliance / Reaver (etc.) <see cref="PendingChoiceKinds.SectorDestination"/>
/// picks. Full Burn hop is click-to-enter; NPC moves stage then confirm (2026-12-06 lock).
/// </summary>
public static class NpcSectorPick
{
    /// <summary>
    /// True when the live PendingChoice is an NPC / Alert / upgrade sector destination
    /// that should use VerseMap highlight + confirm (not Full Burn hop or ship nudge).
    /// </summary>
    public static bool IsActive(GameState game)
    {
        var choice = game.PendingChoice;
        if (choice == null
            || !string.Equals(choice.Kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal))
            return false;

        var contextId = choice.ContextId ?? "";
        if (string.Equals(contextId, SectorDestinationContexts.FullBurnHop, StringComparison.Ordinal))
            return false;
        if (string.Equals(contextId, SectorDestinationContexts.ShipNudge, StringComparison.Ordinal))
            return false;
        // Evade (Nav / Goal / EDS / Contact) is click-to-enter like Full Burn — not NPC confirm.
        if (SectorDestinationContexts.IsEvade(contextId))
            return false;

        return true;
    }

    /// <summary>Legal sector ids from the kernel PendingChoice Options (empty when unset).</summary>
    public static IReadOnlyList<string> LegalSectorIds(GameState game)
    {
        if (!IsActive(game))
            return Array.Empty<string>();
        return game.PendingChoice!.Options ?? Array.Empty<string>();
    }

    /// <summary>Whether PendingHost should pass map clicks through the modal backdrop.</summary>
    public static bool UsesMapPassThrough(PendingChoice? choice)
    {
        if (choice == null
            || !string.Equals(choice.Kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal))
            return false;

        var contextId = choice.ContextId ?? "";
        if (string.Equals(contextId, SectorDestinationContexts.ShipNudge, StringComparison.Ordinal))
            return false;
        if (SectorDestinationContexts.IsEvade(contextId))
            return false;

        // NPC destinations: map must stay clickable under the choice chrome.
        // Full Burn hops are excluded from PendingHost (FlyChrome owns them); pass-through is harmless.
        return true;
    }
}
