using Firefly.Core.Abilities;
using Firefly.Core.State;

namespace Firefly.Core.Cards
{
    /// <summary>
    /// Thin hooks for Showdown may re-rolls (Guardian / Chari). Null = undecided → PendingChoice.
    /// </summary>
    public sealed class ShowdownChoice
    {
        /// <summary>Attacker Guardian: re-roll own die.</summary>
        public bool? AttackerAcceptReroll { get; set; }
        /// <summary>Defender Guardian: re-roll own die.</summary>
        public bool? DefenderAcceptReroll { get; set; }
        /// <summary>Attacker Chari: force defender to re-roll.</summary>
        public bool? AttackerForceRivalReroll { get; set; }
        /// <summary>Defender Chari: force attacker to re-roll.</summary>
        public bool? DefenderForceRivalReroll { get; set; }
    }

    public sealed class ShowdownResult
    {
        public int AttackerTotal { get; }
        public int DefenderTotal { get; }
        public int AttackerDie { get; }
        public int DefenderDie { get; }
        public bool AttackerWins { get; }

        public ShowdownResult(int attackerSkill, int attackerDie, int defenderSkill, int defenderDie)
        {
            AttackerDie = attackerDie;
            DefenderDie = defenderDie;
            AttackerTotal = attackerSkill + attackerDie;
            DefenderTotal = defenderSkill + defenderDie;
            AttackerWins = AttackerTotal > DefenderTotal;
        }

        public ShowdownResult WithDice(int attackerDie, int defenderDie, int attackerSkill, int defenderSkill) =>
            new ShowdownResult(attackerSkill, attackerDie, defenderSkill, defenderDie);
    }

    /// <summary>
    /// PBH Showdown: attacker and defender each add 1d6 to a chosen skill.
    /// Defender wins ties. Thrillin' Heroics Bonus Rolls apply (PBH p.3).
    /// FAQ 4.1 p.9: after choosing the Showdown Skill, treat it as that type of Skill Test.
    /// Guardian / Chari may re-rolls suspend via PendingChoice (FAQ 4.1 p.8).
    /// </summary>
    public static class Showdown
    {
        public static ShowdownResult Resolve(int attackerSkill, int defenderSkill, IRng rng) =>
            Resolve(attackerSkill, defenderSkill, rng, null, null, Skill.Fight, Skill.Fight, null);

        /// <summary>
        /// Showdown roll with Thrillin' Heroics (and Bester: Tech Showdowns skip Heroics).
        /// Dice faces are summed into <see cref="ShowdownResult.AttackerDie"/> /
        /// <see cref="ShowdownResult.DefenderDie"/> so totals stay skill + dice.
        /// </summary>
        public static ShowdownResult Resolve(
            int attackerSkill,
            int defenderSkill,
            IRng rng,
            PlayerState? attacker,
            PlayerState? defender,
            Skill attackSkill,
            Skill defendSkill,
            GameState? game)
        {
            var attackDie = RollShowdownDice(attacker, attackSkill, rng, game);
            var defendDie = RollShowdownDice(defender, defendSkill, rng, game);
            return new ShowdownResult(attackerSkill, attackDie, defenderSkill, defendDie);
        }

        /// <summary>
        /// Director's Cut p.14 / PBH p.3: Firefly face counts as 6 and grants a Bonus Roll.
        /// FAQ 4.1 p.2: re-roll any 1 when the chosen Skill's gear applies.
        /// </summary>
        public static int RollShowdownDice(
            PlayerState? player,
            Skill skill,
            IRng rng,
            GameState? game)
        {
            var sum = 0;
            var heroics = player == null
                || skill != Skill.Tech
                || !AbilityDispatcher.HasNoHeroicsOnTech(player);
            int face;
            do
            {
                face = Dice.D6(rng);
                if (game != null && player != null
                    && AbilityDispatcher.HasRerollOnes(game, player, skill))
                {
                    while (face == 1)
                        face = Dice.D6(rng);
                }
                sum += face;
            } while (heroics && face == 6);
            return sum;
        }

        public static int BestSkill(CrewCard card)
        {
            var best = card.Fight;
            if (card.Tech > best)
                best = card.Tech;
            if (card.Talk > best)
                best = card.Talk;
            return best;
        }

        public static int Of(State.PlayerState player, Skill skill) =>
            skill == Skill.Fight ? player.Fight
            : skill == Skill.Tech ? player.Tech
            : player.Talk;

