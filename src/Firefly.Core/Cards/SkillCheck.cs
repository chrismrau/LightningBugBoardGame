using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Firefly.Core.Abilities;
using Firefly.Core.State;

namespace Firefly.Core.Cards
{
    public enum Skill
    {
        Fight,
        Tech,
        Talk
    }

    /// <summary>
    /// Skill-test Bribes / ability re-roll choices. Null means undecided —
    /// Misbehave / Nav suspend via PendingChoice when required.
    /// </summary>
    public sealed class SkillCheckChoice
    {
        /// <summary>
        /// Dollars to pay as Bribes before rolling. Null = not yet chosen (PendingChoice).
        /// 0 = decline. Positive must be a multiple of 100 and not exceed cash.
        /// Ignored when the test is not Bribes-allowed.
        /// </summary>
        public int? BribeDollars { get; set; }

        /// <summary>
        /// Kaylee / Zoe / Inara <c>skillReroll</c> may: null = undecided (PendingChoice),
        /// true = re-roll once, false = keep the first roll. FAQ 4.1 p.8 — always ask.
        /// </summary>
        public bool? AcceptReroll { get; set; }

        /// <summary>
        /// Discard-to-reroll gear may: null = undecided, true = discard gear and re-roll,
        /// false = decline. FAQ 4.1 p.8 — always ask when carried matching gear exists.
        /// </summary>
        public bool? AcceptDiscardReroll { get; set; }

        /// <summary>Gear id discarded when <see cref="AcceptDiscardReroll"/> is true.</summary>
        public string? DiscardRerollGearId { get; set; }

        /// <summary>
        /// Sheydra / Stitch once-per-job skill switch: null = undecided, true = switch, false = keep.
        /// </summary>
        public bool? AcceptSkillSwitch { get; set; }
    }

