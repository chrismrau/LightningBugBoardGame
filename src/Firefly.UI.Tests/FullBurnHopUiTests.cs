using Firefly.Core.Actions;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Hotseat Full Burn hop-by-hop: adjacent pick, fuel at start, early stop, no auto-path.
/// Every hop (including Keep Flying) uses FlyChrome map targets — no PendingHost id widgets.
/// </summary>
public sealed class FullBurnHopUiTests
{
    private const string Persephone = "alliance-lux-r1-01";
    private const string Pelorum = "alliance-lux-r1-02";

    [Fact]
    public void FullBurnHop_spends_fuel_queues_Nav_and_decrements_remaining()
    {
        var session = StartingJobsTestHelper.Ready();
        var fuelBefore = session.Game.CurrentPlayer.Fuel;
        var range = session.Game.CurrentPlayer.GetEffectiveDriveRange(session.Game);

        Assert.True(session.TryFullBurnHop(Pelorum, out var error), error);
        Assert.Equal(Pelorum, session.Game.CurrentPlayer.SectorId);
        Assert.Equal(fuelBefore - 1, session.Game.CurrentPlayer.Fuel);
        Assert.Equal(range - 1, session.Game.FullBurnRangeRemaining);
        Assert.NotEmpty(session.Game.PendingNavDraws);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.FullBurnHop, null);
        Assert.Equal(range - 1, chrome.FullBurnRangeRemaining);
    }

    [Fact]
    public void FlyLegalBuilder_full_burn_targets_are_adjacent_only()
    {
        var session = StartingJobsTestHelper.Ready();
        var targets = FlyLegalBuilder.FullBurnHopTargets(session.Game);
        Assert.Contains(Pelorum, targets);
        // Auto-path destinations beyond one hop must not appear (Deadwood is Rim).
        Assert.DoesNotContain("rim-blue-sun-r3-04", targets);
        var neighbors = session.Game.Map.Neighbors(Persephone);
        Assert.Equal(neighbors.Count, targets.Count);
        foreach (var id in targets)
            Assert.Contains(id, neighbors);
    }

    [Fact]
    public void Early_stop_after_hop_clears_remaining()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.TryFullBurnHop(Pelorum, out _), "hop");
        session.Game.PendingNavDraws.Clear();
        Assert.True(FlyActionOfferHop(session));
        Assert.True(session.TryStopFullBurn(out var error), error);
        Assert.Equal(0, session.Game.FullBurnRangeRemaining);
        Assert.Null(session.Game.PendingChoice);
    }

    [Fact]
    public void CanStopFullBurn_false_before_first_hop()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.TryStartFullBurn(out var error), error);
        Assert.False(FlyLegalBuilder.CanStopFullBurn(session.Game));
        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.FullBurnHop, null);
        Assert.False(chrome.CanStopFullBurn);
        Assert.True(chrome.FullBurnRangeRemaining > 0);
    }

    [Fact]
    public void Subsequent_hop_uses_map_chrome_not_PendingHost_id_widgets()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.TryFullBurnHop(Pelorum, out var hopError), hopError);
        session.Game.PendingNavDraws.Clear();
        Assert.True(FlyActionOfferHop(session));
        Assert.True(FlyLegalBuilder.IsFullBurnHopPending(session.Game));
        Assert.NotNull(session.Game.PendingChoice?.Options);
        Assert.NotEmpty(session.Game.PendingChoice!.Options!);

        // Without the PendingHost hide, SectorDestination Options render as SingleValue
        // sector-id buttons — that is the hop-2+ regression Christopher hit after #109.
        Assert.Equal(
            ChoiceWidgetMode.SingleValue,
            ChoiceWidgetRegistry.ModeFor(
                PendingChoiceKinds.SectorDestination,
                session.Game.PendingChoice.Options));

        // PendingHost must not expose sector-id option buttons / ContextId chrome.
        var pending = PendingHostBuilder.From(session.Game);
        Assert.False(pending.HasPending);
        Assert.Null(pending.Choice);
        Assert.Equal(PendingQueueKind.None, pending.QueueKind);

        // Same FlyChrome + adjacent map targets as the first hop; Full Stop available.
        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.Equal(FlyUiMode.FullBurnHop, chrome.Mode);
        Assert.True(chrome.CanStopFullBurn);
        Assert.NotEmpty(chrome.LegalSectorIds);
        Assert.Equal(session.Game.PendingChoice.Options!.Count, chrome.LegalSectorIds.Count);
        foreach (var id in chrome.LegalSectorIds)
            Assert.Contains(id, session.Game.PendingChoice.Options);

        var next = chrome.LegalSectorIds[0];
        Assert.True(session.TryFullBurnHop(next, out var secondError), secondError);
        Assert.Equal(next, session.Game.CurrentPlayer.SectorId);
        Assert.NotEmpty(session.Game.PendingNavDraws);
    }

    [Fact]
    public void KeepFlying_Nav_resolve_hides_hop2_from_PendingHost()
    {
        // Exact play path: hop 1 → reveal/resolve Keep Flying Nav → hop 2 PendingChoice.
        // Must not route through PendingHost SingleValueWidget sector-id options.
        var session = StartingJobsTestHelper.Ready();
        session.Game.Decks!.Alliance.PlaceOnTop(
            session.Game.Decks.Catalog.Get("nav_the-big-black"));

        Assert.True(session.TryFullBurnHop(Pelorum, out var hopError), hopError);
        Assert.Single(session.Game.PendingNavDraws);
        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.NotNull(session.NavFaceUp);
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);

        Assert.Null(session.NavFaceUp);
        Assert.True(FlyLegalBuilder.IsFullBurnHopPending(session.Game));
        Assert.Equal(
            SectorDestinationContexts.FullBurnHop,
            session.Game.PendingChoice!.ContextId);
        Assert.NotEmpty(session.Game.PendingChoice.Options!);

        // Registry would still pick SingleValue (id buttons) if PendingHost surfaced Choice.
        Assert.Equal(
            ChoiceWidgetMode.SingleValue,
            ChoiceWidgetRegistry.ModeFor(
                session.Game.PendingChoice.Kind,
                session.Game.PendingChoice.Options));

        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp);
        Assert.False(pending.HasPending);
        Assert.Null(pending.Choice);
        Assert.Equal(PendingQueueKind.None, pending.QueueKind);

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Null(snap.Pending.Choice);
        Assert.Null(snap.PendingChoiceKind);
        Assert.False(snap.Pending.HasPending);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.Equal(FlyUiMode.FullBurnHop, chrome.Mode);
        Assert.True(chrome.CanStopFullBurn);
        Assert.NotEmpty(chrome.LegalSectorIds);
        Assert.Equal(session.Game.PendingChoice.Options!.Count, chrome.LegalSectorIds.Count);
    }

    [Fact]
    public void StartFullBurn_PendingChoice_also_hidden_from_PendingHost()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.TryStartFullBurn(out var error), error);
        Assert.True(FlyLegalBuilder.IsFullBurnHopPending(session.Game));

        var pending = PendingHostBuilder.From(session.Game);
        Assert.False(pending.HasPending);
        Assert.Null(pending.Choice);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.FullBurnHop, null);
        Assert.Equal(FlyUiMode.FullBurnHop, chrome.Mode);
        Assert.NotEmpty(chrome.LegalSectorIds);
        Assert.False(chrome.CanStopFullBurn);
    }

    private static bool FlyActionOfferHop(HotseatGameSession session)
    {
        return FlyAction.TryOfferFullBurnHopChoice(session.Game, out _);
    }
}