        /// <summary>
        /// Next Showdown may that still needs a PendingChoice, or null when fully decided.
        /// Order: attacker own → defender own → attacker force rival → defender force rival.
        /// </summary>
        public static string? NextRerollContext(
            State.PlayerState attacker,
            State.PlayerState defender,
            ShowdownChoice? choice)
        {
            choice ??= new ShowdownChoice();
            if (Abilities.AbilityDispatcher.HasShowdownReroll(attacker)
                && choice.AttackerAcceptReroll == null)
                return State.ShowdownRerollContexts.AttackerOwn;
            if (Abilities.AbilityDispatcher.HasShowdownReroll(defender)
                && choice.DefenderAcceptReroll == null)
                return State.ShowdownRerollContexts.DefenderOwn;
            if (Abilities.AbilityDispatcher.HasShowdownForceRivalReroll(attacker)
                && choice.AttackerForceRivalReroll == null)
                return State.ShowdownRerollContexts.AttackerForceRival;
            if (Abilities.AbilityDispatcher.HasShowdownForceRivalReroll(defender)
                && choice.DefenderForceRivalReroll == null)
                return State.ShowdownRerollContexts.DefenderForceRival;
            return null;
        }

        public static ShowdownResult ApplyRerolls(
            ShowdownResult initial,
            int attackerSkill,
            int defenderSkill,
            ShowdownChoice choice,
            IRng rng) =>
            ApplyRerolls(
                initial, attackerSkill, defenderSkill, choice, rng,
                null, null, Skill.Fight, Skill.Fight, null);

        public static ShowdownResult ApplyRerolls(
            ShowdownResult initial,
            int attackerSkill,
            int defenderSkill,
            ShowdownChoice choice,
            IRng rng,
            PlayerState? attacker,
            PlayerState? defender,
            Skill attackSkill,
            Skill defendSkill,
            GameState? game)
        {
            var attackDie = initial.AttackerDie;
            var defendDie = initial.DefenderDie;
            // FAQ 4.1 p.12: a Showdown re-roll starts over from scratch (Heroics included).
            if (choice.AttackerAcceptReroll == true)
                attackDie = RollShowdownDice(attacker, attackSkill, rng, game);
            if (choice.DefenderAcceptReroll == true)
                defendDie = RollShowdownDice(defender, defendSkill, rng, game);
            if (choice.AttackerForceRivalReroll == true)
                defendDie = RollShowdownDice(defender, defendSkill, rng, game);
            if (choice.DefenderForceRivalReroll == true)
                attackDie = RollShowdownDice(attacker, attackSkill, rng, game);
            return new ShowdownResult(attackerSkill, attackDie, defenderSkill, defendDie);
        }

        public static bool TryMergeRerollSubmission(
            string contextId,
            ChoiceSubmission submission,
            ShowdownChoice? existing,
            out ShowdownChoice merged,
            out string? error)
        {
            merged = existing ?? new ShowdownChoice();
            error = null;
            if (submission == null)
            {
                error = "A choice submission is required.";
                return false;
            }

            bool accept;
            if (submission.Accepted != null)
                accept = submission.Accepted.Value;
            else if (!string.IsNullOrWhiteSpace(submission.SelectedOptionId))
            {
                if (string.Equals(
                        submission.SelectedOptionId,
                        State.SkillRerollOptions.Reroll,
                        System.StringComparison.Ordinal))
                    accept = true;
                else if (string.Equals(
                             submission.SelectedOptionId,
                             State.SkillRerollOptions.Keep,
                             System.StringComparison.Ordinal))
                    accept = false;
                else
                {
                    error = $"Unknown Showdown re-roll option '{submission.SelectedOptionId}'.";
                    return false;
                }
            }
            else
            {
                error = "Accept (re-roll) or decline (keep), or select keep/reroll.";
                return false;
            }

            switch (contextId)
            {
                case State.ShowdownRerollContexts.AttackerOwn:
                    merged.AttackerAcceptReroll = accept;
                    break;
                case State.ShowdownRerollContexts.DefenderOwn:
                    merged.DefenderAcceptReroll = accept;
                    break;
                case State.ShowdownRerollContexts.AttackerForceRival:
                    merged.AttackerForceRivalReroll = accept;
                    break;
                case State.ShowdownRerollContexts.DefenderForceRival:
                    merged.DefenderForceRivalReroll = accept;
                    break;
                default:
                    error = $"Unknown Showdown re-roll context '{contextId}'.";
                    return false;
            }
            return true;
        }
    }
}
