using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// Slice D — skill-test UX: expose last SkillCheckResult (faces + total + band) on Nav
/// FaceUp / session snapshot; PendingHost chrome without re-rolling.
/// GF9 p.6: "Skill Tests are written as a Skill icon, followed by a small die and a number."
/// </summary>
public sealed class NavSkillTestUxTests
{
    private const string Persephone = "alliance-lux-r1-01";

    [Fact]
    public void SkillCheckView_compact_summary_is_faces_total_band()
    {
        var check = new SkillCheck(Skill.Talk, 7);
        var result = new SkillCheckResult(
            check, new DiceRoll(new[] { 4 }), success: true, skillPoints: 5);
        var view = SkillCheckView.From(result, "Keep Flying");
        Assert.NotNull(view);
        Assert.Equal("Talk", view!.Skill);
        Assert.Equal(7, view.Target);
        Assert.Equal(9, view.Total);
        Assert.Equal("4", view.FacesText);
        Assert.Equal("Talk 7 → rolled 9 (4 + 5 skill) → Keep Flying", view.CompactSummary);
    }

    [Fact]
    public void Skill_reroll_PendingHost_shows_LastSkill_without_rerolling()
    {
        var session = SeedKayleeTechRerollPending();
        Assert.Equal(PendingChoiceKinds.SkillReroll, session.Game.PendingChoice!.Kind);
        Assert.NotNull(session.LastNavSkillCheck);
        Assert.Equal(new[] { 1 }, session.LastNavSkillCheck!.Roll.Faces);

        var skill = SkillCheckView.From(session.LastNavSkillCheck, session.LastNavSkillBandText);
        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp, skill);
        Assert.True(pending.HasPending);
        Assert.Equal(PendingQueueKind.Choice, pending.QueueKind);
        Assert.NotNull(pending.LastSkill);
        Assert.Equal(4, pending.LastSkill!.Total);
        Assert.Equal("1", pending.LastSkill.FacesText);
        Assert.Contains("Tech", pending.LastSkill.CompactSummary);

