using System;
using System.Collections.Generic;

namespace Firefly.Core.State
{
    /// <summary>
    /// Shared player-decision wait state on <see cref="GameState"/>.
    /// At most one pending at a time (v1). Actions may suspend mid-resolve by
    /// setting this; play resumes via <see cref="GameState.TrySubmitChoice"/>.
    /// Consumers migrate later — auto-resolve paths stay until each site is wired.
    /// </summary>
    public sealed class PendingChoice
    {
        public string PlayerId { get; }
        /// <summary>
        /// Stable kind id for the waiting decision (see <see cref="PendingChoiceKinds"/>).
        /// </summary>
        public string Kind { get; }
        /// <summary>Optional opaque resume token (card id, job id, sector, etc.).</summary>
        public string? ContextId { get; }
        /// <summary>Legal option ids when the prompt is discrete; null means unconstrained.</summary>
        public IReadOnlyList<string>? Options { get; }
        /// <summary>Optional prompt for tests / future UI.</summary>
        public string? Prompt { get; }

        public PendingChoice(
            string playerId,
            string kind,
            string? contextId = null,
            IReadOnlyList<string>? options = null,
            string? prompt = null)
        {
            if (string.IsNullOrWhiteSpace(playerId))
                throw new ArgumentException("Player id is required.", nameof(playerId));
            if (string.IsNullOrWhiteSpace(kind))
                throw new ArgumentException("Kind is required.", nameof(kind));
            PlayerId = playerId;
            Kind = kind;
            ContextId = contextId;
            Options = options;
            Prompt = prompt;
        }
    }

    /// <summary>
    /// Answer payload for <see cref="GameState.TrySubmitChoice"/>.
    /// Fields are optional; each consumer kind reads what it needs.
    /// </summary>
    public sealed class ChoiceSubmission
    {
        /// <summary>Selected discrete option id when <see cref="PendingChoice.Options"/> is set.</summary>
        public string? SelectedOptionId { get; set; }
        /// <summary>Free-form single value (sector id, crew id, etc.).</summary>
        public string? Value { get; set; }
        /// <summary>Multi-value payload (victim crew ids, goods mix, etc.).</summary>
        public IList<string>? Values { get; set; }
        /// <summary>Numeric amount (bribe dollars, pay cost, fuel count, etc.).</summary>
        public int? Amount { get; set; }
        /// <summary>Binary accept/decline (pay vs Full Stop, Medic Foam, etc.).</summary>
        public bool? Accepted { get; set; }
    }

