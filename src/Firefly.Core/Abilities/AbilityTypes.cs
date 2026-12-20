namespace Firefly.Core.Abilities
{
    /// <summary>
    /// Typed ability DSL identifiers. Engines dispatch on these strings from JSON/TSV —
    /// never by parsing English <c>description</c>. Grow incrementally.
    /// </summary>
    public static class AbilityTypes
    {
        /// <summary>FAQ 4.1 p.8: if Leader would become Disgruntled, Disgruntle this crew instead.</summary>
        public const string RedirectLeaderDisgruntle = "redirectLeaderDisgruntle";

        /// <summary>Simon: +N to Medic Checks (also used by gear later).</summary>
        public const string MedicCheckBonus = "medicCheckBonus";

        /// <summary>Simon: +N to a named crew's Gifted rolls (subject = River Tam).</summary>
        public const string GiftedRollBonus = "giftedRollBonus";

        /// <summary>
        /// Bester Genius Mechanic: On Tech Tests, Thrillin' Heroics bonus dice do not apply.
        /// </summary>
        public const string NoHeroicsOnTech = "noHeroicsOnTech";

        /// <summary>
        /// Passive skill addend (Fight/Tech/Talk) while the source is usable.
        /// Optional <see cref="AbilityDefinition.Location"/> = Alliance | Border | Rim
        /// (ship's current sector Nav region; Sheriff Bourne).
        /// </summary>
        public const string SkillAddend = "skillAddend";

        /// <summary>
        /// Lund Cheap Shot: this crew may add Fight Skill from Gear they are carrying
        /// in Kosherized Fight Tests (FAQ 4.1). Always-on permission.
        /// </summary>
        public const string UseCarriedGearInKosherized = "useCarriedGearInKosherized";

        /// <summary>
        /// Holdout / Vector: this Gear's Fight Skill may be used in Kosherized Fights.
        /// Always-on permission (printed "May be used").
        /// </summary>
        public const string UseInKosherized = "useInKosherized";

        /// <summary>
        /// Two-Fry Dead-Eye: when this crew carries Subject keyword (Sniper Rifle) on Jobs,
        /// reduce Misbehave draw by Amount (default 1), down to a minimum of 1.
        /// FAQ 4.1 p.7: Job-only.
        /// </summary>
        public const string MisbehaveDrawReduce = "misbehaveDrawReduce";

        /// <summary>Big Damn Heroes: take $N when you Proceed while Misbehaving.</summary>
        public const string MisbehaveProceedCash = "misbehaveProceedCash";

        /// <summary>Wash Hard Burn: +N to Full Burn range.</summary>
        public const string FullBurnRangeBonus = "fullBurnRangeBonus";

        /// <summary>Max Gear this crew/Leader may carry (default 1). Amount = limit.</summary>
        public const string GearCarryLimit = "gearCarryLimit";

        /// <summary>Gear does not count toward the carrier's Gear Limit.</summary>
        public const string ExemptFromGearLimit = "exemptFromGearLimit";

        /// <summary>
        /// May re-roll a skill test of the printed skill (Kaylee Tech / Zoe Fight / Inara Negotiate).
        /// Optional — suspends PendingChoiceKinds.SkillReroll.
        /// </summary>
        public const string SkillReroll = "skillReroll";

        /// <summary>
        /// Cortland: may pay Bribes before any Negotiate Test (not Showdowns).
        /// Optional — enables Bribes on Talk tests and always suspends BribeAmount.
        /// </summary>
        public const string BribesOnAnyNegotiate = "bribesOnAnyNegotiate";

        /// <summary>
        /// Barkeep: Shore Leave at Supply Planets is free (printed; no “may” — always-on cost).
        /// </summary>
        public const string FreeShoreLeaveAtSupply = "freeShoreLeaveAtSupply";

        /// <summary>
        /// Nandi Heart of Gold: Hire Crew at no cost (permission — always-on Buy cost when present).
        /// </summary>
        public const string FreeHireCrew = "freeHireCrew";

        /// <summary>
        /// Emma / Helen / Lucy: use a Crew Action to clear Disgruntled from one other crew.
        /// Optional — target pick always suspends when unset.
        /// </summary>
        public const string MoraleBooster = "moraleBooster";

        /// <summary>
        /// Love Bot: use a Crew Action to clear Disgruntled from any one crew (carried gear).
        /// Optional — target pick always suspends when unset.
        /// </summary>
        public const string ClearDisgruntledAction = "clearDisgruntledAction";

        /// <summary>
        /// Board Game Collection: Buy Action Shore Leave in any Sector (permission — planet not required).
        /// </summary>
        public const string ShoreLeaveAnySector = "shoreLeaveAnySector";

        /// <summary>
        /// Extra Ammo Clips / Yolonda's Pistol: discard carried gear to re-roll a Fight test.
        /// Optional — always suspends after the Fight roll when carried.
        /// </summary>
        public const string DiscardToReroll = "discardToReroll";

        /// <summary>
        /// The Guardian: may re-roll your own SHOWDOWN die.
        /// Optional — always suspends after the Showdown roll.
        /// </summary>
        public const string ShowdownReroll = "showdownReroll";

        /// <summary>
        /// Chari: in a SHOWDOWN, may force a Rival to re-roll.
        /// Optional — always suspends after the Showdown roll.
        /// </summary>
        public const string ShowdownForceRivalReroll = "showdownForceRivalReroll";

        /// <summary>
        /// Fully Equipped Med Bay: may re-roll Medic Checks.
        /// Optional — always suspends after the first Medic die.
        /// </summary>
        public const string MedicCheckReroll = "medicCheckReroll";

        /// <summary>
        /// Mandatory re-roll of faces showing 1 (Wash's Dinosaurs / Jayne's Hat / Bow / Guns / Carbine).
        /// No printed “may” — auto-reroll ones. Location = Flying | Misbehaving when scoped;
        /// Subject = Companion when carrier profession required.
        /// </summary>
        public const string RerollOnes = "rerollOnes";

        /// <summary>
        /// Dalin: once per Work Action, pay $Amount to discard and re-draw a Misbehave card.
        /// Optional — always suspends when legal.
        /// </summary>
        public const string MisbehaveDiscardRedraw = "misbehaveDiscardRedraw";

        /// <summary>
        /// Roberta: may discard this crew instead of losing Solid Rep.
        /// Optional — always suspends when Solid would be lost.
        /// </summary>
        public const string DiscardInsteadOfLoseSolid = "discardInsteadOfLoseSolid";

        /// <summary>
        /// Labor Contract: Hire 1 Crew from the named Supply discard pile for free (any sector).
        /// Location = planet name. Permission — Buy path when present.
        /// </summary>
        public const string HireFromSupplyDiscard = "hireFromSupplyDiscard";

        /// <summary>
        /// The Salesman: Buy Action — discard self to buy Upgrade/Drive from any discard at half price.
        /// Optional — Buy path when chosen.
        /// </summary>
        public const string DiscardBuyUpgradeHalf = "discardBuyUpgradeHalf";

        /// <summary>
        /// Corbin: Buy Drive Cores and Ship Upgrades at half price (permission).
        /// </summary>
        public const string HalfPriceDriveAndUpgrade = "halfPriceDriveAndUpgrade";

        /// <summary>
        /// Marco: Buy Explosives/Firearm Gear at half price (permission).
        /// </summary>
        public const string HalfPriceExplosiveFirearmGear = "halfPriceExplosiveFirearmGear";

        /// <summary>
        /// A Very Fine Hat: when Dealing, Consider up to Amount jobs (permission; Amount default 4).
        /// </summary>
        public const string ConsiderJobsUpTo = "considerJobsUpTo";

        /// <summary>
        /// Cortex Uplink: Deal from any location — Consider top face-down of any Contact.
        /// </summary>
        public const string ConsiderTopAnyContact = "considerTopAnyContact";

        /// <summary>
        /// Meadows: may Kill Meadows instead of a crew being Killed / Apprehended / Alliance-seized.
        /// </summary>
        public const string RedirectKillApprehendSeize = "redirectKillApprehendSeize";

        /// <summary>
        /// Carried gear: this crew ignores Alliance Wanted Crew Rolls (Bonnet / Ident Card).
        /// Optional (<c>mandatory: false</c>) = printed "may" (Scan-Proof Shades) — PendingChoice.
        /// </summary>
        public const string IgnoreWantedCrewRoll = "ignoreWantedCrewRoll";

        /// <summary>
        /// Ship upgrade: up to <see cref="AbilityDefinition.Amount"/> crew aboard may ignore
        /// Alliance Wanted Crew Rolls (Cryo / EVA = 1, Stash = 2). Optional — pick via PendingChoice.
        /// </summary>
        public const string IgnoreWantedCrewRollSlots = "ignoreWantedCrewRollSlots";

        /// <summary>
        /// Sheydra / Stitch: once per job, may treat Skill as Subject skill (Fight↔Talk).
        /// Job-only. FAQ 4.1 p.9: Stitch never both Bribes and switch; not Boarding.
        /// </summary>
        public const string OncePerJobSkillSwitch = "oncePerJobSkillSwitch";

        /// <summary>
        /// Fess: Deal with named Contact (Subject) from any location; normal consider/accept.
        /// </summary>
        public const string DealWithNamedContact = "dealWithNamedContact";

        /// <summary>
        /// Holder: when Make-Work, may also take a Fugitive Token.
        /// </summary>
        public const string MakeWorkTakeFugitive = "makeWorkTakeFugitive";

        /// <summary>
        /// Wright: when delivering Fugitives, may take Amount extra $ per Fugitive (Immoral).
        /// </summary>
        public const string FugitiveDeliverBonus = "fugitiveDeliverBonus";

        /// <summary>
        /// Early's Datascope: as a Work Action, reveal top Amount Supply at current planet → discard.
        /// </summary>
        public const string WorkRevealDiscardSupply = "workRevealDiscardSupply";

        /// <summary>
        /// Universal Encyclopedia: Deal from any location — look at top Amount Misbehave; reorder.
        /// </summary>
        public const string DealReorderMisbehave = "dealReorderMisbehave";

        /// <summary>
        /// Kaylee's Fluffy Pink Dress: Buy up to Amount Supply cards (default Buy max is 2).
        /// </summary>
        public const string BuySupplyCardsUpTo = "buySupplyCardsUpTo";

        /// <summary>
        /// Bree: may sell Parts to any Solid Contact for $Amount each (default 300).
        /// Optional — suspends DealSellParts when Parts remain and SellParts is unset.
        /// </summary>
        public const string SellPartsToSolidContact = "sellPartsToSolidContact";

        /// <summary>
        /// Dobson Mole: in Alliance Space, may move Alliance Cruiser to your Sector as a Fly Action.
        /// </summary>
        public const string MoveCruiserAsFly = "moveCruiserAsFly";

        /// <summary>
        /// Emissions Recycler: after two Big Black Nav cards in a row while Full Burning,
        /// may take 1 Fuel (once per Fly Action).
        /// </summary>
        public const string TakeFuelOnDoubleBigBlack = "takeFuelOnDoubleBigBlack";

        /// <summary>
        /// Full Mess Deck: during a Fly Action, may discard Cargo or Contraband to clear all Disgruntled.
        /// </summary>
        public const string DiscardGoodsClearDisgruntled = "discardGoodsClearDisgruntled";

        /// <summary>
        /// Long-Range Scanner Array: during a Fly Action, may resolve Alert Tokens in adjacent Sectors.
        /// </summary>
        public const string ResolveAdjacentAlertTokens = "resolveAdjacentAlertTokens";

        /// <summary>
        /// Cargo Hold: +Amount general Cargo Hold areas (Exterior Cargo Pods).
        /// </summary>
        public const string ExtraCargoHold = "extraCargoHold";

        /// <summary>
        /// Stash: +Amount Stash areas (Concealed Smuggling Compartments).
        /// </summary>
        public const string ExtraStashHold = "extraStashHold";

        /// <summary>
        /// Expanded Crew Quarters / Caravan Pods: +Amount to Ship's Max Crew.
        /// </summary>
        public const string MaxCrewBonus = "maxCrewBonus";

        /// <summary>
        /// Caravan Pods: Amount Cargo Hold spaces that may only hold Passengers or Fugitives.
        /// Esmeralda Coachworks rules.
        /// </summary>
        public const string PassengerFugitiveHold = "passengerFugitiveHold";

        /// <summary>
        /// Compression Coils: Mosey up to Amount sectors (absolute range, not addend).
        /// </summary>
        public const string MoseyRange = "moseyRange";

        /// <summary>
        /// Full Tune-Up / Compression Coils: Ignore all Breakdowns (Nav type Breakdown).
        /// </summary>
        public const string IgnoreBreakdowns = "ignoreBreakdowns";

        /// <summary>
        /// Sky Hook: after completing a Crime Job, Load Amount Contraband (requires Pilot).
        /// </summary>
        public const string AfterCrimeLoadContraband = "afterCrimeLoadContraband";

        /// <summary>
        /// Onboard Chop Shop: after any Salvage Op, take $Amount and Load 1 Contraband.
        /// </summary>
        public const string AfterSalvageCashAndContraband = "afterSalvageCashAndContraband";

        /// <summary>
        /// Hydraulic Docking Clamps: Crime Jobs also count as Salvage Ops.
        /// </summary>
        public const string CrimeCountsAsSalvage = "crimeCountsAsSalvage";
    }
}
