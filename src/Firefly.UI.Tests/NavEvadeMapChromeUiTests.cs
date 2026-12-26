using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Slice B — Nav Evade map chrome: click-to-enter like Full Burn hops (#109/#112).
/// Highlight Options; hide sector-id PendingHost; FlyChrome owns pick; no user-facing sector ids.
/// Goal / EDS / Contact Evade share unified ContextIds via <see cref="SectorDestinationContexts.IsEvade"/>.
/// GF9: "Evade — Move your ship to an adjacent Sector. Do not draw an additional Nav Card."
/// </summary>
public sealed class NavEvadeMapChromeUiTests
{
    private const string Persephone = "alliance-lux-r1-01";
    private const string Pelorum = "alliance-lux-r1-02";
    private const string CutterStart = "border-space-r2-06";
    private const string CutterAdjacent = "border-space-r2-05";

    [Fact]
    public void Evade_pending_hides_PendingHost_and_highlights_Options()
    {
        var session = SeedCustomsInspectionEvade();
        Assert.True(FlyLegalBuilder.IsEvadePending(session.Game));
        Assert.Equal(SectorDestinationContexts.Evade, session.Game.PendingChoice!.ContextId);
        Assert.NotEmpty(session.Game.PendingChoice.Options!);

        // Registry would still pick SingleValue (id buttons) if PendingHost surfaced Choice.
        Assert.Equal(
            ChoiceWidgetMode.SingleValue,
            ChoiceWidgetRegistry.ModeFor(
                PendingChoiceKinds.SectorDestination,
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
        Assert.Equal(FlyUiMode.Evade, chrome.Mode);
        Assert.NotEmpty(chrome.LegalSectorIds);
        Assert.Equal(session.Game.PendingChoice.Options!.Count, chrome.LegalSectorIds.Count);
        foreach (var id in chrome.LegalSectorIds)
            Assert.Contains(id, session.Game.PendingChoice.Options);
        Assert.Contains(Persephone, chrome.LegalSectorIds);
    }

    [Fact]
    public void Evade_map_click_resolves_and_clears_pending_Nav()
    {
        var session = SeedCustomsInspectionEvade();
        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.Equal(FlyUiMode.Evade, chrome.Mode);
        Assert.Contains(Persephone, chrome.LegalSectorIds);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission
                {
                    Value = Persephone,
                    SelectedOptionId = Persephone
                },
                out var error),
            error);

        Assert.Null(session.Game.PendingChoice);
        Assert.Null(session.NavFaceUp);
        Assert.Equal(Persephone, session.Game.CurrentPlayer.SectorId);
        Assert.Empty(session.Game.PendingNavDraws);

        var after = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.NotEqual(FlyUiMode.Evade, after.Mode);
        Assert.Empty(after.LegalSectorIds);
        Assert.False(FlyLegalBuilder.IsEvadePending(session.Game));
    }

    [Fact]
    public void Evade_illegal_sector_rejected_keeps_map_chrome()
    {
        var session = SeedCustomsInspectionEvade();
        var before = session.Game.CurrentPlayer.SectorId;
        // Session Treats failed resume with PendingChoice still set as "suspended" (returns true).
        session.TrySubmitChoice(
            new ChoiceSubmission { Value = "rim-blue-sun-r3-01" },
            out var error);
        Assert.Contains("not legal", error ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(before, session.Game.CurrentPlayer.SectorId);
        Assert.True(FlyLegalBuilder.IsEvadePending(session.Game));
        Assert.False(PendingHostBuilder.From(session.Game, session.NavFaceUp).HasPending);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.Evade, null);
        Assert.Equal(FlyUiMode.Evade, chrome.Mode);
        Assert.Contains(Persephone, chrome.LegalSectorIds);
    }

    [Fact]
    public void FullBurn_hop_still_works_alongside_Evade_detector()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.TryStartFullBurn(out var error), error);
        Assert.True(FlyLegalBuilder.IsFullBurnHopPending(session.Game));
        Assert.False(FlyLegalBuilder.IsEvadePending(session.Game));
        Assert.True(FlyLegalBuilder.IsMapChromeSectorPickPending(session.Game));
        Assert.False(NpcSectorPick.IsActive(session.Game));

        var pending = PendingHostBuilder.From(session.Game);
        Assert.False(pending.HasPending);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.Equal(FlyUiMode.FullBurnHop, chrome.Mode);
        Assert.NotEmpty(chrome.LegalSectorIds);
    }

    [Fact]
    public void Goal_Evade_ContextId_uses_same_map_chrome()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        var legal = FlightEvade.LegalDestinations(session.Game, player);
        Assert.NotEmpty(legal);

        Assert.True(
            session.TrySeedPendingChoice(
                new PendingChoice(
                    player.Id,
                    PendingChoiceKinds.SectorDestination,
                    contextId: SectorDestinationContexts.EvadeGoal(1),
                    prompt: "Evade to an adjacent Sector.",
                    options: legal.ToList()),
                out var seedError),
            seedError);

        Assert.True(SectorDestinationContexts.IsEvade(session.Game.PendingChoice!.ContextId));
        Assert.True(FlyLegalBuilder.IsEvadePending(session.Game));
        Assert.False(NpcSectorPick.IsActive(session.Game));
        Assert.False(PendingHostBuilder.From(session.Game).HasPending);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.Equal(FlyUiMode.Evade, chrome.Mode);
        Assert.Equal(legal.Count, chrome.LegalSectorIds.Count);
        foreach (var id in legal)
            Assert.Contains(id, chrome.LegalSectorIds);
    }

    [Fact]
    public void EDS_Contact_Evade_uses_same_map_chrome()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew(SmokeScenarios.DefaultId, seatCount: 1);
        StartingJobsTestHelper.KeepUpToLimit(session);
        var player = session.Game.CurrentPlayer;
        player.SectorId = CutterStart;
        player.Fuel = 2;
        player.ShipUpgrades.Add(ElectronicDefenseSuiteAction.CardId);
        session.Game.Tokens = new MapTokens(reaverCutterSectorIds: new[] { CutterStart });
        session.Game.PendingEncounter = TokenKind.ReaverCutter;
        session.Game.PendingEncounterSectorId = CutterStart;

        Assert.False(ElectronicDefenseSuiteAction.TryEvadeContact(session.Game, player.Id, null, out _));
        Assert.Equal(SectorDestinationContexts.EvadeEds, session.Game.PendingChoice!.ContextId);
        Assert.True(FlyLegalBuilder.IsEvadePending(session.Game));
        Assert.False(NpcSectorPick.IsActive(session.Game));
        Assert.False(PendingHostBuilder.From(session.Game).HasPending);

        var chrome = FlyLegalBuilder.Build(
            session.Game, session.Movement, FlyUiMode.None, null);
        Assert.Equal(FlyUiMode.Evade, chrome.Mode);
        Assert.Contains(CutterAdjacent, chrome.LegalSectorIds);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission
                {
                    Value = CutterAdjacent,
                    SelectedOptionId = CutterAdjacent
                },
                out var error),
            error);
        Assert.Null(session.Game.PendingChoice);
        Assert.Equal(CutterAdjacent, player.SectorId);
    }

    [Fact]
    public void NpcSectorPick_excludes_Evade_contexts()
    {
        var session = SeedCustomsInspectionEvade();
        Assert.False(NpcSectorPick.IsActive(session.Game));
        Assert.False(NpcSectorPick.UsesMapPassThrough(session.Game.PendingChoice));
        Assert.Empty(NpcSectorPick.LegalSectorIds(session.Game));
    }

    private static HotseatGameSession SeedCustomsInspectionEvade()
    {
        var session = StartingJobsTestHelper.Ready();
        // Place ship on Pelorum so Customs Inspection Evade can reach Persephone.
        session.Game.CurrentPlayer.SectorId = Pelorum;
        session.Game.PendingNavDraws.Clear();
        session.Game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
        session.Game.Decks!.Alliance.PlaceOnTop(
            session.Game.Decks.Catalog.Get("nav_customs-inspection"));

        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.NotNull(session.NavFaceUp);
        // Option 1 on Customs Inspection is the Evade path (warrant + fuel + Evade).
        Assert.True(session.TryResolveNavOption(1, out var resolveError), resolveError);
        Assert.Equal(SectorDestinationContexts.Evade, session.Game.PendingChoice!.ContextId);
        Assert.NotNull(session.NavFaceUp);
        return session;
    }
}
