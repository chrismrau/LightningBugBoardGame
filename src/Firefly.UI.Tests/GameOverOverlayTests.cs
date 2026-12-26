using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Phase 3 Story win UI: overlay from WinnerId / WinReason; freeze actions.
/// First Time Goal 3: "The first player who travels to Ezra with two Goal Tokens
/// and then pays the bank $6000 wins the game."
/// King Goal 3: "The first player to steal the crown wins the game."
/// GF9 Winning p.16 / Director's Cut p.25.
/// </summary>
public sealed class GameOverOverlayTests
{
    private const string Ezra = "border-georgia-r1-02";

    [Fact]
    public void Snapshot_has_no_overlay_before_a_win()
    {
        var session = StartingJobsTestHelper.Ready();
        var snap = PlayViewSnapshot.From(session, session.Game.Map);

        Assert.False(snap.GameOver);
        Assert.Null(snap.GameOverOverlay);
        Assert.Contains(snap.ActionButtons, b => b.Kind == ActionChromeKind.EndTurn && b.Enabled);
        Assert.Contains(snap.ActionButtons, b => b.Id == "fly" && b.Enabled);
    }

    [Fact]
    public void First_Time_pay_at_Ezra_shows_winner_and_reason_and_freezes_actions()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var player = session.Game.CurrentPlayer;
        player.SectorId = Ezra;
        player.Cash = 12000;
        player.BecomeSolid("contact_harken");
        player.BecomeSolid("contact_amnon-duul");

        Assert.True(session.TryFinishTravelPay(out var error), error);
        Assert.True(session.Game.GameOver);

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.True(snap.GameOver);
        Assert.NotNull(snap.GameOverOverlay);
        Assert.Equal("p1", snap.GameOverOverlay!.WinnerId);
        Assert.Equal("Mal", snap.GameOverOverlay.WinnerName);
        Assert.Equal("First Time in the Captain's Chair", snap.GameOverOverlay.StoryName);
        Assert.Equal(session.Game.WinReason, snap.GameOverOverlay.Reason);
        Assert.Contains("Goal 3", snap.GameOverOverlay.Reason);

        Assert.All(snap.ActionButtons, b => Assert.False(b.Enabled));
        Assert.Contains(snap.ActionButtons, b =>
            b.Kind == ActionChromeKind.EndTurn && b.DisabledReason == "The game is over.");
        Assert.False(snap.HasPendingEvents);
        Assert.False(snap.Pending.HasPending);

        Assert.False(session.TryMosey("alliance-lux-r1-02", out var moseyErr));
        Assert.Equal("The game is over.", moseyErr);
        Assert.False(session.TryFinishTravelPay(out var payErr));
        Assert.Equal("The game is over.", payErr);

        var seat = session.Game.CurrentPlayer.Id;
        session.EndTurn();
        Assert.Equal(seat, session.Game.CurrentPlayer.Id);
        Assert.True(session.Game.GameOver);
    }

    [Fact]
    public void King_goal_three_overlay_uses_kernel_win_reason()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        Assert.True(WinCheck.TryCompleteGoal(session.Game, player, 1, out var g1), g1);
        Assert.True(WinCheck.TryCompleteGoal(session.Game, player, 2, out var g2), g2);
        Assert.True(WinCheck.TryCompleteGoal(session.Game, player, 3, out var g3), g3);

        var overlay = GameOverBuilder.From(session.Game);
        Assert.NotNull(overlay);
        Assert.Equal("Mal", overlay!.WinnerName);
        Assert.Equal("The King of All Londinium", overlay.StoryName);
        Assert.Equal("completed Goal 3", overlay.Reason);

        var buttons = ActionBarBuilder.Build(session.Game);
        Assert.All(buttons, b => Assert.False(b.Enabled));
        Assert.False(session.TryWorkGoal(1, out var workErr));
        Assert.Equal("The game is over.", workErr);
    }

    [Fact]
    public void Restart_clears_the_overlay()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var player = session.Game.CurrentPlayer;
        player.SectorId = Ezra;
        player.Cash = 12000;
        player.BecomeSolid("contact_harken");
        player.BecomeSolid("contact_amnon-duul");
        Assert.True(session.TryFinishTravelPay(out var error), error);

        session.StartNew("scenario_king-of-all-londinium");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.False(snap.GameOver);
        Assert.Null(snap.GameOverOverlay);
        Assert.Contains(snap.ActionButtons, b => b.Id == "fly" && b.Enabled);
    }
}
