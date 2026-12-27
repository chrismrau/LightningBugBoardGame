using System;
using System.Collections.Generic;
using Firefly.Core.Cards;
using Firefly.Core.Map;

namespace Firefly.Core.State
{
    /// <summary>
    /// Printed Wanted Men Story Card (reference scan). Documents win over ScenarioCards.json.
    /// Setup: "Each Player starts the game with 1 Warrant. Players' starting locations may
    /// not be within Alliance Space. Start with one random Alliance Alert Card in play."
    /// Crime Pays: "When a player completes an Illegal Job, they Get Paid +$1000 Credits
    /// per Warrant they currently have."
    /// Didn't sign on to Sight-see: "Any time a player completes a Legal Job, all their
    /// Wanted Crew receive a Disgruntled Token."
    /// Nabbed!: "When a player resolves Contact with the Alliance Cruiser, you must remove
    /// your highest cost Crew member."
    /// Director's Cut p.49: Leader does not take a Wanted Token. Leaders cannot be dismissed.
    /// </summary>
    public static class WantedMenRules
    {
        public const int CrimePaysPerWarrant = 1000;

        public const string StartLocationPrompt =
            "Players' starting locations may not be within Alliance Space.";

        public const string NabbedPrompt =
            "Nabbed!: remove your highest cost Crew member.";

        public static bool IsActive(GameState game) =>
            game.Scenario != null && IsActive(game.Scenario);

        public static bool IsActive(ScenarioCard scenario) =>
            scenario.StartingLocationsNotInAllianceSpace
            || scenario.CrimePays
            || scenario.LegalJobDisgruntlesWantedCrew
            || scenario.CruiserContactRemovesHighestCostCrew;

        public static bool IsAllianceSpace(GameState game, string sectorId)
        {
            if (!game.Map.TryGet(sectorId, out var sector))
                return false;
            return sector.NavRegion == NavRegion.Alliance;
        }

