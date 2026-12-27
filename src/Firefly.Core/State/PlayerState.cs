using System;
using System.Collections.Generic;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;

namespace Firefly.Core.State
{
    public sealed class PlayerState
    {
        public string Id { get; }
        public string Name { get; }
        public string SectorId { get; set; }
        public int Fuel { get; set; }
        public int Parts { get; set; }
        public int Cash { get; set; }
        public int DriveRange { get; set; }
        public bool FullBurnRequiresFuel { get; set; }
        public string? ShipId { get; set; }
        public string? LeaderId { get; set; }
        public CrewRoster Roster { get; }
        public int FightBonus { get; set; }
        public int TechBonus { get; set; }
        public int TalkBonus { get; set; }
        public int Warrants { get; set; }
        public int Contraband { get; set; }
        public int Cargo { get; set; }
        public int Fugitives { get; set; }
        public int Passengers { get; set; }
        public int JobHandLimit { get; set; }
        public int ActiveJobLimit { get; set; }
        public IList<string> JobHand { get; }
        /// <summary>
        /// True after this seat has chosen which starting Jobs to keep (Set Up step 6).
        /// </summary>
        public bool StartingJobsDiscarded { get; set; }
        /// <summary>
        /// Wanted Men: true after this seat has placed outside Alliance Space.
        /// </summary>
        public bool StartingLocationPlaced { get; set; }
        public IList<ActiveJob> ActiveJobs { get; }
        public ISet<string> SolidWith { get; }
        public DealModifiers Deal { get; }
        public IList<string> Gear { get; }
        /// <summary>
        /// Gear id → carrying crew id. Missing / empty = Onboard Ship (FAQ 4.1 p.2: unused).
        /// </summary>
        public IDictionary<string, string> GearCarriers { get; }
        public IList<string> ShipUpgrades { get; }
        public string? DriveCoreId { get; set; }
        public int CargoHold { get; set; } = 8;
        public int StashHold { get; set; } = 4;
        /// <summary>
        /// Passenger/Fugitive-only hold spaces (Caravan Pods). Not usable for Cargo/Contraband/Fuel/Parts.
        /// </summary>
        public int PassengerHold { get; set; }
        public int FuelStash { get; set; }
        public int UpgradeSlots { get; set; } = 3;
        public string HavenSectorId { get; set; }
        public int GoalTokens { get; set; }
        public ISet<int> CompletedGoals { get; }
        public IList<BoundBounty> BoundBounties { get; }
        public int GeneralHolds => HoldSpace.GeneralSlots(this);
        public int UsedHolds => HoldSpace.UsedGeneral(this);
        public int FreeHolds => HoldSpace.FreeGeneral(this);

        /// <summary>
        /// Drive range + roster Full Burn bonuses (Wash). Ship-upgrade bonuses need
        /// <see cref="GetEffectiveDriveRange"/>.
        /// </summary>
        public int EffectiveDriveRange => GetEffectiveDriveRange(game: null);

        /// <summary>
        /// Full Burn range including roster and installed ship-upgrade bonuses
        /// (Emissions Recycler +1). Interceptor Optimal Spec −1 per upgrade.
        /// </summary>
        public int GetEffectiveDriveRange(GameState? game)
        {
            var range = DriveRange + AbilityDispatcher.FullBurnRangeBonus(this);
            if (game != null)
                range += AbilityDispatcher.ShipUpgradeFullBurnRangeBonus(game, this);
            if (string.Equals(ShipId, "ship_interceptor", StringComparison.OrdinalIgnoreCase))
                range -= ShipUpgrades.Count;
            return range < 1 ? 1 : range;
        }

