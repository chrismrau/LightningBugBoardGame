using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Hotseat Full Burn hop-by-hop: adjacent pick, fuel at start, early stop, no auto-path.
/// </summary>
public sealed class FullBurnHopUiTests
{
    private const string Persephone = "alliance-lux-r1-01";
    private const string Pelorum = "alliance-lux-r1-02";

    [Fact]
    public void FullBurnHop_spends_fuel_queues_Nav_and_decrements_remaining()
    {
        var session = new HotseatGameSession();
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
        var session = new HotseatGameSession();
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
        var session = new HotseatGameSession();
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
        var session = new HotseatGameSession();
        Assert.True(session.TryStartFullBurn(out var error), error);
        Assert.False(FlyLegalBuilder.CanStopFullBurn(session.Game));
        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.FullBurnHop, null);
        Assert.False(chrome.CanStopFullBurn);
        Assert.True(chrome.FullBurnRangeRemaining > 0);
    }

    private static bool FlyActionOfferHop(HotseatGameSession session)
    {
        return Firefly.Core.Actions.FlyAction.TryOfferFullBurnHopChoice(session.Game, out _);
    }
}