    public sealed class SkillCheck
    {
        private static readonly Regex Pattern = new Regex(
            @"\b(Fight|Tech|Talk|Negotiate)\s+(\d+)(?<tail>(?:\s+Kosherized(?:\s+Rules)?|\s+Bribes)*)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex InvertedPattern = new Regex(
            @"\b(\d+)\+\s*(Fight|Tech|Talk|Negotiate)(?<tail>(?:\s+Kosherized(?:\s+Rules)?|\s+Bribes)*)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public Skill Skill { get; }
        public int Target { get; }
        /// <summary>
        /// GF9 p.6 / Director's Cut p.14: exclude Fight Skill from Gear; crew Fight only.
        /// </summary>
        public bool Kosherized { get; }
        /// <summary>
        /// GF9 p.6 / Director's Cut p.14: Negotiate/Talk tests may pay $100 = +1 before the roll.
        /// </summary>
        public bool BribesAllowed { get; }

        public SkillCheck(Skill skill, int target, bool kosherized = false, bool bribesAllowed = false)
        {
            Skill = skill;
            Target = target;
            Kosherized = kosherized;
            BribesAllowed = bribesAllowed;
        }

        /// <summary>Copy with a substituted skill (Sheydra / Stitch once-per-job switch).</summary>
        public SkillCheck WithSkill(Skill skill) =>
            new SkillCheck(skill, Target, Kosherized, skill == Skill.Talk && BribesAllowed);

        public static bool TryParse(string? text, out SkillCheck check)
        {
            check = null!;
            if (string.IsNullOrWhiteSpace(text))
                return false;
            var match = Pattern.Match(text);
            string label;
            int target;
            string tail;
            if (match.Success)
            {
                label = match.Groups[1].Value;
                target = int.Parse(match.Groups[2].Value);
                tail = match.Groups["tail"].Value;
            }
            else
            {
                match = InvertedPattern.Match(text);
                if (!match.Success)
                    return false;
                target = int.Parse(match.Groups[1].Value);
                label = match.Groups[2].Value;
                tail = match.Groups["tail"].Value;
            }

            Skill skill;
            if (label.Equals("Negotiate", StringComparison.OrdinalIgnoreCase))
                skill = Skill.Talk;
            else if (!Enum.TryParse(label, true, out skill))
                return false;

            var kosherized = Contains(tail, "Kosherized");
            // Printed Bribes apply to Negotiate (Talk) tests. Fight+Bribes is not a rulebook case.
            var bribes = Contains(tail, "Bribes") && skill == Skill.Talk;
            check = new SkillCheck(skill, target, kosherized, bribes);
            return true;
        }

        /// <summary>
        /// Available Skill Points for this test (Director's Cut p.14 / GF9 p.5:
        /// "roll a die and add all your available Skill Points of the appropriate type").
        /// Kept as <c>DiceCount</c> because existing callers treat this as the skill addend.
        /// Kosherized Fights use crew Fight plus FAQ exceptions
        /// (Lund carried Gear; Holdout/Vector <c>useInKosherized</c>; Bourne Border skillAddend)
        /// and exclude ordinary Gear Fight Skill (GF9 / Director's Cut / FAQ 4.1).
        /// When <paramref name="job"/> is Illegal and Lawmen are present, they stay onboard (PBH)
        /// and do not add Skill Points; otherwise the normal roster + carried-gear path is used.
        /// Director's Cut C&amp;P p.49: crew Returned to Ship (and their Gear) do not count.
        /// When <paramref name="onlyCrewId"/> is set (Old Vendetta Choose 1 Crew), only that
        /// Crew's skill (+ their carried Gear unless Kosherized) counts.
        /// When <paramref name="onlyCrewIds"/> is set (Split Crew team), only those Crew count.
        /// </summary>
        public int DiceCount(
            PlayerState player,
            GameState? game = null,
            JobCard? job = null,
            string? onlyCrewId = null,
            IReadOnlyCollection<string>? onlyCrewIds = null)
        {
            if (!string.IsNullOrWhiteSpace(onlyCrewId))
                return DiceCountForOneCrew(player, game, job, onlyCrewId!);

            if (onlyCrewIds != null)
                return DiceCountForCrewSet(player, game, job, onlyCrewIds);

            if (JobWorkCrew.HasAnyoneReturnedToShip(player))
                return DiceCountExcludingReturned(player, game, job);

            if (job == null || job.Legal || !HasOnboardLawman(player, job))
            {
                if (Skill == Skill.Fight)
                    return FightDiceCount(player, game, job);
                if (Skill == Skill.Tech)
                    return player.Tech;
                return player.Talk;
            }

            var crew = LawmanRules.CrewSkillForJob(player, job, Skill);
            if (Skill == Skill.Fight && Kosherized)
            {
                if (game != null)
                    crew += AbilityDispatcher.KosherizedFightAddend(game, player, job);
                return crew;
            }
            if (game != null)
            {
                var addend = AbilityDispatcher.CarriedSkillAddend(game, player, Skill, job: job);
                if (Skill == Skill.Fight)
                    addend += AbilityDispatcher.SectorLocationSkillAddend(game, player, Skill, job);
                return crew + addend;
            }
            return crew;
        }

        /// <summary>
        /// Fight dice: Kosherized = crew Fight + FAQ exceptions (Lund / Holdout / Vector /
        /// Bourne Jurisdiction). Non-Kosherized keeps <see cref="PlayerState.Fight"/> (Roster +
        /// FightBonus gear proxy) and adds live sector-gated skillAddend (Border).
        /// </summary>
        private int FightDiceCount(PlayerState player, GameState? game, JobCard? job)
        {
            if (Kosherized)
            {
                var crew = player.Roster.Fight;
                if (game != null)
                    crew += AbilityDispatcher.KosherizedFightAddend(game, player, job);
                return crew;
            }

            var total = player.Fight;
            if (game != null)
                total += AbilityDispatcher.SectorLocationSkillAddend(game, player, Skill.Fight, job);
            return total;
        }

        private int DiceCountForOneCrew(
            PlayerState player,
            GameState? game,
            JobCard? job,
            string onlyCrewId)
        {
            var member = player.Roster.Find(onlyCrewId);
            if (member == null || JobWorkCrew.IsUnavailable(player, member))
                return 0;
            if (job != null && LawmanRules.StaysOnboardForJob(member, job))
                return 0;

            var crew = Skill switch
            {
                Skill.Fight => member.Card.Fight,
                Skill.Tech => member.Card.Tech,
                _ => member.Card.Talk
            };
            if (Skill == Skill.Fight && Kosherized)
            {
                if (game != null)
                    crew += AbilityDispatcher.KosherizedFightAddend(
                        game, player, job, onlyCrewId: onlyCrewId);
                return crew;
            }
            if (game == null)
                return crew;
            var addend = AbilityDispatcher.CarriedSkillAddendForCrew(
                game, player, Skill, onlyCrewId, job: job);
            if (Skill == Skill.Fight)
                addend += AbilityDispatcher.SectorLocationSkillAddend(
                    game, player, Skill.Fight, job, onlyCrewId: onlyCrewId);
            return crew + addend;
        }

        private int DiceCountForCrewSet(
            PlayerState player,
            GameState? game,
            JobCard? job,
            IReadOnlyCollection<string> onlyCrewIds)
        {
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in onlyCrewIds)
            {
                if (!string.IsNullOrWhiteSpace(id))
                    allowed.Add(id);
            }

            var crew = 0;
            foreach (var member in player.Roster.Members)
            {
                if (!allowed.Contains(member.Id))
                    continue;
                if (JobWorkCrew.IsUnavailable(player, member))
                    continue;
                if (job != null && LawmanRules.StaysOnboardForJob(member, job))
                    continue;
                crew += Skill switch
                {
                    Skill.Fight => member.Card.Fight,
                    Skill.Tech => member.Card.Tech,
                    _ => member.Card.Talk
                };
                if (Skill == Skill.Fight && Kosherized)
                    continue;
                if (game != null)
                {
                    crew += AbilityDispatcher.CarriedSkillAddendForCrew(
                        game, player, Skill, member.Id, job: job);
                    if (Skill == Skill.Fight)
                        crew += AbilityDispatcher.SectorLocationSkillAddend(
                            game, player, Skill.Fight, job, onlyCrewId: member.Id);
                }
            }

            if (Skill == Skill.Fight && Kosherized)
            {
                if (game != null)
                    crew += AbilityDispatcher.KosherizedFightAddend(
                        game, player, job, onlyCrewIds: onlyCrewIds);
                return crew;
            }
            return crew;
        }

