using System;
using System.Text.RegularExpressions;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    public enum BountyHuntKind
    {
        Confrontation,
        LoneTarget,
        Betrayal,
        Jump
    }

    public sealed class BountyResult
    {
        public BountyHuntKind Kind { get; }
        public string BountyId { get; }
        public bool Success { get; }
        public bool BoardingFailed { get; }
        public int Pay { get; }
        public int MoralDisgruntled { get; }
        public int CrewKilled { get; }
        public bool Rescued { get; }
        public ShowdownResult? Showdown { get; }

        public BountyResult(
            BountyHuntKind kind,
            string bountyId,
            bool success,
            bool boardingFailed = false,
            int pay = 0,
            int moralDisgruntled = 0,
            int crewKilled = 0,
            bool rescued = false,
            ShowdownResult? showdown = null)
        {
            Kind = kind;
            BountyId = bountyId;
            Success = success;
            BoardingFailed = boardingFailed;
            Pay = pay;
            MoralDisgruntled = moralDisgruntled;
            CrewKilled = crewKilled;
            Rescued = rescued;
            Showdown = showdown;
        }
    }

    /// <summary>
    /// Pirates &amp; Bounty Hunters bounty hunting (PBH pp.8–12).
    /// Work action. Face-up Most Wanted only. Does not use a job-hand
    /// or active-job slot. One fugitive per Work action (Cortex jump
    /// is the printed exception).
    /// Thin choice hooks: rival/crew ids and rescue flag are caller-supplied
    /// until PendingChoice.
    /// </summary>
    public sealed class BountyAction
    {
        public const int BoardingTarget = 6;
        private static readonly Regex BonusPattern = new Regex(
            @"Bounty Bonus[:\s]*\+?\$(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private enum PendingBountyKind
        {
            None,
            Confront,
            Jump,
            Lone
        }

        private PendingBountyKind _pendingKind;
        private string? _pendingPlayerId;
        private string? _pendingBountyId;
        private string? _pendingRivalId;
        private string? _pendingCrewId;
        private Skill _pendingAttack;
        private Skill _pendingDefend;
        private Skill _pendingBoard;
        private bool _pendingAttackChosen;
        private bool _pendingDefendChosen;
        private bool _pendingBoardChosen;
        private bool _pendingPromptSkills;
        private bool _pendingLone;
        private bool _pendingBoardingPassed;
        private bool _pendingAttackerGearDecided;
        private bool _pendingDefenderGearDecided;
        private bool _pendingRescue;
        private SkillCheckChoice? _pendingBoardingSkillCheck;
        private KillChoice? _pendingKillChoice;
        private bool _resuming;

        /// <summary>
        /// Confrontation: fugitive is in a rival's Crew — same sector, Boarding then Showdown (PBH p.10).
        /// Cortland Negotiate Boarding suspends Bribes via PendingChoice (same as Piracy).
        /// </summary>
        public bool TryApprehendRival(
            GameState game,
            string playerId,
            string bountyId,
            string rivalId,
            string crewId,
            Skill attackSkill,
            Skill defendSkill,
            Skill boardSkill,
            IRng rng,
            out BountyResult? result,
            out string? error,
            KillChoice? killChoice = null,
            SkillCheckChoice? boardingSkillCheck = null,
            bool? acceptMeadowsRedirect = null,
            bool promptSkills = false)
        {
            result = null;
            if (!_resuming)
                ClearPending();
            if (promptSkills)
                _pendingPromptSkills = true;

            if (!BeginWork(game, playerId, bountyId, out var player, out var bounty, out error))
                return false;
            if (string.Equals(playerId, rivalId, StringComparison.Ordinal))
            {
                error = "Use betrayal to nab your own crew.";
                return false;
            }

            var rival = game.GetPlayer(rivalId);
            if (player.SectorId != rival.SectorId)
            {
                error = "Must share a sector with that ship.";
                return false;
            }
            var member = rival.Roster.Find(crewId);
            if (member == null || !bounty.MatchesCrewName(member.Name))
            {
                error = "That crew is not the wanted fugitive on that ship.";
                return false;
            }
            if (member.IsLeader)
            {
                error = "Cannot bind a Leader.";
                return false;
            }

            if (_pendingPromptSkills && !_pendingBoardChosen)
            {
                RememberConfront(
                    playerId, bounty.Id, rivalId, crewId,
                    attackSkill, defendSkill, boardSkill,
                    boardingSkillCheck, killChoice);
                if (!TrySuspendBoardingSkill(game, player, rival, bounty.Id, out error))
                    return false;
                error = "Choose Tech or Negotiate for the Boarding Test.";
                return false;
            }
            if (_pendingBoardChosen)
                boardSkill = _pendingBoard;

            if (!BoardingTest.IsAllowedSkill(boardSkill, rival, out error))
                return false;

            bool boarded;
            if (_pendingBoardingPassed)
            {
                boarded = true;
            }
            else if (!TryPassBoarding(
                    game, player, rival, boardSkill, boardingSkillCheck, rng,
                    contextId: $"bounty-board:confront:{bounty.Id}",
                    out boarded, out error))
            {
                if (game.PendingChoice != null)
                {
                    RememberConfront(
                        playerId, bounty.Id, rivalId, crewId,
                        attackSkill, defendSkill, boardSkill,
                        boardingSkillCheck, killChoice);
                }
                return false;
            }

            if (!boarded)
            {
                ClearPending();
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Confrontation, bounty.Id, success: false, boardingFailed: true);
                return true;
            }
            _pendingBoardingPassed = true;

            if (_pendingPromptSkills && !_pendingAttackChosen)
            {
                RememberConfront(
                    playerId, bounty.Id, rivalId, crewId,
                    attackSkill, defendSkill, boardSkill,
                    boardingSkillCheck, killChoice);
                if (!TrySuspendShowdownSkill(game, player, ShowdownSkillContexts.Attacker, out error))
                    return false;
                error = "Attacker chooses a Showdown Skill.";
                return false;
            }
            if (_pendingAttackChosen)
                attackSkill = _pendingAttack;

            if (_pendingPromptSkills && !_pendingDefendChosen)
            {
                RememberConfront(
                    playerId, bounty.Id, rivalId, crewId,
                    attackSkill, defendSkill, boardSkill,
                    boardingSkillCheck, killChoice);
                if (!TrySuspendShowdownSkill(game, rival, ShowdownSkillContexts.Defender, out error))
                    return false;
                error = "Defender chooses a Showdown Skill.";
                return false;
            }
            if (_pendingDefendChosen)
                defendSkill = _pendingDefend;

            if (!TryPromptShowdownGear(game, player, rival, promptBoth: true, out error))
            {
                RememberConfront(
                    playerId, bounty.Id, rivalId, crewId,
                    attackSkill, defendSkill, boardSkill,
                    boardingSkillCheck, killChoice);
                return false;
            }

            var showdown = Showdown.Resolve(
                Showdown.Of(player, attackSkill), Showdown.Of(rival, defendSkill), rng,
                player, rival, attackSkill, defendSkill, game);
            if (!showdown.AttackerWins)
            {
                RememberConfront(
                    playerId, bounty.Id, rivalId, crewId,
                    attackSkill, defendSkill, boardSkill,
                    boardingSkillCheck, killChoice);
                if (!TryApplyBotch(game, player, bounty, rng, killChoice, out var killed, out error))
                    return false;
                ClearPending();
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Confrontation, bounty.Id, false, crewKilled: killed, showdown: showdown);
                return true;
            }
            ClearPending();

            // Meadows on the defender: may Kill Meadows instead of Apprehend.
            if (MeadowsRedirect.NeedsChoice(rival, acceptMeadowsRedirect))
            {
                RememberMeadowsConfront(
                    playerId, bounty.Id, rivalId, crewId,
                    attackSkill, defendSkill, boardSkill, killChoice, boardingSkillCheck);
                if (!MeadowsRedirect.TrySuspend(
                        game, rival, $"bounty-apprehend:{bounty.Id}", out error))
                    return false;
                error = "Choose whether to Kill Meadows instead of Apprehend.";
                return false;
            }
            if (acceptMeadowsRedirect == true)
            {
                MeadowsRedirect.KillMeadowsInstead(game, rival, rng, killChoice);
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Confrontation, bounty.Id, false, showdown: showdown);
                return true;
            }

            rival.Roster.Remove(member.Id);
            Bind(game, player, bounty, member.Card);
            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;
            result = new BountyResult(BountyHuntKind.Confrontation, bounty.Id, true, showdown: showdown);
            return true;
        }

        private PendingBountyKind _pendingMeadowsKind;

        private void RememberMeadowsConfront(
            string playerId,
            string bountyId,
            string rivalId,
            string crewId,
            Skill attack,
            Skill defend,
            Skill board,
            KillChoice? killChoice,
            SkillCheckChoice? boarding)
        {
            _pendingMeadowsKind = PendingBountyKind.Confront;
            _pendingPlayerId = playerId;
            _pendingBountyId = bountyId;
            _pendingRivalId = rivalId;
            _pendingCrewId = crewId;
            _pendingAttack = attack;
            _pendingDefend = defend;
            _pendingBoard = board;
            _pendingKillChoice = killChoice;
            _pendingBoardingSkillCheck = boarding;
        }

        /// <summary>Resume Meadows redirect on Confrontation Apprehend (after Showdown already won).</summary>
        public bool TryResumeMeadowsRedirect(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out BountyResult? result,
            out string? error)
        {
            result = null;
            error = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.MeadowsRedirect,
                    StringComparison.Ordinal))
            {
                error = "No Meadows redirect choice is pending.";
                return false;
            }
            if (_pendingMeadowsKind != PendingBountyKind.Confront
                || string.IsNullOrWhiteSpace(_pendingPlayerId)
                || string.IsNullOrWhiteSpace(_pendingBountyId)
                || string.IsNullOrWhiteSpace(_pendingRivalId)
                || string.IsNullOrWhiteSpace(_pendingCrewId))
            {
                error = "Meadows bounty resume state is missing.";
                return false;
            }
            if (!MeadowsRedirect.TryParseAccept(submission, out var accept, out error))
                return false;
            if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                return false;

            var player = game.GetPlayer(_pendingPlayerId!);
            var rival = game.GetPlayer(_pendingRivalId!);
            if (game.Bounties == null || !game.Bounties.TryResolve(_pendingBountyId!, out var bounty))
            {
                error = $"Unknown bounty '{_pendingBountyId}'.";
                return false;
            }

            if (accept)
            {
                MeadowsRedirect.KillMeadowsInstead(game, rival, rng, _pendingKillChoice);
                ClearPending();
                _pendingMeadowsKind = PendingBountyKind.None;
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Confrontation, bounty.Id, false);
                return true;
            }

            var member = rival.Roster.Find(_pendingCrewId!);
            if (member == null)
            {
                error = "Wanted crew is no longer on that ship.";
                return false;
            }
            rival.Roster.Remove(member.Id);
            Bind(game, player, bounty, member.Card);
            ClearPending();
            _pendingMeadowsKind = PendingBountyKind.None;
            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;
            result = new BountyResult(BountyHuntKind.Confrontation, bounty.Id, true);
            return true;
        }

        /// <summary>
        /// Resume after Cortland/Bribes PendingChoice on a Negotiate Boarding Test.
        /// </summary>
        public bool TryResumeBoardingBribe(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out BountyResult? result,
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
            if (_pendingKind == PendingBountyKind.None
                || string.IsNullOrWhiteSpace(_pendingPlayerId)
                || string.IsNullOrWhiteSpace(_pendingBountyId)
                || string.IsNullOrWhiteSpace(_pendingRivalId))
            {
                error = "Bounty boarding bribe resume state is missing.";
                return false;
            }

            var player = game.GetPlayer(_pendingPlayerId!);
            if (!SkillCheck.TryMergeBribeSubmission(
                    player, submission, _pendingBoardingSkillCheck, out var merged, out error))
                return false;
            _pendingBoardingSkillCheck = merged;

            if (!game.TrySubmitChoice(_pendingPlayerId!, submission, out _, out error))
                return false;

            _resuming = true;
            try
            {
                if (_pendingKind == PendingBountyKind.Jump)
                {
                    return TryJump(
                        game,
                        _pendingPlayerId!,
                        _pendingRivalId!,
                        _pendingBountyId!,
                        _pendingAttack,
                        _pendingDefend,
                        _pendingBoard,
                        rng,
                        _pendingRescue,
                        out result,
                        out error,
                        _pendingKillChoice,
                        _pendingBoardingSkillCheck,
                        promptSkills: _pendingPromptSkills);
                }

                return TryApprehendRival(
                    game,
                    _pendingPlayerId!,
                    _pendingBountyId!,
                    _pendingRivalId!,
                    _pendingCrewId!,
                    _pendingAttack,
                    _pendingDefend,
                    _pendingBoard,
                    rng,
                    out result,
                    out error,
                    _pendingKillChoice,
                    _pendingBoardingSkillCheck,
                    promptSkills: _pendingPromptSkills);
            }
            finally
            {
                _resuming = false;
            }
        }

        public bool TryApprehendLone(
            GameState game,
            string playerId,
            string bountyId,
            string crewId,
            Skill attackSkill,
            IRng rng,
            out BountyResult? result,
            out string? error,
            KillChoice? killChoice = null,
            bool promptSkills = false)
        {
            result = null;
            if (!_resuming)
                ClearPending();
            if (promptSkills)
                _pendingPromptSkills = true;
            if (!BeginWork(game, playerId, bountyId, out var player, out var bounty, out error))
                return false;
            if (game.Crew == null || !game.Crew.TryGet(crewId, out var crew))
            {
                error = $"Unknown crew '{crewId}'.";
                return false;
            }
            if (!bounty.MatchesCrewName(crew.Name))
            {
                error = $"{crew.Name} is not this bounty.";
                return false;
            }
            if (HiredAnywhere(game, crew.Id) || BoundAnywhere(game, crew.Id))
            {
                if (FindHiredOnRival(game, playerId, crew.Id, out var rivalId))
                {
                    error = $"{crew.Name} is on another ship — use confrontation in the same sector as {rivalId}.";
                    return false;
                }
                error = $"{crew.Name} is already in play.";
                return false;
            }

            // PBH p.10: Work while in the same sector as the Target Fugitive.
            // Lone Target = discard pile of a Supply Planet; otherwise Last Seen (printed pickup).
            if (!TryResolveLoneTargetPlanet(game, bounty, crew, out var targetPlanet, out error))
                return false;
            if (!AtPlanet(game, player, targetPlanet))
            {
                error = $"Must be at {targetPlanet} to nab {crew.Name}.";
                return false;
            }

            // PBH p.10: attacker still chooses a Showdown Skill; the Fugitive uses best available Skill.
            if (_pendingPromptSkills && !_pendingAttackChosen)
            {
                _pendingKind = PendingBountyKind.Lone;
                _pendingLone = true;
                _pendingPlayerId = playerId;
                _pendingBountyId = bounty.Id;
                _pendingCrewId = crewId;
                _pendingAttack = attackSkill;
                if (!TrySuspendShowdownSkill(game, player, ShowdownSkillContexts.Attacker, out error))
                    return false;
                error = "Attacker chooses a Showdown Skill.";
                return false;
            }
            if (_pendingAttackChosen)
                attackSkill = _pendingAttack;

            if (!TryPromptShowdownGear(game, player, defender: null, promptBoth: false, out error))
            {
                _pendingKind = PendingBountyKind.Lone;
                _pendingLone = true;
                _pendingPlayerId = playerId;
                _pendingBountyId = bounty.Id;
                _pendingCrewId = crewId;
                _pendingAttack = attackSkill;
                return false;
            }

            ClearPending();
            var fugitiveSkill = Showdown.BestSkill(crew);
            var showdown = Showdown.Resolve(
                Showdown.Of(player, attackSkill), fugitiveSkill, rng,
                player, null, attackSkill, Skill.Fight, game);
            if (!showdown.AttackerWins)
            {
                _pendingKind = PendingBountyKind.Lone;
                _pendingLone = true;
                _pendingPlayerId = playerId;
                _pendingBountyId = bounty.Id;
                _pendingCrewId = crewId;
                if (!TryApplyBotch(game, player, bounty, rng, killChoice, out var killed, out error))
                    return false;
                ClearPending();
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.LoneTarget, bounty.Id, false, crewKilled: killed, showdown: showdown);
                return true;
            }

            PullCrewFromSupply(game, crew);
            Bind(game, player, bounty, crew);
            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;
            result = new BountyResult(BountyHuntKind.LoneTarget, bounty.Id, true, showdown: showdown);
            return true;
        }

        public bool TryBetray(
            GameState game,
            string playerId,
            string bountyId,
            string crewId,
            out BountyResult? result,
            out string? error,
            IRng? rng = null,
            bool? acceptMeadowsRedirect = null)
        {
            result = null;
            if (!BeginWork(game, playerId, bountyId, out var player, out var bounty, out error))
                return false;
            var member = player.Roster.Find(crewId);
            if (member == null || !bounty.MatchesCrewName(member.Name))
            {
                error = "That crew is not the wanted fugitive on your ship.";
                return false;
            }
            if (member.IsLeader)
            {
                error = "Cannot bind a Leader.";
                return false;
            }

            if (MeadowsRedirect.NeedsChoice(player, acceptMeadowsRedirect))
            {
                if (!MeadowsRedirect.TrySuspend(
                        game, player, $"bounty-betray:{bounty.Id}:{crewId}", out error))
                    return false;
                error = "Choose whether to Kill Meadows instead of Betrayal Apprehend.";
                return false;
            }
            if (acceptMeadowsRedirect == true)
            {
                MeadowsRedirect.KillMeadowsInstead(game, player, rng ?? new SystemRng(), null);
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Betrayal, bounty.Id, false);
                return true;
            }

            player.Roster.Remove(member.Id);
            var disgruntled = player.Roster.DisgruntleWhere(m => !m.IsLeader);
            Bind(game, player, bounty, member.Card);
            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;
            result = new BountyResult(BountyHuntKind.Betrayal, bounty.Id, true, moralDisgruntled: disgruntled);
            return true;
        }

        public bool TryDeliver(
            GameState game,
            string playerId,
            string bountyId,
            out BountyResult? result,
            out string? error)
        {
            result = null;
            if (!CanStart(game, playerId, out var player, out error))
                return false;
            if (game.Bounties == null || !game.Bounties.TryResolve(bountyId, out var bounty))
            {
                error = $"Unknown bounty '{bountyId}'.";
                return false;
            }
            var bound = FindBound(player, bounty.Id);
            if (bound == null || bound.Count == 0)
            {
                error = "You are not transporting that bounty.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(bounty.DropoffPlanet)
                || !AtPlanet(game, player, bounty.DropoffPlanet))
            {
                error = $"Must deliver at {bounty.DropoffPlanet}.";
                return false;
            }

            var pay = bounty.Pay * bound.Count + LawmanBonus(player) * bound.Count;
            player.Cash += pay;
            var moral = 0;
            if (bounty.Immoral)
                moral = player.Roster.DisgruntleMoral();
            foreach (var id in bound.CrewIds)
            {
                if (game.Crew != null && game.Crew.TryGet(id, out var crew))
                    game.RemovedFromPlay.Add(crew.Name);
            }
            player.BoundBounties.Remove(bound);
            game.BountyDeck?.RemoveFromGame(bounty);
            game.RemovedFromPlay.Add(bounty.Name);
            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;
            result = new BountyResult(BountyHuntKind.LoneTarget, bounty.Id, true, pay: pay, moralDisgruntled: moral);
            return true;
        }

        public bool TryJump(
            GameState game,
            string playerId,
            string fromPlayerId,
            string bountyId,
            Skill attackSkill,
            Skill defendSkill,
            Skill boardSkill,
            IRng rng,
            bool rescue,
            out BountyResult? result,
            out string? error,
            KillChoice? killChoice = null,
            SkillCheckChoice? boardingSkillCheck = null,
            bool promptSkills = false)
        {
            result = null;
            if (!_resuming)
                ClearPending();
            if (promptSkills)
                _pendingPromptSkills = true;

            if (!CanStart(game, playerId, out var player, out error))
                return false;
            if (string.Equals(playerId, fromPlayerId, StringComparison.Ordinal))
            {
                error = "Cannot jump your own bounty.";
                return false;
            }
            var rival = game.GetPlayer(fromPlayerId);
            if (player.SectorId != rival.SectorId)
            {
                error = "Must share a sector with that ship.";
                return false;
            }
            if (game.Bounties == null || !game.Bounties.TryResolve(bountyId, out var bounty))
            {
                error = $"Unknown bounty '{bountyId}'.";
                return false;
            }
            var bound = FindBound(rival, bounty.Id);
            if (bound == null)
            {
                error = "That ship is not transporting that bounty.";
                return false;
            }

            if (_pendingPromptSkills && !_pendingBoardChosen)
            {
                RememberJump(
                    playerId, fromPlayerId, bounty.Id,
                    attackSkill, defendSkill, boardSkill, rescue,
                    boardingSkillCheck, killChoice);
                if (!TrySuspendBoardingSkill(game, player, rival, bounty.Id, out error))
                    return false;
                error = "Choose Tech or Negotiate for the Boarding Test.";
                return false;
            }
            if (_pendingBoardChosen)
                boardSkill = _pendingBoard;

            if (!BoardingTest.IsAllowedSkill(boardSkill, rival, out error))
                return false;

            bool boarded;
            if (_pendingBoardingPassed)
            {
                boarded = true;
            }
            else if (!TryPassBoarding(
                    game, player, rival, boardSkill, boardingSkillCheck, rng,
                    contextId: $"bounty-board:jump:{bounty.Id}",
                    out boarded, out error))
            {
                if (game.PendingChoice != null)
                {
                    RememberJump(
                        playerId, fromPlayerId, bounty.Id,
                        attackSkill, defendSkill, boardSkill, rescue,
                        boardingSkillCheck, killChoice);
                }
                return false;
            }

            if (!boarded)
            {
                ClearPending();
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Jump, bounty.Id, false, boardingFailed: true);
                return true;
            }
            _pendingBoardingPassed = true;

            if (_pendingPromptSkills && !_pendingAttackChosen)
            {
                RememberJump(
                    playerId, fromPlayerId, bounty.Id,
                    attackSkill, defendSkill, boardSkill, rescue,
                    boardingSkillCheck, killChoice);
                if (!TrySuspendShowdownSkill(game, player, ShowdownSkillContexts.Attacker, out error))
                    return false;
                error = "Attacker chooses a Showdown Skill.";
                return false;
            }
            if (_pendingAttackChosen)
                attackSkill = _pendingAttack;

            if (_pendingPromptSkills && !_pendingDefendChosen)
            {
                RememberJump(
                    playerId, fromPlayerId, bounty.Id,
                    attackSkill, defendSkill, boardSkill, rescue,
                    boardingSkillCheck, killChoice);
                if (!TrySuspendShowdownSkill(game, rival, ShowdownSkillContexts.Defender, out error))
                    return false;
                error = "Defender chooses a Showdown Skill.";
                return false;
            }
            if (_pendingDefendChosen)
                defendSkill = _pendingDefend;

            if (!TryPromptShowdownGear(game, player, rival, promptBoth: true, out error))
            {
                RememberJump(
                    playerId, fromPlayerId, bounty.Id,
                    attackSkill, defendSkill, boardSkill, rescue,
                    boardingSkillCheck, killChoice);
                return false;
            }

            var showdown = Showdown.Resolve(
                Showdown.Of(player, attackSkill), Showdown.Of(rival, defendSkill), rng,
                player, rival, attackSkill, defendSkill, game);
            if (!showdown.AttackerWins)
            {
                RememberJump(
                    playerId, fromPlayerId, bounty.Id,
                    attackSkill, defendSkill, boardSkill, rescue,
                    boardingSkillCheck, killChoice);
                if (!TryApplyBotch(game, player, bounty, rng, killChoice, out var killed, out error))
                    return false;
                ClearPending();
                if (!game.TryConsumeAction(TurnAction.Work, out error))
                    return false;
                result = new BountyResult(BountyHuntKind.Jump, bounty.Id, false, crewKilled: killed, showdown: showdown);
                return true;
            }
            ClearPending();

            rival.BoundBounties.Remove(bound);
            if (rescue)
            {
                foreach (var id in bound.CrewIds)
                {
                    if (game.Crew != null && game.Crew.TryGet(id, out var crew))
                        player.Roster.TryHire(crew, out _);
                }
                game.BountyDeck?.ReturnToBottom(bounty);
            }
            else
            {
                player.BoundBounties.Add(bound);
            }

            if (!game.TryConsumeAction(TurnAction.Work, out error))
                return false;
            result = new BountyResult(BountyHuntKind.Jump, bounty.Id, true, rescued: rescue, showdown: showdown);
            return true;
        }

        private static bool BeginWork(
            GameState game,
            string playerId,
            string bountyId,
            out PlayerState player,
            out BountyCard bounty,
            out string? error)
        {
            bounty = null!;
            if (!CanStart(game, playerId, out player, out error))
                return false;
            if (game.BountyDeck == null)
            {
                error = "Bounty deck is not in play.";
                return false;
            }
            var face = game.BountyDeck.FindWanted(bountyId);
            var already = FindBound(player, bountyId);
            if (face == null && already == null)
            {
                error = "That bounty is not on the Most Wanted List.";
                return false;
            }
            bounty = face ?? game.Bounties!.Get(already!.BountyId);
            return true;
        }

        private static bool CanStart(GameState game, string playerId, out PlayerState player, out string? error)
        {
            player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            return game.CanTakeAction(TurnAction.Work, out error);
        }

        private static void Bind(GameState game, PlayerState player, BountyCard bounty, CrewCard crew)
        {
            var bound = FindBound(player, bounty.Id);
            if (bound == null)
            {
                if (game.BountyDeck != null && game.BountyDeck.FindWanted(bounty.Id) != null)
                    game.BountyDeck.TryClaimWanted(bounty.Id, out _);
                bound = new BoundBounty(bounty.Id, bounty.Name);
                player.BoundBounties.Add(bound);
            }
            bound.CrewIds.Add(crew.Id);
        }

        private static BoundBounty? FindBound(PlayerState player, string bountyId)
        {
            foreach (var bound in player.BoundBounties)
            {
                if (string.Equals(bound.BountyId, bountyId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(bound.BountyName, bountyId, StringComparison.OrdinalIgnoreCase))
                    return bound;
            }
            return null;
        }

        private static bool TryPassBoarding(
            GameState game,
            PlayerState player,
            PlayerState rival,
            Skill boardSkill,
            SkillCheckChoice? choice,
            IRng rng,
            string contextId,
            out bool success,
            out string? error,
            KillChoice? boardingKill = null)
        {
            success = false;
            var boardCheck = BoardingTest.BuildCheck(player, boardSkill, BoardingTarget);
            if (SkillCheck.NeedsBribeChoice(player, boardCheck, choice))
            {
                if (!SkillCheck.TrySuspendBribeChoice(game, player, contextId: contextId, out error))
                    return false;
                error = "Choose how many Bribes to pay before the Boarding Test.";
                return false;
            }

            if (!boardCheck.TryResolve(
                    player, rng, out var result, out error, choice, game,
                    extraDice: BoardingTest.TechDiceModifier(player, rival, boardSkill)))
                return false;

            if (!BoobyTrapAction.TryApplyRollOneKill(
                    game, player, rival, result, rng, out _, out error, boardingKill))
                return false;

            success = result.Success;
            return true;
        }

        private void RememberConfront(
            string playerId,
            string bountyId,
            string rivalId,
            string crewId,
            Skill attack,
            Skill defend,
            Skill board,
            SkillCheckChoice? boarding,
            KillChoice? kill)
        {
            _pendingKind = PendingBountyKind.Confront;
            _pendingPlayerId = playerId;
            _pendingBountyId = bountyId;
            _pendingRivalId = rivalId;
            _pendingCrewId = crewId;
            _pendingAttack = attack;
            _pendingDefend = defend;
            _pendingBoard = board;
            _pendingBoardingSkillCheck = boarding;
            _pendingKillChoice = kill;
            _pendingRescue = false;
        }

        private void RememberJump(
            string playerId,
            string rivalId,
            string bountyId,
            Skill attack,
            Skill defend,
            Skill board,
            bool rescue,
            SkillCheckChoice? boarding,
            KillChoice? kill)
        {
            _pendingKind = PendingBountyKind.Jump;
            _pendingPlayerId = playerId;
            _pendingBountyId = bountyId;
            _pendingRivalId = rivalId;
            _pendingCrewId = null;
            _pendingAttack = attack;
            _pendingDefend = defend;
            _pendingBoard = board;
            _pendingRescue = rescue;
            _pendingBoardingSkillCheck = boarding;
            _pendingKillChoice = kill;
        }

        private void ClearPending()
        {
            _pendingKind = PendingBountyKind.None;
            _pendingPlayerId = null;
            _pendingBountyId = null;
            _pendingRivalId = null;
            _pendingCrewId = null;
            _pendingBoardingSkillCheck = null;
            _pendingKillChoice = null;
            _pendingRescue = false;
            _pendingAttackChosen = false;
            _pendingDefendChosen = false;
            _pendingBoardChosen = false;
            _pendingPromptSkills = false;
            _pendingLone = false;
            _pendingBoardingPassed = false;
            _pendingAttackerGearDecided = false;
            _pendingDefenderGearDecided = false;
        }

        private bool TryApplyBotch(
            GameState game,
            PlayerState player,
            BountyCard bounty,
            IRng rng,
            KillChoice? killChoice,
            out int killed,
            out string? error)
        {
            return CrewKill.TryKillUpTo(
                game, player, bounty.BotchKill, rng, out killed, out error, killChoice);
        }

        public bool OwnsPending(GameState game)
        {
            if (game.PendingChoice == null || string.IsNullOrWhiteSpace(_pendingPlayerId))
                return false;
            var kind = game.PendingChoice.Kind;
            var ctx = game.PendingChoice.ContextId ?? "";
            return string.Equals(kind, PendingChoiceKinds.BoardingSkill, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.ShowdownSkill, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.ShowdownGear, StringComparison.Ordinal)
                || (string.Equals(kind, PendingChoiceKinds.BribeAmount, StringComparison.Ordinal)
                    && ctx.StartsWith("bounty-board:", StringComparison.Ordinal))
                || string.Equals(kind, PendingChoiceKinds.MeadowsRedirect, StringComparison.Ordinal)
                || string.Equals(kind, PendingChoiceKinds.KillVictim, StringComparison.Ordinal);
        }

        public bool TryResume(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out BountyResult? result,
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
            if (string.Equals(kind, PendingChoiceKinds.BribeAmount, StringComparison.Ordinal))
                return TryResumeBoardingBribe(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.MeadowsRedirect, StringComparison.Ordinal))
                return TryResumeMeadowsRedirect(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.BoardingSkill, StringComparison.Ordinal))
                return TryResumeBoardingSkill(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.ShowdownSkill, StringComparison.Ordinal))
                return TryResumeShowdownSkill(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.ShowdownGear, StringComparison.Ordinal))
                return TryResumeShowdownGear(game, submission, rng, out result, out error);
            if (string.Equals(kind, PendingChoiceKinds.KillVictim, StringComparison.Ordinal))
                return TryResumeKill(game, submission, rng, out result, out error);
            error = $"Bounty cannot resume PendingChoice '{kind}'.";
            return false;
        }

        private bool TryResumeBoardingSkill(
            GameState game, ChoiceSubmission submission, IRng rng,
            out BountyResult? result, out string? error)
        {
            result = null;
            var id = submission.SelectedOptionId ?? submission.Value;
            if (!SkillChoiceOptions.TryParse(id, out var skill)
                || (skill != Skill.Tech && skill != Skill.Talk))
            {
                error = "Boarding Test uses Tech or Negotiate only (PBH p.3).";
                return false;
            }
            if (!game.TrySubmitChoice(game.PendingChoice!.PlayerId, submission, out _, out error))
                return false;
            _pendingBoard = skill;
            _pendingBoardChosen = true;
            return ReenterHunt(game, rng, out result, out error);
        }

        private bool TryResumeShowdownSkill(
            GameState game, ChoiceSubmission submission, IRng rng,
            out BountyResult? result, out string? error)
        {
            result = null;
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
                _pendingDefend = skill;
                _pendingDefendChosen = true;
            }
            else
            {
                _pendingAttack = skill;
                _pendingAttackChosen = true;
            }
            return ReenterHunt(game, rng, out result, out error);
        }

        private bool TryResumeKill(
            GameState game, ChoiceSubmission submission, IRng rng,
            out BountyResult? result, out string? error)
        {
            result = null;
            if (!CrewKill.TryParseKillCount(game.PendingChoice!.ContextId, out var count))
            {
                error = "Kill-victim context is missing the kill count.";
                return false;
            }
            var victim = game.GetPlayer(game.PendingChoice.PlayerId);
            if (!CrewKill.TryMergeVictimSubmission(
                    victim, count, submission, _pendingKillChoice, out var merged, out error))
                return false;
            _pendingKillChoice = merged;
            if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                return false;
            return ReenterHunt(game, rng, out result, out error);
        }

        /// <summary>
        /// Returns false when a Gear PendingChoice was set (caller should Remember and return false).
        /// Scripted hunts (promptSkills false) skip the may.
        /// </summary>
        private bool TryPromptShowdownGear(
            GameState game,
            PlayerState attacker,
            PlayerState? defender,
            bool promptBoth,
            out string? error)
        {
            error = null;
            if (!_pendingPromptSkills)
                return true;

            if (!_pendingAttackerGearDecided)
            {
                if (!ShowdownGearPrompt.NeedsPrompt(attacker))
                    _pendingAttackerGearDecided = true;
                else
                {
                    if (!ShowdownGearPrompt.TrySuspend(
                            game, attacker, ShowdownSkillContexts.Attacker, out error))
                        return false;
                    error = "Attacker may allocate Gear before the Showdown roll.";
                    return false;
                }
            }

            if (promptBoth && defender != null && !_pendingDefenderGearDecided)
            {
                if (!ShowdownGearPrompt.NeedsPrompt(defender))
                    _pendingDefenderGearDecided = true;
                else
                {
                    if (!ShowdownGearPrompt.TrySuspend(
                            game, defender, ShowdownSkillContexts.Defender, out error))
                        return false;
                    error = "Defender may allocate Gear before the Showdown roll.";
                    return false;
                }
            }

            return true;
        }

        private bool TryResumeShowdownGear(
            GameState game, ChoiceSubmission submission, IRng rng,
            out BountyResult? result, out string? error)
        {
            result = null;
            var owner = game.GetPlayer(game.PendingChoice!.PlayerId);
            var ctx = game.PendingChoice.ContextId ?? "";
            if (!ShowdownGearPrompt.TryApply(game, owner, submission, out error))
                return false;
            if (!game.TrySubmitChoice(owner.Id, submission, out _, out error))
                return false;
            if (string.Equals(ctx, ShowdownSkillContexts.Defender, StringComparison.Ordinal))
                _pendingDefenderGearDecided = true;
            else
                _pendingAttackerGearDecided = true;
            return ReenterHunt(game, rng, out result, out error);
        }

        private bool ReenterHunt(
            GameState game, IRng rng, out BountyResult? result, out string? error)
        {
            _resuming = true;
            try
            {
                if (_pendingKind == PendingBountyKind.Jump)
                {
                    return TryJump(
                        game, _pendingPlayerId!, _pendingRivalId!, _pendingBountyId!,
                        _pendingAttack, _pendingDefend, _pendingBoard, rng, _pendingRescue,
                        out result, out error, _pendingKillChoice, _pendingBoardingSkillCheck,
                        promptSkills: _pendingPromptSkills);
                }
                if (_pendingKind == PendingBountyKind.Lone || _pendingLone)
                {
                    return TryApprehendLone(
                        game, _pendingPlayerId!, _pendingBountyId!, _pendingCrewId!,
                        _pendingAttack, rng, out result, out error, _pendingKillChoice,
                        promptSkills: _pendingPromptSkills);
                }
                return TryApprehendRival(
                    game, _pendingPlayerId!, _pendingBountyId!, _pendingRivalId!, _pendingCrewId!,
                    _pendingAttack, _pendingDefend, _pendingBoard, rng,
                    out result, out error, _pendingKillChoice, _pendingBoardingSkillCheck,
                    promptSkills: _pendingPromptSkills);
            }
            finally
            {
                _resuming = false;
            }
        }

        private static bool TrySuspendBoardingSkill(
            GameState game, PlayerState player, PlayerState rival, string bountyId, out string? error)
        {
            var options = new System.Collections.Generic.List<string>();
            if (BoardingTest.IsAllowedSkill(Skill.Tech, rival, out _))
                options.Add(SkillChoiceOptions.Tech);
            if (BoardingTest.IsAllowedSkill(Skill.Talk, rival, out _))
                options.Add(SkillChoiceOptions.Talk);
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.BoardingSkill,
                contextId: bountyId,
                options: options,
                prompt: "Choose Tech or Negotiate for the Boarding Test (PBH: either TECH or NEGOTIATE).");
            return game.TrySetPendingChoice(pending, out error);
        }

        private static bool TrySuspendShowdownSkill(
            GameState game, PlayerState chooser, string context, out string? error)
        {
            var pending = new PendingChoice(
                chooser.Id,
                PendingChoiceKinds.ShowdownSkill,
                contextId: context,
                options: new[] { SkillChoiceOptions.Fight, SkillChoiceOptions.Tech, SkillChoiceOptions.Talk },
                prompt: string.Equals(context, ShowdownSkillContexts.Defender, StringComparison.Ordinal)
                    ? "Defender chooses a Showdown Skill (Fight, Tech, or Negotiate)."
                    : "Attacker chooses a Showdown Skill (Fight, Tech, or Negotiate).");
            return game.TrySetPendingChoice(pending, out error);
        }

        private static bool AtPlanet(GameState game, PlayerState player, string planet)
        {
            if (planet.Equals("Command Cruiser", StringComparison.OrdinalIgnoreCase))
                return !string.IsNullOrEmpty(game.Tokens.AllianceCruiserSectorId)
                    && game.Tokens.AllianceCruiserSectorId == player.SectorId;
            if (!game.Map.TryGet(player.SectorId, out var sector))
                return false;
            var here = BuyAction.ShopPlanet(sector);
            return string.Equals(here, planet, StringComparison.OrdinalIgnoreCase)
                || string.Equals(sector.DisplayName, planet, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HiredAnywhere(GameState game, string crewId)
        {
            foreach (var player in game.Players)
            {
                if (player.Roster.Find(crewId) != null)
                    return true;
            }
            return false;
        }

        private static bool BoundAnywhere(GameState game, string crewId)
        {
            foreach (var player in game.Players)
            {
                foreach (var bound in player.BoundBounties)
                {
                    foreach (var id in bound.CrewIds)
                    {
                        if (id == crewId)
                            return true;
                    }
                }
            }
            return false;
        }

        private static bool TryResolveLoneTargetPlanet(
            GameState game,
            BountyCard bounty,
            CrewCard crew,
            out string targetPlanet,
            out string? error)
        {
            targetPlanet = "";
            error = null;

            // PBH p.10 Lone Target: fugitive in a Supply Planet discard (prefer actual card location).
            if (TryFindCrewSupplyPlanet(game, crew, out var supplyPlanet))
            {
                targetPlanet = supplyPlanet;
                return true;
            }

            // Wanted Last Seen when the card is not tracked on a market (or still "out there").
            if (!bounty.IsCortex && !string.IsNullOrWhiteSpace(bounty.PickupPlanet))
            {
                targetPlanet = bounty.PickupPlanet!;
                return true;
            }

            // Cortex Alert has no Last Seen — subject location is wherever matching crew currently is.
            error = bounty.IsCortex
                ? $"{crew.Name} is not on a Supply Planet — nab them via confrontation or betrayal where they are."
                : $"Must be at {bounty.PickupPlanet} to nab {crew.Name}.";
            return false;
        }

        private static bool TryFindCrewSupplyPlanet(GameState game, CrewCard crew, out string planet)
        {
            planet = "";
            if (game.SupplyDecks == null)
                return false;

            // Prefer discard (printed Lone Target), then face-up / deck at that market.
            foreach (var market in game.SupplyDecks.Markets)
            {
                if (ContainsCrew(market.Discard, crew.Id))
                {
                    planet = market.Planet;
                    return true;
                }
            }
            foreach (var market in game.SupplyDecks.Markets)
            {
                if (ContainsCrew(market.FaceUp, crew.Id) || ContainsCrew(market.Deck, crew.Id))
                {
                    planet = market.Planet;
                    return true;
                }
            }
            return false;
        }

        private static bool ContainsCrew(System.Collections.Generic.IList<SupplyCard> pile, string crewId)
        {
            foreach (var card in pile)
            {
                if (card.Id == crewId)
                    return true;
            }
            return false;
        }

        private static bool FindHiredOnRival(GameState game, string playerId, string crewId, out string rivalId)
        {
            rivalId = "";
            foreach (var other in game.Players)
            {
                if (string.Equals(other.Id, playerId, StringComparison.Ordinal))
                    continue;
                if (other.Roster.Find(crewId) != null)
                {
                    rivalId = other.Id;
                    return true;
                }
            }
            return false;
        }

        private static void PullCrewFromSupply(GameState game, CrewCard crew)
        {
            if (game.SupplyDecks == null)
                return;
            foreach (var market in game.SupplyDecks.Markets)
            {
                Strip(market.Deck, crew.Id);
                Strip(market.FaceUp, crew.Id);
                Strip(market.Discard, crew.Id);
            }
        }

        private static void Strip(System.Collections.Generic.IList<SupplyCard> pile, string crewId)
        {
            for (var i = pile.Count - 1; i >= 0; i--)
            {
                if (pile[i].Id == crewId)
                    pile.RemoveAt(i);
            }
        }

        public static int LawmanBonus(PlayerState player)
        {
            var total = 0;
            foreach (var member in player.Roster.Members)
            {
                var text = member.Card.Description;
                if (string.IsNullOrWhiteSpace(text))
                    continue;
                var match = BonusPattern.Match(text);
                if (match.Success)
                    total += int.Parse(match.Groups[1].Value);
            }
            return total;
        }
    }
}