        /// <summary>
        /// Mosey range: drive core MoseyRange and ship-upgrade <c>moseyRange</c> (take max). Default 1.
        /// </summary>
        public int GetEffectiveMoseyRange(GameState? game)
        {
            var range = 1;
            if (game?.DriveCores != null
                && !string.IsNullOrWhiteSpace(DriveCoreId)
                && game.DriveCores.TryResolve(DriveCoreId, out var core)
                && core.MoseyRange > range)
            {
                range = core.MoseyRange;
            }
            var upgradeMosey = AbilityDispatcher.ShipUpgradeMoseyRange(game, this);
            if (upgradeMosey > range)
                range = upgradeMosey;
            return range < 1 ? 1 : range;
        }

        public void ApplyShip(ShipCard ship)
        {
            if (ship == null)
                throw new ArgumentNullException(nameof(ship));
            ShipId = ship.Id;
            Roster.MaxCrew = ship.MaxCrew;
            CargoHold = ship.CargoHolds;
            StashHold = ship.Stash;
            PassengerHold = 0;
            FuelStash = ship.FuelStash;
            UpgradeSlots = ship.UpgradeSlots;
        }

        public void ApplyDriveCore(DriveCoreCard core)
        {
            if (core == null)
                throw new ArgumentNullException(nameof(core));
            DriveCoreId = core.Id;
            DriveRange = core.Range;
            FullBurnRequiresFuel = core.RequiresFuel;
        }

        public int Fight => Roster.Fight + FightBonus;
        public int Tech => Roster.Tech + TechBonus;
        public int Talk => Roster.Talk + TalkBonus;
        public int WantedCrew => Roster.WantedCount;

        public PlayerState(
            string id,
            string name,
            string sectorId,
            int fuel = 3,
            int parts = 2,
            int cash = 0,
            int driveRange = 5,
            bool fullBurnRequiresFuel = true,
            string? shipId = null,
            int maxCrew = 6)
        {
            Id = id;
            Name = name;
            SectorId = sectorId;
            Fuel = fuel;
            Parts = parts;
            Cash = cash;
            DriveRange = driveRange;
            FullBurnRequiresFuel = fullBurnRequiresFuel;
            ShipId = shipId;
            HavenSectorId = sectorId;
            CompletedGoals = new HashSet<int>();
            BoundBounties = new List<BoundBounty>();
            Roster = new CrewRoster(maxCrew);
            // GF9 p.14: up to 3 Active Jobs and 3 Inactive Jobs in hand.
            // Contact Solid bonuses (Mr. Universe / Higgins) adjust via ContactSolidBenefits.
            JobHandLimit = ContactSolidBenefits.BaseJobHandLimit;
            ActiveJobLimit = ContactSolidBenefits.BaseActiveJobLimit;
            JobHand = new List<string>();
            ActiveJobs = new List<ActiveJob>();
            SolidWith = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Deal = new DealModifiers();
            Gear = new List<string>();
            GearCarriers = new Dictionary<string, string>(StringComparer.Ordinal);
            ShipUpgrades = new List<string>();
        }

        public bool IsSolidWith(string contactIdOrName) => SolidWith.Contains(contactIdOrName);

        public void BecomeSolid(string contactId)
        {
            if (!string.IsNullOrWhiteSpace(contactId))
                SolidWith.Add(contactId);
        }

        public int SolidCount => SolidWith.Count;

        public bool TryLoseSolid(string? contactIdOrName = null)
        {
            if (!string.IsNullOrWhiteSpace(contactIdOrName) && SolidWith.Remove(contactIdOrName))
                return true;
            foreach (var id in SolidWith)
            {
                SolidWith.Remove(id);
                return true;
            }
            return false;
        }

        public ActiveJob? FindActive(string jobId)
        {
            foreach (var job in ActiveJobs)
            {
                if (job.JobId == jobId)
                    return job;
            }
            return null;
        }

        public bool RemoveActive(string jobId)
        {
            for (var i = 0; i < ActiveJobs.Count; i++)
            {
                if (ActiveJobs[i].JobId == jobId)
                {
                    ActiveJobs.RemoveAt(i);
                    return true;
                }
            }
            return false;
        }
    }
}
