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
        var result = new SkillCheckResult(check, new DiceRoll(new[] { 6, 1, 2 }), success: true);
        var view = SkillCheckView.From(result, "Keep Flying");
        Assert.NotNull(view);
        Assert.Equal("Talk", view!.Skill);
        Assert.Equal(7, view.Target);
        Assert.Equal(9, view.Total);
        Assert.Equal("6+1+2", view.FacesText);
        Assert.Equal("Talk 7 → rolled 9 (6+1+2) → Keep Flying", view.CompactSummary);
    }

    [Fact]
    public void Skill_reroll_PendingHost_shows_LastSkill_without_rerolling()
    {
        var session = SeedKayleeTechRerollPending();
        Assert.Equal(PendingChoiceKinds.SkillReroll, session.Game.PendingChoice!.Kind);
        Assert.NotNull(session.LastNavSkillCheck);
        Assert.Equal(new[] { 1, 1, 1 }, session.LastNavSkillCheck!.Roll.Faces);

        var skill = SkillCheckView.From(session.LastNavSkillCheck, session.LastNavSkillBandText);
        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp, skill);
        Assert.True(pending.HasPending);
        Assert.Equal(PendingQueueKind.Choice, pending.QueueKind);
        Assert.NotNull(pending.LastSkill);
        Assert.Equal(3, pending.LastSkill!.Total);
        Assert.Equal("1+1+1", pending.LastSkill.FacesText);
        Assert.Contains("Tech", pending.LastSkill.CompactSummary);

        // Snapshot carries the same roll — UI must not invent a new one.
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.NotNull(snap.Pending.LastSkill);
        Assert.Equal(pending.LastSkill.FacesText, snap.Pending.LastSkill!.FacesText);
        Assert.Equal(pending.LastSkill.Total, snap.Pending.LastSkill.Total);
    }

    [Fact]
    public void NavChoiceResume_SkillReroll_keep_updates_band_on_snapshot()
    {
        var session = SeedKayleeTechRerollPending();
        Assert.True(
            session.TrySubmitChoice(
                new ChoiceSubmission { SelectedOptionId = SkillRerollOptions.Keep },
                out var error),
            error);

        Assert.Null(session.Game.PendingChoice);
        Assert.NotNull(session.LastNavSkillCheck);
        Assert.Equal(3, session.LastNavSkillCheck!.Total);
        Assert.False(string.IsNullOrWhiteSpace(session.LastNavSkillBandText));

        var skill = SkillCheckView.From(session.LastNavSkillCheck, session.LastNavSkillBandText);
        Assert.Contains("→", skill!.CompactSummary);
        Assert.False(string.IsNullOrWhiteSpace(skill.BandText));

        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.NotNull(snap.Pending.LastSkill);
        Assert.Equal(skill.BandText, snap.Pending.LastSkill!.BandText);
    }

    [Fact]
    public void Evade_map_chrome_still_hides_PendingHost_but_keeps_LastSkill_strip_data()
    {
        // Regression: Slice B Evade hide must stay; LastSkill may still ride on the view for the strip.
        var session = new HotseatGameSession();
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
                new DiceRoll(new[] { 6, 1, 2 }),
                success: true),
            "Evade");
        var pending = PendingHostBuilder.From(session.Game, session.NavFaceUp, fakeSkill);
        Assert.False(pending.HasPending);
        Assert.Null(pending.Choice);
        Assert.NotNull(pending.LastSkill);
        Assert.Equal("Talk 7 → rolled 9 (6+1+2) → Evade", pending.LastSkill!.CompactSummary);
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
    }

    private static HotseatGameSession SeedKayleeTechRerollPending()
    {
        // Scripted faces so Kaylee's Tech re-roll suspends with a known first roll.
        var session = new HotseatGameSession(ScriptedRng.FromDieFaces(1, 1, 1));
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
