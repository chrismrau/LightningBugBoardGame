using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Slice F — NavResolveSession holds frozen skill / nested / kill resume without
    /// changing PendingChoice behavior from slices A–E.
    /// </summary>
    public class NavResolveSessionTests
    {
        [Fact]
        public void FreezeSkill_holds_band_until_ClearFrozenKillSkill()
        {
            var session = new NavResolveSession();
            var check = new SkillCheck(Skill.Fight, 7);
            Assert.True(check.TryResolve(
                new PlayerState("p1", "Mal", "alliance-lux-r1-02", fuel: 2) { FightBonus = 8 },
                ScriptedRng.FromDieFaces(6),
                out var result,
                out var error), error);

            session.FreezeSkill(result, "Kill 2 Crew. Full Stop.", bandEffects: null, FlightOutcome.FullStop);
            session.HoldKillResume(1, new NavResolveChoice());
            session.NestedSkillTreeDetails = "Fight 8  1-7 Kill 1 Crew. Warrant Issued. Full Stop.  8+ Evade.";

            Assert.True(session.FrozenSkillReady);
            Assert.Same(result, session.FrozenSkillCheck);
            Assert.Equal("Kill 2 Crew. Full Stop.", session.FrozenBandText);
            Assert.Equal(FlightOutcome.FullStop, session.FrozenOutcome);
            Assert.Equal(1, session.PendingKillOptionIndex);
            Assert.Contains("Fight 8", session.NestedSkillTreeDetails);

            session.ClearFrozenKillSkill();

            Assert.False(session.FrozenSkillReady);
            Assert.Null(session.FrozenSkillCheck);
            Assert.Null(session.FrozenBandText);
            Assert.Null(session.FrozenBandEffects);
            Assert.Equal(FlightOutcome.KeepFlying, session.FrozenOutcome);
            Assert.Equal(-1, session.PendingKillOptionIndex);
            Assert.Null(session.PendingKillResolveChoice);
            Assert.Null(session.PendingRerollResult);
            // Nested stub is owned by the nested-tree resume path, not kill freeze clear.
            Assert.Contains("Fight 8", session.NestedSkillTreeDetails);
        }

        [Fact]
        public void IsResuming_is_true_only_while_a_Nav_resume_flag_is_set()
        {
            var session = new NavResolveSession();
            Assert.False(session.IsResuming);
            session.ResumingKillVictims = true;
            Assert.True(session.IsResuming);
            session.ResumingKillVictims = false;
            session.ResumingSectorDestination = true;
            Assert.True(session.IsResuming);
        }

        [Fact]
        public void Goal_and_Nav_Evade_ContextIds_share_evade_prefix()
        {
            Assert.Equal("evade", SectorDestinationContexts.Evade);
            Assert.Equal("evade:eds", SectorDestinationContexts.EvadeEds);
            Assert.Equal("evade:goal-4", SectorDestinationContexts.EvadeGoal(4));
            Assert.True(SectorDestinationContexts.IsEvade(SectorDestinationContexts.Evade));
            Assert.True(SectorDestinationContexts.IsEvade(SectorDestinationContexts.EvadeEds));
            Assert.True(SectorDestinationContexts.IsEvade(SectorDestinationContexts.EvadeGoal(4)));
            Assert.False(SectorDestinationContexts.IsEvade("goal-evade:4"));
            Assert.True(SectorDestinationContexts.TryParseEvadeGoal("evade:goal-4", out var n));
            Assert.Equal(4, n);
        }

        [Fact]
        public void Overlay_cards_prefer_structured_skillCheck_over_prose_parse()
        {
            var catalog = NavCatalog.LoadFromFile(GameData.NavCardsPath);
            var punctured = catalog.Get("nav_punctured-fuel-lines").Options[0];
            Assert.NotNull(punctured.SkillCheck);
            Assert.Equal(Skill.Tech, punctured.SkillCheck!.Skill);
            Assert.Equal(5, punctured.SkillCheck.Target);
            Assert.True(punctured.HasStructuredBands);

            var tariff = catalog.Get("nav_local-tariff-patrol").Options[0];
            Assert.NotNull(tariff.SkillCheck);
            Assert.Equal(Skill.Talk, tariff.SkillCheck!.Skill);
            Assert.True(tariff.SkillCheck.BribesAllowed);
            Assert.True(tariff.HasStructuredBands);
        }
    }
}
