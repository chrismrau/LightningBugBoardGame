using Firefly.Core.Cards;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Phase 1 Story sheet: goals, completed flags, Goal Tokens, cash-to-win hints
/// from kernel Scenario + PlayerState. GF9 Winning p.16; printed Story cards.
/// </summary>
public sealed class StorySheetTests
{
    [Fact]
    public void King_of_All_Londinium_sheet_shows_three_goals_and_tokens()
    {
        var session = StartingJobsTestHelper.Ready();
        var sheet = StorySheetBuilder.From(session.Game);

        Assert.Equal("scenario_king-of-all-londinium", sheet.ScenarioId);
        Assert.Equal("The King of All Londinium", sheet.Name);
        Assert.Equal("The first player to complete Goal 3 wins.", sheet.WinText);
        Assert.Null(sheet.TravelPayFinish);
        Assert.True(sheet.NumberedGoalsInOrder);
        Assert.True(sheet.UsesGoalTokens);
        Assert.Equal(TokenArtUrls.Goal, sheet.GoalTokenUrl);
        Assert.Equal(0, sheet.GoalTokens);
        Assert.Null(sheet.CashHint);
        Assert.False(sheet.GoalsAreSelectable);
        Assert.Equal(3, sheet.Goals.Count);
        Assert.Equal(0, sheet.CompletedGoalCount);

        Assert.Equal("Takes a Master's Touch", sheet.Goals[0].Name);
        Assert.False(sheet.Goals[0].Completed);
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("Jiangyin"));
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("Misbehave 2"));
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("Talk 9"));
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("1-5") && l.Contains("Pay $1,000"));
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("6-8") && l.Contains("Pay $7,000"));
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("9+") && l.Contains("Pay $5,000"));

        Assert.Equal("...and Knowing is Half the Battle", sheet.Goals[1].Name);
        Assert.Contains(sheet.Goals[1].Lines, l => l.Contains("Londinium"));
        Assert.Contains(sheet.Goals[1].Lines, l => l.Contains("Tech 7"));

        Assert.Equal("Two Card Monty", sheet.Goals[2].Name);
        Assert.Contains(sheet.Goals[2].Lines, l => l.Contains("Boros"));
        Assert.Contains(sheet.Goals[2].Lines, l => l.Contains("Fight 10"));
        Assert.Contains(sheet.Goals[2].Lines, l => l.Contains("crown"));
    }

    [Fact]
    public void Completing_a_King_goal_sets_the_flag_and_Goal_Token()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        Assert.True(WinCheck.TryCompleteGoal(session.Game, player, 1, out var error), error);

        var sheet = StorySheetBuilder.From(session.Game);
        Assert.True(sheet.Goals[0].Completed);
        Assert.False(sheet.Goals[1].Completed);
        Assert.Equal(1, sheet.CompletedGoalCount);
        Assert.Equal(1, sheet.GoalTokens);
    }

    [Fact]
    public void First_Time_sheet_shows_Goal_Tokens_and_cash_hints()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var sheet = StorySheetBuilder.From(session.Game);

        Assert.Equal("First Time in the Captain's Chair", sheet.Name);
        Assert.True(sheet.UsesGoalTokens);
        Assert.Equal(3, sheet.Goals.Count);
        Assert.Contains("Goal 3", sheet.WinText);
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("Solid with 2"));
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("Goal Token"));
        Assert.Equal(6000, sheet.Goals[1].CashNeed);
        Assert.Contains("$6,000", sheet.CashHint);
        Assert.Equal(6000, sheet.Goals[2].PayNeed);
        Assert.Equal(2, sheet.Goals[2].GoalTokensNeed);
        Assert.Contains("Ezra", sheet.Goals[2].Lines[0]);
        Assert.Equal("Goal 2: $6,000", sheet.CompactCashHint);
        Assert.NotNull(sheet.TravelPayFinish);
        Assert.Equal(3, sheet.TravelPayFinish!.GoalNumber);
        Assert.Equal("Pay the bank $6,000", sheet.TravelPayFinish.Label);
        Assert.False(sheet.TravelPayFinish.Enabled);
        Assert.Contains("Goal 1", sheet.TravelPayFinish.BlockReason);
    }

    [Fact]
    public void First_Time_completed_flags_follow_WinCheck_auto_claim()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var player = session.Game.CurrentPlayer;
        player.BecomeSolid("contact_harken");
        player.BecomeSolid("contact_amnon-duul");
        WinCheck.Refresh(session.Game);

        var sheet = StorySheetBuilder.From(session.Game);
        Assert.True(sheet.Goals[0].Completed);
        Assert.False(sheet.Goals[1].Completed);
        Assert.Equal(1, sheet.GoalTokens);
    }

    [Fact]
    public void Wanted_Men_shows_cash_to_win_and_no_Goal_Tokens()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_wanted-men");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var sheet = StorySheetBuilder.From(session.Game);

        Assert.Equal("Wanted Men", sheet.Name);
        Assert.Empty(sheet.Goals);
        Assert.False(sheet.UsesGoalTokens);
        Assert.Contains("$20,000", sheet.WinText);
        Assert.Contains("$30,000", sheet.WinText);
        Assert.Contains("$20,000", sheet.CashHint);
        Assert.Equal("$20,000", sheet.CompactCashHint);
        Assert.Contains(sheet.SpecialRules, r => r.Name == "Crime Pays");
    }

    [Fact]
    public void Awful_Lonely_shows_printed_selectable_Goals_without_inventing_a_pick()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_awful-lonely-in-the-big-black");
        StartingJobsTestHelper.KeepUpToLimit(session);
        Assert.NotNull(SoloGoalPickBuilder.From(session.Game));
        Assert.True(
            session.TrySubmitChoice(new ChoiceSubmission { SelectedOptionId = "2" }, out var pickError),
            pickError);
        var sheet = StorySheetBuilder.From(session.Game);

        Assert.Equal("Awful Lonely in the Big Black", sheet.Name);
        Assert.True(sheet.GoalsAreSelectable);
        Assert.Equal(2, sheet.SelectedSoloGoal);
        Assert.False(sheet.UsesGoalTokens);
        Assert.Equal(3, sheet.Goals.Count);
        Assert.All(sheet.Goals, g => Assert.False(g.Completed));
        Assert.Contains("select one Goal", sheet.WinText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(sheet.Goals[0].Lines, l => l.Contains("Solid with 5"));
        Assert.Equal(15000, sheet.Goals[1].CashNeed);
        Assert.Contains(sheet.Goals[2].Lines, l => l.Contains("20"));
        Assert.Equal("Goal 2: $15,000", sheet.CompactCashHint);

        session.StartNew("scenario_awful-lonely-in-the-big-black");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var beforePick = StorySheetBuilder.From(session.Game);
        Assert.Null(beforePick.CompactCashHint);
        Assert.Equal(20, sheet.GameLengthTokensRemaining);
        Assert.Null(WinCheck.Evaluate(session.Game, WinPhase.Immediate));
    }

    [Fact]
    public void Snapshot_includes_Story_sheet_for_smoke_King()
    {
        var session = StartingJobsTestHelper.Ready();
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Equal(session.Game.Scenario!.Name, snap.StorySheet.Name);
        Assert.Equal(3, snap.StorySheet.Goals.Count);
        Assert.True(snap.StorySheet.UsesGoalTokens);
    }

    [Fact]
    public void Catalog_parses_Awful_Lonely_selectable_Goals_and_Wanted_Men_optional_cash()
    {
        var catalog = ScenarioCatalog.LoadDefault();
        var awful = catalog.Get("scenario_awful-lonely-in-the-big-black");
        Assert.Empty(awful.Goals);
        Assert.Equal(3, awful.SelectableGoals.Count);
        Assert.Equal("endWithCash", awful.SelectableGoals[1].Type);
        Assert.Equal(15000, awful.SelectableGoals[1].Cash);
        Assert.True(awful.Solo);
        Assert.Equal(20, awful.GameLengthTokenCount);

        var wanted = catalog.Get("scenario_wanted-men");
        Assert.Equal(20000, wanted.WinCash);
        Assert.Equal(30000, wanted.WinOptionalCash);
    }

    [Fact]
    public void First_Time_session_hook_pays_the_bank_at_Ezra_and_wins()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        StartingJobsTestHelper.KeepUpToLimit(session);
        var player = session.Game.CurrentPlayer;
        player.SectorId = "border-georgia-r1-02";
        player.Cash = 12000;
        player.BecomeSolid("contact_harken");
        player.BecomeSolid("contact_amnon-duul");

        var sheet = StorySheetBuilder.From(session.Game);
        Assert.True(sheet.Goals[0].Completed);
        Assert.True(sheet.Goals[1].Completed);
        Assert.True(sheet.TravelPayFinish!.Enabled);

        var work = WorkChromeBuilder.Build(session.Game);
        Assert.DoesNotContain(work.Attempts, a => a.Kind == WorkAttemptKind.Goal);

        Assert.True(session.TryFinishTravelPay(out var error), error);
        Assert.True(session.Game.GameOver);
        Assert.Equal("p1", session.Game.WinnerId);
        Assert.Equal(6000, player.Cash);
        Assert.Contains(3, player.CompletedGoals);
        Assert.Equal(TurnAction.None, session.Game.LastAction);
    }

    [Fact]
    public void First_Time_finish_stays_illegal_until_Ezra_tokens_and_cash()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        StartingJobsTestHelper.KeepUpToLimit(session);
        Assert.False(session.TryFinishTravelPay(out var startErr));
        Assert.Contains("Goal 1", startErr);

        var player = session.Game.CurrentPlayer;
        player.BecomeSolid("contact_harken");
        player.BecomeSolid("contact_amnon-duul");
        player.Cash = 12000;
        WinCheck.Refresh(session.Game);
        Assert.False(session.TryFinishTravelPay(out var locErr));
        Assert.Contains("Ezra", locErr);
        Assert.False(session.Game.GameOver);
    }
}
