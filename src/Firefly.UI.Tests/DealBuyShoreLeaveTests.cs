using Firefly.Core.Actions;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// P6 hotseat Deal / Buy / Shore Leave via kernel action hooks on <see cref="HotseatGameSession"/>.
/// </summary>
public sealed class DealBuyShoreLeaveTests
{
    private const string Persephone = "alliance-lux-r1-01";

    [Fact]
    public void ShoreLeave_consumes_Buy_and_clears_Disgruntled()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        Assert.Equal(Persephone, player.SectorId);
        Assert.NotNull(player.Roster.Leader);
        player.Roster.Disgruntle(player.Roster.Leader!);
        var cashBefore = player.Cash;

        Assert.True(session.TryShoreLeave(out var error), error);
        Assert.Equal(TurnAction.Buy, session.Game.LastAction);
        Assert.False(player.Roster.Leader!.Disgruntled);
        Assert.Equal(cashBefore - ShoreLeaveAction.CostPerCrew, player.Cash);

        var buttons = ActionBarBuilder.Build(session.Game);
        Assert.Contains(buttons, b => b.Id == "buy" && !b.Enabled);
        Assert.Contains(buttons, b => b.Id == "shore-leave" && !b.Enabled);
    }

    [Fact]
    public void Buy_fuel_at_Persephone_via_session()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        var fuelBefore = player.Fuel;
        var cashBefore = player.Cash;

        Assert.True(session.TryBuy(new BuyRequest { Fuel = 1 }, out var error), error);
        Assert.Equal(fuelBefore + 1, player.Fuel);
        Assert.Equal(cashBefore - BuyAction.FuelPrice, player.Cash);
        Assert.Equal(TurnAction.Buy, session.Game.LastAction);

        var buyView = EconomyChromeBuilder.BuildBuy(session.Game);
        Assert.Equal("Persephone", buyView.Planet);
        Assert.False(session.Game.CanTakeAction(TurnAction.Buy, out _));
    }

    [Fact]
    public void Buy_chrome_lists_discard_for_Consider_at_Persephone()
    {
        var session = StartingJobsTestHelper.Ready();
        var view = EconomyChromeBuilder.BuildBuy(session.Game);
        Assert.True(view.AtSupplyPlanet);
        Assert.Equal("Persephone", view.Planet);
        Assert.True(view.Discard.Count >= 3); // Priming the Pump
        Assert.Empty(view.Considered);
        Assert.Equal(BuyActionDefaults.MaxBuyCards, view.MaxBuyCards);
        Assert.Equal(BuyActionDefaults.MaxConsider, view.MaxConsider);
        Assert.True(session.Game.SupplyDecks!.TryGet("Persephone", out var market));
        Assert.Empty(market.FaceUp);
    }

    [Fact]
    public void Buy_consider_staging_draw_and_buy_from_discard()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.Game.SupplyDecks!.TryGet("Persephone", out var market));
        var discardId = market.Discard[0].Id;
        var deckBefore = market.Deck.Count;

        Assert.True(session.TryBuyConsiderFromDiscard(discardId, out var addError), addError);
        Assert.True(session.TryBuyConsiderDraw(out var drawError), drawError);
        Assert.NotNull(session.BuyConsideredCards);
        Assert.Equal(2, session.BuyConsideredCards!.Count);
        Assert.Equal(deckBefore - 1, market.Deck.Count);

        var buyId = session.BuyConsideredCards.First(c => c.FromDiscard).Id;
        Assert.True(session.TryFinishBuyConsider(0, 0, new[] { buyId }, out var finishError), finishError);
        Assert.Null(session.BuyConsideredCards);
        Assert.Equal(TurnAction.Buy, session.Game.LastAction);
        // Unbought draw returned to discard; bought removed from discard.
        Assert.DoesNotContain(market.Discard, c => c.Id == buyId);
    }

    [Fact]
    public void Buy_consider_cancel_puts_draws_in_discard_not_deck()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.Game.SupplyDecks!.TryGet("Persephone", out var market));
        var deckBefore = market.Deck.Count;
        var discardBefore = market.Discard.Count;

        Assert.True(session.TryBuyConsiderDraw(out var error), error);
        Assert.Equal(deckBefore - 1, market.Deck.Count);
        var drawnId = session.BuyConsideredCards![0].Id;

        session.CancelBuyConsider();
        Assert.Null(session.BuyConsideredCards);
        Assert.Equal(deckBefore - 1, market.Deck.Count); // irreversible
        Assert.Equal(discardBefore + 1, market.Discard.Count);
        Assert.Contains(market.Discard, c => c.Id == drawnId);
        Assert.False(session.Game.ActionTaken);
    }

    [Fact]
    public void Deal_partial_consider_from_Badger_discard_keeps_one()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.Game.ContactDecks!.TryGet("Badger", out var deck));
        // Seed a discard card if Priming/start deal left the pile empty.
        if (deck.DiscardCount == 0)
        {
            var drawn = deck.DrawConsider(1);
            Assert.Single(drawn);
            deck.MoveToDiscard(drawn[0]);
        }
        var jobId = deck.DiscardPile[0].Id;
        // Make room in the job hand (setup deals starting jobs up to the limit).
        session.Game.CurrentPlayer.JobHand.Clear();

        Assert.True(session.TryDeal(new DealRequest
        {
            ContactName = "Badger",
            ConsiderFromDiscard = { jobId },
            KeepFromConsidered = { jobId }
        }, out var error), error);

        Assert.Equal(TurnAction.Deal, session.Game.LastAction);
        Assert.Contains(jobId, session.Game.CurrentPlayer.JobHand);
    }

    [Fact]
    public void Deal_consider_staging_free_mix_then_keep_one()
    {
        var session = StartingJobsTestHelper.Ready();
        session.Game.CurrentPlayer.JobHand.Clear();
        Assert.True(session.Game.ContactDecks!.TryGet("Badger", out var deck));
        if (deck.DiscardCount == 0)
        {
            var seed = deck.DrawConsider(1);
            deck.MoveToDiscard(seed[0]);
        }
        var discardId = deck.DiscardPile[0].Id;
        var drawBefore = deck.DrawCount;

        Assert.True(session.TryDealConsiderFromDiscard("Badger", discardId, out var addError), addError);
        Assert.True(session.TryDealConsiderDraw("Badger", out var drawError), drawError);
        Assert.NotNull(session.DealConsideredJobs);
        Assert.Equal(2, session.DealConsideredJobs!.Count);
        Assert.Equal(drawBefore - 1, deck.DrawCount);
        Assert.False(session.Game.ActionWasUsed(TurnAction.Deal));

        var keepId = session.DealConsideredJobs.First(j => j.FromDiscard).Id;
        Assert.True(session.TryFinishDealConsider(new DealRequest
        {
            ContactName = "Badger",
            KeepFromConsidered = { keepId }
        }, out var finishError), finishError);
        Assert.Null(session.DealConsideredJobs);
        Assert.Equal(TurnAction.Deal, session.Game.LastAction);
        Assert.Contains(keepId, session.Game.CurrentPlayer.JobHand);
        // Unkept draw → face-up discard.
        Assert.Equal(1, deck.DiscardCount);
    }

    [Fact]
    public void Deal_consider_cancel_puts_draws_in_discard_not_deck()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.Game.ContactDecks!.TryGet("Badger", out var deck));
        var drawBefore = deck.DrawCount;
        var discardBefore = deck.DiscardCount;

        Assert.True(session.TryDealConsiderDraw("Badger", out var error), error);
        Assert.Equal(drawBefore - 1, deck.DrawCount);
        var drawnId = session.DealConsideredJobs![0].Id;

        session.CancelDealConsider();
        Assert.Null(session.DealConsideredJobs);
        Assert.Equal(drawBefore - 1, deck.DrawCount); // irreversible
        Assert.Equal(discardBefore + 1, deck.DiscardCount);
        Assert.Contains(deck.DiscardPile, j => j.Id == drawnId);
        Assert.False(session.Game.ActionTaken);
    }

    [Fact]
    public void Deal_chrome_prefers_local_Badger_at_Persephone()
    {
        var session = StartingJobsTestHelper.Ready();
        var view = EconomyChromeBuilder.BuildDeal(session.Game, null);
        Assert.Equal("Badger", view.SelectedContact);
        Assert.Contains(view.Contacts, c => c.Name == "Badger" && c.AtLocation && c.Reachable);
        Assert.Equal(DealActionDefaults.BaseConsider, view.ConsiderLimit);
        Assert.Equal(DealActionDefaults.MaxKeepFromConsider, view.MaxKeep);
        Assert.True(view.DeckCount > 0);
    }

    [Fact]
    public void ShoreLeave_legality_requires_planet()
    {
        var session = StartingJobsTestHelper.Ready();
        // Mosey into empty space if possible; otherwise assert planet gate via builder on a known empty sector.
        session.Game.CurrentPlayer.SectorId = "alliance-white-sun-r2-01";
        var (ok, reason) = EconomyChromeBuilder.ShoreLeaveLegality(session.Game);
        Assert.False(ok);
        Assert.Contains("Planet", reason);

        var buttons = ActionBarBuilder.Build(session.Game);
        Assert.Contains(buttons, b => b.Id == "shore-leave" && !b.Enabled);
    }

    [Fact]
    public void ContactDeck_RestoreToTop_preserves_order_for_restage()
    {
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.Game.ContactDecks!.TryGet("Badger", out var deck));
        var drawn = deck.DrawConsider(3);
        Assert.Equal(3, drawn.Count);
        deck.RestoreToTop(drawn);
        var again = deck.DrawConsider(3);
        Assert.Equal(drawn.Select(j => j.Id), again.Select(j => j.Id));
    }
}