    /// <summary>
    /// Reserved kind ids. Wired: <see cref="NavPayOrDecline"/>, <see cref="KillVictim"/>,
    /// <see cref="BribeAmount"/>, <see cref="MedFoamDiscard"/>, <see cref="MisbehaveOption"/>,
    /// <see cref="HavenSector"/>, <see cref="RivalPlayer"/>, <see cref="SectorDestination"/>,
    /// <see cref="SkillReroll"/>, <see cref="DiscardToReroll"/>, <see cref="MoraleBoosterTarget"/>,
    /// <see cref="ShowdownReroll"/>, <see cref="HavenFuelAmount"/>, <see cref="MedicReroll"/>,
    /// <see cref="DiscardOrLoseSolid"/>, <see cref="MisbehaveDiscardRedraw"/>,
    /// <see cref="AlertAllianceShip"/>, <see cref="AlertReaverCutter"/>, <see cref="GoodsMix"/>,
    /// <see cref="MisbehaveWarrantOrWanted"/>, <see cref="BoardingSkill"/>, <see cref="ShowdownSkill"/>,
    /// <see cref="PiracyStealJobs"/>, <see cref="PiracyDiscardJobs"/>.
    /// </summary>
    public static class PendingChoiceKinds
    {
        public const string NavPayOrDecline = "nav-pay-or-decline";
        public const string KillVictim = "kill-victim";
        /// <summary>Marked Negotiate Bribes: choose $0 / $100 / … before the roll (GF9 p.6).</summary>
        public const string BribeAmount = "bribe-amount";
        /// <summary>Optional Med Foam discard to succeed a Medic Check (Supplies.tsv / Gear).</summary>
        public const string MedFoamDiscard = "med-foam-discard";
        /// <summary>
        /// Misbehave card option and/or FIRST–NEXT step (GF9 p.14; C&amp;P 2-step cards).
        /// Option ids are <c>0</c>/<c>1</c>/… or <c>step:N</c>.
        /// </summary>
        public const string MisbehaveOption = "misbehave-option";
        /// <summary>
        /// Story / Blue Sun Choosing Havens: pick an eligible Haven sector (Blue Sun p.14;
        /// Any Port setup). <see cref="ChoiceSubmission.Value"/> = sector id.
        /// </summary>
        public const string HavenSector = "haven-sector";
        /// <summary>
        /// Wanted Men Nabbed!: choose among Crew tied for highest hiring cost.
        /// Options = crew ids. <see cref="ChoiceSubmission.SelectedOptionId"/> or Value.
        /// </summary>
        public const string NabbedCrew = "nabbed-crew";
        /// <summary>
        /// Any Rival piracy: choose a same-sector rival ship (PBH pp.3–5).
        /// <see cref="ChoiceSubmission.Value"/> or <see cref="ChoiceSubmission.SelectedOptionId"/> = rival player id.
        /// </summary>
        public const string RivalPlayer = "rival-player";
        /// <summary>
        /// PBH Boarding Test: attacker chooses Tech or Negotiate (PBH p.3 / Director's Cut p.30).
        /// Options: <see cref="SkillChoiceOptions.Tech"/>, <see cref="SkillChoiceOptions.Talk"/>.
        /// </summary>
        public const string BoardingSkill = "boarding-skill";
        /// <summary>
        /// PBH Showdown: attacker chooses a Skill, then the defender chooses
        /// (PBH p.3 / Director's Cut p.30). Options: Fight / Tech / Talk.
        /// ContextId <see cref="ShowdownSkillContexts"/>.
        /// </summary>
        public const string ShowdownSkill = "showdown-skill";
        /// <summary>
        /// PBH p.3 / Director's Cut p.30: may allocate Gear before the Showdown roll.
        /// Options = <c>gear:{id}</c> and <c>crew:{id}</c> for the deciding player.
        /// <see cref="ChoiceSubmission.Values"/> = <c>gearId:crewId</c> (empty crew = Onboard).
        /// Decline via Accepted=false or SelectedOptionId <c>decline</c>.
        /// ContextId <see cref="ShowdownSkillContexts"/>.
        /// </summary>
        public const string ShowdownGear = "showdown-gear";
        /// <summary>
        /// Piracy Job that steals Inactive Jobs: attacker picks which rival hand Jobs to take
        /// (up to the printed max). Options = rival Inactive Job ids. Empty submit = steal none.
        /// </summary>
        public const string PiracyStealJobs = "piracy-steal-jobs";
        /// <summary>
        /// After stealing Jobs, discard down to 3 Inactive Jobs (PBH p.7 / Director's Cut p.32).
        /// Options = current hand Job ids. <see cref="ChoiceSubmission.Values"/> = ids to discard.
        /// </summary>
        public const string PiracyDiscardJobs = "piracy-discard-jobs";
        /// <summary>
        /// Cruiser / Reaver / Corvette / ship-nudge / Safe Harbor destination.
        /// PTR or drawer per card text. <see cref="ChoiceSubmission.Value"/> = sector id;
        /// ship nudge uses <see cref="ChoiceSubmission.Values"/> = via, destination.
        /// ContextId discriminates the resume site (see <see cref="SectorDestinationContexts"/>).
        /// </summary>
        public const string SectorDestination = "sector-destination";
        /// <summary>
        /// Crew/gear <c>skillReroll</c> may: keep the first roll or re-roll once
        /// (Kaylee Tech / Zoe Fight / Inara Negotiate). FAQ 4.1 p.8 — always suspend.
        /// Options: <see cref="SkillRerollOptions"/>.
        /// </summary>
        public const string SkillReroll = "skill-reroll";
        /// <summary>
        /// Discard carried gear to re-roll a Fight test (Extra Ammo Clips / Yolonda's Pistol).
        /// Options: <see cref="DiscardToRerollOptions"/>. ContextId = gear id.
        /// </summary>
        public const string DiscardToReroll = "discard-to-reroll";
        /// <summary>
        /// Morale Booster / Love Bot: pick which Disgruntled crew to clear.
        /// Options = legal crew ids. <see cref="ChoiceSubmission.SelectedOptionId"/> or Value.
        /// </summary>
        public const string MoraleBoosterTarget = "morale-booster-target";
        /// <summary>
        /// Showdown may re-roll (Guardian own die / Chari force rival).
        /// Options: <see cref="SkillRerollOptions"/>. ContextId discriminates side
        /// (see <see cref="ShowdownRerollContexts"/>).
        /// </summary>
        public const string ShowdownReroll = "showdown-reroll";
        /// <summary>
        /// Any Port Friends in Low Places: choose how many free Fuel to Load (0–4) at own Haven.
        /// <see cref="ChoiceSubmission.Amount"/> = fuel count.
        /// </summary>
        public const string HavenFuelAmount = "haven-fuel-amount";
        /// <summary>
        /// Fully Equipped Med Bay: keep or re-roll a Medic Check die.
        /// Options: <see cref="SkillRerollOptions"/>. ContextId = kill count (or victim id).
        /// </summary>
        public const string MedicReroll = "medic-reroll";
        /// <summary>
        /// Meadows: Kill Meadows instead of the threatened crew (Kill / Apprehend / Seize).
        /// Options: <see cref="MeadowsRedirectOptions"/>.
        /// </summary>
        public const string MeadowsRedirect = "meadows-redirect";
        /// <summary>
        /// Ship-upgrade ignore Wanted Crew Roll slots: pick up to N Wanted crew to protect
        /// (Cryo / EVA / Stash). <see cref="ChoiceSubmission.Values"/> = crew ids (empty = none).
        /// ContextId = slot count.
        /// </summary>
        public const string WantedRollIgnoreCrew = "wanted-roll-ignore-crew";
        /// <summary>
        /// Optional carried ignore Wanted Crew Roll gear (Scan-Proof Shades "may").
        /// Options: <see cref="WantedRollIgnoreGearOptions"/>.
        /// </summary>
        public const string WantedRollIgnoreGear = "wanted-roll-ignore-gear";
        /// <summary>
        /// Sheydra / Stitch: switch skill for this test (once per job).
        /// Options: <see cref="SkillSwitchOptions"/>.
        /// </summary>
        public const string SkillSwitch = "skill-switch";
        /// <summary>
        /// Holder Make-Work: also take a Fugitive Token.
        /// Options: <see cref="HolderFugitiveOptions"/>.
        /// </summary>
        public const string MakeWorkFugitive = "make-work-fugitive";
        /// <summary>
        /// Wright: take Immoral +$100 per Fugitive on deliver.
        /// Options: <see cref="WrightBonusOptions"/>.
        /// </summary>
        public const string FugitiveDeliverBonus = "fugitive-deliver-bonus";
        /// <summary>
        /// Universal Encyclopedia: reorder top Misbehave ids in <see cref="ChoiceSubmission.Values"/>.
        /// </summary>
        public const string MisbehaveReorder = "misbehave-reorder";
        /// <summary>
        /// Roberta: discard Roberta or lose Solid Rep.
        /// Options: <see cref="DiscardOrLoseSolidOptions"/>. ContextId = contact id.
        /// </summary>
        public const string DiscardOrLoseSolid = "discard-or-lose-solid";
        /// <summary>
        /// Dalin: pay to discard/redraw Misbehave, or decline.
        /// Options: <see cref="DalinRedrawOptions"/>.
        /// </summary>
        public const string MisbehaveDiscardRedraw = "misbehave-discard-redraw";
        /// <summary>
        /// Bree: sell Parts to a Solid Contact during Deal ($Amount each).
        /// <see cref="ChoiceSubmission.Amount"/> = Parts to sell (0 = decline).
        /// ContextId = Contact name.
        /// </summary>
        public const string DealSellParts = "deal-sell-parts";
        /// <summary>
        /// Emissions Recycler: after two Big Black Nav cards in a row while Full Burning,
        /// may take 1 Fuel (once per Fly Action). Options: <see cref="EmissionsFuelOptions"/>.
        /// </summary>
        public const string EmissionsFuel = "emissions-fuel";
        /// <summary>
        /// Alliance Alert Token success (Kalidasa / Blue Sun): PTR chooses Cruiser or Corvette
        /// in Alliance Space when both are in play. Options: <see cref="AlertAllianceShipOptions"/>.
        /// </summary>
        public const string AlertAllianceShip = "alert-alliance-ship";
        /// <summary>
        /// Reaver Alert Token success: PTR chooses which Reaver Cutter to move when more than
        /// one is on the board. Options = cutter indices as strings.
        /// </summary>
        public const string AlertReaverCutter = "alert-reaver-cutter";
        /// <summary>
        /// Nav Load N Goods / Seize N Goods / Lose|Discard N Goods / Customs stash keep mix.
        /// <see cref="ChoiceSubmission.Values"/> = fuel, parts, cargo, contraband counts
        /// (or contraband, fugitives for stash keep). ContextId discriminates the site.
        /// </summary>
        public const string GoodsMix = "goods-mix";
        /// <summary>
        /// Nav "Discard 1 Ship Upgrade, if able": pick which installed upgrade to discard.
        /// Options = installed ship-upgrade ids. <see cref="ChoiceSubmission.SelectedOptionId"/>.
        /// </summary>
        public const string DiscardShipUpgrade = "discard-ship-upgrade";
        /// <summary>
        /// Regulated Salvage: with FAKE ID, may Load 3 Cargo (no Warrant) or take Otherwise
        /// (Load 3 Contraband, Warrant Issued). Options: <see cref="NavFakeIdSalvageOptions"/>.
        /// </summary>
        public const string NavFakeIdSalvage = "nav-fake-id-salvage";
        /// <summary>
        /// Misbehave optional exclusive discard: up to N Warrants <em>or</em> up to N Wanted Tokens
        /// (Dead to Rights), or warrants-only optional discard (Improbably Complex).
        /// Options: <see cref="MisbehaveWarrantOrWantedOptions"/> (wanted-tokens omitted when warrants-only).
        /// <see cref="ChoiceSubmission.Amount"/> = warrant count; Values = Wanted crew ids.
        /// ContextId = max count (e.g. "2").
        /// </summary>
        public const string MisbehaveWarrantOrWanted = "misbehave-warrant-or-wanted";
        /// <summary>
        /// Food Riots Requires: Discard 1 Cargo or Contraband when both are available.
        /// Options: <see cref="MisbehaveDiscardCargoOrContrabandOptions"/>.
        /// </summary>
        public const string MisbehaveDiscardCargoOrContraband = "misbehave-discard-cargo-or-contraband";
        /// <summary>
        /// Old Vendetta / Hotel: Choose 1 Crew for the Skill Test.
        /// Options = eligible crew ids; submission <see cref="ChoiceSubmission.SelectedOptionId"/>.
        /// </summary>
        public const string MisbehaveChooseCrew = "misbehave-choose-crew";
        /// <summary>
        /// River Gifted band 6: pick Fight / Tech / Negotiate for "3 of any chosen Skill"
        /// (plus Simon giftedRollBonus). Options: <see cref="GiftedSkillOptions"/>.
        /// </summary>
        public const string GiftedSkill = "gifted-skill";
        /// <summary>
        /// Director's Cut C&amp;P p.49 Splitting Up: divide available Crew into two teams.
        /// <see cref="ChoiceSubmission.Values"/> = Team A (Fork) or non-Leader team (Tails);
        /// remaining available Crew form the other team. ContextId = parent Misbehave id.
        /// </summary>
        public const string MisbehaveSplitCrew = "misbehave-split-crew";
        /// <summary>
        /// King of All Londinium Goal 1 band: pay $N to Complete Goal, or Attempt Botched.
        /// Options: <see cref="GoalPayOrBotchOptions"/>. ContextId = dollars required.
        /// </summary>
        public const string GoalPayOrBotch = "goal-pay-or-botch";
        /// <summary>
        /// Mag-Grappler Launchers after Salvage Op Tech 8+: pick 1 Ship Upgrade from any
        /// discard pile. Options = upgrade card ids; <see cref="ChoiceSubmission.SelectedOptionId"/>.
        /// </summary>
        public const string MagGrapplerUpgrade = "mag-grappler-upgrade";
        /// <summary>
        /// Nav discard-pile grab (Cry Baby / Crew / Ship Upgrade). Options = legal card ids,
        /// plus <see cref="NavDiscardGrabOptions.Decline"/> when the printed text is "You may".
        /// <see cref="ChoiceSubmission.SelectedOptionId"/> = card id or decline.
        /// </summary>
        public const string NavDiscardGrab = "nav-discard-grab";
        /// <summary>
        /// Outbound Colonists: "You may sell up to 3 Parts". Options = decline plus sell counts.
        /// <see cref="ChoiceSubmission.SelectedOptionId"/> = <see cref="NavSellPartsOptions.Decline"/>
        /// or a count string.
        /// </summary>
        public const string NavSellParts = "nav-sell-parts";
        /// <summary>
        /// After a Nav Skill Test roll: show faces / total / printed band, then confirm the
        /// printed result (Keep Flying, Full Stop, Evade, Nested Skill Test, or a card action)
        /// before applying it. A single remaining outcome still requires Confirm.
        /// Options: <see cref="NavSkillResultOptions"/>.
        /// GF9 p.6 / Director's Cut p.14: "Compare your total to the results of the Skill Test."
        /// </summary>
        public const string NavSkillResult = "nav-skill-result";
        /// <summary>
        /// Set Up Starting Jobs: keep 0–Max Hand of the dealt Jobs; discard the rest
        /// (Standard Game Set Up step 6; FAQ 4.1 p.4).
        /// <see cref="ChoiceSubmission.Values"/> = Job ids to keep (empty = discard all).
        /// </summary>
        public const string StartingJobDiscard = "starting-job-discard";
        /// <summary>
        /// Awful Lonely: "Before the Game begins, select one of the following Goals."
        /// Options are printed Goal numbers as strings.
        /// </summary>
        public const string SoloGoalPick = "solo-goal-pick";
        /// <summary>
        /// Awful Lonely Set Up: "you may also select up to 4 Crew cards from any deck
        /// - up to a total value of $1000." Printed "may" — Decline is legal.
        /// <see cref="ChoiceSubmission.Values"/> = Crew card ids. Decline via Accepted=false
        /// or SelectedOptionId <c>decline</c>.
        /// </summary>
        public const string BonusStartingCrew = "bonus-starting-crew";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.NavSkillResult"/>.</summary>
    public static class NavSkillResultOptions
    {
        public const string Confirm = "confirm";
        public const string KeepFlying = "keep-flying";
        public const string FullStop = "full-stop";
        public const string Evade = "evade";
        public const string NestedSkillTest = "nested-skill-test";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.NavDiscardGrab"/>.</summary>
    public static class NavDiscardGrabOptions
    {
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.NavSellParts"/>.</summary>
    public static class NavSellPartsOptions
    {
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.GoalPayOrBotch"/>.</summary>
    public static class GoalPayOrBotchOptions
    {
        public const string PayComplete = "pay-complete";
        public const string Botch = "botch";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.MisbehaveWarrantOrWanted"/>.</summary>
    public static class MisbehaveWarrantOrWantedOptions
    {
        /// <summary>Decline discard — Proceed with zero discards.</summary>
        public const string None = "none";
        /// <summary>Discard up to N ship Warrants (<see cref="ChoiceSubmission.Amount"/>).</summary>
        public const string Warrants = "warrants";
        /// <summary>Clear Wanted on chosen crew (<see cref="ChoiceSubmission.Values"/> = crew ids).</summary>
        public const string WantedTokens = "wanted-tokens";
    }

