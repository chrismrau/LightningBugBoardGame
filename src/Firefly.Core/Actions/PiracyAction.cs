using System;
using System.Collections.Generic;
using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    /// <summary>
    /// Thin hooks for Any Rival piracy Work. Empty <see cref="PiracyChoice.RivalId"/>
    /// suspends via <see cref="PendingChoiceKinds.RivalPlayer"/> when same-sector rivals exist.
    /// </summary>
    public sealed class PiracyChoice
    {
        /// <summary>
        /// Rival player id. Empty → <see cref="PendingChoiceKinds.RivalPlayer"/> when legal
        /// rivals share the sector; scripted tests set this to skip suspend.
        /// </summary>
        public string RivalId { get; set; } = "";
        /// <summary>
        /// When true, unset Boarding / Showdown skills and post-Showdown steal steps
        /// suspend via PendingChoice instead of scripted defaults. Session / UI set this.
        /// Scripted tests leave this false and keep Tech / Fight defaults.
        /// </summary>
        public bool PromptTableChoices { get; set; }

        /// <summary>Tech or Negotiate (Talk) only — PBH p.3. Ignored until chosen when prompting.</summary>
        public Skill BoardSkill { get; set; } = Skill.Tech;
        public bool BoardSkillChosen { get; set; }
        public Skill AttackSkill { get; set; } = Skill.Fight;
        public bool AttackSkillChosen { get; set; }
        public Skill DefendSkill { get; set; } = Skill.Fight;
        public bool DefendSkillChosen { get; set; }
        public bool AttackerGearDecided { get; set; }
        public bool DefenderGearDecided { get; set; }

        /// <summary>Defender stash rearrange decided (including Decline).</summary>
        public bool StashRearrangeDecided { get; set; }
        /// <summary>Counts placed in Stash. Negative = max-protect default (scripted / Decline).</summary>
        public int StashFuel { get; set; } = -1;
        public int StashParts { get; set; } = -1;
        public int StashCargo { get; set; } = -1;
        public int StashContraband { get; set; } = -1;
        public int StashPassengers { get; set; } = -1;
        public int StashFugitives { get; set; } = -1;

        /// <summary>Attacker jettison / kick decided (including Decline = none).</summary>
        public bool JettisonDecided { get; set; }

        /// <summary>Attacker steal-Goods mix decided. Steal* stay -1 until then when prompting.</summary>
        public bool StealGoodsDecided { get; set; }

        /// <summary>Attacker Inactive Job steal decided. Null until then when prompting.</summary>
        public bool StealJobsDecided { get; set; }

        /// <summary>Boarding Bribes / Cortland (Negotiate Boarding is not a Showdown).</summary>
        public SkillCheckChoice? BoardingSkillCheck { get; set; }

        /// <summary>Booby Trap: Kill 1 boarder Crew when a die face is 1.</summary>
        public KillChoice? BoardingKill { get; set; }

        /// <summary>Guardian / Chari Showdown may re-rolls.</summary>
        public ShowdownChoice? Showdown { get; set; }

        /// <summary>Goods to jettison from the attacker's ship before stealing (make room).</summary>
        public int JettisonFuel { get; set; }
        public int JettisonParts { get; set; }
        public int JettisonCargo { get; set; }
        public int JettisonContraband { get; set; }
        public int KickPassengers { get; set; }
        public int KickFugitives { get; set; }

        /// <summary>Goods to steal from the rival (unprotected / not in Stash).</summary>
        public int StealFuel { get; set; } = -1;
        public int StealParts { get; set; } = -1;
        public int StealCargo { get; set; } = -1;
        public int StealContraband { get; set; } = -1;

        /// <summary>Inactive Job ids to steal from the rival's hand.</summary>
        public IList<string>? StealJobIds { get; set; }

        /// <summary>
        /// After stealing Jobs, discard down to hand limit (PBH p.7).
        /// Required when hand exceeds <see cref="PlayerState.JobHandLimit"/>.
        /// </summary>
        public IList<string>? DiscardJobHandIds { get; set; }

        public KillChoice? KillChoice { get; set; }

        /// <summary>Zero Tolerance / Roberta thin hooks when a Piracy Warrant is Issued.</summary>
        public SolidRepChoice? SolidRep { get; set; }
    }

    public sealed class PiracyResult
    {
        public JobCard Job { get; }
        public bool BoardingFailed { get; }
        public bool ShowdownLost { get; }
        public bool Success { get; }
        public int Pay { get; }
        public int MoralDisgruntled { get; }
        public int CrewKilled { get; }
        public int WarrantsIssued { get; }
        public int GoodsStolen { get; }
        public int JobsStolen { get; }
        public ShowdownResult? Showdown { get; }
        public SkillCheckResult? Boarding { get; }

        public PiracyResult(
            JobCard job,
            bool boardingFailed = false,
            bool showdownLost = false,
            bool success = false,
            int pay = 0,
            int moralDisgruntled = 0,
            int crewKilled = 0,
            int warrantsIssued = 0,
            int goodsStolen = 0,
            int jobsStolen = 0,
            ShowdownResult? showdown = null,
            SkillCheckResult? boarding = null)
        {
            Job = job;
            BoardingFailed = boardingFailed;
            ShowdownLost = showdownLost;
            Success = success;
            Pay = pay;
            MoralDisgruntled = moralDisgruntled;
            CrewKilled = crewKilled;
            WarrantsIssued = warrantsIssued;
            GoodsStolen = goodsStolen;
            JobsStolen = jobsStolen;
            Showdown = showdown;
            Boarding = boarding;
        }
    }

    /// <summary>
    /// Pirates &amp; Bounty Hunters piracy Jobs with pickup "Any Rival".
    /// PBH pp.3–7: same-sector boarding → showdown → steal printed Goods or Inactive Jobs.
    /// PBH printed p.5: place Active on attempt; boarding fail leaves the Job Active.
    /// Missing rival pick suspends via <see cref="PendingChoiceKinds.RivalPlayer"/>.
    /// </summary>
    public sealed class PiracyAction
    {
        private bool _resuming;
        private string? _pendingPiracyPlayerId;
        private string? _pendingPiracyJobId;
        private PiracyChoice? _pendingPiracyChoice;
        private SkillCheckResult? _pendingBoarding;
        private ShowdownResult? _pendingShowdownInitial;
        private int _pendingAttackerSkill;
        private int _pendingDefenderSkill;

        public bool TryPirate(
            GameState game,
            string playerId,
            string jobId,
            PiracyChoice choice,
            IRng rng,
            out PiracyResult? result,
            out string? error)
        {
            result = null;
            if (choice == null)
            {
                error = "Piracy requires a rival choice.";
                return false;
            }
            if (game.PendingChoice != null && !_resuming)
            {
                error = "Resolve the pending choice before continuing piracy.";
                return false;
            }
            if (!CanStart(game, playerId, out var player, out error))
                return false;
            if (!game.UsePiratesBountyHunters)
            {
                error = "Piracy Jobs require the Pirates & Bounty Hunters expansion.";
                return false;
            }
            if (game.Jobs == null || !game.Jobs.TryGet(jobId, out var job))
            {
                error = $"Unknown job '{jobId}'.";
                return false;
            }
            if (!IsAnyRivalPiracy(job))
            {
                error = "That job is not an Any Rival piracy Job.";
                return false;
            }
            if (!player.JobHand.Contains(jobId) && player.FindActive(jobId) == null)
            {
                error = "That job is not in hand or active.";
                return false;
            }
            // PBH p.5: need an Active Job slot to attempt.
            if (player.FindActive(jobId) == null && player.ActiveJobs.Count >= player.ActiveJobLimit)
            {
                error = $"Already have {player.ActiveJobLimit} active job(s).";
                return false;
            }

            if (string.IsNullOrWhiteSpace(choice.RivalId))
            {
                var rivals = SameSectorRivalIds(game, playerId);
                if (rivals.Count == 0)
                {
                    error = "Must choose a rival ship in the same sector.";
                    return false;
                }
                if (!TrySuspendRivalChoice(game, playerId, jobId, choice, rivals, out error))
                    return false;
                error = "Choose a rival ship in the same sector.";
                return false;
            }

            if (string.Equals(playerId, choice.RivalId, StringComparison.Ordinal))
            {
                error = "Cannot pirate your own ship.";
                return false;
            }

            var rival = game.GetPlayer(choice.RivalId);
            if (player.SectorId != rival.SectorId)
            {
                error = "Must share a sector with that ship (PBH: Any Rival).";
                return false;
            }

            var terms = PiracyTerms.FromJob(job);

            if (choice.PromptTableChoices && !choice.BoardSkillChosen)
            {
                if (!TrySuspendBoardingSkill(game, player, rival, jobId, choice, out error))
                    return false;
                error = "Choose Tech or Negotiate for the Boarding Test.";
                return false;
            }

            if (!BoardingTest.IsAllowedSkill(choice.BoardSkill, rival, out error))
                return false;

            // PBH p.5: place the card in the Active Job area when attempting.
            ActivatePiracyJob(player, jobId);
            game.WorkGearLocked = true;

            SkillCheckResult boarding;
            if (_pendingBoarding != null)
            {
                boarding = _pendingBoarding;
                _pendingBoarding = null;
            }
            else
            {
                var boardCheck = BoardingTest.BuildCheck(player, choice.BoardSkill, terms.BoardingTarget);
                // Cortland: Negotiate Boarding is a Negotiate Test — Bribes may apply (not Showdown).
                if (SkillCheck.NeedsBribeChoice(player, boardCheck, choice.BoardingSkillCheck))
                {
                    if (!SkillCheck.TrySuspendBribeChoice(
                            game, player, contextId: $"piracy-board:{jobId}", out error))
                        return false;
                    RememberPiracy(playerId, jobId, choice);
                    error = "Choose how many Bribes to pay before the Boarding Test.";
                    return false;
                }

                if (!boardCheck.TryResolve(
                        player, rng, out boarding, out error, choice.BoardingSkillCheck,
                        game: game, extraDice: BoardingTest.TechDiceModifier(player, rival, choice.BoardSkill)))
                    return false;
            }

            if (!BoobyTrapAction.TryApplyRollOneKill(
                    game, player, rival, boarding, rng, out _, out error, choice.BoardingKill))
                return false;

            if (!boarding.Success)
            {
                // PBH p.5: failed Boarding → Job remains in Active Job area; Work Action over.
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                ClearPiracyPending();
                game.WorkGearLocked = false;
                result = new PiracyResult(job, boardingFailed: true, boarding: boarding);
                return true;
            }

            // Director's Cut p.32: defender may rearrange Hold/Stash; too late once Showdown is rolled.
            if (choice.PromptTableChoices && !choice.StashRearrangeDecided)
            {
                if (!TrySuspendStashRearrange(game, rival, jobId, choice, boarding, out error))
                    return false;
                error = "Defender may rearrange Goods between Hold and Stash before the Showdown.";
                return false;
            }

            if (choice.PromptTableChoices && !choice.AttackSkillChosen)
            {
                if (!TrySuspendShowdownSkill(
                        game, player, jobId, choice, boarding, ShowdownSkillContexts.Attacker, out error))
                    return false;
                error = "Attacker chooses a Showdown Skill.";
                return false;
            }

            if (choice.PromptTableChoices && !choice.DefendSkillChosen)
            {
                if (!TrySuspendShowdownSkill(
                        game, rival, jobId, choice, boarding, ShowdownSkillContexts.Defender, out error))
                    return false;
                error = "Defender chooses a Showdown Skill.";
                return false;
            }

            // PBH p.3: both players may allocate Gear before the Showdown roll.
            if (choice.PromptTableChoices && !choice.AttackerGearDecided)
            {
                if (!ShowdownGearPrompt.NeedsPrompt(player))
                    choice.AttackerGearDecided = true;
                else
                {
                    if (!ShowdownGearPrompt.TrySuspend(
                            game, player, ShowdownSkillContexts.Attacker, out error))
                        return false;
                    _pendingBoarding = boarding;
                    RememberPiracy(playerId, jobId, choice);
                    error = "Attacker may allocate Gear before the Showdown roll.";
                    return false;
                }
            }

            if (choice.PromptTableChoices && !choice.DefenderGearDecided)
            {
                if (!ShowdownGearPrompt.NeedsPrompt(rival))
                    choice.DefenderGearDecided = true;
                else
                {
                    if (!ShowdownGearPrompt.TrySuspend(
                            game, rival, ShowdownSkillContexts.Defender, out error))
                        return false;
                    _pendingBoarding = boarding;
                    RememberPiracy(playerId, jobId, choice);
                    error = "Defender may allocate Gear before the Showdown roll.";
                    return false;
                }
            }

            var attackerSkill = Showdown.Of(player, choice.AttackSkill);
            var defenderSkill = Showdown.Of(rival, choice.DefendSkill);
            ShowdownResult showdown;
            if (_pendingShowdownInitial != null)
            {
                showdown = _pendingShowdownInitial;
            }
            else
            {
                showdown = Showdown.Resolve(
                    attackerSkill, defenderSkill, rng,
                    player, rival, choice.AttackSkill, choice.DefendSkill, game);
                _pendingShowdownInitial = showdown;
                _pendingAttackerSkill = attackerSkill;
                _pendingDefenderSkill = defenderSkill;
            }

            choice.Showdown ??= new ShowdownChoice();
            var nextCtx = Showdown.NextRerollContext(player, rival, choice.Showdown);
            if (nextCtx != null)
            {
                var decidingPlayer = nextCtx.StartsWith("defender", StringComparison.Ordinal)
                    ? rival
                    : player;
                var pending = new PendingChoice(
                    decidingPlayer.Id,
                    PendingChoiceKinds.ShowdownReroll,
                    contextId: nextCtx,
                    options: new[] { SkillRerollOptions.Keep, SkillRerollOptions.Reroll },
                    prompt: "Showdown re-roll?");
                if (!game.TrySetPendingChoice(pending, out error))
                    return false;
                _pendingBoarding = boarding;
                RememberPiracy(playerId, jobId, choice);
                error = "Choose whether to re-roll in the Showdown.";
                return false;
            }

            showdown = Showdown.ApplyRerolls(
                showdown, _pendingAttackerSkill, _pendingDefenderSkill, choice.Showdown, rng,
                player, rival, choice.AttackSkill, choice.DefendSkill, game);

            if (!showdown.AttackerWins)
            {
                var lost = FinishShowdownLoss(
                    game, player, rival, job, terms, showdown, boarding, choice, rng, out result, out error);
                if (lost)
                {
                    ClearPiracyPending();
                    game.WorkGearLocked = false;
                }
                else if (game.PendingChoice != null)
                {
                    _pendingBoarding = boarding;
                    _pendingShowdownInitial = showdown;
                    RememberPiracy(playerId, jobId, choice);
                }
                return lost;
            }

            var won = FinishShowdownWin(
                game, player, rival, job, terms, showdown, boarding, choice, out result, out error);
            if (won)
            {
                ClearPiracyPending();
                game.WorkGearLocked = false;
            }
            else if (game.PendingChoice != null)
            {
                _pendingBoarding = boarding;
                _pendingShowdownInitial = showdown;
                _pendingAttackerSkill = attackerSkill;
                _pendingDefenderSkill = defenderSkill;
                RememberPiracy(playerId, jobId, choice);
            }
            return won;
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.RivalPlayer"/>: merge rival id and re-enter
        /// <see cref="TryPirate"/>.
        /// </summary>
        public bool TryResumeRival(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out PiracyResult? result,
            out string? error)
        {
            result = null;
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.RivalPlayer,
                    StringComparison.Ordinal))
            {
                error = "No rival player choice is pending.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(_pendingPiracyPlayerId)
                || string.IsNullOrWhiteSpace(_pendingPiracyJobId)
                || _pendingPiracyChoice == null)
            {
                error = "Piracy rival resume state is missing.";
                return false;
            }

            var rivalId = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(rivalId))
            {
                error = "A rival player id is required.";
                return false;
            }

            var playerId = _pendingPiracyPlayerId!;
            if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                return false;

            var choice = _pendingPiracyChoice;
            choice.RivalId = rivalId!;
            var jobId = _pendingPiracyJobId!;
            // Keep job/player remembered only via locals; rival resume clears soft state.
            _pendingPiracyPlayerId = null;
            _pendingPiracyJobId = null;
            _pendingPiracyChoice = null;

            _resuming = true;
            try
            {
                return TryPirate(game, playerId, jobId, choice, rng, out result, out error);
            }
            finally
            {
                _resuming = false;
            }
        }

        /// <summary>
        /// Resume after Cortland/Bribes PendingChoice on a Negotiate Boarding Test.
        /// </summary>
        public bool TryResumeBoardingBribe(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out PiracyResult? result,
            out string? error)
        {
            result = null;
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.BribeAmount,
                    StringComparison.Ordinal))
            {
                error = "No boarding bribe choice is pending.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(_pendingPiracyPlayerId)
                || string.IsNullOrWhiteSpace(_pendingPiracyJobId)
                || _pendingPiracyChoice == null)
            {
                error = "Piracy boarding bribe resume state is missing.";
                return false;
            }

            var playerId = _pendingPiracyPlayerId!;
            var player = game.GetPlayer(playerId);
            if (!SkillCheck.TryMergeBribeSubmission(
                    player, submission, _pendingPiracyChoice.BoardingSkillCheck, out var merged, out error))
                return false;
            _pendingPiracyChoice.BoardingSkillCheck = merged;

            if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                return false;

            var choice = _pendingPiracyChoice;
            var jobId = _pendingPiracyJobId!;
            _resuming = true;
            try
            {
                return TryPirate(game, playerId, jobId, choice, rng, out result, out error);
            }
            finally
            {
                _resuming = false;
            }
        }

        /// <summary>
        /// Resume after Guardian / Chari Showdown re-roll PendingChoice.
        /// </summary>
        public bool TryResumeShowdownReroll(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out PiracyResult? result,
            out string? error)
        {
            result = null;
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.ShowdownReroll,
                    StringComparison.Ordinal))
            {
                error = "No Showdown re-roll choice is pending.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(_pendingPiracyPlayerId)
                || string.IsNullOrWhiteSpace(_pendingPiracyJobId)
                || _pendingPiracyChoice == null
                || _pendingShowdownInitial == null)
            {
                error = "Piracy Showdown re-roll resume state is missing.";
                return false;
            }

            var contextId = game.PendingChoice.ContextId ?? "";
            var submittingPlayerId = game.PendingChoice.PlayerId;
            if (!Showdown.TryMergeRerollSubmission(
                    contextId, submission, _pendingPiracyChoice.Showdown, out var merged, out error))
                return false;
            _pendingPiracyChoice.Showdown = merged;

            if (!game.TrySubmitChoice(submittingPlayerId, submission, out _, out error))
                return false;

            var choice = _pendingPiracyChoice;
            var jobId = _pendingPiracyJobId!;
            var playerId = _pendingPiracyPlayerId!;
            _resuming = true;
            try
            {
                return TryPirate(game, playerId, jobId, choice, rng, out result, out error);
            }
            finally
            {
                _resuming = false;
            }
        }

        private bool TrySuspendRivalChoice(
            GameState game,
            string playerId,
            string jobId,
            PiracyChoice choice,
            IReadOnlyList<string> rivals,
            out string? error)
        {
            var pending = new PendingChoice(
                playerId,
                PendingChoiceKinds.RivalPlayer,
                contextId: jobId,
                options: rivals,
                prompt: "Choose a rival ship in the same sector.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            RememberPiracy(playerId, jobId, choice);
            return true;
        }

        private void RememberPiracy(string playerId, string jobId, PiracyChoice choice)
        {
            _pendingPiracyPlayerId = playerId;
            _pendingPiracyJobId = jobId;
            _pendingPiracyChoice = choice;
        }

        private void ClearPiracyPending()
        {
            _pendingPiracyPlayerId = null;
            _pendingPiracyJobId = null;
            _pendingPiracyChoice = null;
            _pendingBoarding = null;
            _pendingShowdownInitial = null;
            _pendingAttackerSkill = 0;
            _pendingDefenderSkill = 0;
        }

        public static IReadOnlyList<string> SameSectorRivalIds(GameState game, string playerId)
        {
            var player = game.GetPlayer(playerId);
            var rivals = new List<string>();
            foreach (var other in game.Players)
            {
                if (string.Equals(other.Id, playerId, StringComparison.Ordinal))
                    continue;
                if (string.Equals(other.SectorId, player.SectorId, StringComparison.OrdinalIgnoreCase))
                    rivals.Add(other.Id);
            }
            return rivals;
        }

        private static bool FinishShowdownLoss(
            GameState game,
            PlayerState player,
            PlayerState rival,
            JobCard job,
            PiracyTerms terms,
            ShowdownResult showdown,
            SkillCheckResult boarding,
            PiracyChoice choice,
            IRng rng,
            out PiracyResult? result,
            out string? error)
        {
            result = null;
            var killed = 0;
            if (terms.KillOnLoss > 0)
            {
                if (!CrewKill.TryKillUpTo(
                        game, player, terms.KillOnLoss, rng, out killed, out error, choice.KillChoice))
                    return false;
            }

            // FAQ 4.1 p.12: all Illegal Piracy Jobs → Warrant Issued on Showdown loss.
            // GF9 p.16 Zero Tolerance + Losing Rep (pass Job; Piracy has no PendingMisbehave).
            var warrants = 0;
            if (!job.Legal)
            {
                if (!WarrantIssuer.TryIssue(
                        game, player, out error,
                        choice.SolidRep, choice.SolidRep?.DiscardRobertaInstead,
                        workingJob: job))
                    return false;
                warrants = 1;
            }

            // FAQ 4.1 p.11–12: Warrant during Work discards the Job being Worked.
            DiscardPiracyJob(game, player, job);
            // FAQ 4.1 p.12: Niska Pound of Flesh when Warrant Issued on his Piracy Job.
            if (warrants > 0 && ContactSolidBenefits.IsNiskaJob(job))
            {
                if (!CrewKill.TryKillUpTo(
                        game, player, 1, rng, out var niskaKilled, out error, choice.KillChoice))
                    return false;
                killed += niskaKilled;
            }

            ActiveAlertRules.OnJobBotched(game, player);
            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;

            result = new PiracyResult(
                job,
                showdownLost: true,
                crewKilled: killed,
                warrantsIssued: warrants,
                showdown: showdown,
                boarding: boarding);
            return true;
        }

        private bool FinishShowdownWin(
            GameState game,
            PlayerState player,
            PlayerState rival,
            JobCard job,
            PiracyTerms terms,
            ShowdownResult showdown,
            SkillCheckResult boarding,
            PiracyChoice choice,
            out PiracyResult? result,
            out string? error)
        {
            result = null;

            // Director's Cut p.32: after winning but before stealing Goods, may jettison / kick.
            if (choice.PromptTableChoices && terms.StealsGoods && !choice.JettisonDecided)
            {
                if (!TrySuspendJettison(game, player, job.Id, choice, out error))
                    return false;
                error = "You may jettison Goods (or kick Passengers / Fugitives on a planet) before stealing.";
                return false;
            }

            if (!TryJettison(game, player, choice, out error))
                return false;

            if (choice.PromptTableChoices && terms.StealsGoods && !choice.StealGoodsDecided)
            {
                if (!TrySuspendStealGoods(game, player, rival, job.Id, terms, choice, out error))
                    return false;
                error = "Choose which unprotected Goods to steal.";
                return false;
            }

            if (choice.PromptTableChoices && terms.StealsJobs && !choice.StealJobsDecided)
            {
                if (!TrySuspendStealJobs(game, player, rival, job.Id, terms, choice, out error))
                    return false;
                error = "Choose which Inactive Jobs to steal.";
                return false;
            }

            var goodsStolen = 0;
            var jobsStolen = 0;
            var pay = 0;

            if (terms.StealsJobs)
            {
                // Preview hand size after removing this Job and stealing, before mutating.
                var previewHand = player.JobHand.Count - (player.JobHand.Contains(job.Id) ? 1 : 0);
                var stealCount = PreviewStealJobCount(rival, terms.MaxStealJobs, choice);
                if (previewHand + stealCount > player.JobHandLimit)
                {
                    var need = previewHand + stealCount - player.JobHandLimit;
                    if (choice.DiscardJobHandIds == null || choice.DiscardJobHandIds.Count != need)
                    {
                        if (choice.PromptTableChoices)
                        {
                            if (!TrySuspendDiscardJobs(game, player, job, rival, terms, choice, need, out error))
                                return false;
                            error = $"After stealing Jobs, discard down to {player.JobHandLimit} Inactive Jobs (need {need}).";
                            return false;
                        }
                        error = $"After stealing Jobs, discard down to {player.JobHandLimit} Inactive Jobs (need {need}).";
                        return false;
                    }
                }

                player.JobHand.Remove(job.Id);
                player.RemoveActive(job.Id);
                if (!TryStealJobs(player, rival, terms.MaxStealJobs, choice, out jobsStolen, out error))
                    return false;
                pay = jobsStolen * terms.PayPerJob;
                if (!TryDiscardHandDown(game, player, choice, out error))
                    return false;
            }
            else if (terms.StealsGoods)
            {
                player.JobHand.Remove(job.Id);
                player.RemoveActive(job.Id);
                if (!TryStealGoods(player, rival, terms, choice, out goodsStolen, out error))
                    return false;
                pay = goodsStolen * terms.PayPerGood;
            }
            else
            {
                player.JobHand.Remove(job.Id);
                player.RemoveActive(job.Id);
            }

            pay += WantedMenRules.CrimePaysBonus(game, player, job);
            player.Cash += pay;
            WantedMenRules.AfterJobCompleted(game, player, job);

            // PBH Subjective Morality: Immoral when the target Leader is Moral.
            var moral = 0;
            if (IsImmoralAgainst(rival))
                moral = player.Roster.DisgruntleMoral();

            if (game.Contacts != null && game.Contacts.TryFindByName(job.ContactName, out var contact))
            {
                ContactSolidBenefits.BecomeSolid(game, player, contact.Id);
                if (game.ContactDecks != null && game.ContactDecks.TryGet(contact.Name, out var deck))
                    deck.MoveToDiscard(job);
            }

            ActiveAlertRules.OnJobCompleted(game, job.ContactName);
            // ScenarioCards.json Increased Enforcement (Any Port): Illegal Job → Warrant.
            // Zero Tolerance strips Harken Solid immediately after BecomeSolid (GF9 p.16).
            if (game.Scenario != null && game.Scenario.IncreasedEnforcement && !job.Legal)
            {
                if (!WarrantIssuer.TryIssue(
                        game, player, out error,
                        choice.SolidRep, choice.SolidRep?.DiscardRobertaInstead))
                    return false;
            }

            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;

            result = new PiracyResult(
                job,
                success: true,
                pay: pay,
                moralDisgruntled: moral,
                goodsStolen: goodsStolen,
                jobsStolen: jobsStolen,
                showdown: showdown,
                boarding: boarding);
            return true;
        }

        public static bool IsAnyRivalPiracy(JobCard job) =>
            string.Equals(job.JobType, "Piracy", StringComparison.OrdinalIgnoreCase)
            && JobTerms.IsAnyRival(job.PickupLocation);

        /// <summary>
        /// PBH Subjective Morality: Immoral when targeting a Moral Leader.
        /// </summary>
        public static bool IsImmoralAgainst(PlayerState rival)
        {
            var leader = rival.Roster.Leader;
            return leader != null && leader.Moral;
        }

        private static void ActivatePiracyJob(PlayerState player, string jobId)
        {
            if (player.FindActive(jobId) != null)
                return;
            player.JobHand.Remove(jobId);
            player.ActiveJobs.Add(new ActiveJob(jobId));
        }

        private static void DiscardPiracyJob(GameState game, PlayerState player, JobCard job)
        {
            player.JobHand.Remove(job.Id);
            player.RemoveActive(job.Id);
            if (game.ContactDecks != null && game.ContactDecks.TryGet(job.ContactName, out var deck))
                deck.MoveToDiscard(job);
        }

        private static bool TryJettison(GameState game, PlayerState player, PiracyChoice choice, out string? error)
        {
            error = null;
            if (choice.JettisonFuel < 0 || choice.JettisonParts < 0
                || choice.JettisonCargo < 0 || choice.JettisonContraband < 0
                || choice.KickPassengers < 0 || choice.KickFugitives < 0)
            {
                error = "Jettison / kick amounts cannot be negative.";
                return false;
            }
            if (player.Fuel < choice.JettisonFuel || player.Parts < choice.JettisonParts
                || player.Cargo < choice.JettisonCargo || player.Contraband < choice.JettisonContraband
                || player.Passengers < choice.KickPassengers || player.Fugitives < choice.KickFugitives)
            {
                error = "Cannot jettison more Goods / people than are on board.";
                return false;
            }

            // PBH p.7 / Director's Cut p.32: kick Passengers/Fugitives only in Sectors with planets.
            if ((choice.KickPassengers > 0 || choice.KickFugitives > 0)
                && !IsPlanetarySector(game, player.SectorId))
            {
                error = "Cannot kick Passengers or Fugitives off in empty space.";
                return false;
            }

            player.Fuel -= choice.JettisonFuel;
            player.Parts -= choice.JettisonParts;
            player.Cargo -= choice.JettisonCargo;
            player.Contraband -= choice.JettisonContraband;
            player.Passengers -= choice.KickPassengers;
            player.Fugitives -= choice.KickFugitives;
            return true;
        }

        private static bool IsPlanetarySector(GameState game, string sectorId)
        {
            if (!game.Map.TryGet(sectorId, out var sector))
                return false;
            return ShoreLeaveAction.HasPlanet(sector);
        }

        private static int PreviewStealJobCount(PlayerState rival, int max, PiracyChoice choice)
        {
            if (max <= 0)
                return 0;
            if (choice.StealJobsDecided)
                return Math.Min(choice.StealJobIds?.Count ?? 0, max);
            if (choice.StealJobIds != null && choice.StealJobIds.Count > 0)
                return Math.Min(choice.StealJobIds.Count, max);
            return Math.Min(rival.JobHand.Count, max);
        }

        private static bool TryStealJobs(
            PlayerState player,
            PlayerState rival,
            int max,
            PiracyChoice choice,
            out int stolen,
            out string? error)
        {
            stolen = 0;
            error = null;
            if (max <= 0)
                return true;

            IList<string> ids;
            if (choice.StealJobsDecided || (choice.StealJobIds != null && choice.StealJobIds.Count > 0))
            {
                ids = choice.StealJobIds ?? new List<string>();
                if (ids.Count > max)
                {
                    error = $"May steal at most {max} Inactive Job(s).";
                    return false;
                }
            }
            else
            {
                // Thin default: take from the front of the rival hand up to max.
                ids = new List<string>();
                for (var i = 0; i < rival.JobHand.Count && ids.Count < max; i++)
                    ids.Add(rival.JobHand[i]);
            }

            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
            {
                if (!unique.Add(id))
                {
                    error = "Cannot steal the same job twice.";
                    return false;
                }
                if (!rival.JobHand.Contains(id))
                {
                    error = $"Rival does not have inactive job '{id}'.";
                    return false;
                }
            }

            foreach (var id in ids)
            {
                rival.JobHand.Remove(id);
                player.JobHand.Add(id);
                stolen++;
            }
            return true;
        }

        private static bool TryDiscardHandDown(
            GameState game,
            PlayerState player,
            PiracyChoice choice,
            out string? error)
        {
            error = null;
            var need = player.JobHand.Count - player.JobHandLimit;
            if (need <= 0)
                return true;

            var ids = choice.DiscardJobHandIds;
            if (ids == null || ids.Count != need)
            {
                error = $"After stealing Jobs, discard down to {player.JobHandLimit} Inactive Jobs (need {need}).";
                return false;
            }

            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in ids)
            {
                if (!unique.Add(id))
                {
                    error = "Cannot discard the same hand job twice.";
                    return false;
                }
                if (!player.JobHand.Contains(id))
                {
                    error = $"Job '{id}' is not in hand.";
                    return false;
                }
            }

            foreach (var id in ids)
            {
                player.JobHand.Remove(id);
                if (game.Jobs != null && game.Jobs.TryGet(id, out var discarded)
                    && game.ContactDecks != null
                    && game.ContactDecks.TryGet(discarded.ContactName, out var deck))
                    deck.MoveToDiscard(discarded);
            }
            return true;
        }

        private static bool TryStealGoods(
            PlayerState player,
            PlayerState rival,
            PiracyTerms terms,
            PiracyChoice choice,
            out int stolen,
            out string? error)
        {
            stolen = 0;
            error = null;
            UnprotectedGoods(rival, choice, out var openFuel, out var openParts, out var openCargo, out var openContra);
            var available = openFuel + openParts + openCargo + openContra;
            var cap = terms.StealAllGoods ? available : Math.Min(terms.MaxStealGoods, available);
            if (cap <= 0)
                return true;

            int fuel, parts, cargo, contra;
            if (choice.StealFuel < 0 && choice.StealParts < 0
                && choice.StealCargo < 0 && choice.StealContraband < 0)
            {
                // Thin default: prefer Contraband, Cargo, Parts, Fuel (same order as Nav seize).
                AutoPick(cap, openFuel, openParts, openCargo, openContra,
                    out fuel, out parts, out cargo, out contra);
            }
            else
            {
                fuel = Math.Max(0, choice.StealFuel);
                parts = Math.Max(0, choice.StealParts);
                cargo = Math.Max(0, choice.StealCargo);
                contra = Math.Max(0, choice.StealContraband);
            }

            if (fuel > openFuel || parts > openParts || cargo > openCargo || contra > openContra)
            {
                error = "Cannot steal Goods protected in the rival's Stash.";
                return false;
            }

            var take = fuel + parts + cargo + contra;
            if (take > cap)
            {
                error = $"May steal at most {cap} Goods from this Job.";
                return false;
            }

            if (!HoldSpace.Fits(player, addFuel: fuel, addParts: parts, addCargo: cargo, addContraband: contra))
            {
                error = "Not enough empty hold space for stolen Goods (jettison first).";
                return false;
            }

            rival.Fuel -= fuel;
            rival.Parts -= parts;
            rival.Cargo -= cargo;
            rival.Contraband -= contra;
            player.Fuel += fuel;
            player.Parts += parts;
            player.Cargo += cargo;
            player.Contraband += contra;
            stolen = take;
            return true;
        }

        private static void AutoPick(
            int cap,
            int openFuel,
            int openParts,
            int openCargo,
            int openContra,
            out int fuel,
            out int parts,
            out int cargo,
            out int contra)
        {
            fuel = 0;
            parts = 0;
            cargo = 0;
            contra = 0;
            var remaining = cap;
            Take(ref remaining, openContra, ref contra);
            Take(ref remaining, openCargo, ref cargo);
            Take(ref remaining, openParts, ref parts);
            Take(ref remaining, openFuel, ref fuel);
        }

        private static void Take(ref int remaining, int available, ref int taken)
        {
            if (remaining <= 0 || available <= 0)
                return;
            var n = Math.Min(remaining, available);
            taken += n;
            remaining -= n;
        }

        /// <summary>
        /// Director's Cut / PBH: Goods in Stash cannot be stolen.
        /// Explicit stash counts (player rearrange) win; otherwise max-protect packing
        /// (scripted tests / Decline). Fuel-only stash slots hide Fuel first.
        /// </summary>
        internal static void UnprotectedGoods(
            PlayerState player,
            out int openFuel,
            out int openParts,
            out int openCargo,
            out int openContra) =>
            UnprotectedGoods(player, choice: null, out openFuel, out openParts, out openCargo, out openContra);

        internal static void UnprotectedGoods(
            PlayerState player,
            PiracyChoice? choice,
            out int openFuel,
            out int openParts,
            out int openCargo,
            out int openContra)
        {
            if (choice != null
                && choice.StashFuel >= 0
                && choice.StashParts >= 0
                && choice.StashCargo >= 0
                && choice.StashContraband >= 0)
            {
                openFuel = Math.Max(0, player.Fuel - choice.StashFuel);
                openParts = Math.Max(0, player.Parts - choice.StashParts);
                openCargo = Math.Max(0, player.Cargo - choice.StashCargo);
                openContra = Math.Max(0, player.Contraband - choice.StashContraband);
                return;
            }

            var fuelOnly = Math.Max(0, player.FuelStash);
            var fuelInFuelStash = Math.Min(player.Fuel, fuelOnly);
            var fuelLeft = player.Fuel - fuelInFuelStash;
            var stash = Math.Max(0, player.StashHold);
            var half = fuelLeft + player.Parts;
            var halfProtected = Math.Min(half, stash * HoldSpace.FuelOrPartsPerHold);
            var slotsUsedByHalf = (halfProtected + HoldSpace.FuelOrPartsPerHold - 1) / HoldSpace.FuelOrPartsPerHold;
            var fullSlotsLeft = Math.Max(0, stash - slotsUsedByHalf);
            var protectContra = Math.Min(player.Contraband, fullSlotsLeft);
            fullSlotsLeft -= protectContra;
            var protectCargo = Math.Min(player.Cargo, fullSlotsLeft);
            var protectFuel = fuelInFuelStash + Math.Min(fuelLeft, halfProtected);
            var protectParts = Math.Min(player.Parts, halfProtected - Math.Min(fuelLeft, halfProtected));
            openFuel = player.Fuel - protectFuel;
            openParts = player.Parts - protectParts;
            openCargo = player.Cargo - protectCargo;
            openContra = player.Contraband - protectContra;
        }

        public bool OwnsPending(GameState game)
        {
            if (game.PendingChoice == null || string.IsNullOrWhiteSpace(_pendingPiracyPlayerId))
                return false;
            var kind = game.PendingChoice.Kind;
            var ctx = game.PendingChoice.ContextId;
            return string.Equals(kind, PendingChoiceKinds.RivalPlayer, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.BoardingSkill, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.ShowdownSkill, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.ShowdownGear, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.ShowdownReroll, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.PiracyStealJobs, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.PiracyDiscardJobs, StringComparison.Ordinal)
                || (string.Equals(kind, PendingChoiceKinds.BribeAmount, StringComparison.Ordinal)
                    && ctx != null && ctx.StartsWith("piracy-board:", StringComparison.Ordinal))
                || (string.Equals(kind, PendingChoiceKinds.GoodsMix, StringComparison.Ordinal)
                    && GoodsMixContexts.IsPiracyGoodsMix(ctx))
                || string.Equals(kind, PendingChoiceKinds.KillVictim, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.MedFoamDiscard, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.MedicReroll, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.DiscardOrLoseSolid, StringComparison.Ordinal);
        }

        public bool TryResume(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out PiracyResult? result,
            out string? error)
        {
            result = null;
            error = null;
            if (game.PendingChoice == null)
            {
                error = "No choice is pending.";
                return false;
            }

            var kind = game.PendingChoice.Kind;
            if (string.Equals(kind, PendingChoiceKinds.RivalPlayer, StringComparison.Ordinal))
                return TryResumeRival(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.BribeAmount, StringComparison.Ordinal))
                return TryResumeBoardingBribe(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.ShowdownReroll, StringComparison.Ordinal))
                return TryResumeShowdownReroll(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.BoardingSkill, StringComparison.Ordinal))
                return TryResumeBoardingSkill(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.ShowdownSkill, StringComparison.Ordinal))
                return TryResumeShowdownSkill(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.ShowdownGear, StringComparison.Ordinal))
                return TryResumeShowdownGear(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.GoodsMix, StringComparison.Ordinal))
                return TryResumeGoodsMix(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.PiracyStealJobs, StringComparison.Ordinal))
                return TryResumeStealJobs(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.PiracyDiscardJobs, StringComparison.Ordinal))
                return TryResumeDiscardJobs(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.KillVictim, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.MedFoamDiscard, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.MedicReroll, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.DiscardOrLoseSolid, StringComparison.Ordinal))
                return TryResumeMidPiracyChoice(game, submission, rng, out result, out error);

            error = $"Piracy cannot resume PendingChoice '{kind}'.";
            return false;
        }

        private bool TryResumeBoardingSkill(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (!TryReadyResume(game, PendingChoiceKinds.BoardingSkill, out error))
                return false;
            var id = submission.SelectedOptionId ?? submission.Value;
            if (!SkillChoiceOptions.TryParse(id, out var skill)
                || (skill != Skill.Tech && skill != Skill.Talk))
            {
                error = "Boarding Test uses Tech or Negotiate only (PBH p.3).";
                return false;
            }
            var playerId = _pendingPiracyPlayerId!;
            if (!game.TrySubmitChoice(game.PendingChoice!.PlayerId, submission, out _, out error))
                return false;
            _pendingPiracyChoice!.BoardSkill = skill;
            _pendingPiracyChoice.BoardSkillChosen = true;
            return Reenter(game, rng, out result, out error);
        }

        private bool TryResumeShowdownSkill(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (!TryReadyResume(game, PendingChoiceKinds.ShowdownSkill, out error))
                return false;
            var id = submission.SelectedOptionId ?? submission.Value;
            if (!SkillChoiceOptions.TryParse(id, out var skill))
            {
                error = "Showdown Skill must be Fight, Tech, or Negotiate.";
                return false;
            }
            var ctx = game.PendingChoice!.ContextId ?? "";
            if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                return false;
            if (string.Equals(ctx, ShowdownSkillContexts.Defender, StringComparison.Ordinal))
            {
                _pendingPiracyChoice!.DefendSkill = skill;
                _pendingPiracyChoice.DefendSkillChosen = true;
            }
            else
            {
                _pendingPiracyChoice!.AttackSkill = skill;
                _pendingPiracyChoice.AttackSkillChosen = true;
            }
            return Reenter(game, rng, out result, out error);
        }

        private bool TryResumeShowdownGear(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (!TryReadyResume(game, PendingChoiceKinds.ShowdownGear, out error))
                return false;
            var owner = game.GetPlayer(game.PendingChoice!.PlayerId);
            var ctx = game.PendingChoice.ContextId ?? "";
            if (!ShowdownGearPrompt.TryApply(game, owner, submission, out error))
                return false;
            if (!game.TrySubmitChoice(owner.Id, submission, out _, out error))
                return false;
            if (string.Equals(ctx, ShowdownSkillContexts.Defender, StringComparison.Ordinal))
                _pendingPiracyChoice!.DefenderGearDecided = true;
            else
                _pendingPiracyChoice!.AttackerGearDecided = true;
            return Reenter(game, rng, out result, out error);
        }

        private bool TryResumeGoodsMix(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (!TryReadyResume(game, PendingChoiceKinds.GoodsMix, out error))
                return false;
            var ctx = game.PendingChoice!.ContextId;
            var decline = submission.Accepted == false
                || string.Equals(submission.SelectedOptionId, "decline", StringComparison.OrdinalIgnoreCase);
            if (!TryParseMix(submission, decline, out var fuel, out var parts, out var cargo, out var contra,
                    out var pax, out var fug, out error))
                return false;

            if (GoodsMixContexts.IsPiracyStash(ctx))
            {
                var rival = game.GetPlayer(game.PendingChoice.PlayerId);
                if (!decline && !TryValidateStashPack(rival, fuel, parts, cargo, contra, pax, fug, out error))
                    return false;
                if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                    return false;
                if (decline)
                {
                    _pendingPiracyChoice!.StashFuel = -1;
                    _pendingPiracyChoice.StashParts = -1;
                    _pendingPiracyChoice.StashCargo = -1;
                    _pendingPiracyChoice.StashContraband = -1;
                }
                else
                {
                    _pendingPiracyChoice!.StashFuel = fuel;
                    _pendingPiracyChoice.StashParts = parts;
                    _pendingPiracyChoice.StashCargo = cargo;
                    _pendingPiracyChoice.StashContraband = contra;
                    _pendingPiracyChoice.StashPassengers = pax;
                    _pendingPiracyChoice.StashFugitives = fug;
                }
                _pendingPiracyChoice.StashRearrangeDecided = true;
                return Reenter(game, rng, out result, out error);
            }

            if (GoodsMixContexts.IsPiracyJettison(ctx))
            {
                if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                    return false;
                if (decline)
                {
                    _pendingPiracyChoice!.JettisonFuel = 0;
                    _pendingPiracyChoice.JettisonParts = 0;
                    _pendingPiracyChoice.JettisonCargo = 0;
                    _pendingPiracyChoice.JettisonContraband = 0;
                    _pendingPiracyChoice.KickPassengers = 0;
                    _pendingPiracyChoice.KickFugitives = 0;
                }
                else
                {
                    _pendingPiracyChoice!.JettisonFuel = fuel;
                    _pendingPiracyChoice.JettisonParts = parts;
                    _pendingPiracyChoice.JettisonCargo = cargo;
                    _pendingPiracyChoice.JettisonContraband = contra;
                    _pendingPiracyChoice.KickPassengers = pax;
                    _pendingPiracyChoice.KickFugitives = fug;
                }
                _pendingPiracyChoice.JettisonDecided = true;
                return Reenter(game, rng, out result, out error);
            }

            if (GoodsMixContexts.IsPiracySteal(ctx))
            {
                if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                    return false;
                if (decline)
                {
                    _pendingPiracyChoice!.StealFuel = 0;
                    _pendingPiracyChoice.StealParts = 0;
                    _pendingPiracyChoice.StealCargo = 0;
                    _pendingPiracyChoice.StealContraband = 0;
                }
                else
                {
                    _pendingPiracyChoice!.StealFuel = fuel;
                    _pendingPiracyChoice.StealParts = parts;
                    _pendingPiracyChoice.StealCargo = cargo;
                    _pendingPiracyChoice.StealContraband = contra;
                }
                _pendingPiracyChoice.StealGoodsDecided = true;
                return Reenter(game, rng, out result, out error);
            }

            error = "Unknown piracy Goods mix context.";
            return false;
        }

        private bool TryResumeStealJobs(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (!TryReadyResume(game, PendingChoiceKinds.PiracyStealJobs, out error))
                return false;
            var stealNone = string.Equals(submission.SelectedOptionId, "steal-none", StringComparison.OrdinalIgnoreCase)
                || submission.Accepted == false;
            var ids = stealNone
                ? (IList<string>)new List<string>()
                : (submission.Values ?? (IList<string>)Array.Empty<string>());
            if (stealNone)
            {
                submission.SelectedOptionId = "steal-none";
                submission.Values = new List<string>();
            }
            if (!game.TrySubmitChoice(game.PendingChoice!.PlayerId, submission, out _, out error))
                return false;
            _pendingPiracyChoice!.StealJobIds = new List<string>(ids);
            _pendingPiracyChoice.StealJobsDecided = true;
            return Reenter(game, rng, out result, out error);
        }

        private bool TryResumeDiscardJobs(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (!TryReadyResume(game, PendingChoiceKinds.PiracyDiscardJobs, out error))
                return false;
            var ids = submission.Values;
            if (ids == null || ids.Count == 0)
            {
                error = "Choose which Inactive Jobs to discard.";
                return false;
            }
            if (!game.TrySubmitChoice(game.PendingChoice!.PlayerId, submission, out _, out error))
                return false;
            _pendingPiracyChoice!.DiscardJobHandIds = new List<string>(ids);
            return Reenter(game, rng, out result, out error);
        }

        private bool TryResumeMidPiracyChoice(
            GameState game, ChoiceSubmission submission, IRng rng,
            out PiracyResult? result, out string? error)
        {
            result = null;
            if (_pendingPiracyChoice == null
                || string.IsNullOrWhiteSpace(_pendingPiracyPlayerId)
                || string.IsNullOrWhiteSpace(_pendingPiracyJobId))
            {
                error = "Piracy resume state is missing.";
                return false;
            }

            var kind = game.PendingChoice!.Kind;
            var owner = game.PendingChoice.PlayerId;
            if (string.Equals(kind, PendingChoiceKinds.KillVictim, StringComparison.Ordinal))
            {
                if (!CrewKill.TryParseKillCount(game.PendingChoice.ContextId, out var killCount))
                {
                    error = "Kill-victim context is missing the kill count.";
                    return false;
                }
                var victim = game.GetPlayer(owner);
                if (!CrewKill.TryMergeVictimSubmission(
                        victim, killCount, submission, _pendingPiracyChoice.KillChoice,
                        out var mergedKill, out error))
                    return false;
                _pendingPiracyChoice.KillChoice = mergedKill;
                if (!game.TrySubmitChoice(owner, submission, out _, out error))
                    return false;
            }
            else if (string.Equals(kind, PendingChoiceKinds.DiscardOrLoseSolid, StringComparison.Ordinal))
            {
                if (!ContactSolidBenefits.TryResumeDiscardOrLoseSolid(
                        game, submission, _pendingPiracyChoice.SolidRep, out error))
                    return false;
            }
            else
            {
                if (!game.TrySubmitChoice(owner, submission, out _, out error))
                    return false;
            }

            return Reenter(game, rng, out result, out error);
        }

        private bool TryReadyResume(GameState game, string kind, out string? error)
        {
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(game.PendingChoice.Kind, kind, StringComparison.Ordinal))
            {
                error = $"No {kind} choice is pending.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(_pendingPiracyPlayerId)
                || string.IsNullOrWhiteSpace(_pendingPiracyJobId)
                || _pendingPiracyChoice == null)
            {
                error = "Piracy resume state is missing.";
                return false;
            }
            return true;
        }

        private bool Reenter(
            GameState game, IRng rng, out PiracyResult? result, out string? error)
        {
            var choice = _pendingPiracyChoice!;
            var jobId = _pendingPiracyJobId!;
            var playerId = _pendingPiracyPlayerId!;
            _resuming = true;
            try
            {
                return TryPirate(game, playerId, jobId, choice, rng, out result, out error);
            }
            finally
            {
                _resuming = false;
            }
        }

        private bool TrySuspendBoardingSkill(
            GameState game,
            PlayerState player,
            PlayerState rival,
            string jobId,
            PiracyChoice choice,
            out string? error)
        {
            var options = new List<string>();
            if (BoardingTest.IsAllowedSkill(Skill.Tech, rival, out _))
                options.Add(SkillChoiceOptions.Tech);
            if (BoardingTest.IsAllowedSkill(Skill.Talk, rival, out _))
                options.Add(SkillChoiceOptions.Talk);
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.BoardingSkill,
                contextId: jobId,
                options: options,
                prompt: "Choose Tech or Negotiate for the Boarding Test (PBH: either TECH or NEGOTIATE).");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            RememberPiracy(player.Id, jobId, choice);
            return true;
        }

        private bool TrySuspendShowdownSkill(
            GameState game,
            PlayerState chooser,
            string jobId,
            PiracyChoice choice,
            SkillCheckResult boarding,
            string context,
            out string? error)
        {
            var pending = new PendingChoice(
                chooser.Id,
                PendingChoiceKinds.ShowdownSkill,
                contextId: context,
                options: new[] { SkillChoiceOptions.Fight, SkillChoiceOptions.Tech, SkillChoiceOptions.Talk },
                prompt: string.Equals(context, ShowdownSkillContexts.Defender, StringComparison.Ordinal)
                    ? "Defender chooses a Showdown Skill (Fight, Tech, or Negotiate)."
                    : "Attacker chooses a Showdown Skill (Fight, Tech, or Negotiate).");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _pendingBoarding = boarding;
            RememberPiracy(_pendingPiracyPlayerId ?? chooser.Id, jobId, choice);
            return true;
        }

        private bool TrySuspendStashRearrange(
            GameState game,
            PlayerState rival,
            string jobId,
            PiracyChoice choice,
            SkillCheckResult boarding,
            out string? error)
        {
            var pending = new PendingChoice(
                rival.Id,
                PendingChoiceKinds.GoodsMix,
                contextId: GoodsMixContexts.PiracyStash(jobId),
                prompt: "Rearrange Goods, Passengers, and Fugitives into Stash before the Showdown. Decline keeps current packing.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _pendingBoarding = boarding;
            RememberPiracy(_pendingPiracyPlayerId ?? "", jobId, choice);
            return true;
        }

        private bool TrySuspendJettison(
            GameState game, PlayerState player, string jobId, PiracyChoice choice, out string? error)
        {
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.GoodsMix,
                contextId: GoodsMixContexts.PiracyJettison(jobId),
                prompt: "You may jettison Goods to make room before stealing. Kick Passengers / Fugitives only on a planet. Decline to keep everything.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            RememberPiracy(player.Id, jobId, choice);
            return true;
        }

        private bool TrySuspendStealGoods(
            GameState game,
            PlayerState player,
            PlayerState rival,
            string jobId,
            PiracyTerms terms,
            PiracyChoice choice,
            out string? error)
        {
            UnprotectedGoods(rival, choice, out var openFuel, out var openParts, out var openCargo, out var openContra);
            var available = openFuel + openParts + openCargo + openContra;
            var cap = terms.StealAllGoods ? available : Math.Min(terms.MaxStealGoods, available);
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.GoodsMix,
                contextId: GoodsMixContexts.PiracySteal(jobId),
                prompt: $"Steal up to {cap} unprotected Goods (Fuel {openFuel}, Parts {openParts}, Cargo {openCargo}, Contraband {openContra}). Decline to steal none.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            RememberPiracy(player.Id, jobId, choice);
            return true;
        }

        private bool TrySuspendStealJobs(
            GameState game,
            PlayerState player,
            PlayerState rival,
            string jobId,
            PiracyTerms terms,
            PiracyChoice choice,
            out string? error)
        {
            var options = new List<string>(rival.JobHand) { "steal-none" };
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.PiracyStealJobs,
                contextId: jobId,
                options: options,
                prompt: $"Steal up to {terms.MaxStealJobs} Inactive Job(s) from the rival, or choose steal-none.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            RememberPiracy(player.Id, jobId, choice);
            return true;
        }

        private bool TrySuspendDiscardJobs(
            GameState game,
            PlayerState player,
            JobCard job,
            PlayerState rival,
            PiracyTerms terms,
            PiracyChoice choice,
            int need,
            out string? error)
        {
            var preview = new List<string>();
            foreach (var id in player.JobHand)
            {
                if (!string.Equals(id, job.Id, StringComparison.OrdinalIgnoreCase))
                    preview.Add(id);
            }
            var stealIds = choice.StealJobIds ?? new List<string>();
            if (!choice.StealJobsDecided && stealIds.Count == 0)
            {
                for (var i = 0; i < rival.JobHand.Count && stealIds.Count < terms.MaxStealJobs; i++)
                    stealIds.Add(rival.JobHand[i]);
            }
            foreach (var id in stealIds)
                preview.Add(id);

            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.PiracyDiscardJobs,
                contextId: need.ToString(),
                options: preview,
                prompt: $"Discard {need} Inactive Job(s) to get down to {player.JobHandLimit}.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            RememberPiracy(player.Id, job.Id, choice);
            return true;
        }

        private static bool TryParseMix(
            ChoiceSubmission submission,
            bool decline,
            out int fuel, out int parts, out int cargo, out int contra, out int pax, out int fug,
            out string? error)
        {
            fuel = parts = cargo = contra = pax = fug = 0;
            error = null;
            if (decline)
                return true;
            var values = submission.Values;
            if (values == null || values.Count < 4)
            {
                error = "Goods mix needs fuel, parts, cargo, contraband counts.";
                return false;
            }
            if (!int.TryParse(values[0], out fuel) || fuel < 0
                || !int.TryParse(values[1], out parts) || parts < 0
                || !int.TryParse(values[2], out cargo) || cargo < 0
                || !int.TryParse(values[3], out contra) || contra < 0)
            {
                error = "Goods mix counts must be zero or more.";
                return false;
            }
            if (values.Count > 4 && (!int.TryParse(values[4], out pax) || pax < 0))
            {
                error = "Passenger count must be zero or more.";
                return false;
            }
            if (values.Count > 5 && (!int.TryParse(values[5], out fug) || fug < 0))
            {
                error = "Fugitive count must be zero or more.";
                return false;
            }
            return true;
        }

        internal static bool TryValidateStashPack(
            PlayerState player,
            int fuel, int parts, int cargo, int contra, int pax, int fug,
            out string? error)
        {
            error = null;
            if (fuel > player.Fuel || parts > player.Parts || cargo > player.Cargo
                || contra > player.Contraband || pax > player.Passengers || fug > player.Fugitives)
            {
                error = "Stash counts cannot exceed Goods / people on board.";
                return false;
            }

            var fuelOnly = Math.Max(0, player.FuelStash);
            var fuelInFuelOnly = Math.Min(fuel, fuelOnly);
            var fuelLeft = fuel - fuelInFuelOnly;
            if (fuelLeft + parts + cargo + contra + pax + fug == 0 && fuelInFuelOnly == fuel)
            {
                // remaining stash packing only cares about general StashHold
            }

            var used = HoldSpace.UsedGeneral(
                fuelLeft, parts, cargo, contra, pax, fug, fuelOnlySlots: 0, passengerOnlySlots: 0);
            if (used > Math.Max(0, player.StashHold))
            {
                error = $"Stash packing uses {used} of {player.StashHold} Stash spaces.";
                return false;
            }
            return true;
        }

        private static bool CanStart(GameState game, string playerId, out PlayerState player, out string? error)
        {
            player = game.GetPlayer(playerId);
            error = null;
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            return game.CanTakeAction(TurnAction.Work, out error);
        }
    }
}