        private int DiceCountExcludingReturned(PlayerState player, GameState? game, JobCard? job)
        {
            var crew = 0;
            foreach (var member in player.Roster.Members)
            {
                if (JobWorkCrew.IsUnavailable(player, member))
                    continue;
                if (job != null && LawmanRules.StaysOnboardForJob(member, job))
                    continue;
                crew += Skill switch
                {
                    Skill.Fight => member.Card.Fight,
                    Skill.Tech => member.Card.Tech,
                    _ => member.Card.Talk
                };
            }

            if (Skill == Skill.Fight && Kosherized)
            {
                if (game != null)
                    crew += AbilityDispatcher.KosherizedFightAddend(game, player, job);
                return crew;
            }
            if (game != null)
            {
                var addend = AbilityDispatcher.CarriedSkillAddend(game, player, Skill, job: job);
                if (Skill == Skill.Fight)
                    addend += AbilityDispatcher.SectorLocationSkillAddend(game, player, Skill, job);
                return crew + addend;
            }
            // Fallback without game: use ship bonuses only when no returned-crew gear path.
            if (Skill == Skill.Fight)
                return crew + player.FightBonus;
            if (Skill == Skill.Tech)
                return crew + player.TechBonus;
            return crew + player.TalkBonus;
        }

        private static bool HasOnboardLawman(PlayerState player, JobCard job)
        {
            foreach (var member in player.Roster.Members)
            {
                if (LawmanRules.StaysOnboardForJob(member, job))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// True when Bribes need a PendingChoice amount.
        /// Printed Bribes: auto-decline when cash &lt; $100 (PR #34).
        /// Cortland <c>bribesOnAnyNegotiate</c> may: always suspend (FAQ 4.1 p.8) even if
        /// unaffordable (only $0 is sensible).
        /// </summary>
        public static bool NeedsBribeChoice(
            PlayerState player,
            SkillCheck check,
            SkillCheckChoice? choice)
        {
            if (check == null || !check.BribesAllowed)
                return false;
            if (choice?.BribeDollars != null)
                return false;
            if (Abilities.AbilityDispatcher.HasBribesOnAnyNegotiate(player))
                return true;
            return player.Cash >= 100;
        }

        /// <summary>
        /// Apply Cortland (or future) "any Negotiate" Bribes enablement to a Talk test.
        /// Showdowns are not SkillCheck paths — excluded by not wiring Showdown.
        /// </summary>
        public static SkillCheck WithAbilityBribes(SkillCheck check, PlayerState player)
        {
            if (check == null)
                throw new ArgumentNullException(nameof(check));
            if (check.Skill != Skill.Talk || check.BribesAllowed)
                return check;
            if (!Abilities.AbilityDispatcher.HasBribesOnAnyNegotiate(player))
                return check;
            return new SkillCheck(check.Skill, check.Target, check.Kosherized, bribesAllowed: true);
        }

        /// <summary>
        /// Suspend with <see cref="State.PendingChoiceKinds.BribeAmount"/>.
        /// Submission uses <see cref="State.ChoiceSubmission.Amount"/> ($0 or $100 increments).
        /// </summary>
        public static bool TrySuspendBribeChoice(
            GameState game,
            PlayerState player,
            string? contextId,
            out string? error,
            string? prompt = null)
        {
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.BribeAmount,
                contextId: contextId,
                options: null,
                prompt: prompt
                    ?? $"Pay Bribes before rolling ($0–${(player.Cash / 100) * 100} in $100 increments)?");
            return game.TrySetPendingChoice(pending, out error);
        }

        /// <summary>
        /// Suspend with <see cref="State.PendingChoiceKinds.SkillReroll"/> after the first roll.
        /// Options: keep / reroll. FAQ 4.1 p.8 — always suspend for printed may re-roll.
        /// </summary>
        public static bool TrySuspendSkillReroll(
            GameState game,
            PlayerState player,
            string? contextId,
            out string? error,
            string? prompt = null)
        {
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.SkillReroll,
                contextId: contextId,
                options: new[] { SkillRerollOptions.Keep, SkillRerollOptions.Reroll },
                prompt: prompt ?? "Re-roll this skill test?");
            return game.TrySetPendingChoice(pending, out error);
        }