    /// <summary>
    /// Discrete option ids for <see cref="PendingChoiceKinds.MisbehaveDiscardCargoOrContraband"/>.
    /// </summary>
    public static class MisbehaveDiscardCargoOrContrabandOptions
    {
        public const string Cargo = "cargo";
        public const string Contraband = "contraband";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.NavFakeIdSalvage"/>.</summary>
    public static class NavFakeIdSalvageOptions
    {
        /// <summary>Use FAKE ID: Load 3 Cargo and Full Stop (no Warrant).</summary>
        public const string UseFakeId = "use-fake-id";
        /// <summary>Otherwise: Load 3 Contraband, Warrant Issued, Full Stop.</summary>
        public const string Otherwise = "otherwise";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.AlertAllianceShip"/>.</summary>
    public static class AlertAllianceShipOptions
    {
        public const string AllianceCruiser = "alliance-cruiser";
        public const string OperativeCorvette = "operative-corvette";
    }

    /// <summary>ContextId prefixes / ids for <see cref="PendingChoiceKinds.GoodsMix"/>.</summary>
    public static class GoodsMixContexts
    {
        public const string LoadPrefix = "load:";
        public const string SeizePrefix = "seize:";
        public const string LosePrefix = "lose:";
        public const string StashKeepPrefix = "stash-keep:";
        /// <summary>
        /// Rogue Trader / Freighter Convoy buy-on-the-go.
        /// Values = fuel, parts, cargo, contraband counts. Decline via Accepted=false
        /// or SelectedOptionId <c>decline</c>.
        /// </summary>
        public const string OpportunityBuyPrefix = "opportunity-buy:";
        /// <summary>
        /// PBH piracy: defender rearranges Hold/Stash before the Showdown is rolled
        /// (Director's Cut p.32). Values = fuel, parts, cargo, contraband, passengers, fugitives
        /// placed in Stash. Decline keeps the current max-protect packing.
        /// </summary>
        public const string PiracyStashPrefix = "piracy-stash:";
        /// <summary>
        /// PBH piracy: after winning the Showdown, attacker may jettison Goods / kick people
        /// before stealing (Director's Cut p.32). Values = fuel, parts, cargo, contraband,
        /// passengers, fugitives to remove. Decline = jettison none.
        /// </summary>
        public const string PiracyJettisonPrefix = "piracy-jettison:";
        /// <summary>
        /// PBH piracy: attacker chooses which unprotected Goods to steal.
        /// Values = fuel, parts, cargo, contraband. Decline = steal none.
        /// </summary>
        public const string PiracyStealPrefix = "piracy-steal:";

