using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>One button on the bottom action bar (legal-first via kernel <see cref="GameState.CanTakeAction"/>).</summary>
public sealed record ActionButtonView(
    string Id,
    string Label,
    bool Enabled,
    string? DisabledReason,
    TurnAction? TurnAction,
    ActionChromeKind Kind);

public enum ActionChromeKind
{
    TurnAction,
    ShoreLeave,
    BetterOffer,
    EndTurn
}

/// <summary>What the pending host should show right now (banner + optional choice payload).</summary>
public sealed record EncounterView(
    string TokenKind,
    string? SectorId,
    string? SubjectPlayerId,
    string Prompt,
    IReadOnlyList<EncounterOptionView> Options);

public sealed record EncounterOptionView(string Id, string Label, string? Detail = null);

public sealed record AlertTokensPendingView(
    int SectorCount,
    string? FirstSectorId,
    string Prompt,
    CardFaceView? ActiveAlertFace = null);

public sealed record PendingHostView(
    bool HasPending,
    string PriorityLabel,
    string Summary,
    PendingQueueKind QueueKind,
    PendingChoiceView? Choice,
    NavRevealView? Nav = null,
    MisbehaveRevealView? Misbehave = null,
    EncounterView? Encounter = null,
    AlertTokensPendingView? AlertTokens = null,
    SkillCheckView? LastSkill = null);

public enum PendingQueueKind
{
    None,
    Alerts,
    Encounter,
    Nav,
    Misbehave,
    GoalWork,
    Choice
}

/// <summary>Immutable PendingChoice projection for Blazor (no live GameState refs).</summary>
public sealed record PendingChoiceView(
    string PlayerId,
    string Kind,
    string? ContextId,
    string? Prompt,
    IReadOnlyList<string>? Options,
    ChoiceWidgetMode WidgetMode,
    CardFaceView? ContextFace = null);