        public static bool IsEligibleStartSector(GameState game, PlayerState player, string sectorId)
        {
            if (string.IsNullOrWhiteSpace(sectorId) || !game.Map.TryGet(sectorId, out var sector))
                return false;
            if (sector.NavRegion == NavRegion.Alliance)
                return false;
            foreach (var other in game.Players)
            {
                if (string.Equals(other.Id, player.Id, StringComparison.Ordinal))
                    continue;
                if (other.StartingLocationPlaced
                    && string.Equals(other.SectorId, sectorId, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        public static IReadOnlyList<string> EligibleStartSectors(GameState game, PlayerState player)
        {
            var list = new List<string>();
            foreach (var sector in game.Map.Sectors.Values)
            {
                if (IsEligibleStartSector(game, player, sector.Id))
                    list.Add(sector.Id);
            }
            return list;
        }

        /// <summary>
        /// After Story warrants / Alert: enforce or suspend starting locations.
        /// Interactive play always asks. Headless tests must already sit outside Alliance Space.
        /// </summary>
        public static void ApplyStartingLocations(GameState game, bool interactive)
        {
            var scenario = game.Scenario;
            if (scenario == null || !scenario.StartingLocationsNotInAllianceSpace)
                return;

            if (!interactive)
            {
                foreach (var player in game.Players)
                {
                    if (!IsEligibleStartSector(game, player, player.SectorId))
                    {
                        throw new ArgumentException(
                            $"Wanted Men: '{player.Name}' must start outside Alliance Space.");
                    }
                    player.StartingLocationPlaced = true;
                    player.HavenSectorId = player.SectorId;
                }
                return;
            }

            foreach (var player in game.Players)
                player.StartingLocationPlaced = false;

            TrySuspendNextStartPick(game, out _);
        }

        public static bool OwnsStartPick(GameState game) =>
            game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.SectorDestination,
                StringComparison.Ordinal)
            && string.Equals(
                game.PendingChoice.ContextId,
                SectorDestinationContexts.WantedMenStart,
                StringComparison.Ordinal);

        public static bool TrySuspendNextStartPick(GameState game, out string? error)
        {
            error = null;
            var scenario = game.Scenario;
            if (scenario == null || !scenario.StartingLocationsNotInAllianceSpace)
                return false;

            // GF9 p.4: last player places first, then reverse order.
            for (var i = game.Players.Count - 1; i >= 0; i--)
            {
                var player = game.Players[i];
                if (player.StartingLocationPlaced)
                    continue;

                var options = EligibleStartSectors(game, player);
                var pending = new PendingChoice(
                    player.Id,
                    PendingChoiceKinds.SectorDestination,
                    contextId: SectorDestinationContexts.WantedMenStart,
                    options: options,
                    prompt: StartLocationPrompt);
                return game.TrySetPendingChoice(pending, out error);
            }

            return false;
        }

        public static bool TryResumeStartPick(
            GameState game,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            if (!OwnsStartPick(game) || game.PendingChoice == null)
            {
                error = "No Wanted Men starting location is pending.";
                return false;
            }

            var player = game.GetPlayer(game.PendingChoice.PlayerId);
            var sectorId = submission.Value ?? submission.SelectedOptionId;
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                error = "Choose a starting Sector outside Alliance Space.";
                return false;
            }
            if (!IsEligibleStartSector(game, player, sectorId!))
            {
                error = "Starting locations may not be within Alliance Space, and may not share a Sector.";
                return false;
            }

            if (!game.TrySubmitChoice(player.Id, submission, out _, out error))
                return false;

            player.SectorId = sectorId!;
            player.HavenSectorId = sectorId!;
            player.StartingLocationPlaced = true;

            if (TrySuspendNextStartPick(game, out error))
                return true;
            return string.IsNullOrEmpty(error);
        }

        public static int CrimePaysBonus(GameState game, PlayerState player, JobCard job)
        {
            if (game.Scenario == null || !game.Scenario.CrimePays || job.Legal)
                return 0;
            return CrimePaysPerWarrant * Math.Max(0, player.Warrants);
        }

        /// <summary>
        /// Apply Story completion specials after the Job has paid.
        /// Crime Pays is added to Pay separately so the bonus is visible in the payout.
        /// </summary>
        public static int AfterJobCompleted(GameState game, PlayerState player, JobCard job)
        {
            if (game.Scenario == null || !game.Scenario.LegalJobDisgruntlesWantedCrew || !job.Legal)
                return 0;
            // Director's Cut p.49: Leader does not take a Wanted Token, so is never Wanted Crew.
            return player.Roster.DisgruntleWhere(m => m.Wanted && !m.IsLeader);
        }

        public static bool OwnsNabbedPending(GameState game) =>
            game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.NabbedCrew,
                StringComparison.Ordinal);

        public static IReadOnlyList<CrewMember> HighestCostRemovableCrew(PlayerState player)
        {
            var best = int.MinValue;
            var tied = new List<CrewMember>();
            foreach (var member in player.Roster.Members)
            {
                // Leaders cannot be dismissed (GF9 p.10). Nabbed removes a Crew member.
                if (member.IsLeader)
                    continue;
                if (member.Card.Cost > best)
                {
                    best = member.Card.Cost;
                    tied.Clear();
                    tied.Add(member);
                }
                else if (member.Card.Cost == best)
                {
                    tied.Add(member);
                }
            }
            return tied;
        }

        /// <summary>
        /// Apply Nabbed after Alliance Cruiser Contact. Unique highest-cost Crew is removed
        /// immediately. A cost tie suspends so the player chooses. Only the Leader remaining
        /// removes nobody.
        /// </summary>
        public static bool TryApplyNabbed(
            GameState game,
            PlayerState player,
            string? chosenCrewId,
            out string? removedId,
            out string? error)
        {
            removedId = null;
            error = null;
            if (game.Scenario == null || !game.Scenario.CruiserContactRemovesHighestCostCrew)
                return true;

            var tied = HighestCostRemovableCrew(player);
            if (tied.Count == 0)
                return true;

            CrewMember? target = null;
            if (tied.Count == 1)
            {
                target = tied[0];
            }
            else if (!string.IsNullOrWhiteSpace(chosenCrewId))
            {
                foreach (var member in tied)
                {
                    if (member.Id.Equals(chosenCrewId, StringComparison.OrdinalIgnoreCase)
                        || member.Name.Equals(chosenCrewId, StringComparison.OrdinalIgnoreCase))
                    {
                        target = member;
                        break;
                    }
                }
                if (target == null)
                {
                    error = "Nabbed! requires choosing one of the highest-cost Crew.";
                    return false;
                }
            }
            else
            {
                var options = new List<string>();
                foreach (var member in tied)
                    options.Add(member.Id);
                var pending = new PendingChoice(
                    player.Id,
                    PendingChoiceKinds.NabbedCrew,
                    options: options,
                    prompt: NabbedPrompt);
                if (!game.TrySetPendingChoice(pending, out error))
                    return false;
                error = NabbedPrompt;
                return false;
            }

            player.Roster.Remove(target.Id);
            game.RemovedFromPlay.Add(target.Id);
            removedId = target.Id;
            return true;
        }

        public static bool TryResumeNabbed(
            GameState game,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            if (!OwnsNabbedPending(game) || game.PendingChoice == null)
            {
                error = "No Nabbed! Crew choice is pending.";
                return false;
            }

            var player = game.GetPlayer(game.PendingChoice.PlayerId);
            var crewId = submission.SelectedOptionId ?? submission.Value;
            if (!game.TrySubmitChoice(player.Id, submission, out _, out error))
                return false;

            if (!TryApplyNabbed(game, player, crewId, out _, out error))
                return false;
            return string.IsNullOrEmpty(error);
        }
    }
}