        public static string Load(int count) => LoadPrefix + count;
        public static string Seize(int count) => SeizePrefix + count;
        public static string Lose(int count) => LosePrefix + count;
        public static string StashKeep(int keepTotal) => StashKeepPrefix + keepTotal;
        public static string OpportunityBuy(bool sellsContraband) =>
            OpportunityBuyPrefix + (sellsContraband ? "contraband" : "cargo");
        public static string PiracyStash(string jobId) => PiracyStashPrefix + jobId;
        public static string PiracyJettison(string jobId) => PiracyJettisonPrefix + jobId;
        public static string PiracySteal(string jobId) => PiracyStealPrefix + jobId;

        public static bool IsPiracyStash(string? contextId) =>
            !string.IsNullOrWhiteSpace(contextId)
            && contextId.StartsWith(PiracyStashPrefix, StringComparison.Ordinal);
        public static bool IsPiracyJettison(string? contextId) =>
            !string.IsNullOrWhiteSpace(contextId)
            && contextId.StartsWith(PiracyJettisonPrefix, StringComparison.Ordinal);
        public static bool IsPiracySteal(string? contextId) =>
            !string.IsNullOrWhiteSpace(contextId)
            && contextId.StartsWith(PiracyStealPrefix, StringComparison.Ordinal);
        public static bool IsPiracyGoodsMix(string? contextId) =>
            IsPiracyStash(contextId) || IsPiracyJettison(contextId) || IsPiracySteal(contextId);