        // Snapshot carries the same roll — UI must not invent a new one.
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.NotNull(snap.Pending.LastSkill);
        Assert.Equal(pending.LastSkill.FacesText, snap.Pending.LastSkill!.FacesText);
        Assert.Equal(pending.LastSkill.Total, snap.Pending.LastSkill.Total);
    }

    [Fact]
    public void NavChoiceResume_SkillReroll_keep_clears_LastSkill_after_FullStop()
    {
        var session = SeedKayleeTechRerollPending();
        // Strip visible mid-reroll (same test).
        Assert.NotNull(session.LastNavSkillCheck);
        Assert.Equal(4, session.LastNavSkillCheck!.Total);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { SelectedOptionId = SkillRerollOptions.Keep },
                out var error),
            error);

        // Keep the first roll, then confirm the printed Full Stop before the move ends.
        Assert.Equal(PendingChoiceKinds.NavSkillResult, session.Game.PendingChoice!.Kind);
        Assert.NotNull(session.LastNavSkillCheck);
        Assert.Equal(4, session.LastNavSkillCheck!.Total);
        Assert.Contains(NavSkillResultOptions.FullStop, session.Game.PendingChoice.Options!);

        var confirmSnap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.NotNull(confirmSnap.Pending.LastSkill);
        Assert.Equal("1", confirmSnap.Pending.LastSkill!.FacesText);

        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { SelectedOptionId = NavSkillResultOptions.FullStop },
                out var confirmError),
            confirmError);

        // Full Stop ends the move — prefs LastSkill strip clears for the next hop/card.
        Assert.Null(session.Game.PendingChoice);
        Assert.Null(session.LastNavSkillCheck);
        Assert.Null(session.LastNavSkillBandText);

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Null(snap.Pending.LastSkill);
    }

    [Fact]
    public void Evade_map_chrome_still_hides_PendingHost_but_keeps_LastSkill_strip_data()
    {
        // Regression: Slice B Evade hide must stay; LastSkill may still ride on the view for the strip.
        var session = StartingJobsTestHelper.Ready();
        Assert.True(session.TrySeedPendingChoice(
            new PendingChoice(
                session.Game.CurrentPlayer.Id,
                PendingChoiceKinds.SectorDestination,
                contextId: SectorDestinationContexts.Evade,
                options: new[] { "alliance-lux-r1-02" },
                prompt: "Evade to an adjacent Sector."),
            out var seedError), seedError);

        var fakeSkill = SkillCheckView.From(
            new SkillCheckResult(
                new SkillCheck(Skill.Talk, 7),
                new DiceRoll(new[] { 4 }),
                success: true,
                skillPoints: 5),
            "Evade");
        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp, fakeSkill);
        Assert.False(pending.HasPending);
        Assert.Null(pending.Choice);
        Assert.NotNull(pending.LastSkill);
        Assert.Equal("Talk 7 → rolled 9 (4 + 5 skill) → Evade", pending.LastSkill!.CompactSummary);
    }

    [Fact]
    public void NavChoiceResume_still_routes_BribeAmount()
    {
        // Happy-path registry: bribe widgets stay on Nav resume (do not invent new kinds).
        Assert.Equal(
            ChoiceWidgetMode.Amount,
            ChoiceWidgetRegistry.ModeFor(PendingChoiceKinds.BribeAmount, null));
        Assert.Equal(
            ChoiceWidgetMode.AcceptDecline,
            ChoiceWidgetRegistry.ModeFor(
                PendingChoiceKinds.SkillReroll,
                new[] { SkillRerollOptions.Keep, SkillRerollOptions.Reroll }));
        Assert.Equal(
            ChoiceWidgetMode.AcceptDecline,
            ChoiceWidgetRegistry.ModeFor(PendingChoiceKinds.DiscardToReroll, null));
        Assert.Equal(
            ChoiceWidgetMode.Options,
            ChoiceWidgetRegistry.ModeFor(
                PendingChoiceKinds.NavSkillResult,
                new[] { NavSkillResultOptions.FullStop }));
        Assert.Contains(PendingChoiceKinds.NavSkillResult, ChoiceWidgetRegistry.RegisteredKinds);
    }

    [Fact]
    public void FullBurn_hop_skill_shows_roll_then_confirms_before_FullStop()
    {
        const string pelorum = "alliance-lux-r1-02";
        var session = StartingJobsTestHelper.Ready(ScriptedRng.FromDieFaces(1, 1));
        session.Game.CurrentPlayer.TechBonus = 1;
        session.Game.Decks!.Alliance.PlaceOnTop(
            session.Game.Decks.Catalog.Get("nav_minor-technical-difficulty"));

        Assert.True(session.TryFullBurnHop(pelorum, out var hopError), hopError);
        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);

        Assert.Equal(PendingChoiceKinds.NavSkillResult, session.Game.PendingChoice!.Kind);
        Assert.NotNull(session.LastNavSkillCheck);
        Assert.NotNull(session.NavFaceUp);
        Assert.Contains("Full Stop", session.Game.PendingChoice.Prompt ?? "");

        var skill = SkillCheckView.From(session.LastNavSkillCheck, session.LastNavSkillBandText);
        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp, skill);
        Assert.True(pending.HasPending);
        Assert.Equal(PendingQueueKind.Choice, pending.QueueKind);
        Assert.NotNull(pending.LastSkill);
        Assert.False(string.IsNullOrWhiteSpace(pending.LastSkill!.FacesText));
        Assert.Equal(ChoiceWidgetMode.Options, pending.Choice!.WidgetMode);

        var option = session.Game.PendingChoice.Options![0];
        Assert.True(
            session.TrySubmitChoice(new ChoiceSubmission { SelectedOptionId = option }, out var confirmError),
            confirmError);
        Assert.Null(session.NavFaceUp);
        Assert.Null(session.LastNavSkillCheck);
        Assert.Equal(0, session.Game.FullBurnRangeRemaining);
    }

    private static HotseatGameSession SeedKayleeTechRerollPending()
    {
        // Scripted faces so Kaylee's Tech re-roll suspends with a known first roll.
        var session = StartingJobsTestHelper.Ready(ScriptedRng.FromDieFaces(1));
        var game = session.Game;
        var crew = CrewCatalog.LoadDefault();
        Assert.True(game.CurrentPlayer.Roster.TryHire(crew.Get("crew_kaylee"), out _));
        game.PendingNavDraws.Clear();
        game.PendingNavDraws.Add(new PendingNavDraw(Persephone, NavRegion.Alliance));
        game.Decks!.Alliance.PlaceOnTop(
            game.Decks.Catalog.Get("nav_minor-technical-difficulty"));

        Assert.True(session.TryDrawNav(out var drawError), drawError);
        Assert.NotNull(session.NavFaceUp);
        Assert.True(session.TryResolveNavOption(0, out var resolveError), resolveError);
        Assert.Equal(PendingChoiceKinds.SkillReroll, game.PendingChoice!.Kind);
        return session;
    }
}
