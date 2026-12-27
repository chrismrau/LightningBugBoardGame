using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>UI Fly mode — presentation only; legality stays in the kernel.</summary>
public enum FlyUiMode
{
    None,
    /// <summary>Action bar Fly pressed — choose Mosey vs Full Burn.</summary>
    PickKind,
    Mosey,
    FullBurn,
    /// <summary>Mid Full Burn: pick next adjacent hop or stop early.</summary>
    FullBurnHop,
    /// <summary>
    /// Nav / EDS / Goal / Reaver Contact Evade: click an adjacent legal sector
    /// (GF9: move to adjacent Sector; no extra Nav; Full Stop).
    /// </summary>
    Evade
}

/// <summary>Chrome strip while the seat is picking a Fly move.</summary>
public sealed record FlyChromeView(
    FlyUiMode Mode,
    bool CanFullBurn,
    string? FullBurnBlockReason,
    int DriveRange,
    int MoseyRange,
    int Fuel,
    bool FullBurnRequiresFuel,
    int FullBurnRangeRemaining,
    bool CanStopFullBurn,
    IReadOnlyList<string> LegalSectorIds,
    IReadOnlyList<string> PathSectorIds,
    string? PathDestinationId,
    bool PathReady);

/// <summary>One printable option on a face-up Nav card.</summary>
public sealed record NavOptionView(
    int Index,
    string Label,
    string Details,
    string Outcome);

/// <summary>
/// Compact skill-test chrome (prefs v1: faces + total + band).
/// Faces are the Skill Test d6 (and Thrillin' Heroics Bonus Rolls), not one face per Skill Point.
/// Built from kernel <see cref="SkillCheckResult"/> — never re-rolls.
/// Example: "Talk 7 → rolled 9 (6 + 3 skill) → Keep Flying".
/// </summary>
public sealed record SkillCheckView(
    string Skill,
    int Target,
    IReadOnlyList<int> Faces,
    int Total,
    int SkillPoints,
    int BribeBonus,
    int BribeDollarsPaid,
    bool Success,
    string? BandText)
{
    public string FacesText =>
        Faces.Count == 0 ? "—" : string.Join("+", Faces);

    /// <summary>Die faces plus Skill Points (and Bribes when paid) so the total is readable.</summary>
    public string RollBreakdown
    {
        get
        {
            var parts = new List<string> { FacesText, $"{SkillPoints} skill" };
            if (BribeBonus > 0)
                parts.Add($"{BribeBonus} bribes");
            return string.Join(" + ", parts);
        }
    }

    /// <summary>Compact one-liner for PendingHost strip.</summary>
    public string CompactSummary
    {
        get
        {
            var core = $"{Skill} {Target} → rolled {Total} ({RollBreakdown})";
            if (!string.IsNullOrWhiteSpace(BandText))
                return $"{core} → {BandText.Trim()}";
            return core;
        }
    }

    public static SkillCheckView? From(SkillCheckResult? result, string? bandText)
    {
        if (result == null)
            return null;
        return new SkillCheckView(
            result.Check.Skill.ToString(),
            result.Check.Target,
            result.Roll.Faces.ToList(),
            result.Total,
            result.SkillPoints,
            result.BribeBonus,
            result.BribeDollarsPaid,
            result.Success,
            bandText);
    }
}

/// <summary>Queued / face-up Nav for the PendingHost reveal/resolve happy path.</summary>
public sealed record NavRevealView(
    int QueuedCount,
    bool HasFaceUp,
    string? CardId,
    string? CardName,
    string? CardType,
    string? Region,
    string? SectorId,
    IReadOnlyList<NavOptionView> Options,
    CardFaceView? Face = null,
    SkillCheckView? LastSkill = null)
{
    public bool NeedsReveal => QueuedCount > 0 && !HasFaceUp;
    public bool NeedsResolve => HasFaceUp;
}

