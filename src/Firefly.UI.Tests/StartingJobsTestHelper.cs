using Firefly.Core.Cards;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Existing play-loop tests need a table after Set Up. Keep up to Max Hand, then continue.
/// Dedicated starting-Jobs tests construct <see cref="HotseatGameSession"/> without this.
/// </summary>
internal static class StartingJobsTestHelper
{
    public static HotseatGameSession Ready(IRng? rng = null)
    {
        var session = rng == null ? new HotseatGameSession() : new HotseatGameSession(rng);
        KeepUpToLimit(session);
        return session;
    }

    public static void KeepUpToLimit(HotseatGameSession session)
    {
        while (session.Game.PendingChoice != null
            && string.Equals(
                session.Game.PendingChoice.Kind,
                PendingChoiceKinds.StartingJobDiscard,
                StringComparison.Ordinal))
        {
            var player = session.Game.GetPlayer(session.Game.PendingChoice.PlayerId);
            var keep = player.JobHand.Take(player.JobHandLimit).ToList();
            Assert.True(
                session.TrySubmitChoice(new ChoiceSubmission { Values = keep }, out var error),
                error);
        }

        if (session.Game.PendingChoice != null
            && string.Equals(
                session.Game.PendingChoice.Kind,
                PendingChoiceKinds.BonusStartingCrew,
                StringComparison.Ordinal))
        {
            Assert.True(
                session.TrySubmitChoice(
                    new ChoiceSubmission
                    {
                        Accepted = false,
                        SelectedOptionId = SoloStoryRules.DeclineOption
                    },
                    out var declineError),
                declineError);
        }

        while (WantedMenRules.OwnsStartPick(session.Game) && session.Game.PendingChoice != null)
        {
            var options = session.Game.PendingChoice.Options;
            Assert.NotNull(options);
            Assert.NotEmpty(options!);
            var pick = options![0];
            Assert.True(
                session.TrySubmitChoice(
                    new ChoiceSubmission { Value = pick, SelectedOptionId = pick },
                    out var startError),
                startError);
        }
    }
}
