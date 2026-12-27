using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

public sealed class KalidasaNavUiTests
{
    [Fact]
    public void Wanted_Men_Kalidasa_off_has_no_Corvette_and_no_Persistent_Pursuit()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_wanted-men", useKalidasa: false);
        StartingJobsTestHelper.KeepUpToLimit(session);

        Assert.False(session.UseKalidasa);
        Assert.Null(session.Game.Tokens.OperativeCorvetteSectorId);
        Assert.Equal(0, session.Game.Decks!.Alliance.CountCard("nav_persistent-pursuit"));
        Assert.Equal(0, session.Game.Decks.Border.CountCard("nav_persistent-pursuit"));
        Assert.Equal(0, session.Game.Decks.Rim.CountCard("nav_persistent-pursuit"));
    }

    [Fact]
    public void Wanted_Men_Kalidasa_on_places_Corvette_and_Persistent_Pursuit()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew("scenario_wanted-men", useKalidasa: true);
        StartingJobsTestHelper.KeepUpToLimit(session);

        Assert.True(session.UseKalidasa);
        Assert.Equal(
            GameSetup.OperativeCorvetteStartSectorId,
            session.Game.Tokens.OperativeCorvetteSectorId);
        Assert.Equal(4, session.Game.Decks!.Border.CountCard("nav_persistent-pursuit"));

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.True(snap.UseKalidasa);
        Assert.Contains(snap.Markers, m => m.Kind == MarkerKind.Corvette);
    }
}
