using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Playtest bug 2: Buy-opened discard panel must close when Buy ends, without
/// closing a player-opened browse or slamming shut on a pending map pick.
/// </summary>
public sealed class DiscardPanelStateTests
{
    [Fact]
    public void Buy_start_opens_focused_supply_pile()
    {
        var panel = new DiscardPanelState();
        panel.OpenForBuy(DiscardBrowseTargets.Supply("Persephone"));

        Assert.True(panel.IsOpen);
        Assert.True(panel.OpenedForBuy);
        Assert.Equal(DiscardBrowseTargets.Supply("Persephone"), panel.FocusTarget);
    }

    [Fact]
    public void Buy_finish_closes_Buy_opened_panel()
    {
        var panel = new DiscardPanelState();
        panel.OpenForBuy(DiscardBrowseTargets.Supply("Persephone"));

        panel.OnBuyEnded();

        Assert.False(panel.IsOpen);
        Assert.False(panel.OpenedForBuy);
        Assert.Null(panel.FocusTarget);
    }

    [Fact]
    public void Buy_cancel_closes_Buy_opened_panel()
    {
        var panel = new DiscardPanelState();
        panel.OpenForBuy(DiscardBrowseTargets.Supply("Silverhold"));
        panel.OpenForBuy(DiscardBrowseTargets.Supply("Silverhold")); // Inspect discards mid-Buy

        panel.OnBuyEnded();

        Assert.False(panel.IsOpen);
        Assert.False(panel.OpenedForBuy);
    }

    [Fact]
    public void Manual_Discards_browse_stays_open_until_player_closes()
    {
        var panel = new DiscardPanelState();
        panel.OpenManual();
        panel.UserSetOpen(true);

        Assert.True(panel.IsOpen);
        Assert.False(panel.OpenedForBuy);

        panel.OnBuyEnded();
        Assert.True(panel.IsOpen);

        panel.UserSetOpen(false);
        Assert.False(panel.IsOpen);
    }

    [Fact]
    public void Player_reopening_Discards_during_Buy_is_manual_and_stays_after_Buy_ends()
    {
        var panel = new DiscardPanelState();
        panel.OpenForBuy(DiscardBrowseTargets.Supply("Persephone"));
        panel.UserSetOpen(false);
        panel.UserSetOpen(true);

        Assert.True(panel.IsOpen);
        Assert.False(panel.OpenedForBuy);

        panel.OnBuyEnded();
        Assert.True(panel.IsOpen);
    }

    [Fact]
    public void Pending_choice_or_map_pick_does_not_close_panel_while_Buy_is_in_progress()
    {
        var panel = new DiscardPanelState();
        panel.OpenForBuy(DiscardBrowseTargets.Supply("Persephone"));

        panel.OnPendingOrMapPickStarted();

        Assert.True(panel.IsOpen);
        Assert.True(panel.OpenedForBuy);
        Assert.Equal(DiscardBrowseTargets.Supply("Persephone"), panel.FocusTarget);
    }

    [Fact]
    public void Deal_or_inspect_open_is_not_closed_by_Buy_ended()
    {
        var panel = new DiscardPanelState();
        panel.OpenManual(DiscardBrowseTargets.Contact("Badger"));

        panel.OnBuyEnded();

        Assert.True(panel.IsOpen);
        Assert.Equal(DiscardBrowseTargets.Contact("Badger"), panel.FocusTarget);
    }
}
