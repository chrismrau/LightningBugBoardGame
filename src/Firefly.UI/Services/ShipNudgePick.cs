using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// Two-step VerseMap pick for Nav ship nudge (<see cref="SectorDestinationContexts.ShipNudge"/>).
/// Prefs 2026-12-06: two sequential map clicks; second hop cannot return to the original Sector.
/// </summary>
public static class ShipNudgePick
{
    public static bool IsActive(GameState game) =>
        game.PendingChoice != null
        && string.Equals(
            game.PendingChoice.Kind,
            PendingChoiceKinds.SectorDestination,
            StringComparison.Ordinal)
        && string.Equals(
            game.PendingChoice.ContextId,
            SectorDestinationContexts.ShipNudge,
            StringComparison.Ordinal);

    /// <summary>Nav draw Sector that starts the two-Sector path.</summary>
    public static string? OriginSectorId(DrawnNav? faceUp) => faceUp?.SectorId;

    /// <summary>
    /// Legal highlights: via neighbors when no via staged; dest neighbors (excluding origin) after.
    /// </summary>
    public static IReadOnlyList<string> LegalSectorIds(
        GameState game,
        DrawnNav? faceUp,
        string? stagedViaSectorId)
    {
        if (!IsActive(game))
            return Array.Empty<string>();

        var origin = OriginSectorId(faceUp);
        if (string.IsNullOrWhiteSpace(origin))
            return game.PendingChoice!.Options ?? Array.Empty<string>();

        if (string.IsNullOrWhiteSpace(stagedViaSectorId))
            return NavResolver.EligibleShipNudgeViaSectors(game, origin!);

        return NavResolver.EligibleShipNudgeDestSectors(game, origin!, stagedViaSectorId!);
    }

    public static bool UsesMapPassThrough(PendingChoice? choice) =>
        choice != null
        && string.Equals(choice.Kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal)
        && string.Equals(choice.ContextId, SectorDestinationContexts.ShipNudge, StringComparison.Ordinal);
}
