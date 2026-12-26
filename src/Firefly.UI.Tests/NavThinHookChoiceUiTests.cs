using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Slice E UI: Opportunity buy / discard grab / Mag-Grappler / Customs stash-keep
/// route through NavChoiceResume; GoodsMix widget covers stash-keep.
/// </summary>
public sealed class NavThinHookChoiceUiTests
{
    private const string Persephone = "alliance-lux-r1-01";
    private const string Pelorum = "alliance-lux-r1-02";

    [Fact]
    public void ChoiceWidgetRegistry_covers_discard_grab_and_sell_parts()
    {
        Assert.Equal(
            ChoiceWidgetMode.GoodsMix,
            ChoiceWidgetRegistry.ModeFor(PendingChoiceKinds.GoodsMix, null));
        Assert.Equal(
            ChoiceWidgetMode.Options,
            ChoiceWidgetRegistry.ModeFor(PendingChoiceKinds.NavDiscardGrab, new[] { "decline", "crew_x" }));
        Assert.Equal(
            ChoiceWidgetMode.Options,
            ChoiceWidgetRegistry.ModeFor(PendingChoiceKinds.NavSellParts, new[] { "decline", "1" }));
        Assert.Equal(
            ChoiceWidgetMode.Options,
            ChoiceWidgetRegistry.ModeFor(PendingChoiceKinds.MagGrapplerUpgrade, new[] { "ship-upgrade_cry-baby" }));
        Assert.Contains(PendingChoiceKinds.NavDiscardGrab, ChoiceWidgetRegistry.RegisteredKinds);
        Assert.Contains(PendingChoiceKinds.NavSellParts, ChoiceWidgetRegistry.RegisteredKinds);
    }

    [Fact]
    public void Session_Rogue_Trader_suspends_opportunity_buy_and_Decline_resumes()
    {
        var session = SeedNavOnPelorum("nav_a-rogue-trader");
        session.Game.CurrentPlayer.Cash = 800;
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);
        Assert.Equal(PendingChoiceKinds.GoodsMix, session.Game.PendingChoice!.Kind);
        Assert.True(GoodsMixContexts.TryParseOpportunityBuy(session.Game.PendingChoice.ContextId, out _));

        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp);
        Assert.True(pending.HasPending);
        Assert.Equal(ChoiceWidgetMode.GoodsMix, pending.Choice!.WidgetMode);

        Assert.True(
            session.TrySubmitChoice(new ChoiceSubmission { Accepted = false }, out var submitError),
            submitError);
        Assert.Null(session.Game.PendingChoice);
        Assert.Equal(800, session.Game.CurrentPlayer.Cash);
    }

    [Fact]
    public void Session_Customs_stash_keep_GoodsMix_accepts_contraband_fugitive_Values()
    {
        var session = SeedNavOnPelorum("nav_customs-inspection");
        var player = session.Game.CurrentPlayer;
        player.StashHold = 4;
        player.Contraband = 3;
        player.Fugitives = 3;

        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);
        Assert.Equal(PendingChoiceKinds.GoodsMix, session.Game.PendingChoice!.Kind);
        Assert.True(GoodsMixContexts.TryParseStashKeep(session.Game.PendingChoice.ContextId, out var keep));
        Assert.Equal(4, keep);

        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp);
        Assert.Equal(ChoiceWidgetMode.GoodsMix, pending.Choice!.WidgetMode);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { Values = new[] { "1", "3" } },
                out var submitError),
            submitError);
        Assert.Null(session.Game.PendingChoice);
        Assert.Equal(1, player.Contraband);
        Assert.Equal(3, player.Fugitives);
    }

    [Fact]
    public void NavChoiceResume_routes_MagGrappler_after_FaceUp_clears()
    {
        var session = SeedNavOnPelorum("nav_damaged-spy-satellite");
        var player = session.Game.CurrentPlayer;
        player.ShipUpgrades.Add(MagGrapplerAction.CardId);
        player.TechBonus = 8;
        var upgradeA = new SupplyCard(
            "ship-upgrade_cry-baby",
            "Cry Baby",
            400,
            SupplyKind.ShipUpgrade);
        var upgradeB = new SupplyCard(
            "ship-upgrade_cargo-hold",
            "Cargo Hold",
            400,
            SupplyKind.ShipUpgrade);
        var market = new SupplyMarket("Persephone");
        market.Discard.Add(upgradeA);
        market.Discard.Add(upgradeB);
        session.Game.SupplyDecks = new SupplyDecks(new[] { market });

        Assert.True(session.TryResolveNavOption(1, out var resolveError), resolveError);
        // Optional Cry Baby grab first (printed "You may").
        if (session.Game.PendingChoice?.Kind == PendingChoiceKinds.NavDiscardGrab)
        {
            Assert.True(
                session.TrySubmitChoice(
                    new ChoiceSubmission { SelectedOptionId = NavDiscardGrabOptions.Decline },
                    out var declineError),
                declineError);
        }

        Assert.Equal(PendingChoiceKinds.MagGrapplerUpgrade, session.Game.PendingChoice!.Kind);
        Assert.Contains(upgradeA.Id, session.Game.PendingChoice.Options!);
        Assert.Contains(upgradeB.Id, session.Game.PendingChoice.Options!);
        Assert.Null(session.NavFaceUp);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { SelectedOptionId = upgradeB.Id },
                out var submitError),
            submitError);
        Assert.Null(session.Game.PendingChoice);
        Assert.Contains(upgradeB.Id, player.ShipUpgrades);
    }

    private static HotseatGameSession SeedNavOnPelorum(string navCardId)
    {
        var session = StartingJobsTestHelper.Ready(ScriptedRng.FromDieFaces(6, 6, 6, 6, 6, 6, 6, 6));
        var game = session.Game;
        game.CurrentPlayer.SectorId = Pelorum;
        game.PendingNavDraws.Clear();
        game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
        game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get(navCardId));
        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.NotNull(session.NavFaceUp);
        return session;
    }
}
