using System;
using System.Collections.Generic;
using Firefly.Core.Abilities;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    /// <summary>
    /// PBH p.3 / Director's Cut p.30: "When resolving a Showdown, both players may
    /// allocate their Gear to any Crew they wish before the Showdown roll."
    /// Printed "may" — Decline keeps the current carriage.
    /// Confrontation follows normal Showdown rules (PBH p.10). Gear for the Hunt
    /// (PBH p.9) locks swaps after a Bounty Work begins; the Showdown subsection
    /// is the printed exception immediately before the roll.
    /// </summary>
    public static class ShowdownGearPrompt
    {
        public const string Decline = "decline";
        public const string GearPrefix = "gear:";
        public const string CrewPrefix = "crew:";

        public static bool NeedsPrompt(PlayerState player) =>
            player.Gear != null && player.Gear.Count > 0;

        public static bool TrySuspend(
            GameState game,
            PlayerState player,
            string sideContext,
            out string? error)
        {
            var options = new List<string>();
            foreach (var gearId in player.Gear)
                options.Add(GearPrefix + gearId);
            foreach (var member in player.Roster.Members)
                options.Add(CrewPrefix + member.Id);
            options.Add(Decline);
            options.Add("allocate");

            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.ShowdownGear,
                contextId: sideContext,
                options: options,
                prompt: "You may allocate Gear to any Crew before the Showdown roll (PBH p.3). Decline keeps current Gear.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            game.ShowdownGearAllocationOpen = true;
            return true;
        }

        public static bool TryApply(
            GameState game,
            PlayerState player,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            var decline = submission.Accepted == false
                || string.Equals(submission.SelectedOptionId, Decline, StringComparison.OrdinalIgnoreCase);
            if (decline)
            {
                game.ShowdownGearAllocationOpen = false;
                return true;
            }

            var values = submission.Values;
            if (values == null)
            {
                error = "Allocate Gear as gearId:crewId pairs, or Decline.";
                return false;
            }

            // Snapshot intended carriage, then apply so carry limits see the final loadout.
            var intended = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var gearId in player.Gear)
                intended[gearId] = GearCarriage.CarrierOf(player, gearId) ?? "";

            foreach (var raw in values)
            {
                if (string.IsNullOrWhiteSpace(raw))
                    continue;
                var split = raw.IndexOf(':');
                if (split <= 0)
                {
                    error = $"Gear assignment '{raw}' must be gearId:crewId.";
                    return false;
                }
                var gearId = raw.Substring(0, split);
                var crewId = raw.Substring(split + 1);
                if (!OwnsGear(player, gearId))
                {
                    error = $"Gear '{gearId}' is not on the ship.";
                    return false;
                }
                if (!string.IsNullOrWhiteSpace(crewId) && player.Roster.Find(crewId) == null)
                {
                    error = $"Crew '{crewId}' is not on the ship.";
                    return false;
                }
                intended[gearId] = crewId ?? "";
            }

            game.ShowdownGearAllocationOpen = true;
            foreach (var gearId in new List<string>(player.Gear))
                player.GearCarriers.Remove(gearId);

            foreach (var pair in intended)
            {
                if (string.IsNullOrWhiteSpace(pair.Value))
                    continue;
                if (!GearCarriage.TryAssign(game, player, pair.Key, pair.Value, out error))
                {
                    game.ShowdownGearAllocationOpen = false;
                    return false;
                }
            }

            GearCarriage.RefreshSkillBonuses(game, player);
            game.ShowdownGearAllocationOpen = false;
            return true;
        }

        private static bool OwnsGear(PlayerState player, string gearId)
        {
            foreach (var id in player.Gear)
            {
                if (string.Equals(id, gearId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
