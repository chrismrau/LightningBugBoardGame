using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

public sealed class WantedMenUiTests
{
    [Fact]
    public void Wanted_Men_session_asks_for_a_Border_or_Rim_start_after_Jobs()
    {
        var session = new HotseatGameSession();
        session.StartNew("scenario_wanted-men");
        StartingJobsDiscardKeep(session);

        Assert.True(WantedMenRules.OwnsStartPick(session.Game));
        Assert.Equal(1, session.Game.CurrentPlayer.Warrants);
        Assert.NotNull(session.Game.AllianceAlertDeck!.Active);
        Assert.DoesNotContain(
            "alliance-lux-r1-01",
            session.Game.PendingChoice!.Options!);

        var sheet = StorySheetBuilder.From(session.Game);
        Assert.Contains(sheet.SpecialRules, r => r.Name == "Crime Pays");
        Assert.Contains(sheet.SpecialRules, r => r.Name == "Nabbed!");
    }

    private static void StartingJobsDiscardKeep(HotseatGameSession session)
    {
        while (session.Game.PendingChoice != null
            && session.Game.PendingChoice.Kind == PendingChoiceKinds.StartingJobDiscard)
        {
            var player = session.Game.GetPlayer(session.Game.PendingChoice.PlayerId);
            var keep = player.JobHand.Take(player.JobHandLimit).ToList();
            Assert.True(
                session.TrySubmitChoice(new ChoiceSubmission { Values = keep }, out var error),
                error);
        }
    }
}
