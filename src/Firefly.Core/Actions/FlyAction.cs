using System;
using System.Collections.Generic;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    public sealed class FlyResult
    {
        public MovementPlan Plan { get; }
        public bool StoppedForEncounter { get; }

        public FlyResult(MovementPlan plan, bool stoppedForEncounter)
        {
            Plan = plan;
            StoppedForEncounter = stoppedForEncounter;
        }
    }

    /// <summary>
    /// Goods discarded for Full Mess Deck mid-Fly.
    /// </summary>
    public enum FullMessDiscardKind
    {
        Cargo,
        Contraband
    }

    /// <summary>
    /// Official Fly action: Mosey or Full Burn. Consumes the player's one action for the turn.
    /// Full Burn spends 1 fuel at initiate (unless the drive does not require it), then the player
    /// picks an adjacent Sector per hop (GF9 / Director's Cut): enter → Nav → remaining range −1.
    /// Player may stop early without using the full allotment. Keep Flying / Full Stop / Evade
    /// from Nav still apply. Movement stops on the first Cruiser or Cutter Contact entered.
    /// Also: Dobson Mole Cruiser move; Full Mess Deck / Long-Range Scanner mid-Fly mays.
    /// </summary>
    public sealed class FlyAction
    {
        private readonly MovementEngine _movement;

        public FlyAction(MovementEngine movement)
        {
            _movement = movement;
        }

        public bool TryMosey(
            GameState game,
            string playerId,
            string toSectorId,
            out FlyResult? result,
            out string? error,
            bool useDecoyNavSat = false)
        {
            result = null;
            if (!CanAct(game, playerId, out var player, out error))
                return false;

            var moseyRange = player.GetEffectiveMoseyRange(game);
            var reaverEntry = ReaverEntryAllowance.For(game, player);
            if (!_movement.TryMosey(
                    player.SectorId,
                    toSectorId,
                    moseyRange,
                    game.Tokens,
                    reaverEntry,
                    out var plan,
                    out error) || plan == null)
                return false;

            if (useDecoyNavSat
                && !DecoyNavSatAction.TryDiscardAtMoveStart(game, player, out error))
                return false;

            ApplyMosey(game, player, plan, truncateOnEncounter: true, out result, useDecoyNavSat);
            SoloStoryRules.AfterTableSettled(game);
            return true;
        }

        /// <summary>
        /// Initiate Full Burn only: spend initiate Fuel, consume Fly, set
        /// <see cref="GameState.FullBurnRangeRemaining"/> to Drive Range, and suspend with a
        /// hop <see cref="PendingChoice"/>. First sector is chosen via
        /// <see cref="TryFullBurnHop"/> / <see cref="TryResumeFullBurnHop"/>.
        /// </summary>
        public bool TryStartFullBurn(
            GameState game,
            string playerId,
            out string? error,
            bool useDecoyNavSat = false,
            bool useFuelCatalyzer = false)
        {
            if (!TryBeginFullBurn(
                    game,
                    playerId,
                    useDecoyNavSat,
                    useFuelCatalyzer,
                    requirePath: null,
                    out _,
                    out error))
                return false;

            if (!TryOfferFullBurnHopChoice(game, out error))
                return false;
            return true;
        }

        /// <summary>
        /// Enter one adjacent Full Burn sector: Nav draw queued, remaining range −1.
        /// When no Full Burn is active, initiates (Fuel + Fly action) then hops.
        /// </summary>
        public bool TryFullBurnHop(
            GameState game,
            string playerId,
            string toSectorId,
            out FlyResult? result,
            out string? error,
            bool useDecoyNavSat = false,
            bool useFuelCatalyzer = false)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (game.GameOver)
            {
                error = "The game is over.";
                return false;
            }

            // Resume / clear a pending hop choice when present.
            if (game.PendingChoice != null
                && string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.SectorDestination,
                    StringComparison.Ordinal)
                && string.Equals(
                    game.PendingChoice.ContextId,
                    SectorDestinationContexts.FullBurnHop,
                    StringComparison.Ordinal))
            {
                if (!string.Equals(game.PendingChoice.PlayerId, playerId, StringComparison.Ordinal))
                {
                    error = "Full Burn hop choice belongs to another player.";
                    return false;
                }

                var submission = new ChoiceSubmission
                {
                    Value = toSectorId,
                    SelectedOptionId = toSectorId
                };
                if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                    return false;
            }
            else if (game.PendingChoice != null)
            {
                error = "Resolve the pending choice before Full Burn hopping.";
                return false;
            }

            if (game.FullBurnRangeRemaining < 1)
            {
                // Fresh initiate + first hop.
                if (!TryBeginFullBurn(
                        game,
                        playerId,
                        useDecoyNavSat,
                        useFuelCatalyzer,
                        requirePath: null,
                        out _,
                        out error))
                    return false;
            }
            else
            {
                // Mid-burn hop: Nav / alerts / encounter must be clear.
                if (game.PendingNavDraws.Count > 0
                    || game.PendingAlertSectors.Count > 0
                    || game.PendingEncounter.HasValue)
                {
                    error = "Resolve pending Nav / Alert / encounter before the next Full Burn hop.";
                    return false;
                }
            }

            return TryEnterFullBurnHop(game, player, toSectorId, out result, out error);
        }

        /// <summary>
        /// Resume after <see cref="SectorDestinationContexts.FullBurnHop"/> PendingChoice.
        /// </summary>
        public bool TryResumeFullBurnHop(
            GameState game,
            ChoiceSubmission submission,
            out FlyResult? result,
            out string? error)
        {
            result = null;
            if (game.PendingChoice == null
                || game.PendingChoice.Kind != PendingChoiceKinds.SectorDestination
                || !string.Equals(
                    game.PendingChoice.ContextId,
                    SectorDestinationContexts.FullBurnHop,
                    StringComparison.Ordinal))
            {
                error = "No Full Burn hop choice is pending.";
                return false;
            }

            var sectorId = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                error = "Full Burn hop requires a sector id.";
                return false;
            }

            return TryFullBurnHop(
                game,
                game.PendingChoice.PlayerId,
                sectorId,
                out result,
                out error);
        }

        /// <summary>
        /// Early stop: end Full Burn without spending remaining hops (Director's Cut Keep Flying
        /// is "may move again"). Requires at least one hop entered this Fly Action.
        /// </summary>
        public bool TryStopFullBurn(
            GameState game,
            string playerId,
            out string? error)
        {
            error = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (game.GameOver)
            {
                error = "The game is over.";
                return false;
            }

            if (game.FullBurnRangeRemaining < 1)
            {
                error = "No Full Burn is in progress.";
                return false;
            }

            if (game.FullBurnHopsEnteredThisAction < 1)
            {
                error = "Enter at least one Sector before ending the Full Burn early.";
                return false;
            }

            if (game.PendingNavDraws.Count > 0
                || game.PendingAlertSectors.Count > 0
                || game.PendingEncounter.HasValue)
            {
                error = "Resolve pending Nav / Alert / encounter before ending the Full Burn.";
                return false;
            }

            if (game.PendingChoice != null)
            {
                if (!string.Equals(
                        game.PendingChoice.Kind,
                        PendingChoiceKinds.SectorDestination,
                        StringComparison.Ordinal)
                    || !string.Equals(
                        game.PendingChoice.ContextId,
                        SectorDestinationContexts.FullBurnHop,
                        StringComparison.Ordinal))
                {
                    error = "Resolve the pending choice before ending the Full Burn.";
                    return false;
                }

                game.ClearFullBurnHopPendingChoice();
            }

            game.FullBurnRangeRemaining = 0;
            SoloStoryRules.AfterTableSettled(game);
            return true;
        }

        /// <summary>
        /// Suspend with adjacent legal Full Burn hop options when remaining range allows.
        /// No-op (success) when remaining is 0 or other pending events block hopping.
        /// </summary>
        public static bool TryOfferFullBurnHopChoice(GameState game, out string? error)
        {
            error = null;
            if (game.FullBurnRangeRemaining < 1)
                return true;
            if (game.PendingNavDraws.Count > 0
                || game.PendingAlertSectors.Count > 0
                || game.PendingEncounter.HasValue)
                return true;
            if (game.PendingChoice != null)
                return true;

            var player = game.CurrentPlayer;
            var options = LegalFullBurnHopSectors(game, player);
            if (options.Count == 0)
            {
                // Nowhere legal to go — Full Burn ends.
                game.FullBurnRangeRemaining = 0;
                return true;
            }

            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.SectorDestination,
                contextId: SectorDestinationContexts.FullBurnHop,
                options: options,
                // Prompt is kernel-facing; UI uses FlyChrome map pick (no sector-id widgets).
                prompt: $"Full Burn: choose an adjacent sector on the map ({game.FullBurnRangeRemaining} range left), or stop early.");
            return game.TrySetPendingChoice(pending, out error);
        }

        /// <summary>
        /// Adjacent sectors the current ship may Full Burn into (Reaver / map gates).
        /// </summary>
        public static IReadOnlyList<string> LegalFullBurnHopSectors(GameState game, PlayerState player)
        {
            var list = new List<string>();
            var reaverEntry = ReaverEntryAllowance.For(game, player);
            foreach (var neighbor in game.Map.Neighbors(player.SectorId))
            {
                if (game.Tokens.EncounterAt(neighbor) == TokenKind.ReaverCutter
                    && !reaverEntry.Allows(MovementKind.FullBurn))
                    continue;
                list.Add(neighbor);
            }

            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>
        /// Batch Full Burn along an explicit path (tests / helpers). Spends initiate Fuel once,
        /// enters each hop and queues Nav per sector, then ends the burn (no leftover hop pick).
        /// Interactive play should use <see cref="TryStartFullBurn"/> / <see cref="TryFullBurnHop"/>.
        /// </summary>
        public bool TryFullBurn(
            GameState game,
            string playerId,
            IReadOnlyList<string> path,
            out FlyResult? result,
            out string? error,
            bool useDecoyNavSat = false,
            bool useFuelCatalyzer = false)
        {
            result = null;
            if (!TryBeginFullBurn(
                    game,
                    playerId,
                    useDecoyNavSat,
                    useFuelCatalyzer,
                    requirePath: path,
                    out var player,
                    out error))
                return false;

            var reaverEntry = ReaverEntryAllowance.For(game, player);
            var range = game.FullBurnRangeRemaining;
            if (!_movement.TryFullBurn(
                    path,
                    range,
                    game.Tokens,
                    reaverEntry,
                    out var plan,
                    out error) || plan == null)
            {
                // Begin already consumed action + fuel — leave state; caller should not hit this
                // after path was validated at begin for requirePath. Re-validate failed.
                game.FullBurnRangeRemaining = 0;
                return false;
            }

            ApplyFullBurnPlan(
                game,
                player,
                plan,
                truncateOnEncounter: true,
                endBurnAfterPlan: true,
                out result);
            SoloStoryRules.AfterTableSettled(game);
            return true;
        }

        public bool TryFullBurnTo(
            GameState game,
            string playerId,
            string toSectorId,
            out FlyResult? result,
            out string? error,
            bool useDecoyNavSat = false,
            bool useFuelCatalyzer = false)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }

            var path = _movement.Pathfinder.ShortestPath(player.SectorId, toSectorId);
            if (path == null)
            {
                error = $"No path from '{player.SectorId}' to '{toSectorId}'.";
                return false;
            }

            return TryFullBurn(
                game, playerId, path, out result, out error, useDecoyNavSat, useFuelCatalyzer);
        }

        /// <summary>
        /// Dobson Mole: In Alliance Space, move Alliance Cruiser to your Sector as a Fly Action.
        /// Supplies.tsv / PBH. Queues Cruiser Contact for Outlaws in that Sector (FAQ 4.1 p.14).
        /// </summary>
        public bool TryMoveCruiserWithDobson(
            GameState game,
            string playerId,
            out string? error,
            string? safeHarborRedirectSectorId = null)
        {
            error = null;
            if (!CanAct(game, playerId, out var player, out error))
                return false;

            if (!AbilityDispatcher.HasMoveCruiserAsFly(player))
            {
                error = "Dobson Mole ability is required to move the Cruiser as a Fly Action.";
                return false;
            }

            if (!IsAllianceSpace(game, player.SectorId))
            {
                error = "Dobson may only move the Cruiser while in Alliance Space.";
                return false;
            }

            if (HavenRules.NeedsSafeHarborRedirect(game, player.SectorId, safeHarborRedirectSectorId))
            {
                var options = HavenRules.EligibleSafeHarborRedirects(game, player.SectorId);
                var pending = new PendingChoice(
                    player.Id,
                    PendingChoiceKinds.SectorDestination,
                    contextId: SectorDestinationContexts.SafeHarbor(player.SectorId),
                    options: options,
                    prompt: "Safe Harbor: choose an adjacent Sector for the Alliance Cruiser.");
                if (!game.TrySetPendingChoice(pending, out error))
                    return false;
                error = pending.Prompt;
                return false;
            }

            if (!HavenRules.TryPlaceAllianceCruiser(
                    game,
                    player.SectorId,
                    safeHarborRedirectSectorId,
                    out error))
                return false;

            game.ClearPendingEvents();
            game.TryConsumeAction(TurnAction.Fly, out _);
            var cruiserSector = game.Tokens.AllianceCruiserSectorId ?? player.SectorId;
            AllianceCruiserContact.QueueForOutlawsInSector(game, cruiserSector);
            return true;
        }

        /// <summary>
        /// Resume Dobson after Safe Harbor redirect PendingChoice.
        /// </summary>
        public bool TryResumeDobsonSafeHarbor(
            GameState game,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            if (game.PendingChoice == null
                || game.PendingChoice.Kind != PendingChoiceKinds.SectorDestination
                || !SectorDestinationContexts.TryParseSafeHarbor(
                    game.PendingChoice.ContextId, out _))
            {
                error = "No Dobson Safe Harbor choice is pending.";
                return false;
            }

            var playerId = game.PendingChoice.PlayerId;
            if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                return false;

            var redirect = submission.SelectedOptionId ?? submission.Value;
            return TryMoveCruiserWithDobson(
                game,
                playerId,
                out error,
                safeHarborRedirectSectorId: redirect);
        }

        /// <summary>
        /// Full Mess Deck: during a Fly Action, discard 1 Cargo or Contraband to clear all Disgruntled.
        /// Esmeralda rules: in addition to the Fly Action, not instead.
        /// </summary>
        public bool TryFullMessDeck(
            GameState game,
            string playerId,
            FullMessDiscardKind discard,
            out int cleared,
            out string? error)
        {
            cleared = 0;
            error = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (!game.ActionWasUsed(TurnAction.Fly))
            {
                error = "Full Mess Deck may only be used during a Fly Action.";
                return false;
            }
            if (game.PendingChoice != null)
            {
                error = "Resolve the pending choice before using Full Mess Deck.";
                return false;
            }
            if (!AbilityDispatcher.HasDiscardGoodsClearDisgruntled(game, player, AbilityContext.Flying))
            {
                error = "Full Mess Deck is not installed.";
                return false;
            }

            if (discard == FullMessDiscardKind.Cargo)
            {
                if (player.Cargo < 1)
                {
                    error = "No Cargo to discard.";
                    return false;
                }
                player.Cargo--;
            }
            else
            {
                if (player.Contraband < 1)
                {
                    error = "No Contraband to discard.";
                    return false;
                }
                player.Contraband--;
            }

            cleared = player.Roster.ClearDisgruntled();
            return true;
        }

        /// <summary>
        /// Long-Range Scanner Array: during a Fly Action, resolve Alert Tokens in an adjacent Sector.
        /// Blue Sun: may do this at any time during Fly; does not interrupt; multiple times allowed.
        /// </summary>
        public bool TryLongRangeScanner(
            GameState game,
            string playerId,
            string adjacentSectorId,
            IRng rng,
            out AlertResolution? resolution,
            out string? error,
            AlertResolveChoice? choice = null)
        {
            resolution = null;
            error = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (!game.ActionWasUsed(TurnAction.Fly))
            {
                error = "Long-Range Scanner may only be used during a Fly Action.";
                return false;
            }
            if (game.PendingChoice != null)
            {
                error = "Resolve the pending choice before using Long-Range Scanner.";
                return false;
            }
            if (!AbilityDispatcher.HasResolveAdjacentAlertTokens(game, player, AbilityContext.Flying))
            {
                error = "Long-Range Scanner Array is not installed.";
                return false;
            }
            if (!game.UseAlertTokens)
            {
                error = "Alert Tokens are not in use.";
                return false;
            }
            if (!AreAdjacent(game, player.SectorId, adjacentSectorId))
            {
                error = "Long-Range Scanner target must be an adjacent Sector.";
                return false;
            }

            return AlertTokenResolver.TryResolveSector(
                game, adjacentSectorId, rng, choice, out resolution, out error);
        }

        /// <summary>
        /// Resume Emissions Recycler after two Big Black Nav cards: take 1 Fuel or decline.
        /// After resolve, may offer the next Full Burn hop.
        /// </summary>
        public static bool TryResumeEmissionsFuel(
            GameState game,
            ChoiceSubmission submission,
            out bool tookFuel,
            out string? error)
        {
            tookFuel = false;
            error = null;
            if (game.PendingChoice == null
                || game.PendingChoice.Kind != PendingChoiceKinds.EmissionsFuel)
            {
                error = "No Emissions Recycler fuel choice is pending.";
                return false;
            }

            if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                return false;

            var player = game.CurrentPlayer;
            game.ConsecutiveBigBlackNavThisFly = 0;

            var take = string.Equals(
                submission.SelectedOptionId,
                EmissionsFuelOptions.TakeFuel,
                StringComparison.Ordinal);
            if (!take)
            {
                TryOfferFullBurnHopChoice(game, out _);
                SoloStoryRules.AfterTableSettled(game);
                return true;
            }

            if (game.EmissionsFuelTakenThisFly)
            {
                error = "Emissions Recycler fuel already taken this Fly Action.";
                return false;
            }
            if (!HoldSpace.Fits(player, addFuel: 1))
            {
                error = "No hold space for Fuel.";
                return false;
            }

            player.Fuel++;
            game.EmissionsFuelTakenThisFly = true;
            tookFuel = true;
            TryOfferFullBurnHopChoice(game, out _);
            SoloStoryRules.AfterTableSettled(game);
            return true;
        }

        private bool TryBeginFullBurn(
            GameState game,
            string playerId,
            bool useDecoyNavSat,
            bool useFuelCatalyzer,
            IReadOnlyList<string>? requirePath,
            out PlayerState player,
            out string? error)
        {
            player = game.GetPlayer(playerId);
            error = null;

            if (!CanAct(game, playerId, out player, out error))
                return false;

            if (useFuelCatalyzer && !FuelCatalyzerAction.HasCatalyzer(player))
            {
                error = "Modded Fuel Catalyzer ship upgrade is not installed.";
                return false;
            }

            var initiateFuel = player.FullBurnRequiresFuel ? 1 : 0;
            var catalyzerFuel = FuelCatalyzerAction.ExtraFuelToActivate(game, player, useFuelCatalyzer);
            var fuelNeeded = initiateFuel + catalyzerFuel;
            if (player.Fuel < fuelNeeded)
            {
                error = fuelNeeded > 1
                    ? "Not enough fuel for Full Burn with Fuel Catalyzer."
                    : "Not enough fuel for Full Burn.";
                return false;
            }

            var range = FuelCatalyzerAction.DriveRangeForInitiate(game, player, useFuelCatalyzer);
            if (requirePath != null)
            {
                var reaverEntry = ReaverEntryAllowance.For(game, player);
                if (!_movement.TryFullBurn(
                        requirePath,
                        range,
                        game.Tokens,
                        reaverEntry,
                        out var plan,
                        out error) || plan == null)
                    return false;

                if (plan.FromSectorId != player.SectorId)
                {
                    error = "Full Burn path must start in the player's current sector.";
                    return false;
                }
            }

            if (useDecoyNavSat
                && !DecoyNavSatAction.TryDiscardAtMoveStart(game, player, out error))
                return false;

            game.ClearPendingEvents();
            if (useDecoyNavSat)
                game.DecoyNavSatActiveThisFly = true;

            if (!game.TryConsumeAction(TurnAction.Fly, out error))
                return false;

            if (catalyzerFuel > 0)
            {
                player.Fuel -= catalyzerFuel;
                FuelCatalyzerAction.ActivateThisTurn(game);
            }

            if (initiateFuel > 0 && player.FullBurnRequiresFuel)
                player.Fuel -= initiateFuel;

            game.FullBurnRangeRemaining = range;
            game.FullBurnHopsEnteredThisAction = 0;
            return true;
        }

        private bool TryEnterFullBurnHop(
            GameState game,
            PlayerState player,
            string toSectorId,
            out FlyResult? result,
            out string? error)
        {
            result = null;
            if (game.FullBurnRangeRemaining < 1)
            {
                error = "No Full Burn range remaining.";
                return false;
            }

            var path = new[] { player.SectorId, toSectorId };
            var reaverEntry = ReaverEntryAllowance.For(game, player);
            if (!_movement.TryFullBurn(
                    path,
                    driveRange: 1,
                    game.Tokens,
                    reaverEntry,
                    out var plan,
                    out error) || plan == null)
                return false;

            ApplyFullBurnPlan(
                game,
                player,
                plan,
                truncateOnEncounter: true,
                endBurnAfterPlan: false,
                out result);

            // After a hop that did not Contact-stop, offer next hop only once Nav is resolved.
            // Nav queue / alerts / encounter block the offer (TryOffer no-ops).
            if (result != null && !result.StoppedForEncounter)
                TryOfferFullBurnHopChoice(game, out _);

            SoloStoryRules.AfterTableSettled(game);
            return true;
        }

        private static bool IsAllianceSpace(GameState game, string sectorId)
        {
            if (!game.Map.TryGet(sectorId, out var sector))
                return false;
            return sector.NavRegion == NavRegion.Alliance;
        }

        private static bool AreAdjacent(GameState game, string fromSectorId, string toSectorId)
        {
            foreach (var n in game.Map.Neighbors(fromSectorId))
            {
                if (string.Equals(n, toSectorId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool CanAct(GameState game, string playerId, out PlayerState player, out string? error)
        {
            player = game.GetPlayer(playerId);
            error = null;
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            return game.CanTakeAction(TurnAction.Fly, out error);
        }

        private static void ApplyMosey(
            GameState game,
            PlayerState player,
            MovementPlan plan,
            bool truncateOnEncounter,
            out FlyResult result,
            bool useDecoyNavSat = false)
        {
            game.ClearPendingEvents();
            if (useDecoyNavSat)
                game.DecoyNavSatActiveThisFly = true;

            if (!game.TryConsumeAction(TurnAction.Fly, out _))
            {
                // Should not fail after ClearPendingEvents; leave state unchanged if it does.
            }

            ApplyEnteredSteps(game, player, plan, truncateOnEncounter, decrementFullBurnRange: false, out result);
        }

        /// <summary>
        /// Ram Jets already consumed its Action slot and discarded the upgrade; apply Full Burn
        /// movement without a second <see cref="GameState.TryConsumeAction"/>.
        /// </summary>
        internal static void ApplyRamJetsBurn(
            GameState game,
            PlayerState player,
            MovementPlan plan,
            out FlyResult result,
            bool useDecoyNavSat = false)
        {
            if (useDecoyNavSat)
                game.DecoyNavSatActiveThisFly = true;

            // Initiate Fuel already handled by RamJetsAction; set allotment from plan length.
            var hops = plan.EnteredSteps.Count;
            game.FullBurnRangeRemaining = hops;
            game.FullBurnHopsEnteredThisAction = 0;

            ApplyFullBurnPlan(
                game,
                player,
                plan,
                truncateOnEncounter: true,
                endBurnAfterPlan: true,
                out result);
        }

        private static void ApplyFullBurnPlan(
            GameState game,
            PlayerState player,
            MovementPlan plan,
            bool truncateOnEncounter,
            bool endBurnAfterPlan,
            out FlyResult result)
        {
            // Initiate Fuel already spent in TryBeginFullBurn / RamJets; do not charge plan.FuelCost.
            ApplyEnteredSteps(
                game,
                player,
                plan,
                truncateOnEncounter,
                decrementFullBurnRange: true,
                out result);

            if (endBurnAfterPlan || result.StoppedForEncounter)
                game.FullBurnRangeRemaining = 0;
        }

        private static void ApplyEnteredSteps(
            GameState game,
            PlayerState player,
            MovementPlan plan,
            bool truncateOnEncounter,
            bool decrementFullBurnRange,
            out FlyResult result)
        {
            var steps = new List<MovementStep>();
            var path = new List<string> { plan.FromSectorId };
            var stopped = false;

            foreach (var step in plan.EnteredSteps)
            {
                steps.Add(step);
                path.Add(step.SectorId);
                if (decrementFullBurnRange && game.FullBurnRangeRemaining > 0)
                {
                    game.FullBurnRangeRemaining--;
                    game.FullBurnHopsEnteredThisAction++;
                }

                if (AlertTokenRules.SectorHasAlerts(game.Tokens, step.SectorId, game.UseAlertTokens))
                    game.PendingAlertSectors.Add(step.SectorId);

                // FAQ 4.1 p.14: Alliance Contact before Nav; if Contact Full Stops, do not draw Nav.
                // Legal ships ignore Cruiser/Corvette presence and still draw. Named Alliance Cruiser Nav is separate.
                // Reaver Contact is start-of-turn (or immediate when the Cutter moves onto you) —
                // Blue Sun Mosey / Reaver-Flage entry does not resolve Contact mid-Fly.
                var stopForContact = false;
                if (truncateOnEncounter && step.Encounter.HasValue)
                {
                    var encounter = step.Encounter.Value;
                    if (encounter != TokenKind.ReaverCutter)
                    {
                        // Director's Cut: Cruiser / Corvette Contact only for Outlaw Ships.
                        var allianceToken = encounter == TokenKind.AllianceCruiser
                            || encounter == TokenKind.OperativeCorvette;
                        if (!allianceToken || AlertTokenRules.IsOutlawShip(player))
                        {
                            game.PendingEncounter = encounter;
                            game.PendingEncounterSectorId = step.SectorId;
                            game.PendingEncounterPlayerId = player.Id;
                            // FAQ Cry Baby: entering Cruiser Sector deferred Nav until Contact or Cry Baby.
                            game.PendingEncounterDeferredNav =
                                encounter == TokenKind.AllianceCruiser;
                            stopForContact = true;
                            stopped = true;
                        }
                    }
                }

                if (step.DrawsNavCard && !stopForContact)
                    game.PendingNavDraws.Add(new PendingNavDraw(step.SectorId, step.NavRegion));

                if (stopped)
                    break;
            }

            var applied = new MovementPlan(
                plan.Kind,
                plan.FromSectorId,
                path[path.Count - 1],
                path,
                steps,
                fuelCost: 0);

            player.SectorId = applied.ToSectorId;
            result = new FlyResult(applied, stopped);
        }

        /// <summary>
        /// Spend Nav-granted Fly range bonus to enter more Full Burn sectors (no second initiate Fuel).
        /// Fuel Coupling Failure still discards 1 Fuel per sector entered when that flag is set.
        /// </summary>
        public bool TryContinueFullBurn(
            GameState game,
            string playerId,
            IReadOnlyList<string> path,
            out FlyResult? result,
            out string? error)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (game.FlyRangeBonusThisAction < 1)
            {
                error = "No Fly range bonus to spend.";
                return false;
            }
            if (game.PendingNavDraws.Count > 0 || game.PendingAlertSectors.Count > 0 || game.PendingEncounter.HasValue)
            {
                error = "Resolve pending Nav / Alert / encounter before continuing the Fly.";
                return false;
            }
            if (path == null || path.Count < 2)
            {
                error = "Continue path must include origin and at least one entered sector.";
                return false;
            }
            if (path[0] != player.SectorId)
            {
                error = "Continue path must start in the player's current sector.";
                return false;
            }

            var hops = path.Count - 1;
            if (hops > game.FlyRangeBonusThisAction)
            {
                error = $"Path length {hops} exceeds Fly range bonus {game.FlyRangeBonusThisAction}.";
                return false;
            }

            var reaverEntry = ReaverEntryAllowance.For(game, player);
            if (!_movement.TryFullBurn(path, hops, game.Tokens, reaverEntry, out var plan, out error) || plan == null)
                return false;

            if (game.DiscardFuelPerExtraSectorThisFly)
            {
                if (player.Fuel < hops)
                {
                    error = "Not enough fuel.";
                    return false;
                }
                player.Fuel -= hops;
            }

            // Already paid Full Burn initiate Fuel; do not charge again.
            // Temporarily use FullBurnRangeRemaining so ApplyEnteredSteps can decrement hops entered.
            var priorRemaining = game.FullBurnRangeRemaining;
            game.FullBurnRangeRemaining = hops;
            ApplyEnteredSteps(
                game,
                player,
                plan,
                truncateOnEncounter: true,
                decrementFullBurnRange: true,
                out result);
            game.FullBurnRangeRemaining = priorRemaining;
            game.FlyRangeBonusThisAction -= hops;
            return true;
        }
    }

    /// <summary>UI / stop sentinel for Full Burn early end (not a sector option).</summary>
    public static class FullBurnHopOptions
    {
        public const string Stop = "full-burn-stop";
    }
}