        public static bool TryParseLoad(string? contextId, out int count) =>
            TryParseCount(contextId, LoadPrefix, out count);

        public static bool TryParseSeize(string? contextId, out int count) =>
            TryParseCount(contextId, SeizePrefix, out count);

        public static bool TryParseLose(string? contextId, out int count) =>
            TryParseCount(contextId, LosePrefix, out count);

        public static bool TryParseStashKeep(string? contextId, out int keepTotal) =>
            TryParseCount(contextId, StashKeepPrefix, out keepTotal);

        public static bool TryParseOpportunityBuy(string? contextId, out bool sellsContraband)
        {
            sellsContraband = false;
            if (string.IsNullOrWhiteSpace(contextId)
                || !contextId.StartsWith(OpportunityBuyPrefix, StringComparison.Ordinal))
                return false;
            var tail = contextId.Substring(OpportunityBuyPrefix.Length);
            if (string.Equals(tail, "contraband", StringComparison.Ordinal))
            {
                sellsContraband = true;
                return true;
            }
            return string.Equals(tail, "cargo", StringComparison.Ordinal);
        }

        private static bool TryParseCount(string? contextId, string prefix, out int count)
        {
            count = 0;
            if (string.IsNullOrWhiteSpace(contextId)
                || !contextId.StartsWith(prefix, StringComparison.Ordinal))
                return false;
            return int.TryParse(contextId.Substring(prefix.Length), out count) && count >= 0;
        }
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.EmissionsFuel"/>.</summary>
    public static class EmissionsFuelOptions
    {
        public const string TakeFuel = "take-fuel";
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.MeadowsRedirect"/>.</summary>
    public static class MeadowsRedirectOptions
    {
        public const string KillMeadows = "kill-meadows";
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.WantedRollIgnoreGear"/>.</summary>
    public static class WantedRollIgnoreGearOptions
    {
        public const string Ignore = "ignore";
        public const string TakeRoll = "take-roll";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.SkillSwitch"/>.</summary>
    public static class SkillSwitchOptions
    {
        public const string Switch = "switch";
        public const string Keep = "keep";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.GiftedSkill"/>.</summary>
    public static class GiftedSkillOptions
    {
        public const string Fight = "fight";
        public const string Tech = "tech";
        public const string Negotiate = "negotiate";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.MakeWorkFugitive"/>.</summary>
    public static class HolderFugitiveOptions
    {
        public const string TakeFugitive = "take-fugitive";
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.FugitiveDeliverBonus"/>.</summary>
    public static class WrightBonusOptions
    {
        public const string TakeBonus = "take-bonus";
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.DiscardOrLoseSolid"/>.</summary>
    public static class DiscardOrLoseSolidOptions
    {
        public const string DiscardCrew = "discard-crew";
        public const string LoseSolid = "lose-solid";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.MisbehaveDiscardRedraw"/>.</summary>
    public static class DalinRedrawOptions
    {
        public const string PayRedraw = "pay-redraw";
        public const string Decline = "decline";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.DiscardToReroll"/>.</summary>
    public static class DiscardToRerollOptions
    {
        public const string Discard = "discard";
        public const string Decline = "decline";
    }

