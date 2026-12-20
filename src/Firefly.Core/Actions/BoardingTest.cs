using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    /// <summary>
    /// PBH p.3 / Director's Cut: Boarding Rival Ships.
    /// "The player may choose to use either TECH or NEGOTIATE skill."
    /// FAQ 4.1 p.9: Boarding is a prerequisite — not convertible to Fight (Stitch).
    /// Printed piracy cards: Tech 6 or Negotiate 6 (Skill Test: d6 + Skill Points).
    /// Cortland: Negotiate Boarding is a Negotiate Test (not a Showdown) — Bribes apply.
    /// </summary>
    public static class BoardingTest
    {
        public const int DefaultTarget = 6;

        public static bool IsAllowedSkill(Skill skill) =>
            skill == Skill.Tech || skill == Skill.Talk;

        /// <summary>
        /// Boarding skill gate including Electronic Defense Suite on the defender
        /// (Supplies.tsv: rivals may not use Tech for Boarding Tests).
        /// </summary>
        public static bool IsAllowedSkill(Skill skill, PlayerState? defender, out string? error)
        {
            if (!IsAllowedSkill(skill))
            {
                error = "Boarding Test uses Tech or Negotiate only (PBH p.3).";
                return false;
            }

            if (skill == Skill.Tech
                && defender != null
                && ElectronicDefenseSuiteAction.BlocksTechBoarding(defender))
            {
                error = "Electronic Defense Suite: rivals may not use Tech Skill for Boarding Tests.";
                return false;
            }

            error = null;
            return true;
        }

        /// <summary>
        /// Resolve a Boarding Test. Fails closed if Fight (or other) is chosen.
        /// Applies Cortland <c>bribesOnAnyNegotiate</c> on Talk. Callers must suspend
        /// via <see cref="SkillCheck.NeedsBribeChoice"/> before resolving when needed.
        /// Optional <paramref name="defender"/> applies Mag-Grappler / Booby Trap / EDS Tech mods.
        /// </summary>
        public static bool TryResolve(
            PlayerState player,
            Skill skill,
            IRng rng,
            out SkillCheckResult result,
            out string? error,
            int target = DefaultTarget,
            SkillCheckChoice? choice = null,
            PlayerState? defender = null,
            GameState? game = null)
        {
            result = null!;
            if (!IsAllowedSkill(skill, defender, out error))
                return false;

            if (target < 1)
                target = DefaultTarget;

            var check = SkillCheck.WithAbilityBribes(new SkillCheck(skill, target), player);
            var extraDice = TechDiceModifier(player, defender, skill);
            return check.TryResolve(
                player, rng, out result, out error, choice, game, extraDice: extraDice);
        }

        /// <summary>
        /// Build the Boarding SkillCheck with Cortland Bribes enablement (no roll yet).
        /// </summary>
        public static SkillCheck BuildCheck(PlayerState player, Skill skill, int target = DefaultTarget)
        {
            if (target < 1)
                target = DefaultTarget;
            return SkillCheck.WithAbilityBribes(new SkillCheck(skill, target), player);
        }

        /// <summary>
        /// Mag-Grappler +3 Tech (attacker) and Booby Trap −2 Tech (defender) for Boarding.
        /// </summary>
        public static int TechDiceModifier(
            PlayerState attacker,
            PlayerState? defender,
            Skill boardSkill) =>
            MagGrapplerAction.BoardingTechDiceModifier(attacker, boardSkill)
            + BoobyTrapAction.BoardingTechDiceModifier(defender, boardSkill);

        /// <summary>
        /// Parse "Tech 6 or Negotiate 6" style boarding target from job Description.
        /// </summary>
        public static int TargetFromDescription(string? description)
        {
            if (string.IsNullOrWhiteSpace(description))
                return DefaultTarget;
            if (SkillCheck.TryParse(description, out var check))
                return check.Target;
            return DefaultTarget;
        }
    }
}
