using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Awful Lonely UI: pick a Goal, show Game Length Tokens, Fly ends the solo turn.
/// Printed Story Card Solo Game Turn / Winning the Game.
/// </summary>
public sealed class AwfulLonelyUiTests
{
    private const string Pelorum = "alliance-lux-r1-02";

    [Fact]
    public void After_starting_jobs_the_solo_goal_overlay_blocks_play()
    {
        var session = new HotseatGameSession();
        session.StartNew("scenario_awful-lonely-in-the-big-black", seatCount: 2);
        StartingJobsTestHelper.KeepUpToLimit(session);

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Equal(1, snap.SeatCount);
        Assert.Null(snap.BonusStartingCrew);
        Assert.NotNull(snap.SoloGoalPick);
        Assert.Equal(3, snap.SoloGoalPick!.Goals.Count);
        Assert.Contains(snap.ActionButtons, b => b.Id == "fly" && !b.Enabled);
        Assert.Contains(snap.ActionButtons, b => b.Kind == ActionChromeKind.EndTurn && !b.Enabled);
        Assert.Equal(20, snap.StorySheet.GameLengthTokensRemaining);
        Assert.Equal(4, snap.ActionsPerTurn);
    }

    [Fact]
    public void After_starting_jobs_bonus_crew_overlay_offers_decline()
    {
        var session = new HotseatGameSession();
        session.StartNew("scenario_awful-lonely-in-the-big-black");
        while (session.Game.PendingChoice != null
            && session.Game.PendingChoice.Kind == PendingChoiceKinds.StartingJobDiscard)
        {
            var keep = session.Game.CurrentPlayer.JobHand.Take(3).ToList();
            Assert.True(session.TrySubmitChoice(new ChoiceSubmission { Values = keep }, out var error), error);
        }

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.NotNull(snap.BonusStartingCrew);
        Assert.Contains("up to 4 Crew", snap.BonusStartingCrew!.Prompt);
        Assert.Contains("$1000", snap.BonusStartingCrew.Prompt);
        Assert.True(snap.BonusStartingCrew.Cards.Count > 0);
        Assert.Null(snap.SoloGoalPick);
    }

    [Fact]
    public void Picking_goal_two_enables_actions_and_shows_the_timer()
    {
        var session = ReadyAwful(goal: "2");
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Null(snap.SoloGoalPick);
        Assert.Equal(2, snap.StorySheet.SelectedSoloGoal);
        Assert.Contains(snap.ActionButtons, b => b.Id == "deal" && b.Enabled);
        Assert.Contains("20", snap.StorySheet.TimerHint);
    }

    [Fact]
    public void Mosey_ends_the_turn_and_spends_a_game_length_token()
    {
        var session = ReadyAwful(goal: "2");
        Assert.True(session.TryMosey(Pelorum, out var error), error);
        Assert.Equal(19, session.Game.GameLengthTokensRemaining);
        Assert.Equal(0, session.Game.ActionsUsedThisTurn);
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Equal(19, snap.StorySheet.GameLengthTokensRemaining);
        Assert.False(snap.GameOver);
    }

    [Fact]
    public void Final_turn_loss_shows_the_game_over_overlay()
    {
        var session = ReadyAwful(goal: "2");
        session.Game.GameLengthTokensRemaining = 1;
        Assert.True(session.TryMosey(Pelorum, out var error), error);
        Assert.True(session.Game.SoloFinalTurnInProgress);
        Assert.False(session.Game.CanTakeAction(TurnAction.Fly, out var flyError));
        Assert.Contains("final turn", flyError, StringComparison.OrdinalIgnoreCase);
        var finalSnap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Contains(finalSnap.ActionButtons, b => b.Id == "fly" && !b.Enabled);
        Assert.Contains(
            finalSnap.ActionButtons,
            b => b.Id == "fly" && (b.DisabledReason ?? "").Contains("final turn", StringComparison.OrdinalIgnoreCase));
        session.EndTurn();

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.True(snap.GameOver);
        Assert.NotNull(snap.GameOverOverlay);
        Assert.False(snap.GameOverOverlay!.Won);
        Assert.Contains("Time ran out", snap.GameOverOverlay.Reason);
        Assert.Contains(snap.ActionButtons, b => b.Id == "fly" && !b.Enabled);
    }

    private static HotseatGameSession ReadyAwful(string goal)
    {
        var session = new HotseatGameSession();
        session.StartNew("scenario_awful-lonely-in-the-big-black");
        StartingJobsTestHelper.KeepUpToLimit(session);
        Assert.True(
            session.TrySubmitChoice(new ChoiceSubmission { SelectedOptionId = goal }, out var error),
            error);
        return session;
    }
}