/// <summary>Builds Fly legal-sector highlights from kernel movement helpers (no fuel math in the UI).</summary>
public static class FlyLegalBuilder
{
    public static IReadOnlyList<string> MoseyTargets(GameState game, MovementEngine movement)
    {
        var player = game.CurrentPlayer;
        var range = player.GetEffectiveMoseyRange(game);
        if (range <= 1)
            return movement.MoseyDestinations(player.SectorId).ToList();

        var reachable = movement.Pathfinder.Reachable(player.SectorId, range);
        return reachable
            .Where(id => !string.Equals(id, player.SectorId, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>Adjacent legal hops for the active Full Burn (not auto-path destinations).</summary>
    public static IReadOnlyList<string> FullBurnHopTargets(GameState game) =>
        FlyAction.LegalFullBurnHopSectors(game, game.CurrentPlayer);

    /// <summary>
    /// Kernel hop PendingChoice after initiate / Keep Flying. Presentation uses FlyChrome + VerseMap
    /// (same as the first hop) — not PendingHost sector-id widgets.
    /// </summary>
    public static bool IsFullBurnHopPending(GameState game) =>
        game.PendingChoice != null
        && string.Equals(
            game.PendingChoice.Kind,
            PendingChoiceKinds.SectorDestination,
            StringComparison.Ordinal)
        && string.Equals(
            game.PendingChoice.ContextId,
            SectorDestinationContexts.FullBurnHop,
            StringComparison.Ordinal);

    /// <summary>
    /// Kernel Evade PendingChoice (<c>evade</c> / <c>evade:eds</c> / <c>evade:goal-…</c>).
    /// Presentation uses FlyChrome + VerseMap click-to-enter — not PendingHost sector-id widgets.
    /// </summary>
    public static bool IsEvadePending(GameState game) =>
        game.PendingChoice != null
        && string.Equals(
            game.PendingChoice.Kind,
            PendingChoiceKinds.SectorDestination,
            StringComparison.Ordinal)
        && SectorDestinationContexts.IsEvade(game.PendingChoice.ContextId);

    /// <summary>
    /// True when VerseMap + FlyChrome own a SectorDestination pick (Full Burn hop or Evade).
    /// PendingHost must not surface sector-id Options for these contexts.
    /// </summary>
    public static bool IsMapChromeSectorPickPending(GameState game) =>
        IsFullBurnHopPending(game) || IsEvadePending(game);

    /// <summary>Legal Evade destinations from the kernel PendingChoice Options.</summary>
    public static IReadOnlyList<string> EvadeTargets(GameState game)
    {
        if (!IsEvadePending(game))
            return Array.Empty<string>();
        return game.PendingChoice!.Options ?? Array.Empty<string>();
    }

    /// <summary>
    /// Mirror <see cref="FlyAction.TryFullBurn"/> / <see cref="FlyAction.TryStartFullBurn"/>
    /// initiate-fuel gate (no Catalyzer in P3 chrome).
    /// </summary>
    public static bool CanInitiateFullBurn(GameState game, out string? reason)
    {
        reason = null;
        if (!game.CanTakeAction(TurnAction.Fly, out reason))
            return false;

        var player = game.CurrentPlayer;
        var fuelNeeded = player.FullBurnRequiresFuel ? 1 : 0;
        if (player.Fuel < fuelNeeded)
        {
            reason = "Not enough fuel for Full Burn.";
            return false;
        }

        return true;
    }

    public static bool CanStopFullBurn(GameState game) =>
        game.FullBurnRangeRemaining > 0
        && game.FullBurnHopsEnteredThisAction > 0
        && game.PendingNavDraws.Count == 0
        && game.PendingAlertSectors.Count == 0
        && !game.PendingEncounter.HasValue
        && (game.PendingChoice == null
            || (string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.SectorDestination,
                    StringComparison.Ordinal)
                && string.Equals(
                    game.PendingChoice.ContextId,
                    SectorDestinationContexts.FullBurnHop,
                    StringComparison.Ordinal)));

    public static FlyChromeView Build(
        GameState game,
        MovementEngine movement,
        FlyUiMode mode,
        IReadOnlyList<string>? pathPreview)
    {
        var player = game.CurrentPlayer;
        var canBurn = CanInitiateFullBurn(game, out var burnReason);
        var path = pathPreview ?? Array.Empty<string>();

        // Pending Full Burn hop / Evade choices drive map highlights even if chrome mode lagged.
        var hopPending = IsFullBurnHopPending(game);
        var evadePending = IsEvadePending(game);
        if (evadePending)
            mode = FlyUiMode.Evade;
        else if (hopPending && mode is FlyUiMode.None or FlyUiMode.PickKind or FlyUiMode.FullBurn)
            mode = FlyUiMode.FullBurnHop;

        IReadOnlyList<string> legal = mode switch
        {
            FlyUiMode.Mosey => MoseyTargets(game, movement),
            FlyUiMode.FullBurn => FullBurnHopTargets(game),
            FlyUiMode.FullBurnHop => hopPending && game.PendingChoice!.Options != null
                ? game.PendingChoice.Options
                : FullBurnHopTargets(game),
            FlyUiMode.Evade => EvadeTargets(game),
            _ => Array.Empty<string>()
        };

        return new FlyChromeView(
            mode,
            canBurn,
            canBurn ? null : burnReason,
            player.GetEffectiveDriveRange(game),
            player.GetEffectiveMoseyRange(game),
            player.Fuel,
            player.FullBurnRequiresFuel,
            game.FullBurnRangeRemaining,
            CanStopFullBurn(game),
            legal,
            path,
            path.Count >= 2 ? path[^1] : null,
            path.Count >= 2);
    }

    public static NavRevealView FromNav(
        GameState game,
        DrawnNav? faceUp,
        SkillCheckView? lastSkill = null)
    {
        if (faceUp == null)
        {
            return new NavRevealView(
                game.PendingNavDraws.Count,
                false,
                null,
                null,
                null,
                null,
                null,
                Array.Empty<NavOptionView>(),
                LastSkill: lastSkill);
        }

        var options = new List<NavOptionView>(faceUp.Card.Options.Count);
        for (var i = 0; i < faceUp.Card.Options.Count; i++)
        {
            var opt = faceUp.Card.Options[i];
            options.Add(new NavOptionView(
                i,
                string.IsNullOrWhiteSpace(opt.Name) ? $"Option {i + 1}" : opt.Name!,
                opt.Details,
                opt.Outcome.ToString()));
        }

        return new NavRevealView(
            game.PendingNavDraws.Count,
            true,
            faceUp.Card.Id,
            faceUp.Card.Name,
            faceUp.Card.Type,
            faceUp.Region.ToString(),
            faceUp.SectorId,
            options,
            CardFaceBuilder.FromNav(game, faceUp.Card.Id),
            lastSkill);
    }
}

/// <summary>
/// Routes PendingChoice submits that belong to a face-up Nav resolve back through
/// <see cref="NavResolver"/> resume hooks. Plain GameState submits stay for non-Nav waits.
/// </summary>
public static class NavChoiceResume
{
    public static bool TryResume(
        GameState game,
        NavResolver nav,
        ChoiceSubmission submission,
        IRng rng,
        out string? error)
    {
        error = null;
        var kind = game.PendingChoice?.Kind;
        if (kind == null)
        {
            error = "No choice is pending.";
            return false;
        }

        // Emissions Recycler is Fly-scoped (after Nav discard); not NavResolver state.
        if (string.Equals(kind, PendingChoiceKinds.EmissionsFuel, StringComparison.Ordinal))
            return FlyAction.TryResumeEmissionsFuel(game, submission, out _, out error);

        // Full Burn hop pick (after Keep Flying / initiate) — not a Nav card destination.
        if (string.Equals(kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal)
            && string.Equals(
                game.PendingChoice?.ContextId,
                SectorDestinationContexts.FullBurnHop,
                StringComparison.Ordinal))
        {
            var fly = new FlyAction(new MovementEngine(game.Map));
            return fly.TryResumeFullBurnHop(game, submission, out _, out error);
        }

        if (nav.FaceUp == null)
        {
            // Non-Nav SectorDestination resumes (Cry Baby / Flak / Dobson Safe Harbor / Evade).
            if (string.Equals(kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal))
            {
                var contextId = game.PendingChoice?.ContextId ?? "";
                if (string.Equals(contextId, SectorDestinationContexts.CryBaby, StringComparison.Ordinal))
                    return CryBabyAction.TryResumeDestination(game, submission, out error);
                if (string.Equals(contextId, SectorDestinationContexts.FlakGun, StringComparison.Ordinal))
                    return FlakGunAction.TryResumeDestination(game, submission, out error);
                if (SectorDestinationContexts.TryParseSafeHarbor(contextId, out _))
                {
                    var fly = new FlyAction(new MovementEngine(game.Map));
                    return fly.TryResumeDobsonSafeHarbor(game, submission, out error);
                }
                if (string.Equals(contextId, SectorDestinationContexts.EvadeEds, StringComparison.Ordinal))
                    return ElectronicDefenseSuiteAction.TryResumeEvadeContact(game, submission, out error);
                if (string.Equals(contextId, SectorDestinationContexts.Evade, StringComparison.Ordinal))
                    return ReaverContact.TryResumeEvade(game, submission, rng, out _, out error);
                if (string.Equals(contextId, SectorDestinationContexts.WantedMenStart, StringComparison.Ordinal))
                    return WantedMenRules.TryResumeStartPick(game, submission, out error);
            }

            // Mag-Grappler after Salvage finishes Nav first; FaceUp is already clear.
            if (string.Equals(kind, PendingChoiceKinds.MagGrapplerUpgrade, StringComparison.Ordinal))
                return MagGrapplerAction.TryResumeUpgradePick(game, submission, out _, out error);

            // Non-Nav PendingChoice (P2 smoke / other actions) — clear via kernel only.
            return game.TrySubmitChoice(
                game.PendingChoice!.PlayerId,
                submission,
                out _,
                out error);
        }

        if (string.Equals(kind, PendingChoiceKinds.NavPayOrDecline, StringComparison.Ordinal))
            return nav.TryResumeNavPayOrDecline(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.KillVictim, StringComparison.Ordinal))
        {
            if (nav.TryResumeKillVictims(game, submission, out _, out error, rng))
                return true;
            // Mid-Nav Reaver Contact kill suspend uses a different resume entry.
            return nav.TryResumeMidNavReaverKillVictims(game, submission, rng, out _, out error);
        }

        if (string.Equals(kind, PendingChoiceKinds.BribeAmount, StringComparison.Ordinal))
            return nav.TryResumeBribeAmount(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.SkillReroll, StringComparison.Ordinal))
            return nav.TryResumeSkillReroll(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.GiftedSkill, StringComparison.Ordinal))
            return nav.TryResumeGiftedSkill(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.DiscardToReroll, StringComparison.Ordinal))
            return nav.TryResumeDiscardToReroll(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.MedFoamDiscard, StringComparison.Ordinal))
        {
            if (nav.TryResumeMedFoam(game, submission, out _, out error, rng))
                return true;
            return nav.TryResumeMidNavReaverMedFoam(game, submission, rng, out _, out error);
        }

        if (string.Equals(kind, PendingChoiceKinds.GoodsMix, StringComparison.Ordinal))
            return nav.TryResumeGoodsMix(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.NavFakeIdSalvage, StringComparison.Ordinal))
            return nav.TryResumeFakeIdSalvage(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.SectorDestination, StringComparison.Ordinal))
            return nav.TryResumeSectorDestination(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.DiscardShipUpgrade, StringComparison.Ordinal))
            return nav.TryResumeDiscardShipUpgrade(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.NavDiscardGrab, StringComparison.Ordinal))
            return nav.TryResumeDiscardGrab(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.NavSellParts, StringComparison.Ordinal))
            return nav.TryResumeSellParts(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.NavSkillResult, StringComparison.Ordinal))
            return nav.TryResumeSkillResult(game, submission, out _, out error, rng);

        if (string.Equals(kind, PendingChoiceKinds.MagGrapplerUpgrade, StringComparison.Ordinal))
            return MagGrapplerAction.TryResumeUpgradePick(game, submission, out _, out error);

        // Unknown Nav-tied kind: document as gap — clear choice only so the host unblocks;
        // FaceUp remains for a later resolve attempt.
        error =
            $"PendingChoice kind '{kind}' has no Nav resume wired in P3; resolve manually or End Turn.";
        return false;
    }
}