        /// <summary>
        /// Sheydra / Stitch: suspend once-per-job skill switch may.
        /// FAQ 4.1 p.9: never both Bribes and Stitch switch.
        /// </summary>
        public static bool NeedsSkillSwitchChoice(
            PlayerState player,
            SkillCheck check,
            SkillCheckChoice? choice,
            ActiveJob? activeJob,
            AbilityContext? context = null)
        {
            if (choice?.AcceptSkillSwitch != null)
                return false;
            if (activeJob != null && activeJob.SkillSwitchUsedThisJob)
                return false;
            // FAQ: either bribable Negotiate or Fight switch — never both.
            if (choice?.BribeDollars != null && choice.BribeDollars > 0)
                return false;
            return AbilityDispatcher.FindOncePerJobSkillSwitch(player, check.Skill, context) != null;
        }

        public static bool TrySuspendSkillSwitch(
            GameState game,
            PlayerState player,
            string? contextId,
            out string? error,
            string? prompt = null)
        {
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.SkillSwitch,
                contextId: contextId,
                options: new[] { SkillSwitchOptions.Switch, SkillSwitchOptions.Keep },
                prompt: prompt ?? "Switch this skill test once per job?");
            return game.TrySetPendingChoice(pending, out error);
        }

        public static bool TryMergeSkillSwitchSubmission(
            ChoiceSubmission submission,
            SkillCheckChoice? existing,
            out SkillCheckChoice merged,
            out string? error)
        {
            merged = existing ?? new SkillCheckChoice();
            error = null;
            if (submission == null)
            {
                error = "A choice submission is required.";
                return false;
            }

            bool accept;
            if (submission.Accepted != null)
                accept = submission.Accepted.Value;
            else if (string.Equals(
                         submission.SelectedOptionId,
                         SkillSwitchOptions.Switch,
                         StringComparison.Ordinal))
                accept = true;
            else if (string.Equals(
                         submission.SelectedOptionId,
                         SkillSwitchOptions.Keep,
                         StringComparison.Ordinal))
                accept = false;
            else
            {
                error = "Switch or keep the printed skill.";
                return false;
            }

            merged.AcceptSkillSwitch = accept;
            return true;
        }

