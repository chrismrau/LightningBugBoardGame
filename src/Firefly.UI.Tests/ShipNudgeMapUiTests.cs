using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Ship nudge two-step VerseMap pick (Slice C / prefs 2026-12-06).
/// Printed: "The player to your right must move your ship two Sectors."
/// </summary>
public sealed class ShipNudgeMapUiTests
{
    private const string Persephone = "alliance-lux-r1-01";
    private const string Pelorum = "alliance-lux-r1-02";
    // Adjacent to Pelorum, not Persephone — legal second hop after via Pelorum.
    private const string WhiteSunR402 = "alliance-white-sun-r4-02";

    [Fact]
    public void ShipNudgePick_active_and_highlights_via_Options()
    {
        var session = SeedShipNudgePending();
        Assert.True(ShipNudgePick.IsActive(session.Game));
        Assert.False(NpcSectorPick.IsActive(session.Game));
        Assert.True(ShipNudgePick.UsesMapPassThrough(session.Game.PendingChoice));
        Assert.True(PendingHostBuilder.From(session.Game, session.NavFaceUp).HasPending);

        var legal = ShipNudgePick.LegalSectorIds(session.Game, session.NavFaceUp, null);
        Assert.Contains(Pelorum, legal);
        Assert.DoesNotContain(Persephone, legal);
        Assert.Equal(session.Game.PendingChoice!.Options!.Count, legal.Count);
    }

    [Fact]
    public void Two_map_clicks_nudge_ship_and_reject_return_to_origin()
    {
        var session = SeedShipNudgePending();
        Assert.True(session.TryStageShipNudgeHop(Pelorum, out var viaError), viaError);
        Assert.Equal(Pelorum, session.StagedShipNudgeViaSectorId);

        var destLegal = ShipNudgePick.LegalSectorIds(
            session.Game, session.NavFaceUp, Pelorum);
        Assert.DoesNotContain(Persephone, destLegal);
        Assert.Contains(WhiteSunR402, destLegal);

        Assert.False(
            session.TryStageShipNudgeHop(Persephone, out var originError),
            "second hop may not return to the draw Sector");
        Assert.Contains("legal", originError ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Pelorum, session.StagedShipNudgeViaSectorId);

        Assert.True(
            session.TryStageShipNudgeHop(WhiteSunR402, out var destError),
            destError);
        Assert.Null(session.Game.PendingChoice);
        Assert.Null(session.StagedShipNudgeViaSectorId);
        Assert.Equal(WhiteSunR402, session.Game.CurrentPlayer.SectorId);
        Assert.Null(session.NavFaceUp);
    }

    private static HotseatGameSession SeedShipNudgePending()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew(SmokeScenarios.DefaultId, seatCount: 2);
        StartingJobsTestHelper.KeepUpToLimit(session);
        session.Game.PendingNavDraws.Clear();
        session.Game.PendingNavDraws.Add(new PendingNavDraw(Persephone, NavRegion.Alliance));
        session.Game.Decks!.Alliance.PlaceOnTop(
            session.Game.Decks.Catalog.Get("nav_nav-system-on-the-fritz"));

        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.NotNull(session.NavFaceUp);
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);
        Assert.Equal(SectorDestinationContexts.ShipNudge, session.Game.PendingChoice!.ContextId);
        Assert.Equal(session.Game.Players[1].Id, session.Game.PendingChoice.PlayerId);
        Assert.NotNull(session.Game.PendingChoice.Options);
        return session;
    }
}