    /// <summary>Discrete Skill option ids for Boarding / Showdown PendingChoice.</summary>
    public static class SkillChoiceOptions
    {
        public const string Fight = "fight";
        public const string Tech = "tech";
        public const string Talk = "talk";

        public static bool TryParse(string? id, out Firefly.Core.Cards.Skill skill)
        {
            skill = Firefly.Core.Cards.Skill.Fight;
            if (string.Equals(id, Fight, StringComparison.OrdinalIgnoreCase))
            {
                skill = Firefly.Core.Cards.Skill.Fight;
                return true;
            }
            if (string.Equals(id, Tech, StringComparison.OrdinalIgnoreCase))
            {
                skill = Firefly.Core.Cards.Skill.Tech;
                return true;
            }
            if (string.Equals(id, Talk, StringComparison.OrdinalIgnoreCase)
                || string.Equals(id, "negotiate", StringComparison.OrdinalIgnoreCase))
            {
                skill = Firefly.Core.Cards.Skill.Talk;
                return true;
            }
            return false;
        }

        public static string FromSkill(Firefly.Core.Cards.Skill skill) =>
            skill == Firefly.Core.Cards.Skill.Tech ? Tech
            : skill == Firefly.Core.Cards.Skill.Talk ? Talk
            : Fight;
    }

