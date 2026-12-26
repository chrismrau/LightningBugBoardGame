using Firefly.Core.Abilities;
using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Crew Action UI: printed Morale Booster / Love Bot “use an Action”, plus hire via Buy.
/// Director’s Cut p.15: four Action types — Fly, Buy, Deal, Work. Hiring Crew is Buy (p.18).
/// Supplies.tsv Emma: “You may use an Action on your turn to remove Disgruntled from a Crew other than Emma.”
/// Love Bot: “You may use an Action on your turn to Remove Disgruntled from a Crew.”
/// FAQ 4.1 p.8: abilities that say “may” are optional.
/// </summary>
public sealed class CrewActionTests
{
    [Fact]
    public void Crew_button_disabled_at_King_start_without_a_Morale_Booster()
    {
        var session = StartingJobsTestHelper.Ready();
        var (ok, reason) = CrewChromeBuilder.Legality(session.Game);
        Assert.False(ok);
        Assert.Contains("Emma", reason, StringComparison.OrdinalIgnoreCase);

        var buttons = ActionBarBuilder.Build(session.Game);
        Assert.Contains(buttons, b => b.Id == "crew" && !b.Enabled);
        Assert.Contains(buttons, b => b.Id == "buy" && b.Enabled);
    }

    [Fact]
    public void Buy_hires_a_Supply_Crew_card_onto_the_roster()
    {
        // Director’s Cut p.18: “Taking a Buy Action allows you to purchase Supply Cards (Crew, Gear and Ship Upgrades)”
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.Game.SupplyDecks!.TryGet("Persephone", out var market));
        var crewCard = FindCrewOnPersephone(session, market);
        Assert.NotNull(crewCard);

        var cashBefore = session.Game.CurrentPlayer.Cash;
        Assert.True(session.TryBuyConsiderFromDiscard(crewCard!.Id, out var considerError), considerError);
        Assert.True(
            session.TryFinishBuyConsider(0, 0, new[] { crewCard.Id }, out var buyError),
            buyError);

        Assert.NotNull(session.Game.CurrentPlayer.Roster.Find(crewCard.Id));
        Assert.Equal(cashBefore - crewCard.Cost, session.Game.CurrentPlayer.Cash);
        Assert.Equal(TurnAction.Buy, session.Game.LastAction);
        Assert.DoesNotContain(market.Discard, c => c.Id == crewCard.Id);
    }

    [Fact]
    public void Morale_Booster_clears_Disgruntled_and_consumes_Crew()
    {
        var session = StartingJobsTestHelper.Ready();
        HireEmma(session);
        var leader = session.Game.CurrentPlayer.Roster.Leader!;
        session.Game.CurrentPlayer.Roster.Disgruntle(leader);

        var (ok, _) = CrewChromeBuilder.Legality(session.Game);
        Assert.True(ok);
        var chrome = CrewChromeBuilder.Build(session.Game);
        Assert.Contains(chrome.Targets, t => t.CrewId == leader.Id);
        Assert.DoesNotContain(chrome.Targets, t => t.CrewId == "crew_emma");

        Assert.True(session.TryMoraleBooster(leader.Id, out var error), error);
        Assert.False(leader.Disgruntled);
        Assert.Equal(TurnAction.Crew, session.Game.LastAction);
        Assert.False(session.Game.CanTakeAction(TurnAction.Crew, out _));
    }

    [Fact]
    public void Morale_Booster_without_target_suspends_and_session_resume_clears()
    {
        var session = StartingJobsTestHelper.Ready();
        HireEmma(session);
        var leader = session.Game.CurrentPlayer.Roster.Leader!;
        session.Game.CurrentPlayer.Roster.Disgruntle(leader);

        // Session returns true when the kernel suspends a PendingChoice (same as Shore Leave / Deal).
        Assert.True(session.TryMoraleBooster(null, out var error), error);
        Assert.Equal(PendingChoiceKinds.MoraleBoosterTarget, session.Game.PendingChoice!.Kind);
        Assert.Contains(leader.Id, session.Game.PendingChoice.Options!);
        Assert.False(session.Game.ActionWasUsed(TurnAction.Crew));

        Assert.True(
            session.TrySubmitChoice(new ChoiceSubmission { SelectedOptionId = leader.Id }, out var submitError),
            submitError);
        Assert.Null(session.Game.PendingChoice);
        Assert.False(leader.Disgruntled);
        Assert.Equal(TurnAction.Crew, session.Game.LastAction);
    }

    [Fact]
    public void Emma_cannot_clear_her_own_Disgruntled()
    {
        var session = StartingJobsTestHelper.Ready();
        HireEmma(session);
        var emma = session.Game.CurrentPlayer.Roster.Find("crew_emma")!;
        session.Game.CurrentPlayer.Roster.Disgruntle(emma);

        var (ok, reason) = CrewChromeBuilder.Legality(session.Game);
        Assert.False(ok);
        Assert.Contains("Disgruntled", reason, StringComparison.OrdinalIgnoreCase);
        Assert.False(session.TryMoraleBooster(emma.Id, out _));
        Assert.True(emma.Disgruntled);
        Assert.False(session.Game.ActionWasUsed(TurnAction.Crew));
    }

    [Fact]
    public void Love_Bot_clears_any_Disgruntled_crew_including_the_carrier()
    {
        var session = StartingJobsTestHelper.Ready();
        session.StartNew(SmokeScenarios.DefaultId, useBlueSun: true);
        StartingJobsTestHelper.KeepUpToLimit(session);
        var player = session.Game.CurrentPlayer;
        Assert.True(session.Game.Crew!.TryGet("crew_kaylee", out var kaylee));
        Assert.True(player.Roster.TryHire(kaylee, out _));
        player.Gear.Add("gear_love-bot_bluesun");
        Assert.True(GearCarriage.TryAssign(
            session.Game, player, "gear_love-bot_bluesun", kaylee.Id, out var assignError), assignError);
        player.Roster.Disgruntle(player.Roster.Find(kaylee.Id)!);

        Assert.True(CrewChromeBuilder.Legality(session.Game).Ok);
        Assert.True(session.TryMoraleBooster(kaylee.Id, out var error), error);
        Assert.False(player.Roster.Find(kaylee.Id)!.Disgruntled);
        Assert.Equal(TurnAction.Crew, session.Game.LastAction);
    }

    private static void HireEmma(HotseatGameSession session)
    {
        Assert.True(session.Game.Crew!.TryGet("crew_emma", out var emma));
        Assert.True(session.Game.CurrentPlayer.Roster.TryHire(emma, out _));
    }

    private static SupplyCard? FindCrewOnPersephone(HotseatGameSession session, SupplyMarket market)
    {
        foreach (var card in market.Discard)
        {
            if (card.Kind == SupplyKind.Crew)
                return card;
        }

        // Priming the Pump may not leave a Crew in discard; pull from the deck into discard for the test.
        while (market.TryDraw(out var drawn))
        {
            market.Discard.Add(drawn);
            if (drawn.Kind == SupplyKind.Crew)
                return drawn;
        }

        return null;
    }
}
