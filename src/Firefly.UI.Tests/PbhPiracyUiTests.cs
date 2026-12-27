using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// PBH piracy Work + player-chosen Boarding / Showdown skills in the hotseat session.
/// PBH p.3: boarding Tech or Negotiate; attacker then defender choose Showdown Skills.
/// </summary>
public sealed class PbhPiracyUiTests
{
    private const string Persephone = "alliance-lux-r1-01";
    private const string ContractJumper = "job_amnon-duul_contract-jumper";

    [Fact]
    public void Work_chrome_enables_Any_Rival_piracy_when_a_rival_shares_the_sector()
    {
        var session = PbhTwoSeatSameSector();
        session.Game.CurrentPlayer.JobHand.Add(ContractJumper);

        var view = WorkChromeBuilder.Build(session.Game);
        var piracy = Assert.Single(view.Attempts, a => a.Id == ContractJumper);
        Assert.True(piracy.Enabled, piracy.BlockReason);
        Assert.DoesNotContain("PiracyAction", piracy.BlockReason ?? "");
    }

    [Fact]
    public void TryWork_piracy_suspends_for_rival_then_player_chosen_boarding_skill()
    {
        var session = PbhTwoSeatSameSector();
        session.Game.CurrentPlayer.JobHand.Add(ContractJumper);

        Assert.True(session.TryWork(ContractJumper, out var error), error);
        Assert.NotNull(session.Game.PendingChoice);
        Assert.Equal(PendingChoiceKinds.RivalPlayer, session.Game.PendingChoice!.Kind);

        Assert.True(session.TrySubmitChoice(
            new ChoiceSubmission { SelectedOptionId = "p2" }, out error), error);
        Assert.Equal(PendingChoiceKinds.BoardingSkill, session.Game.PendingChoice!.Kind);
        Assert.Contains(SkillChoiceOptions.Tech, session.Game.PendingChoice.Options!);
        Assert.Contains(SkillChoiceOptions.Talk, session.Game.PendingChoice.Options!);

        var host = PendingHostBuilder.From(session.Game);
        Assert.Equal(ChoiceWidgetMode.Options, host.Choice!.WidgetMode);
    }

    [Fact]
    public void Piracy_showdown_offers_gear_decline_when_attacker_has_gear()
    {
        var session = PbhTwoSeatSameSector();
        var mal = session.Game.CurrentPlayer;
        mal.JobHand.Add(ContractJumper);
        mal.Gear.Add("gear_pistol");
        mal.TechBonus = 8;
        mal.FightBonus = 8;

        Assert.True(session.TryWork(ContractJumper, out var error), error);
        Assert.True(session.TrySubmitChoice(new ChoiceSubmission { SelectedOptionId = "p2" }, out error), error);
        Assert.True(session.TrySubmitChoice(
            new ChoiceSubmission { SelectedOptionId = SkillChoiceOptions.Talk }, out error), error);

        // Boarding can fail on live RNG; retry Work until the Showdown gear prompt or a loss path ends.
        for (var i = 0; i < 12 && session.Game.PendingChoice == null && mal.FindActive(ContractJumper) != null; i++)
        {
            if (!session.Game.CanTakeAction(TurnAction.Work, out _))
                session.EndTurn();
            if (session.Game.CurrentPlayer.Id != "p1")
                session.EndTurn();
            Assert.True(session.TryWork(ContractJumper, out error), error);
            if (session.Game.PendingChoice?.Kind == PendingChoiceKinds.RivalPlayer)
                Assert.True(session.TrySubmitChoice(new ChoiceSubmission { SelectedOptionId = "p2" }, out error), error);
            if (session.Game.PendingChoice?.Kind == PendingChoiceKinds.BoardingSkill)
                Assert.True(session.TrySubmitChoice(
                    new ChoiceSubmission { SelectedOptionId = SkillChoiceOptions.Talk }, out error), error);
        }

        if (session.Game.PendingChoice?.Kind == PendingChoiceKinds.GoodsMix)
            Assert.True(session.TrySubmitChoice(
                new ChoiceSubmission { Accepted = false, SelectedOptionId = "decline" }, out error), error);

        if (session.Game.PendingChoice?.Kind == PendingChoiceKinds.ShowdownSkill)
            Assert.True(session.TrySubmitChoice(
                new ChoiceSubmission { SelectedOptionId = SkillChoiceOptions.Fight }, out error), error);
        if (session.Game.PendingChoice?.Kind == PendingChoiceKinds.ShowdownSkill)
            Assert.True(session.TrySubmitChoice(
                new ChoiceSubmission { SelectedOptionId = SkillChoiceOptions.Fight }, out error), error);

        Assert.Equal(PendingChoiceKinds.ShowdownGear, session.Game.PendingChoice!.Kind);
        var host = PendingHostBuilder.From(session.Game);
        Assert.Equal(ChoiceWidgetMode.ShowdownGear, host.Choice!.WidgetMode);
        Assert.True(session.TrySubmitChoice(
            new ChoiceSubmission { Accepted = false, SelectedOptionId = "decline" }, out error), error);
    }

    [Fact]
    public void Bounty_confront_does_not_auto_pick_boarding_or_showdown_skills()
    {
        var session = PbhTwoSeatSameSector();
        PutWantedBillyOnRival(session);

        Assert.True(session.TryBountyConfront("bounty_billy", "p2", "crew_billy", out var error), error);
        Assert.Equal(PendingChoiceKinds.BoardingSkill, session.Game.PendingChoice!.Kind);

        Assert.True(session.TrySubmitChoice(
            new ChoiceSubmission { SelectedOptionId = SkillChoiceOptions.Talk }, out error), error);
        // Boarding may succeed or fail depending on the live RNG; either way the skill was chosen.
        if (session.Game.PendingChoice != null)
        {
            Assert.Equal(PendingChoiceKinds.ShowdownSkill, session.Game.PendingChoice.Kind);
            Assert.Equal(ShowdownSkillContexts.Attacker, session.Game.PendingChoice.ContextId);
        }
    }

    private static HotseatGameSession PbhTwoSeatSameSector()
    {
        var session = new HotseatGameSession(new SystemRng(1));
        session.StartNew(SmokeScenarios.DefaultId, useBountyDeck: true, seatCount: 2);
        StartingJobsTestHelper.KeepUpToLimit(session);
        session.Game.GetPlayer("p2").SectorId = Persephone;
        session.Game.CurrentPlayer.SectorId = Persephone;
        return session;
    }

    private static void PutWantedBillyOnRival(HotseatGameSession session)
    {
        var game = session.Game;
        Assert.NotNull(game.BountyDeck);
        Assert.NotNull(game.Crew);
        if (game.BountyDeck!.FindWanted("bounty_billy") == null)
        {
            // Cycle until Billy is face-up, or inject by claiming isn't available — seed FaceUp via deck API if present.
            for (var i = 0; i < 20 && game.BountyDeck.FindWanted("bounty_billy") == null; i++)
                game.BountyDeck.CycleWantedList();
        }

        if (game.BountyDeck.FindWanted("bounty_billy") == null)
        {
            // Last resort: confrontation still needs the card on the Most Wanted List.
            Assert.Fail("bounty_billy was not on the Most Wanted List after cycling.");
        }

        Assert.True(game.Crew!.TryGet("crew_billy", out var billy));
        Assert.True(game.GetPlayer("p2").Roster.TryHire(billy!, out var hireErr), hireErr);
    }
}