/// <summary>
/// Pending banner priority per playspace plan: Alerts → Encounter → Nav → Misbehave/Goal → Choice.
/// When a <see cref="PendingChoice"/> is set mid-resolve it still wins the interactive host
/// (player must answer), but the sticky label follows queue priority when no choice is open.
/// </summary>
public static class PendingHostBuilder
{
    /// <param name="navFaceUp">
    /// Session-owned face-up Nav (not on GameState). Counts as pending until resolved.
    /// </param>
    /// <param name="lastSkill">
    /// Last Nav skill roll from the session NavResolver (faces/total/band chrome).
    /// </param>
    public static PendingHostView From(
        GameState game,
        DrawnNav? navFaceUp = null,
        SkillCheckView? lastSkill = null)
    {
        var navView = FlyLegalBuilder.FromNav(game, navFaceUp, lastSkill);
        var misbehaveView = WorkChromeBuilder.FromPending(game);
        var hasNavPending = game.PendingNavDraws.Count > 0 || navFaceUp != null;

        var encounterView = BuildEncounter(game);
        var alertTokensView = game.PendingAlertSectors.Count > 0
            ? new AlertTokensPendingView(
                game.PendingAlertSectors.Count,
                game.PendingAlertSectors[0],
                $"Resolve Alert Tokens in {game.PendingAlertSectors.Count} sector(s) before Nav (Blue Sun).",
                game.AllianceAlertDeck?.Active != null
                    ? CardFaceBuilder.FromAlert(game, game.AllianceAlertDeck.Active.Id)
                    : null)
            : null;

        // Full Burn hop / Evade PendingChoice are owned by FlyChrome + VerseMap.
        // Do not surface sector-id option lists / ContextId in PendingHost.
        var fullBurnHopOnly =
            FlyLegalBuilder.IsFullBurnHopPending(game)
            && game.PendingAlertSectors.Count == 0
            && !game.PendingEncounter.HasValue
            && !hasNavPending
            && game.PendingMisbehave == null
            && game.PendingGoalWork == null;
        // Evade may still have FaceUp Nav / Encounter / Goal Work mid-resolve — FlyChrome owns the pick.
        var evadeMapOwned = FlyLegalBuilder.IsEvadePending(game);

        if ((!game.HasPendingEvents && navFaceUp == null) || fullBurnHopOnly || evadeMapOwned)
        {
            return new PendingHostView(
                false,
                "",
                "",
                PendingQueueKind.None,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        PendingChoiceView? choice = null;
        // Starting Jobs discard is owned by StartingJobsChrome (card faces + keep).
        var startingJobsDiscard = game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.StartingJobDiscard,
                StringComparison.Ordinal);

        if (startingJobsDiscard
            && game.PendingAlertSectors.Count == 0
            && !game.PendingEncounter.HasValue
            && !hasNavPending
            && game.PendingMisbehave == null
            && game.PendingGoalWork == null)
        {
            return new PendingHostView(
                false,
                "",
                "",
                PendingQueueKind.None,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        if (game.PendingChoice != null && !FlyLegalBuilder.IsMapChromeSectorPickPending(game))
        {
            var pc = game.PendingChoice;
            // Prefer the live face-up Nav / Misbehave when a mid-resolve choice is open.
            var contextFace = navView.Face
                ?? misbehaveView.Face
                ?? CardFaceBuilder.TryBuildFromContext(game, pc.Kind, pc.ContextId);
            choice = new PendingChoiceView(
                pc.PlayerId,
                pc.Kind,
                pc.ContextId,
                pc.Prompt,
                pc.Options,
                ChoiceWidgetRegistry.ModeFor(pc.Kind, pc.Options),
                contextFace);
        }

        // Interactive choice always surfaces in the host when present (except map-chrome picks).
        if (choice != null)
        {
            return new PendingHostView(
                true,
                "Choice",
                choice.Prompt ?? $"PendingChoice: {choice.Kind}",
                PendingQueueKind.Choice,
                choice,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        if (game.PendingAlertSectors.Count > 0)
        {
            return new PendingHostView(
                true,
                "Alert Tokens",
                $"Alert Tokens ({game.PendingAlertSectors.Count}) — resolve before other actions",
                PendingQueueKind.Alerts,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        if (game.PendingEncounter.HasValue)
        {
            var encSummary = encounterView?.Prompt
                ?? $"Encounter: {game.PendingEncounter}";
            return new PendingHostView(
                true,
                "Encounter",
                encSummary,
                PendingQueueKind.Encounter,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        if (hasNavPending)
        {
            var summary = navFaceUp != null
                ? $"Nav: {navFaceUp.Card.Name} — choose an option"
                : $"Nav draws ({game.PendingNavDraws.Count}) — reveal to resolve";
            return new PendingHostView(
                true,
                "Nav",
                summary,
                PendingQueueKind.Nav,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        if (game.PendingMisbehave != null)
        {
            var summary = misbehaveView.HasFaceUp
                ? $"Misbehave: {misbehaveView.CardName} — {misbehaveView.Remaining} remaining"
                : $"Misbehave ({misbehaveView.Remaining}) — reveal to resolve";
            return new PendingHostView(
                true,
                "Misbehave",
                summary,
                PendingQueueKind.Misbehave,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        if (game.PendingGoalWork != null)
        {
            return new PendingHostView(
                true,
                "Goal Work",
                $"Goal {game.PendingGoalWork.GoalNumber} — {game.PendingGoalWork.Phase}",
                PendingQueueKind.GoalWork,
                null,
                navView,
                misbehaveView,
                encounterView,
                alertTokensView,
                lastSkill);
        }

        return new PendingHostView(
            true, "Pending", "Pending events", PendingQueueKind.None, null,
            navView, misbehaveView, encounterView, alertTokensView, lastSkill);
    }

    private static EncounterView? BuildEncounter(GameState game)
    {
        if (!game.PendingEncounter.HasValue)
            return null;

        var kind = game.PendingEncounter.Value;
        var sector = game.PendingEncounterSectorId;
        var subject = game.PendingEncounterPlayerId;
        var options = new List<EncounterOptionView>();

        switch (kind)
        {
            case Firefly.Core.Movement.TokenKind.OperativeCorvette:
            {
                var player = game.CurrentPlayer;
                var wanted = player.Roster.WantedMembers();
                if (wanted.Count == 0)
                {
                    options.Add(new EncounterOptionView(
                        "resolve",
                        "Resolve Corvette Contact",
                        "Discard Fugitive Tokens not in Stash; Full Stop if Flying."));
                }
                else
                {
                    foreach (var member in wanted)
                    {
                        options.Add(new EncounterOptionView(
                            member.Id,
                            $"Remove {member.Name}",
                            "Wanted crew removed from play (Corvette Contact)."));
                    }
                }
                return new EncounterView(
                    kind.ToString(),
                    sector,
                    subject,
                    "Operative's Corvette Contact — Outlaw ship",
                    options);
            }
            case Firefly.Core.Movement.TokenKind.AllianceCruiser:
                var nabbed = game.Scenario != null && game.Scenario.CruiserContactRemovesHighestCostCrew;
                options.Add(new EncounterOptionView(
                    "board",
                    "Resolve Cruiser boarding",
                    nabbed
                        ? "Pay fine, clear warrants, seize Contraband / Fugitive Tokens. Nabbed!: remove your highest cost Crew member."
                        : "Pay fine, clear warrants, seize Contraband / Fugitive Tokens."));
                if (ActiveAlertRules.CanUseIncarcerationOrder(game, AllianceCruiserContact.Subject(game)))
                {
                    foreach (var member in AllianceCruiserContact.Subject(game).Roster.WantedMembers())
                    {
                        options.Add(new EncounterOptionView(
                            "incarcerate:" + member.Id,
                            $"Incarceration Order · {member.Name}",
                            "Waive one warrant by removing Wanted crew (Active Alert)."));
                    }
                }
                return new EncounterView(
                    kind.ToString(),
                    sector,
                    subject,
                    "Alliance Cruiser Contact",
                    options);
            case Firefly.Core.Movement.TokenKind.ReaverCutter:
                // Reaver Contact Evade: SectorDestination evade ContextIds use FlyChrome map pick.
                return new EncounterView(
                    kind.ToString(),
                    sector,
                    subject,
                    "Reaver Cutter Contact — click an adjacent sector to Evade",
                    Array.Empty<EncounterOptionView>());
            default:
                return new EncounterView(
                    kind.ToString(),
                    sector,
                    subject,
                    $"Encounter: {kind}",
                    Array.Empty<EncounterOptionView>());
        }
    }
}

/// <summary>Builds action-bar buttons from kernel legality only — no client-side rules.</summary>
public static class ActionBarBuilder
{
    private static readonly TurnAction[] TurnActions =
    {
        TurnAction.Fly,
        TurnAction.Deal,
        TurnAction.Work,
        TurnAction.Buy,
        TurnAction.Crew
    };

    /// <param name="navFaceUpBlocking">
    /// True when a Nav card is face-up on the session resolver (GameState.HasPendingEvents
    /// does not see FaceUp). Blocks turn actions the same way queued Nav draws do.
    /// </param>
    public static IReadOnlyList<ActionButtonView> Build(GameState game, bool navFaceUpBlocking = false)
    {
        var list = new List<ActionButtonView>(TurnActions.Length + 3);
        var faceUpBlock = navFaceUpBlocking
            ? "Resolve the face-up Nav card before taking another action."
            : null;

        foreach (var action in TurnActions)
        {
            var ok = game.CanTakeAction(action, out var error);
            if (ok && faceUpBlock != null)
            {
                ok = false;
                error = faceUpBlock;
            }
            // Crew Action is printed as “use an Action” on Emma/Helen/Lucy and Love Bot.
            // Hide the button unless that Action can actually clear a Disgruntled crew.
            if (ok && action == TurnAction.Crew)
            {
                var (crewOk, crewReason) = CrewChromeBuilder.Legality(game, navFaceUpBlocking);
                ok = crewOk;
                error = crewReason;
            }
            var label = action.ToString();
            if (!ok && action == TurnAction.Fly && game.SoloFinalTurnInProgress)
                label = "Fly (final turn)";
            list.Add(new ActionButtonView(
                action.ToString().ToLowerInvariant(),
                label,
                ok,
                ok ? null : error,
                action,
                ActionChromeKind.TurnAction));
        }

        // Shore Leave consumes Buy (GF9 / AGENTS.md). Legality mirrors ShoreLeaveAction gates.
        {
            var (ok, reason) = EconomyChromeBuilder.ShoreLeaveLegality(game, navFaceUpBlocking);
            list.Add(new ActionButtonView(
                "shore-leave",
                "Shore Leave",
                ok,
                ok ? null : reason,
                TurnAction.Buy,
                ActionChromeKind.ShoreLeave));
        }

        // A Better Offer is not an action (FAQ 4.1 p.1). Enabled only when a legal poach target exists.
        {
            var (ok, reason) = BetterOfferLegality(game);
            list.Add(new ActionButtonView(
                "better-offer",
                "A Better Offer",
                ok,
                ok ? null : reason,
                null,
                ActionChromeKind.BetterOffer));
        }

        // EndTurn allowed with 0/1/2 actions (GF9 BBG p.6 "may take 2 Actions").
        // After a printed Story win the game is over — freeze EndTurn too.
        var gameOver = game.GameOver;
        var startingJobs = game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.StartingJobDiscard,
                StringComparison.Ordinal);
        var soloGoalPick = game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.SoloGoalPick,
                StringComparison.Ordinal);
        var bonusCrew = game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.BonusStartingCrew,
                StringComparison.Ordinal);
        list.Add(new ActionButtonView(
            "end-turn",
            "End Turn",
            Enabled: !gameOver && !startingJobs && !soloGoalPick && !bonusCrew,
            DisabledReason: gameOver
                ? "The game is over."
                : startingJobs
                    ? "Discard starting Jobs before the first turn."
                    : bonusCrew
                        ? "Choose or Decline bonus starting Crew before the game begins."
                        : soloGoalPick
                            ? "Select a solo Goal before the game begins."
                            : null,
            TurnAction: null,
            ActionChromeKind.EndTurn));

        return list;
    }

    /// <summary>
    /// Table-visible scan for same-sector Disgruntled non-Leader crew the current seat can afford.
    /// Does not invent rules — mirrors <c>PoachAction.TryPoach</c> preconditions.
    /// </summary>
    public static (bool Ok, string Reason) BetterOfferLegality(GameState game)
    {
        if (game.GameOver)
            return (false, "The game is over.");
        if (game.HasPendingEvents)
            return (false, "Resolve pending events first.");

        var player = game.CurrentPlayer;
        foreach (var rival in game.Players)
        {
            if (string.Equals(rival.Id, player.Id, StringComparison.Ordinal))
                continue;
            if (rival.SectorId != player.SectorId)
                continue;

            foreach (var member in rival.Roster.Members)
            {
                if (member.IsLeader || !member.Disgruntled)
                    continue;
                var cost = Math.Max(0, member.Card.Cost);
                if (player.Cash < cost)
                    continue;
                if (player.Roster.Count >= player.Roster.MaxCrew)
                    return (false, $"Roster is full ({player.Roster.MaxCrew}).");
                return (true, "");
            }
        }

        return (false, "No Disgruntled rival crew in this sector.");
    }
}