        /// <summary>
        /// Apply once-per-job skill switch when accepted; marks ActiveJob latch; clears Bribes.
        /// </summary>
        public static SkillCheck ApplySkillSwitchIfChosen(
            PlayerState player,
            SkillCheck check,
            SkillCheckChoice? choice,
            ActiveJob? activeJob,
            AbilityContext? context = null)
        {
            if (choice?.AcceptSkillSwitch != true)
                return check;
            var ability = AbilityDispatcher.FindOncePerJobSkillSwitch(player, check.Skill, context);
            if (ability == null || !AbilityDispatcher.TryParseSkillLabel(ability.Subject, out var to))
                return check;
            if (activeJob != null)
                activeJob.SkillSwitchUsedThisJob = true;
            // FAQ 4.1 p.9: switched Fight is not a bribable Negotiate.
            return check.WithSkill(to);
        }

        /// <summary>
        /// Suspend discard-to-reroll gear may. ContextId = gear id to discard on accept.
        /// </summary>
        public static bool TrySuspendDiscardToReroll(
            GameState game,
            PlayerState player,
            string gearId,
            out string? error,
            string? prompt = null)
        {
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.DiscardToReroll,
                contextId: gearId,
                options: new[] { DiscardToRerollOptions.Discard, DiscardToRerollOptions.Decline },
                prompt: prompt ?? "Discard gear to re-roll this Fight test?");
            return game.TrySetPendingChoice(pending, out error);
        }

        /// <summary>
        /// Validate discard/decline into <see cref="SkillCheckChoice.AcceptDiscardReroll"/>.
        /// </summary>
        public static bool TryMergeDiscardToRerollSubmission(
            ChoiceSubmission submission,
            string? gearId,
            SkillCheckChoice? existing,
            out SkillCheckChoice merged,
            out string? error)
        {
            merged = existing ?? new SkillCheckChoice();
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
                        DiscardToRerollOptions.Discard,
                        StringComparison.Ordinal))
                    accept = true;
                else if (string.Equals(
                             submission.SelectedOptionId,
                             DiscardToRerollOptions.Decline,
                             StringComparison.Ordinal))
                    accept = false;
                else
                {
                    error = $"Unknown discard-to-reroll option '{submission.SelectedOptionId}'.";
                    return false;
                }
            }
            else
            {
                error = "Accept (discard) or decline, or select discard/decline.";
                return false;
            }

            merged.AcceptDiscardReroll = accept;
            if (accept)
                merged.DiscardRerollGearId = gearId;
            return true;
        }

        /// <summary>
        /// Validate keep/reroll submission into <see cref="SkillCheckChoice.AcceptReroll"/>.
        /// </summary>
        public static bool TryMergeSkillRerollSubmission(
            ChoiceSubmission submission,
            SkillCheckChoice? existing,
            out SkillCheckChoice merged,
            out string? error)
        {
            merged = existing ?? new SkillCheckChoice();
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
                        SkillRerollOptions.Reroll,
                        StringComparison.Ordinal))
                    accept = true;
                else if (string.Equals(
                             submission.SelectedOptionId,
                             SkillRerollOptions.Keep,
                             StringComparison.Ordinal))
                    accept = false;
                else
                {
                    error = $"Unknown skill re-roll option '{submission.SelectedOptionId}'.";
                    return false;
                }
            }
            else
            {
                error = "Accept (re-roll) or decline (keep), or select keep/reroll.";
                return false;
            }

            merged.AcceptReroll = accept;
            return true;
        }

        /// <summary>
        /// Re-roll the Skill Test die only; keep Bribes already paid on the first attempt.
        /// Director's Cut p.14: roll a die and add Skill Points (plus Bribes already paid).
        /// </summary>
        public SkillCheckResult RerollKeepingBribes(
            PlayerState player,
            IRng rng,
            SkillCheckResult previous,
            GameState? game = null,
            AbilityContext? abilityContext = null,
            JobCard? job = null,
            string? onlyCrewId = null,
            IReadOnlyCollection<string>? onlyCrewIds = null,
            int extraDice = 0)
        {
            if (previous == null)
                throw new ArgumentNullException(nameof(previous));
            var skillPoints = DiceCount(player, game, job, onlyCrewId, onlyCrewIds) + Math.Max(0, extraDice);
            var roll = RollSkillTest(player, rng, game, abilityContext);
            var total = roll.Sum + skillPoints + previous.BribeBonus;
            return new SkillCheckResult(
                this,
                roll,
                total >= Target,
                previous.BribeDollarsPaid,
                previous.BribeBonus,
                skillPoints);
        }

        /// <summary>
        /// Mandatory re-roll faces of 1 when carried <c>rerollOnes</c> gear applies.
        /// FAQ 4.1 p.8: no “may” on these cards — always re-roll ones.
        /// </summary>
        public static DiceRoll ApplyRerollOnes(
            GameState? game,
            PlayerState player,
            Skill skill,
            DiceRoll roll,
            IRng rng,
            AbilityContext? abilityContext = null)
        {
            if (game == null || roll == null || roll.Faces.Count == 0)
                return roll;
            if (!AbilityDispatcher.HasRerollOnes(game, player, skill, abilityContext))
                return roll;

            var faces = new int[roll.Faces.Count];
            var changed = false;
            for (var i = 0; i < roll.Faces.Count; i++)
            {
                faces[i] = roll.Faces[i];
                if (faces[i] == 1)
                {
                    faces[i] = Dice.D6(rng);
                    changed = true;
                }
            }
            return changed ? new DiceRoll(faces) : roll;
        }

        /// <summary>
        /// Validate <see cref="ChoiceSubmission.Amount"/> as Bribe dollars and merge into a
        /// <see cref="SkillCheckChoice"/>. Does not clear PendingChoice.
        /// </summary>
        public static bool TryMergeBribeSubmission(
            PlayerState player,
            ChoiceSubmission submission,
            SkillCheckChoice? existing,
            out SkillCheckChoice merged,
            out string? error)
        {
            merged = existing ?? new SkillCheckChoice();
            error = null;
            if (submission == null)
            {
                error = "A choice submission is required.";
                return false;
            }
            if (submission.Amount == null)
            {
                error = "Bribe dollar amount is required (use 0 to decline).";
                return false;
            }

            var dollars = submission.Amount.Value;
            if (dollars < 0)
            {
                error = "Bribe dollars cannot be negative.";
                return false;
            }
            if (dollars % 100 != 0)
            {
                error = "Bribes must be paid in $100 increments.";
                return false;
            }
            if (player.Cash < dollars)
            {
                error = $"Need ${dollars} to pay Bribes.";
                return false;
            }

            merged.BribeDollars = dollars;
            return true;
        }

        /// <summary>
        /// Resolve the test. When Bribes are allowed, pays <see cref="SkillCheckChoice.BribeDollars"/>
        /// before rolling ($100 = +1). Null / unset bribe dollars are treated as decline ($0) —
        /// callers that need PendingChoice must suspend first via <see cref="NeedsBribeChoice"/>.
        /// Fails closed if the bribe amount is invalid.
        /// Optional <paramref name="game"/> enables mandatory <c>rerollOnes</c> gear
        /// and Thrillin' Heroics Bonus Rolls. <paramref name="extraDice"/> is extra Skill Points.
        /// </summary>
        public bool TryResolve(
            PlayerState player,
            IRng rng,
            out SkillCheckResult result,
            out string? error,
            SkillCheckChoice? choice = null,
            GameState? game = null,
            AbilityContext? abilityContext = null,
            JobCard? job = null,
            string? onlyCrewId = null,
            IReadOnlyCollection<string>? onlyCrewIds = null,
            int extraDice = 0)
        {
            result = null!;
            error = null;

            var bribeDollars = 0;
            var bribeBonus = 0;
            if (BribesAllowed && choice?.BribeDollars is int requested && requested != 0)
            {
                if (requested < 0)
                {
                    error = "Bribe dollars cannot be negative.";
                    return false;
                }
                if (requested % 100 != 0)
                {
                    error = "Bribes must be paid in $100 increments.";
                    return false;
                }
                if (player.Cash < requested)
                {
                    error = $"Need ${requested} to pay Bribes.";
                    return false;
                }
                bribeDollars = requested;
                bribeBonus = bribeDollars / 100;
                player.Cash -= bribeDollars;
            }

            // Director's Cut p.14: "roll a die and add all your available Skill Points".
            // extraDice is extra Skill Points (River Gifted icons, Mag-Grappler Boarding Tech).
            var skillPoints = DiceCount(player, game, job, onlyCrewId, onlyCrewIds) + Math.Max(0, extraDice);
            var roll = RollSkillTest(player, rng, game, abilityContext);
            var total = roll.Sum + skillPoints + bribeBonus;
            var success = total >= Target;
            result = new SkillCheckResult(this, roll, success, bribeDollars, bribeBonus, skillPoints);
            return true;
        }

        /// <summary>
        /// One d6 Skill Test roll. FAQ 4.1 p.2: re-roll any 1. Director's Cut p.14 Thrillin'
        /// Heroics: a Firefly face counts as 6 and grants a Bonus Roll added to the total.
        /// </summary>
        private DiceRoll RollSkillTest(
            PlayerState player,
            IRng rng,
            GameState? game,
            AbilityContext? abilityContext)
        {
            var faces = new List<int>();
            var heroics = HeroicsBonusApplies(player, abilityContext);
            var face = RollOneSkillDie(game, player, rng, abilityContext);
            faces.Add(face);
            while (heroics && face == 6)
            {
                face = RollOneSkillDie(game, player, rng, abilityContext);
                faces.Add(face);
            }
            return new DiceRoll(faces);
        }

        private int RollOneSkillDie(
            GameState? game,
            PlayerState player,
            IRng rng,
            AbilityContext? abilityContext)
        {
            var face = Dice.D6(rng);
            if (game != null && AbilityDispatcher.HasRerollOnes(game, player, Skill, abilityContext))
            {
                // FAQ 4.1 p.2: re-roll any 1 until the face is not 1.
                while (face == 1)
                    face = Dice.D6(rng);
            }
            return face;
        }

        /// <summary>
        /// Bester Genius Mechanic: On Tech Tests, Thrillin' Heroics bonus dice do not apply.
        /// </summary>
        private bool HeroicsBonusApplies(PlayerState player, AbilityContext? abilityContext)
        {
            if (Skill != Skill.Tech)
                return true;
            return !AbilityDispatcher.HasNoHeroicsOnTech(player, abilityContext);
        }

        public SkillCheckResult Resolve(
            PlayerState player,
            IRng rng,
            SkillCheckChoice? choice = null,
            GameState? game = null,
            AbilityContext? abilityContext = null,
            JobCard? job = null)
        {
            if (!TryResolve(player, rng, out var result, out var error, choice, game, abilityContext, job))
                throw new InvalidOperationException(error ?? "Skill check failed.");
            return result;
        }

        public static FlightOutcome OutcomeFor(string? details, bool success)
        {
            var text = details ?? "";
            if (success)
            {
                if (Contains(text, "Keep Flying"))
                    return FlightOutcome.KeepFlying;
                if (Contains(text, "Evade"))
                    return FlightOutcome.Evade;
                return FlightOutcome.FullStop;
            }

            if (Contains(text, "Full Stop"))
                return FlightOutcome.FullStop;
            if (Contains(text, "Evade"))
                return FlightOutcome.Evade;
            return FlightOutcome.FullStop;
        }

        /// <summary>
        /// Director's Cut p.14 / GF9: Skill Tests list results under the target; the rolled
        /// total selects the matching printed band (e.g. 1-4 … / 5+ …).
        /// Bracketed Nested Skill Tests (Kalidasa / Director's Cut) are opaque to the outer
        /// band scan so inner 1-7 / 8+ markers do not steal the outer fail band.
        /// </summary>
        public static string? BandText(string? details, int sum)
        {
            if (string.IsNullOrWhiteSpace(details))
                return null;
            string? picked = null;
            foreach (var (min, max, text) in EnumerateTopLevelBands(details))
            {
                if (sum >= min && sum <= max)
                    picked = text;
            }
            return string.IsNullOrWhiteSpace(picked) ? null : picked;
        }

        /// <summary>
        /// Unwrap a Nested Skill Test stub (<c>[Fight 8 …]</c>) for the second roll.
        /// Director's Cut Kalidasa Nested Skill Tests.
        /// </summary>
        public static string UnwrapNestedSkillTree(string? bandText)
        {
            if (string.IsNullOrWhiteSpace(bandText))
                return "";
            var text = bandText.Trim();
            if (text.Length >= 2 && text[0] == '[')
            {
                var close = text.LastIndexOf(']');
                if (close > 0)
                    text = text.Substring(1, close - 1);
                else
                    text = text.Substring(1);
            }
            return text.Trim().TrimEnd(',', ' ', '.');
        }

        /// <summary>
        /// True when band text is itself a Skill Test (Nested Skill Tree stub), including
        /// bracket-wrapped Kalidasa Nav / Job forms.
        /// </summary>
        public static bool IsNestedSkillTree(string? bandText) =>
            !string.IsNullOrWhiteSpace(bandText)
            && TryParse(UnwrapNestedSkillTree(bandText), out _);

        private static readonly Regex BandStarter = new Regex(
            @"(\d+)\s*(?:-\s*(\d+)|\+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static IEnumerable<(int Min, int Max, string Text)> EnumerateTopLevelBands(string details)
        {
            var starts = new List<(int Index, int Length, int Min, int Max)>();
            foreach (Match match in BandStarter.Matches(details))
            {
                if (BracketDepthAt(details, match.Index) != 0)
                    continue;
                var min = int.Parse(match.Groups[1].Value);
                var max = match.Groups[2].Success ? int.Parse(match.Groups[2].Value) : int.MaxValue;
                starts.Add((match.Index, match.Length, min, max));
            }

            for (var i = 0; i < starts.Count; i++)
            {
                var start = starts[i];
                var contentStart = start.Index + start.Length;
                while (contentStart < details.Length
                       && (details[contentStart] == ' '
                           || details[contentStart] == '\t'
                           || details[contentStart] == ':'
                           || details[contentStart] == ';'
                           || details[contentStart] == ','))
                    contentStart++;
                var contentEnd = i + 1 < starts.Count ? starts[i + 1].Index : details.Length;
                var text = details.Substring(contentStart, contentEnd - contentStart).Trim().TrimEnd('.');
                yield return (start.Min, start.Max, text);
            }
        }

        private static int BracketDepthAt(string text, int index)
        {
            var depth = 0;
            for (var i = 0; i < index && i < text.Length; i++)
            {
                if (text[i] == '[')
                    depth++;
                else if (text[i] == ']' && depth > 0)
                    depth--;
            }
            return depth;
        }

        private static bool Contains(string text, string value) =>
            text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    public sealed class SkillCheckResult
    {
        public SkillCheck Check { get; }
        public DiceRoll Roll { get; }
        public bool Success { get; }
        public int BribeDollarsPaid { get; }
        public int BribeBonus { get; }
        /// <summary>
        /// Crew + carried Gear Skill Points (plus Gifted / Boarding addends) added to the die.
        /// Director's Cut p.14: roll a die and add available Skill Points.
        /// </summary>
        public int SkillPoints { get; }
        private readonly int? _totalOverride;
        /// <summary>Die (and Heroics Bonus Rolls) plus Skill Points plus Bribes.</summary>
        public int Total => _totalOverride ?? (Roll.Sum + SkillPoints + BribeBonus);

        public SkillCheckResult(
            SkillCheck check,
            DiceRoll roll,
            bool success,
            int bribeDollarsPaid = 0,
            int bribeBonus = 0,
            int skillPoints = 0,
            int? totalOverride = null)
        {
            Check = check;
            Roll = roll;
            Success = success;
            BribeDollarsPaid = bribeDollarsPaid;
            BribeBonus = bribeBonus;
            SkillPoints = skillPoints;
            _totalOverride = totalOverride;
        }

        /// <summary>Rebuild success after adding post-roll modifiers (e.g. Misbehave +N with gear).</summary>
        public SkillCheckResult WithTotal(int total) =>
            new SkillCheckResult(
                Check, Roll, total >= Check.Target, BribeDollarsPaid, BribeBonus, SkillPoints, total);
    }
}