    /// <summary>ContextId values for <see cref="PendingChoiceKinds.ShowdownSkill"/>.</summary>
    public static class ShowdownSkillContexts
    {
        public const string Attacker = "attacker";
        public const string Defender = "defender";
    }

    /// <summary>ContextId values for <see cref="PendingChoiceKinds.ShowdownReroll"/>.</summary>
    public static class ShowdownRerollContexts
    {
        public const string AttackerOwn = "attacker-own";
        public const string DefenderOwn = "defender-own";
        public const string AttackerForceRival = "attacker-force-rival";
        public const string DefenderForceRival = "defender-force-rival";
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.SkillReroll"/>.</summary>
    public static class SkillRerollOptions
    {
        public const string Keep = "keep";
        public const string Reroll = "reroll";
    }

    /// <summary>ContextId prefixes / ids for <see cref="PendingChoiceKinds.SectorDestination"/>.</summary>
    public static class SectorDestinationContexts
    {
        public const string CruiserPatrol = "cruiser-patrol";
        /// <summary>
        /// Wanted Men: "Players' starting locations may not be within Alliance Space."
        /// Map pick; <see cref="ChoiceSubmission.Value"/> = sector id.
        /// </summary>
        public const string WantedMenStart = "wanted-men-start";
        public const string AllianceEntanglements = "alliance-entanglements";
        public const string SafeHarborPrefix = "safe-harbor:";
        public const string ShipNudge = "ship-nudge";
        public const string ReaverCutter = "reaver-cutter";
        public const string OperativeCorvette = "operative-corvette";
        /// <summary>Cry Baby: deploying player chooses Cruiser destination (1 Sector Alliance).</summary>
        public const string CryBaby = "cry-baby";
        /// <summary>Hull-Mounted Flak Gun: deployer chooses Reaver Cutter destination (1 Sector Rim/Border).</summary>
        public const string FlakGun = "flak-gun";
        /// <summary>Alliance Alert Safe Harbor redirect (PTR) when Cruiser would land on a Haven.</summary>
        public const string AlertSafeHarborPrefix = "alert-safe-harbor:";
        /// <summary>Alliance Alert: Corvette drive-off Reaver destination.</summary>
        public const string AlertDriveOffReaver = "alert-drive-off-reaver";
        /// <summary>
        /// Full Burn hop: pick an adjacent Sector (GF9 / Director's Cut Fly Action).
        /// <see cref="ChoiceSubmission.Value"/> or SelectedOptionId = sector id.
        /// </summary>
        public const string FullBurnHop = "full-burn-hop";
        /// <summary>
        /// Nav / Reaver Contact Evade: pick an adjacent Sector
        /// (GF9: "Move your ship to an adjacent Sector. Do not draw an additional Nav Card.").
        /// <see cref="ChoiceSubmission.Value"/> or SelectedOptionId = sector id.
        /// </summary>
        public const string Evade = "evade";
        /// <summary>Electronic Defense Suite Contact Evade (same Options shape; distinct resume).</summary>
        public const string EvadeEds = "evade:eds";
        /// <summary>Goal Work Evade: <c>evade:goal-{n}</c> (unified with Nav Evade).</summary>
        public const string EvadeGoalPrefix = "evade:goal-";

