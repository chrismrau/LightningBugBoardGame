using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Hotseat NPC Alliance/Reaver map-click + confirm (FF-36 / preferences 2026-12-06).
/// </summary>
public sealed class NpcMapClickUiTests
{
    private const string Londinium = "alliance-white-sun-r1-02";
    private const string Bernadette = "alliance-white-sun-r1-01";
    private const string Pelorum = "alliance-lux-r1-02";
    private const string Santo = "alliance-qin-shi-huang-r1-01";
    private const string Persephone = "alliance-lux-r1-01";

    [Fact]
    public void NpcSectorPick_active_for_Cruiser_Patrol_not_FullBurnHop()
    {
        var session = SeedCruiserPatrolPending();
        Assert.True(NpcSectorPick.IsActive(session.Game));
        Assert.True(NpcSectorPick.UsesMapPassThrough(session.Game.PendingChoice));
        var legal = NpcSectorPick.LegalSectorIds(session.Game);
        Assert.Contains(Bernadette, legal);
        Assert.DoesNotContain(Persephone, legal);

        // Full Burn hop is not NPC map-confirm (FlyChrome owns hop UX; PendingHost hidden).
        session.Game.ClearPendingChoice();
        Assert.True(session.TryStartFullBurn(out _), "start burn");
        Assert.False(NpcSectorPick.IsActive(session.Game));
        Assert.True(NpcSectorPick.UsesMapPassThrough(session.Game.PendingChoice));
        Assert.False(PendingHostBuilder.From(session.Game).HasPending);
    }

    [Fact]
    public void Stage_and_confirm_moves_Alliance_Cruiser()
    {
        var session = SeedCruiserPatrolPending();
        Assert.True(session.TryStageNpcDestination(Bernadette, out var stageError), stageError);
        Assert.Equal(Bernadette, session.StagedNpcDestinationSectorId);

        Assert.False(
            session.TryStageNpcDestination(Persephone, out var bad),
            "far Alliance sector must be rejected");
        Assert.Contains("legal", bad ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Bernadette, session.StagedNpcDestinationSectorId);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { Value = Bernadette, SelectedOptionId = Bernadette },
                out var submitError),
            submitError);
        Assert.Null(session.Game.PendingChoice);
        Assert.Null(session.StagedNpcDestinationSectorId);
        Assert.Equal(Bernadette, session.Game.Tokens.AllianceCruiserSectorId);
    }

    [Fact]
    public void NavChoiceResume_routes_CryBaby_without_FaceUp()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        // Install Cry Baby + put player on Cruiser sector.
        player.ShipUpgrades.Add(CryBabyAction.CardId);
        session.Game.Tokens = session.Game.Tokens.WithAllianceCruiser(player.SectorId);

        Assert.False(CryBabyAction.TryDeploy(session.Game, player.Id, null, out _));
        Assert.Equal(SectorDestinationContexts.CryBaby, session.Game.PendingChoice!.ContextId);
        Assert.True(NpcSectorPick.IsActive(session.Game));
        var legal = NpcSectorPick.LegalSectorIds(session.Game);
        Assert.NotEmpty(legal);
        var dest = legal[0];

        Assert.True(session.TryStageNpcDestination(dest, out var stageError), stageError);
        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { Value = dest, SelectedOptionId = dest },
                out var error),
            error);
        Assert.Null(session.Game.PendingChoice);
        Assert.Equal(dest, session.Game.Tokens.AllianceCruiserSectorId);
        Assert.DoesNotContain(
            CryBabyAction.CardId,
            player.ShipUpgrades,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Dead_Ahead_Keep_Flying_opens_map_pick_and_moves_Cutter()
    {
        // FAQ 4.1 p.13: adjacent Sector, not occupied by a Firefly. Kalidasa off (default smoke).
        const string cutterStart = "border-space-r2-06";
        const string cutterAdjacent = "border-space-r2-05";
        var session = StartingJobsTestHelper.Ready();
        Assert.False(session.UseKalidasa);
        session.Game.CurrentPlayer.SectorId = cutterStart;
        session.Game.PendingNavDraws.Clear();
        session.Game.PendingNavDraws.Add(new PendingNavDraw(cutterStart, NavRegion.Border));
        session.Game.Decks!.Border.PlaceOnTop(session.Game.Decks.Catalog.Get("nav_reavers-dead-ahead"));

        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);
        Assert.Equal(SectorDestinationContexts.ReaverCutter, session.Game.PendingChoice!.ContextId);
        Assert.True(NpcSectorPick.IsActive(session.Game));
        Assert.True(NpcSectorPick.UsesMapPassThrough(session.Game.PendingChoice));
        var legal = NpcSectorPick.LegalSectorIds(session.Game);
        Assert.Contains(cutterAdjacent, legal);
        Assert.DoesNotContain(cutterStart, legal);

        Assert.False(
            session.TryStageNpcDestination(cutterStart, out var occupied),
            "draw Sector is occupied by the Firefly");
        Assert.Contains("legal", occupied ?? "", StringComparison.OrdinalIgnoreCase);

        Assert.True(session.TryStageNpcDestination(cutterAdjacent, out var stageError), stageError);
        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { Value = cutterAdjacent, SelectedOptionId = cutterAdjacent },
                out var submitError),
            submitError);
        Assert.Null(session.Game.PendingChoice);
        Assert.Null(session.NavFaceUp);
        Assert.Equal(cutterAdjacent, session.Game.Tokens.ReaverCutterSectorIds[0]);
        Assert.Equal(cutterStart, session.Game.CurrentPlayer.SectorId);
    }

    private static HotseatGameSession SeedCruiserPatrolPending()
    {
        var session = StartingJobsTestHelper.Ready();
        // Two seats so PTR is distinct.
        session.StartNew(SmokeScenarios.DefaultId, seatCount: 2);
        StartingJobsTestHelper.KeepUpToLimit(session);
        session.Game.Tokens = session.Game.Tokens.WithAllianceCruiser(Londinium);
        session.Game.PendingNavDraws.Clear();
        session.Game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
        session.Game.Decks!.Alliance.PlaceOnTop(session.Game.Decks.Catalog.Get("nav_cruiser-patrol"));

        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.NotNull(session.NavFaceUp);
        // Session returns true on suspend (PendingChoice set) as well as full resolve.
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);
        Assert.Equal(SectorDestinationContexts.CruiserPatrol, session.Game.PendingChoice!.ContextId);
        Assert.Equal(session.Game.Players[1].Id, session.Game.PendingChoice.PlayerId);
        Assert.NotNull(session.Game.PendingChoice.Options);
        return session;
    }
}
