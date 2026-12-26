using Firefly.Core.Cards;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Phase 4 Story win UI: player discards starting Jobs; Story startingJobs honored.
/// Standard Game Set Up step 6; First Time / Wanted Men printed Set-Up.
/// </summary>
public sealed class StartingJobsDiscardUiTests
{
    [Fact]
    public void New_session_opens_starting_Jobs_discard_before_play()
    {
        var session = new HotseatGameSession();
        var snap = PlayViewSnapshot.From(session, session.Game.Map);

        Assert.NotNull(snap.StartingJobsDiscard);
        Assert.Equal(5, snap.StartingJobsDiscard!.Jobs.Count);
        Assert.Equal(3, snap.StartingJobsDiscard.HandLimit);
        Assert.False(snap.Pending.HasPending);
        Assert.Contains(snap.ActionButtons, b => b.Id == "fly" && !b.Enabled);
        Assert.Contains(snap.ActionButtons, b => b.Kind == ActionChromeKind.EndTurn && !b.Enabled);
        Assert.All(session.Game.SupplyDecks!.Markets, m => Assert.Equal(0, m.Discard.Count));
    }

    [Fact]
    public void Confirm_keep_three_primes_supply_and_enables_actions()
    {
        var session = new HotseatGameSession();
        var keep = session.Game.CurrentPlayer.JobHand.Take(3).ToList();
        Assert.True(session.TrySubmitChoice(new ChoiceSubmission { Values = keep }, out var error), error);

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Null(snap.StartingJobsDiscard);
        Assert.Equal(keep, session.Game.CurrentPlayer.JobHand);
        Assert.Contains(snap.ActionButtons, b => b.Id == "fly" && b.Enabled);
        Assert.All(session.Game.SupplyDecks!.Markets, m => Assert.Equal(3, m.Discard.Count));
    }

    [Fact]
    public void First_Time_snapshot_shows_Harken_and_Amnon_jobs_only()
    {
        var session = new HotseatGameSession();
        session.StartNew("scenario_first-time-in-the-captains-chair");
        var view = StartingJobsDiscardBuilder.From(session.Game);
        Assert.NotNull(view);
        Assert.Equal(2, view!.Jobs.Count);
        Assert.All(view.Jobs, j =>
            Assert.True(
                ContactNames.EqualsName(j.ContactName, "Harken")
                || ContactNames.EqualsName(j.ContactName, "Amnon Duul")));
    }

    [Fact]
    public void Wanted_Men_snapshot_shows_only_printed_Contacts()
    {
        var session = new HotseatGameSession();
        session.StartNew("scenario_wanted-men");
        var view = StartingJobsDiscardBuilder.From(session.Game);
        Assert.NotNull(view);
        Assert.Equal(5, view!.Jobs.Count);
        var allowed = new[] { "Patience", "Badger", "Niska", "Mr. Universe", "Fanty & Mingo" };
        Assert.All(view.Jobs, j =>
            Assert.Contains(allowed, name => ContactNames.EqualsName(name, j.ContactName)));
    }

    [Fact]
    public void King_and_Awful_Lonely_use_standard_five_Contact_deal()
    {
        foreach (var id in new[]
                 {
                     "scenario_king-of-all-londinium",
                     "scenario_awful-lonely-in-the-big-black"
                 })
        {
            var session = new HotseatGameSession();
            session.StartNew(id);
            var view = StartingJobsDiscardBuilder.From(session.Game);
            Assert.NotNull(view);
            Assert.Equal(5, view!.Jobs.Count);
        }
    }
}