        public static string EvadeGoal(int goalNumber) => EvadeGoalPrefix + goalNumber;

        public static bool IsEvade(string? contextId)
        {
            if (string.IsNullOrWhiteSpace(contextId))
                return false;
            if (string.Equals(contextId, Evade, StringComparison.Ordinal)
                || string.Equals(contextId, EvadeEds, StringComparison.Ordinal))
                return true;
            return contextId.StartsWith(EvadeGoalPrefix, StringComparison.Ordinal);
        }

        public static bool TryParseEvadeGoal(string? contextId, out int goalNumber)
        {
            goalNumber = 0;
            if (string.IsNullOrWhiteSpace(contextId)
                || !contextId.StartsWith(EvadeGoalPrefix, StringComparison.Ordinal))
                return false;
            return int.TryParse(
                contextId.Substring(EvadeGoalPrefix.Length),
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,
                out goalNumber);
        }

        public static string SafeHarbor(string intendedSectorId) =>
            SafeHarborPrefix + intendedSectorId;

        public static string AlertSafeHarbor(string intendedSectorId) =>
            AlertSafeHarborPrefix + intendedSectorId;

        public static bool TryParseAlertSafeHarbor(string? contextId, out string intendedSectorId)
        {
            intendedSectorId = "";
            if (string.IsNullOrWhiteSpace(contextId)
                || !contextId.StartsWith(AlertSafeHarborPrefix, StringComparison.Ordinal))
                return false;
            intendedSectorId = contextId.Substring(AlertSafeHarborPrefix.Length);
            return !string.IsNullOrWhiteSpace(intendedSectorId);
        }

        public static bool TryParseSafeHarbor(string? contextId, out string intendedSectorId)
        {
            intendedSectorId = "";
            if (string.IsNullOrWhiteSpace(contextId)
                || !contextId.StartsWith(SafeHarborPrefix, StringComparison.Ordinal))
                return false;
            intendedSectorId = contextId.Substring(SafeHarborPrefix.Length);
            return !string.IsNullOrWhiteSpace(intendedSectorId);
        }
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.MedFoamDiscard"/>.</summary>
    public static class MedFoamDiscardOptions
    {
        public const string Discard = "discard";
        public const string Decline = "decline";
    }
}
