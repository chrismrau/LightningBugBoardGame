using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.Movement;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    public sealed class NavResolution
    {
        public DrawnNav Drawn { get; }
        public NavOption Option { get; }
        public FlightOutcome Outcome { get; }
        public bool Stopped { get; }
        public SkillCheckResult? SkillCheck { get; }
        public ReaverContactResult? ReaverContact { get; }
        public CorvetteContactResult? CorvetteContact { get; }
        public bool ReaverCutterBlockedByCorvette { get; }
        public int CrewKilled { get; }
        public int WarrantsIssued { get; }
        public int FuelLost { get; }
        public int CashGained { get; }
        public int GoodsLoaded { get; }
        public int MoralDisgruntled { get; }
        public int DisgruntledCleared { get; }
        public int ContrabandSeized { get; }
        public int FugitivesSeized { get; }
        public int GoodsSeized { get; }

        public NavResolution(
            DrawnNav drawn,
            NavOption option,
            FlightOutcome outcome,
            bool stopped,
            SkillCheckResult? skillCheck = null,
            ReaverContactResult? reaverContact = null,
            CorvetteContactResult? corvetteContact = null,
            bool reaverCutterBlockedByCorvette = false,
            int crewKilled = 0,
            int warrantsIssued = 0,
            int fuelLost = 0,
            int cashGained = 0,
            int goodsLoaded = 0,
            int moralDisgruntled = 0,
            int disgruntledCleared = 0,
            int contrabandSeized = 0,
            int fugitivesSeized = 0,
            int goodsSeized = 0)
        {
            Drawn = drawn;
            Option = option;
            Outcome = outcome;
            Stopped = stopped;
            SkillCheck = skillCheck;
            ReaverContact = reaverContact;
            CorvetteContact = corvetteContact;
            ReaverCutterBlockedByCorvette = reaverCutterBlockedByCorvette;
            CrewKilled = crewKilled;
            WarrantsIssued = warrantsIssued;
            FuelLost = fuelLost;
            CashGained = cashGained;
            GoodsLoaded = goodsLoaded;
            MoralDisgruntled = moralDisgruntled;
            DisgruntledCleared = disgruntledCleared;
            ContrabandSeized = contrabandSeized;
            FugitivesSeized = fugitivesSeized;
            GoodsSeized = goodsSeized;
        }
    }

    /// <summary>
    /// Optional destinations when resolving Nav options that move tokens or Evade.
    /// </summary>
    public sealed class NavResolveChoice
    {
        public string? EvadeToSectorId { get; set; }
        public string? ReaverCutterToSectorId { get; set; }
        public int ReaverCutterIndex { get; set; }
        public string? OperativeCorvetteToSectorId { get; set; }
        /// <summary>
        /// When Corvette enters a Cutter's Sector, where that Cutter is driven off to (Reaver Starting Zone).
        /// </summary>
        public string? DriveOffReaverToSectorId { get; set; }
        public CorvetteContactChoice? CorvetteContact { get; set; }
        /// <summary>
        /// Destination for Cruiser Patrol / Alliance Entanglements / Safe Harbor redirect.
        /// Patrol: chosen by the player to the right. Entanglements: chosen by the drawer.
        /// Null → <see cref="PendingChoiceKinds.SectorDestination"/>.
        /// </summary>
        public string? AllianceCruiserToSectorId { get; set; }
        /// <summary>
        /// Crew discarded when an option Requires Discarding 1 Crew (not the Leader).
        /// </summary>
        public string? DiscardCrewId { get; set; }
        /// <summary>
        /// When a skill-check band or option Loads N Goods (Fuel/Parts/Cargo/Contraband), the chosen mix.
        /// Counts must sum to the printed Load N. Thin hook until the shared PendingChoice layer.
        /// </summary>
        public int LoadGoodsFuel { get; set; }
        public int LoadGoodsParts { get; set; }
        public int LoadGoodsCargo { get; set; }
        public int LoadGoodsContraband { get; set; }
        /// <summary>
        /// For "Load up to N …" / "Load Fuel, no limit": how many to take.
        /// Negative = fill to max that Fits (capped by printed up-to). Thin hook until PendingChoice.
        /// </summary>
        public int LoadAmount { get; set; } = -1;
        /// <summary>
        /// Customs-style: how many Contraband / Fugitives remain in Stash after seizure.
        /// When both types are present and exceed StashHold, counts must sum to min(total, StashHold).
        /// Negative = auto-pack (protect Contraband first). Thin hook until PendingChoice.
        /// </summary>
        public int KeepInStashContraband { get; set; } = -1;
        public int KeepInStashFugitives { get; set; } = -1;
        /// <summary>
        /// When a band seizes N Goods not in Stash, the chosen mix to remove.
        /// Counts must sum to the seized amount. Negative fields → auto order.
        /// Also used for Lose/Discard N Goods (any Goods, including Stash).
        /// </summary>
        public int SeizeGoodsFuel { get; set; } = -1;
        public int SeizeGoodsParts { get; set; } = -1;
        public int SeizeGoodsCargo { get; set; } = -1;
        public int SeizeGoodsContraband { get; set; } = -1;
        /// <summary>
        /// "Discard 1 Ship Upgrade, if able" — installed upgrade id to discard.
        /// Null when able and unset → PendingChoice; empty ship → skip (if able).
        /// </summary>
        public string? DiscardShipUpgradeId { get; set; }
        /// <summary>
        /// Mag-Grappler after Salvage Op Tech 8+: Ship Upgrade id to take from any discard.
        /// When unset and multiple upgrades are available, suspends
        /// <see cref="PendingChoiceKinds.MagGrapplerUpgrade"/>.
        /// </summary>
        public string? MagGrapplerUpgradeId { get; set; }
        /// <summary>
        /// Buy-on-the-go Opportunity purchases (Rogue Trader / Freighter Convoy).
        /// Negative = unset (interactive "You may" suspends with Decline). Zero after Decline = buy none.
        /// </summary>
        public int BuyFuel { get; set; } = -1;
        public int BuyParts { get; set; } = -1;
        public int BuyCargo { get; set; } = -1;
        public int BuyContraband { get; set; } = -1;
        /// <summary>
        /// Outbound Colonists: sell up to N Parts at the printed price.
        /// Negative = unset ("You may" suspends with Decline). Zero after Decline = sell none.
        /// </summary>
        public int SellParts { get; set; } = -1;
        /// <summary>
        /// Discard-pile grab: planet Supply discard (optional when "any") and card id to take.
        /// Null id suspends <see cref="PendingChoiceKinds.NavDiscardGrab"/> when legal cards exist.
        /// </summary>
        public string? TakeFromDiscardPlanet { get; set; }
        public string? TakeFromDiscardCardId { get; set; }
        /// <summary>Optional discard grab declined ("You may take…").</summary>
        public bool DeclineDiscardGrab { get; set; }
        /// <summary>
        /// Nav System on the Fritz: player-to-the-right 2-Sector path (via then destination).
        /// Origin is the Nav draw Sector. Null → <see cref="PendingChoiceKinds.SectorDestination"/>.
        /// </summary>
        public string? ShipNudgeViaSectorId { get; set; }
        public string? ShipNudgeToSectorId { get; set; }
        /// <summary>Kill / Medic hooks. Victim ids from PendingChoice resume or tests.</summary>
        public KillChoice? Kill { get; set; }
        /// <summary>Skill-test Bribes; null BribeDollars suspends when affordable.</summary>
        public SkillCheckChoice? SkillCheck { get; set; }
        /// <summary>
        /// River Gifted band 6: Fight / Tech / Talk. Null suspends
        /// <see cref="PendingChoiceKinds.GiftedSkill"/> when the Gifted die is 6.
        /// </summary>
        public Skill? GiftedSkill { get; set; }
        /// <summary>
        /// Harken Solid — Your Papers are in Order (may ignore Customs Inspection).
        /// Requires CountsAsSolidWith Harken (Privilege Suspension blocks).
        /// </summary>
        public bool IgnoreCustomsInspection { get; set; }
        /// <summary>
        /// Electronic Defense Suite: spend 1 Fuel to ignore the Reaver Cutter Nav Card and Evade.
        /// Supplies.tsv / ShipUpgrades.json. Requires EvadeToSectorId.
        /// </summary>
        public bool IgnoreReaverCutterWithEds { get; set; }
        /// <summary>
        /// Electronic Defense Suite: after a Reaver Cutter Nav moves the Cutter onto you, spend 1 Fuel
        /// to ignore the Contact Event and Evade (no Fight / Crew kills). Requires EvadeToSectorId.
        /// </summary>
        public bool UseEdsToIgnoreContact { get; set; }
        /// <summary>
        /// Printed pay-vs-decline (e.g. Spend 1 Part to Keep Flying. Otherwise, Full Stop):
        /// true = pay and Keep Flying; false = decline → Full Stop.
        /// Null when affordable suspends via <see cref="PendingChoiceKinds.NavPayOrDecline"/>.
        /// </summary>
        public bool? PayNavCost { get; set; }
        /// <summary>
        /// Emissions Recycler: after two Big Black in a row while Full Burning, true = take 1 Fuel,
        /// false = decline. Null → PendingChoice when the may applies.
        /// </summary>
        public bool? TakeEmissionsFuel { get; set; }
        /// <summary>
        /// Regulated Salvage: with FAKE ID, true = Load 3 Cargo (no Warrant); false = Otherwise
        /// (Load 3 Contraband, Warrant Issued). Null when Fake ID is present suspends via
        /// <see cref="PendingChoiceKinds.NavFakeIdSalvage"/>. Without Fake ID the resolver
        /// forces false (Otherwise) without suspending.
        /// </summary>
        public bool? UseFakeIdSalvage { get; set; }
        /// <summary>
        /// After a Nav Skill Test roll: true skips the result-confirm suspend (scripted tests).
        /// Null / false → live play suspends <see cref="PendingChoiceKinds.NavSkillResult"/>
        /// so the player sees faces / total / band and confirms before the outcome applies.
        /// </summary>
        public bool ConfirmSkillResult { get; set; }
    }

    /// <summary>Discrete option ids for <see cref="PendingChoiceKinds.NavPayOrDecline"/>.</summary>
    public static class NavPayOrDeclineOptions
    {
        public const string Pay = "pay";
        public const string Decline = "decline";
    }

    /// <summary>
    /// Resolves queued Full Burn Nav draws in order.
    /// Conditional options run a Fight/Tech/Talk test to pick Keep Flying vs Full Stop.
    /// Skill-check bands also apply printed side effects (Kill Crew, Lose/Discard Fuel,
    /// Warrant Issued, Load Goods, Take $ / Parts) for the rolled total.
    /// Option-level Moral / Warrant / Seize micro-effects (Disgruntle Moral Crew, free-text
    /// Warrant Issued, stash-aware Customs seizure) apply when printed outside skill bands.
    /// Option-level Salvage Loads (Cargo / Contraband / Parts / Goods / Fuel) pack via HoldSpace
    /// when printed outside skill bands; skill-band Loads stay band-only.
    /// Opportunity buy-on-the-go / sell Parts / discard-pile grabs apply from printed option
    /// (and skill-band discard grabs). Unset thin hooks suspend PendingChoice; "You may" always
    /// offers Decline.
    /// Option Requires / Spend costs (Parts, Fuel, Cargo, crew keywords, Solid, Moral Crew, …)
    /// are enforced before applying flight outcomes; unmet gates fail closed.
    /// Printed pay-vs-decline (Spend … to Keep Flying. Otherwise, Full Stop) suspends via
    /// <see cref="PendingChoiceKinds.NavPayOrDecline"/> when the cost is affordable unless
    /// <see cref="NavResolveChoice.PayNavCost"/> is already set; decline → Full Stop.
    /// Regulated Salvage FAKE ID vs Otherwise suspends via
    /// <see cref="PendingChoiceKinds.NavFakeIdSalvage"/> when Fake ID is present unless
    /// <see cref="NavResolveChoice.UseFakeIdSalvage"/> is set; without Fake ID → Otherwise.
    /// Skill-band Kill N suspends via <see cref="PendingChoiceKinds.KillVictim"/> when the
    /// player must pick victims unless <see cref="KillChoice.VictimCrewIds"/> is set.
    /// Nested Skill Tests (Kalidasa / Director's Cut): outer fail bands that are themselves
    /// Skill Tests (bracketed <c>[Fight …]</c>) roll the nested Fight and apply that band
    /// (Kill / Warrant / Evade / Full Stop / Discard Ship Upgrade / Lose|Discard Goods).
    /// Marked Negotiate Bribes suspend via <see cref="PendingChoiceKinds.BribeAmount"/>;
    /// optional Med Foam discard via <see cref="PendingChoiceKinds.MedFoamDiscard"/>.
    /// Cruiser / Reaver / Corvette / ship-nudge / Safe Harbor / Evade destinations suspend via
    /// <see cref="PendingChoiceKinds.SectorDestination"/> when the thin hook is unset.
    /// Named "Alliance Cruiser" Nav snaps the Cruiser onto the ship and queues Contact.
    /// Cruiser Patrol / Alliance Entanglements move the Cruiser per card text without that snap/Contact.
    /// Reaver Cutter cards move a Cutter; the named "Reaver Cutter" card applies Contact immediately.
    /// Operative's Corvette cards move the Corvette per card text; Contact if it ends on an Outlaw.
    /// Evade moves to an adjacent Sector and clears remaining Nav draws.
    /// Frozen skill / nested / kill resume lives on <see cref="NavResolveSession"/>.
    /// </summary>
    public sealed class NavResolver
    {
        public DrawnNav? FaceUp { get; private set; }

        /// <summary>
        /// Last skill-test roll for the current FaceUp Nav (or mid-resolve of that card).
        /// UI reads faces / total / band from this — do not re-roll for display.
        /// Stays through bribe / re-roll / result confirm / pending band outcomes for the same test;
        /// cleared once that result is confirmed and the Nav move has ended (Keep Flying → next
        /// hop, Full Stop / Evade / end Fly), and also on <see cref="DrawNext"/>.
        /// </summary>
        public SkillCheckResult? LastSkillCheck { get; private set; }

        /// <summary>Printed band text picked for <see cref="LastSkillCheck"/> (if any).</summary>
        public string? LastSkillBandText { get; private set; }

        /// <summary>
        /// Frozen skill / nested Skill Test / kill-resume snapshot for PendingChoice re-entry.
        /// </summary>
        private readonly NavResolveSession _session = new NavResolveSession();

        public bool HasPending(GameState game) => game.PendingNavDraws.Count > 0 || FaceUp != null;

        public DrawnNav DrawNext(GameState game)
        {
            if (FaceUp != null)
                return FaceUp;
            if (game.Decks == null)
                throw new System.InvalidOperationException("Nav decks have not been loaded.");
            if (game.PendingNavDraws.Count == 0)
                throw new System.InvalidOperationException("No pending Nav draws.");
            // FAQ 4.1 p.14: Alliance Contact is resolved before the Nav Card for that Sector.
            if (game.PendingEncounter.HasValue)
            {
                throw new System.InvalidOperationException(
                    "Resolve Contact before drawing a Nav Card.");
            }
            if (MustResolveAlertsBeforeNav(game))
            {
                throw new System.InvalidOperationException(
                    "Resolve Alert Tokens before drawing a Nav Card.");
            }

            var pending = game.PendingNavDraws[0];
            game.PendingNavDraws.RemoveAt(0);
            var card = game.Decks.For(pending.Region).Draw();
            ClearLastSkill();
            ClearSkillResultConfirm();
            _session.ClearGifted();
            FaceUp = new DrawnNav(card, pending.Region, pending.SectorId);
            return FaceUp;
        }

        private void RememberSkill(SkillCheckResult? check, string? bandText = null, bool setBand = false)
        {
            if (check == null)
                return;
            LastSkillCheck = check;
            if (setBand)
                LastSkillBandText = bandText;
        }

        private void ClearLastSkill()
        {
            LastSkillCheck = null;
            LastSkillBandText = null;
        }

        private void ClearSkillResultConfirm()
        {
            _session.SkillResultConfirmed = false;
            _session.PendingSkillResultOptionIndex = -1;
            _session.PendingSkillResultResolveChoice = null;
            _session.ConfirmedSkillResultOption = null;
        }

        private bool IsSkillResultConfirmed(NavResolveChoice? choice) =>
            _session.SkillResultConfirmed || choice?.ConfirmSkillResult == true;

        private void ApplyConfirmedSkillResultOutcome(ref FlightOutcome outcome)
        {
            var selected = _session.ConfirmedSkillResultOption;
            if (string.IsNullOrWhiteSpace(selected))
                return;
            if (string.Equals(selected, NavSkillResultOptions.KeepFlying, StringComparison.Ordinal))
                outcome = FlightOutcome.KeepFlying;
            else if (string.Equals(selected, NavSkillResultOptions.FullStop, StringComparison.Ordinal))
                outcome = FlightOutcome.FullStop;
            else if (string.Equals(selected, NavSkillResultOptions.Evade, StringComparison.Ordinal))
                outcome = FlightOutcome.Evade;
        }

        /// <summary>
        /// Suspend after a decided Nav Skill Test so the player sees faces / total / band
        /// and confirms the printed result before it applies.
        /// GF9 p.6 / Director's Cut p.14: "Compare your total to the results of the Skill Test."
        /// GF9 p.7: every Nav option results in Keep Flying, Full Stop, or Evade.
        /// </summary>
        private bool TrySuspendSkillResult(
            GameState game,
            DrawnNav drawn,
            int optionIndex,
            NavResolveChoice? choice,
            SkillCheckResult check,
            string? bandText,
            IReadOnlyList<NavEffect>? bandEffects,
            FlightOutcome outcome,
            out string? error)
        {
            error = null;
            var options = BuildSkillResultOptions(bandText, outcome);
            var prompt = BuildSkillResultPrompt(check, bandText, outcome, options);
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.NavSkillResult,
                contextId: BuildNavPayContext(drawn.Card.Id, optionIndex),
                options: options,
                prompt: prompt);
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.FreezeSkill(check, bandText, bandEffects, outcome);
            // Band effects are re-picked on resume from the frozen band text / structured overlay.
            _session.PendingSkillResultOptionIndex = optionIndex;
            _session.PendingSkillResultResolveChoice = choice;
            RememberSkill(check, bandText, setBand: true);
            return true;
        }

        private static IReadOnlyList<string> BuildSkillResultOptions(string? bandText, FlightOutcome outcome)
        {
            if (IsNestedSkillTreeStub(bandText))
                return new[] { NavSkillResultOptions.NestedSkillTest };

            var options = new List<string>();
            var text = bandText ?? "";
            var keep = ContainsPrinted(text, "Keep Flying");
            var stop = ContainsPrinted(text, "Full Stop");
            var evade = ContainsPrinted(text, "Evade");
            // Printed result choices on this band. A single remaining outcome is still a Confirm.
            if (keep)
                options.Add(NavSkillResultOptions.KeepFlying);
            if (stop)
                options.Add(NavSkillResultOptions.FullStop);
            if (evade)
                options.Add(NavSkillResultOptions.Evade);

            if (options.Count == 0)
            {
                if (outcome == FlightOutcome.KeepFlying)
                    options.Add(NavSkillResultOptions.KeepFlying);
                else if (outcome == FlightOutcome.Evade)
                    options.Add(NavSkillResultOptions.Evade);
                else
                    options.Add(NavSkillResultOptions.FullStop);
            }

            if (options.Count == 1)
                return options;

            // Multiple printed flight results on one band: present each; player picks.
            return options;
        }

        private static string BuildSkillResultPrompt(
            SkillCheckResult check,
            string? bandText,
            FlightOutcome outcome,
            IReadOnlyList<string> options)
        {
            var skill = check.Check.Skill == Skill.Talk ? "Negotiate" : check.Check.Skill.ToString();
            var faces = check.Roll.Faces.Count == 0
                ? "—"
                : string.Join("+", check.Roll.Faces);
            var verdict = check.Success ? "succeeded" : "failed";
            var band = string.IsNullOrWhiteSpace(bandText) ? outcome.ToString() : bandText.Trim();
            var choiceHint = options.Count == 1
                ? "Confirm the only available result."
                : "Choose the printed result.";
            if (!check.Success)
                return $"{skill} {check.Check.Target} {verdict}: rolled {check.Total} ({faces}). Penalty: {band} {choiceHint}";
            return $"{skill} {check.Check.Target} {verdict}: rolled {check.Total} ({faces}). {band} {choiceHint}";
        }

        private static bool ContainsPrinted(string text, string token) =>
            text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.NavSkillResult"/>: apply the printed
        /// result only after the player confirms (or chooses among printed options).
        /// </summary>
        public bool TryResumeSkillResult(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.NavSkillResult,
                    StringComparison.Ordinal))
            {
                error = "No Skill Test result confirm is pending.";
                return false;
            }

            var optionIndex = _session.PendingSkillResultOptionIndex;
            if (optionIndex < 0)
            {
                error = "Nav Skill Test result context is missing the option index.";
                return false;
            }

            var selected = submission?.SelectedOptionId ?? submission?.Value;
            var legal = game.PendingChoice.Options;
            var allowed = false;
            if (!string.IsNullOrWhiteSpace(selected) && legal != null)
            {
                for (var i = 0; i < legal.Count; i++)
                {
                    if (string.Equals(legal[i], selected, StringComparison.Ordinal))
                    {
                        allowed = true;
                        break;
                    }
                }
            }
            if (!allowed)
            {
                error = "Choose the printed Skill Test result to continue.";
                return false;
            }

            var choice = _session.PendingSkillResultResolveChoice ?? new NavResolveChoice();

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission!, out _, out error))
                return false;

            _session.PendingSkillResultOptionIndex = -1;
            _session.PendingSkillResultResolveChoice = null;
            _session.SkillResultConfirmed = true;
            _session.ConfirmedSkillResultOption = selected;
            _session.ResumingSkillResult = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingSkillResult = false;
            }
        }

        /// <summary>
        /// Director's Cut / Blue Sun: resolve Alert Tokens before drawing a Nav Card for that Sector.
        /// </summary>
        public static bool MustResolveAlertsBeforeNav(GameState game)
        {
            if (game.PendingAlertSectors.Count == 0 || game.PendingNavDraws.Count == 0)
                return false;
            return string.Equals(
                game.PendingAlertSectors[0],
                game.PendingNavDraws[0].SectorId,
                System.StringComparison.OrdinalIgnoreCase);
        }

        public bool TryResolve(
            GameState game,
            int optionIndex,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null,
            NavResolveChoice? choice = null)
        {
            resolution = null;
            error = null;
            if (game.GameOver)
            {
                error = "The game is over.";
                return false;
            }
            if (FaceUp == null)
            {
                error = "No Nav card is face up. Draw next first.";
                return false;
            }

            // Pay-vs-decline / kill-victim / bribe / Med Foam / sector-dest / Fake ID / discard-upgrade resume clears PendingChoice before re-entering.
            if (game.PendingChoice != null
                && choice?.PayNavCost == null
                && !_session.IsResuming)
            {
                error = "Resolve the pending choice before continuing Nav.";
                return false;
            }

            var drawnEarly = FaceUp;
            if (IsReaverCutterCardProtectedByCorvette(game, drawnEarly))
            {
                game.Decks!.For(drawnEarly.Region).ResolveIntoDiscard(drawnEarly.Card);
                FaceUp = null;
                ClearLastSkill();
                resolution = new NavResolution(
                    drawnEarly,
                    drawnEarly.Card.Options.Count > 0
                        ? drawnEarly.Card.Options[0]
                        : new NavOption(null, "", FlightOutcome.KeepFlying),
                    FlightOutcome.KeepFlying,
                    stopped: false,
                    reaverCutterBlockedByCorvette: true);
                return true;
            }

            // Harken Solid: Your Papers are in Order — may ignore Customs Inspection (card text).
            // Privilege Suspension: CountsAsSolidWith(Harken) is false, so ignore is refused.
            if (choice != null
                && choice.IgnoreCustomsInspection
                && ContactSolidBenefits.IsCustomsInspection(drawnEarly.Card))
            {
                if (!ContactSolidBenefits.IsSolidHarken(game, game.CurrentPlayer))
                {
                    error = "Ignoring Customs Inspection requires Solid with Harken.";
                    return false;
                }
                game.Decks!.For(drawnEarly.Region).ResolveIntoDiscard(drawnEarly.Card);
                FaceUp = null;
                ClearLastSkill();
                var ignored = drawnEarly.Card.Options.Count > 0
                    ? drawnEarly.Card.Options[optionIndex >= 0 && optionIndex < drawnEarly.Card.Options.Count
                        ? optionIndex
                        : 0]
                    : new NavOption(null, "", FlightOutcome.KeepFlying);
                resolution = new NavResolution(
                    drawnEarly,
                    ignored,
                    FlightOutcome.KeepFlying,
                    stopped: false);
                return true;
            }

            // Electronic Defense Suite: Spend 1 Fuel to Evade Reaver Cutter / ignore Reaver Cutter Nav.
            // Supplies.tsv: "Spend 1 Fuel to Evade Reaver Cutter. Ignore the effects of either the
            // Reaver Cutter Nav Card or Contact Event."
            if (choice != null
                && choice.IgnoreReaverCutterWithEds
                && ElectronicDefenseSuiteAction.IsReaverCutterNavCard(drawnEarly.Card))
            {
                var edsPlayer = game.CurrentPlayer;
                if (!ElectronicDefenseSuiteAction.HasEds(edsPlayer))
                {
                    error = "Electronic Defense Suite ship upgrade is not installed.";
                    return false;
                }
                if (edsPlayer.Fuel < 1)
                {
                    error = "Electronic Defense Suite requires 1 Fuel to Evade Reaver Cutter.";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(choice.EvadeToSectorId))
                {
                    var fromForOptions = edsPlayer.SectorId;
                    edsPlayer.SectorId = drawnEarly.SectorId;
                    var edsOptions = FlightEvade.LegalDestinations(game, edsPlayer);
                    edsPlayer.SectorId = fromForOptions;
                    if (edsOptions.Count == 0)
                    {
                        error = "No legal Evade destinations.";
                        return false;
                    }
                    if (!TrySuspendSectorDestination(
                            game,
                            edsPlayer.Id,
                            SectorDestinationContexts.Evade,
                            optionIndex,
                            choice,
                            edsOptions,
                            "Choose an adjacent sector to Evade.",
                            out error))
                        return false;
                    error = "Choose an adjacent sector to Evade.";
                    return false;
                }

                var fromBeforeEds = edsPlayer.SectorId;
                edsPlayer.SectorId = drawnEarly.SectorId;
                if (!FlightEvade.CanMove(game, edsPlayer, choice.EvadeToSectorId!, out error))
                {
                    edsPlayer.SectorId = fromBeforeEds;
                    return false;
                }

                edsPlayer.Fuel -= 1;
                if (!FlightEvade.TryMove(game, edsPlayer, choice.EvadeToSectorId!, out error))
                {
                    edsPlayer.Fuel += 1;
                    edsPlayer.SectorId = fromBeforeEds;
                    return false;
                }

                game.Decks!.For(drawnEarly.Region).ResolveIntoDiscard(drawnEarly.Card);
                FaceUp = null;
                ClearLastSkill();
                game.PendingNavDraws.Clear();
                var edsOption = drawnEarly.Card.Options.Count > 0
                    ? drawnEarly.Card.Options[optionIndex >= 0 && optionIndex < drawnEarly.Card.Options.Count
                        ? optionIndex
                        : 0]
                    : new NavOption(null, "", FlightOutcome.Evade);
                resolution = new NavResolution(
                    drawnEarly,
                    edsOption,
                    FlightOutcome.Evade,
                    stopped: true);
                return true;
            }

            // Full Tune-Up / Compression Coils / Enhanced Graviton: Ignore all Breakdowns.
            // Supplies.tsv / Director's Cut p.19 reliability upgrades.
            if (IsBreakdownNavCard(drawnEarly.Card)
                && AbilityDispatcher.HasIgnoreBreakdowns(game, game.CurrentPlayer))
            {
                game.Decks!.For(drawnEarly.Region).ResolveIntoDiscard(drawnEarly.Card);
                FaceUp = null;
                ClearLastSkill();
                var ignoredBreakdown = drawnEarly.Card.Options.Count > 0
                    ? drawnEarly.Card.Options[optionIndex >= 0 && optionIndex < drawnEarly.Card.Options.Count
                        ? optionIndex
                        : 0]
                    : new NavOption(null, "", FlightOutcome.KeepFlying);
                resolution = new NavResolution(
                    drawnEarly,
                    ignoredBreakdown,
                    FlightOutcome.KeepFlying,
                    stopped: false);
                return true;
            }

            // Decoy Nav Sat Cluster: Reaver / Alliance Ship movers (Cruiser + Corvette) → Big Black.
            // Supplies.tsv: "treat all Nav Cards that would normally move a Reaver or Alliance Ship
            // as a \"Big Black\" card instead."
            if (game.DecoyNavSatActiveThisFly
                && DecoyNavSatAction.IsReaverOrAllianceShipMover(drawnEarly.Card))
            {
                game.Decks!.For(drawnEarly.Region).ResolveIntoDiscard(drawnEarly.Card);
                FaceUp = null;
                ClearLastSkill();
                var decoyOption = drawnEarly.Card.Options.Count > 0
                    ? drawnEarly.Card.Options[optionIndex >= 0 && optionIndex < drawnEarly.Card.Options.Count
                        ? optionIndex
                        : 0]
                    : new NavOption(null, "Keep Flying!", FlightOutcome.KeepFlying);
                if (!TryOfferEmissionsRecyclerFuel(
                        game,
                        game.CurrentPlayer,
                        drawnEarly,
                        choice,
                        out error,
                        treatAsBigBlack: true))
                    return false;
                resolution = new NavResolution(
                    drawnEarly,
                    decoyOption,
                    FlightOutcome.KeepFlying,
                    stopped: false);
                return true;
            }

            if (optionIndex < 0 || optionIndex >= FaceUp.Card.Options.Count)
            {
                error = "Invalid option index.";
                return false;
            }

            var drawn = FaceUp;
            var option = drawn.Card.Options[optionIndex];
            var outcome = option.Outcome;
            var tokensBefore = game.Tokens;
            var pendingBefore = game.PendingEncounter;
            var pendingSectorBefore = game.PendingEncounterSectorId;
            var player = game.CurrentPlayer;
            var fuelBefore = player.Fuel;
            var partsBefore = player.Parts;
            var cargoBefore = player.Cargo;
            var contraBefore = player.Contraband;
            var cashBefore = player.Cash;
            var rangeBonusBefore = game.FlyRangeBonusThisAction;
            var fuelCouplingBefore = game.DiscardFuelPerExtraSectorThisFly;

            SkillCheckResult? check = null;
            string? bandText = null;
            IReadOnlyList<NavEffect>? bandEffects = null;
            if (_session.FrozenSkillReady)
            {
                check = _session.FrozenSkillCheck;
                bandText = _session.FrozenBandText;
                bandEffects = _session.FrozenBandEffects;
                outcome = _session.FrozenOutcome;
                RememberSkill(check, bandText, setBand: true);
            }
            else if (!TryResolveOptionSkillCheck(
                game,
                drawn,
                option,
                optionIndex,
                player,
                choice,
                rng,
                ref outcome,
                out check,
                out bandText,
                out bandEffects,
                out error))
            {
                return false;
            }

            // After the roll (and any printed may re-roll), show the result and wait for confirm
            // before applying Keep Flying / Full Stop / Evade / nested test / band penalties.
            // GF9 p.6 / Director's Cut p.14: compare the total to the listed results.
            if (check != null && !IsSkillResultConfirmed(choice))
            {
                if (!TrySuspendSkillResult(
                        game,
                        drawn,
                        optionIndex,
                        choice,
                        check,
                        bandText,
                        bandEffects,
                        outcome,
                        out error))
                    return false;
                error = game.PendingChoice?.Prompt ?? "Confirm the Skill Test result.";
                return false;
            }

            if (check != null
                && (string.IsNullOrWhiteSpace(bandText) || !IsNestedSkillTreeStub(bandText)))
                ApplyConfirmedSkillResultOutcome(ref outcome);

            // Confirmed outer band is a Nested Skill Test — roll it now (Director's Cut Kalidasa).
            if (check != null
                && !string.IsNullOrWhiteSpace(bandText)
                && IsNestedSkillTreeStub(bandText)
                && _session.NestedSkillTreeDetails == null)
            {
                // Drop the outer freeze so nested bribe / re-roll can re-enter without restoring the stub.
                var nestedStub = bandText!;
                ClearFrozenKillSkill();
                _session.NestedSkillTreeDetails = SkillCheck.UnwrapNestedSkillTree(nestedStub);
                // Outer confirm does not carry into the nested test; each roll gets its own chrome.
                if (choice == null || !choice.ConfirmSkillResult)
                {
                    _session.SkillResultConfirmed = false;
                    _session.ConfirmedSkillResultOption = null;
                }
                if (!TryResolveNestedSkillTree(
                        game,
                        player,
                        optionIndex,
                        bandText!,
                        choice,
                        rng,
                        ref outcome,
                        out check,
                        out bandText,
                        out bandEffects,
                        out error))
                    return false;

                if (check != null && !IsSkillResultConfirmed(choice))
                {
                    if (!TrySuspendSkillResult(
                            game,
                            drawn,
                            optionIndex,
                            choice,
                            check,
                            bandText,
                            bandEffects,
                            outcome,
                            out error))
                        return false;
                    error = game.PendingChoice?.Prompt ?? "Confirm the Skill Test result.";
                    return false;
                }
            }

            // Suspend Kill N victim / Med Foam / Discard Ship Upgrade before token moves / costs.
            if (check != null)
            {
                var plannedKill = PlannedSkillBandKillCount(bandText, bandEffects);
                if (CrewKill.NeedsVictimChoice(player, plannedKill, choice?.Kill))
                {
                    _session.FreezeSkill(check, bandText, bandEffects, outcome);
                    _session.HoldKillResume(optionIndex, choice);
                    if (!CrewKill.TrySuspendVictimChoice(game, player, plannedKill, out error))
                    {
                        ClearFrozenKillSkill();
                        return false;
                    }
                    error = "Choose which crew are killed.";
                    return false;
                }

                if (CrewKill.NeedsMedFoamChoice(game, player, plannedKill, choice?.Kill))
                {
                    _session.FreezeSkill(check, bandText, bandEffects, outcome);
                    _session.HoldKillResume(optionIndex, choice);
                    if (!CrewKill.TrySuspendMedFoamChoice(game, player, plannedKill, out error))
                    {
                        ClearFrozenKillSkill();
                        return false;
                    }
                    error = "Choose whether to discard Med Foam for a successful Medic Check.";
                    return false;
                }

                if (NeedsDiscardShipUpgradeChoice(player, bandText, choice))
                {
                    _session.FreezeSkill(check, bandText, bandEffects, outcome);
                    if (!TrySuspendDiscardShipUpgrade(game, optionIndex, choice, out error))
                    {
                        ClearFrozenKillSkill();
                        return false;
                    }
                    error = "Choose which Ship Upgrade to discard.";
                    return false;
                }
            }

            string? goodsContext = null;
            string? goodsPrompt = null;
            if (check != null
                && NeedsGoodsMixChoice(
                    player, bandText, option.Details, choice, check != null, out goodsContext, out goodsPrompt))
            {
                _session.FreezeSkill(check, bandText, bandEffects, outcome);
                if (!TrySuspendGoodsMix(game, optionIndex, choice, goodsContext!, goodsPrompt!, out error))
                {
                    ClearFrozenKillSkill();
                    return false;
                }
                error = goodsPrompt;
                return false;
            }

            if (check == null
                && NeedsGoodsMixChoice(
                    player, null, option.Details, choice, skillCheckPresent: false,
                    out goodsContext, out goodsPrompt))
            {
                if (!TrySuspendGoodsMix(game, optionIndex, choice, goodsContext!, goodsPrompt!, out error))
                    return false;
                error = goodsPrompt;
                return false;
            }

            // Regulated Salvage: "If you have FAKE ID, you may: … Otherwise: …"
            if (NeedsFakeIdSalvageChoice(game, player, option.Details, choice))
            {
                if (!TrySuspendFakeIdSalvage(game, optionIndex, choice, out error))
                    return false;
                error = "Choose whether to use FAKE ID for Regulated Salvage.";
                return false;
            }

            if (IsFakeIdSalvageBranch(option.Details ?? "")
                && !MisbehaveResolver.HasTag(game, player, "Fake ID")
                && choice?.UseFakeIdSalvage == null)
            {
                choice ??= new NavResolveChoice();
                choice.UseFakeIdSalvage = false;
            }

            var grabText = check != null && !string.IsNullOrWhiteSpace(bandText)
                ? bandText
                : option.Details;
            if (NeedsDiscardGrabChoice(game, player, grabText, choice, out var grabPrompt))
            {
                if (check != null)
                    _session.FreezeSkill(check, bandText, bandEffects, outcome);
                if (!TrySuspendDiscardGrab(game, optionIndex, choice, grabText, grabPrompt, out error))
                {
                    if (check != null)
                        ClearFrozenKillSkill();
                    return false;
                }
                error = grabPrompt;
                return false;
            }

            if (NeedsBuyOnTheGoChoice(option.Details, choice, out var buyPrompt, out var buyContext))
            {
                if (!TrySuspendGoodsMix(game, optionIndex, choice, buyContext, buyPrompt, out error))
                    return false;
                error = buyPrompt;
                return false;
            }

            if (NeedsSellPartsChoice(player, option.Details, choice, out var sellPrompt, out var sellOptions))
            {
                if (!TrySuspendSellParts(game, optionIndex, choice, sellPrompt, sellOptions, out error))
                    return false;
                error = sellPrompt;
                return false;
            }

            if (NeedsSectorDestinationChoice(
                    game,
                    drawn,
                    option,
                    choice,
                    out var sectorContext,
                    out var sectorChooserId,
                    out var sectorOptions,
                    out var sectorPrompt))
            {
                if (!TrySuspendSectorDestination(
                        game,
                        sectorChooserId,
                        sectorContext,
                        optionIndex,
                        choice,
                        sectorOptions,
                        sectorPrompt,
                        out error))
                    return false;
                error = sectorPrompt;
                return false;
            }

            if (!ApplyTokenMoves(
                game,
                drawn,
                option,
                choice,
                out var triggersReaverContact,
                out var triggersCorvetteContact,
                out error))
                return false;

            void RollbackTokens()
            {
                game.Tokens = tokensBefore;
                game.PendingEncounter = pendingBefore;
                game.PendingEncounterSectorId = pendingSectorBefore;
            }

            void RollbackResources()
            {
                player.Fuel = fuelBefore;
                player.Parts = partsBefore;
                player.Cargo = cargoBefore;
                player.Contraband = contraBefore;
                player.Cash = cashBefore;
                game.FlyRangeBonusThisAction = rangeBonusBefore;
                game.DiscardFuelPerExtraSectorThisFly = fuelCouplingBefore;
            }

            if (triggersReaverContact || outcome == FlightOutcome.Evade)
            {
                if (choice == null || string.IsNullOrWhiteSpace(choice.EvadeToSectorId))
                {
                    RollbackTokens();
                    var fromForOptions = game.CurrentPlayer.SectorId;
                    game.CurrentPlayer.SectorId = drawn.SectorId;
                    var evadeOptions = FlightEvade.LegalDestinations(game, game.CurrentPlayer);
                    game.CurrentPlayer.SectorId = fromForOptions;
                    if (evadeOptions.Count == 0)
                    {
                        error = "No legal Evade destinations.";
                        return false;
                    }
                    if (!TrySuspendSectorDestination(
                            game,
                            game.CurrentPlayer.Id,
                            SectorDestinationContexts.Evade,
                            optionIndex,
                            choice,
                            evadeOptions,
                            "Choose an adjacent sector to Evade.",
                            out error))
                        return false;
                    error = "Choose an adjacent sector to Evade.";
                    return false;
                }
                var fromSector = game.CurrentPlayer.SectorId;
                game.CurrentPlayer.SectorId = drawn.SectorId;
                var canEvade = FlightEvade.CanMove(game, game.CurrentPlayer, choice.EvadeToSectorId!, out error);
                game.CurrentPlayer.SectorId = fromSector;
                if (!canEvade)
                {
                    RollbackTokens();
                    return false;
                }
            }

            if (triggersReaverContact && rng == null && (choice == null || !choice.UseEdsToIgnoreContact))
            {
                RollbackTokens();
                error = "Reaver Contact requires a Fight roll.";
                return false;
            }

            if (!TryApplyRequiresAndCosts(
                game,
                option.Details,
                ref outcome,
                choice,
                out var needsPayOrDecline,
                out error))
            {
                RollbackTokens();
                RollbackResources();
                if (needsPayOrDecline)
                {
                    if (!TrySuspendNavPayOrDecline(game, drawn, optionIndex, choice, out error))
                        return false;
                    error = "Pay Nav cost or decline to Full Stop.";
                }
                return false;
            }

            if (!TryApplyAlertTokenEffects(game, drawn, option.Details, out error))
            {
                RollbackTokens();
                RollbackResources();
                return false;
            }

            if (check != null
                && !CanApplySkillBandEffects(game, player, bandText, bandEffects, choice, out error))
            {
                RollbackTokens();
                RollbackResources();
                return false;
            }

            if (NeedsShipNudgeChoice(game, drawn, option.Details, choice, out var nudgePrompt))
            {
                if (!TrySuspendSectorDestination(
                        game,
                        game.PlayerToTheRightOf(game.CurrentPlayer.Id).Id,
                        SectorDestinationContexts.ShipNudge,
                        optionIndex,
                        choice,
                        options: EligibleShipNudgeViaSectors(game, drawn.SectorId),
                        nudgePrompt,
                        out error))
                    return false;
                error = nudgePrompt;
                return false;
            }

            if (!CanApplyOptionMicroEffects(
                game, drawn, player, option, choice, check != null, out error))
            {
                RollbackTokens();
                RollbackResources();
                return false;
            }

            ReaverContactResult? reaverContact = null;
            CorvetteContactResult? corvetteContact = null;
            var stopped = outcome == FlightOutcome.FullStop || outcome == FlightOutcome.Evade;
            if (stopped)
                game.FullBurnRangeRemaining = 0;

            if (triggersReaverContact)
            {
                game.CurrentPlayer.SectorId = drawn.SectorId;
                if (choice != null && choice.UseEdsToIgnoreContact)
                {
                    if (!ElectronicDefenseSuiteAction.HasEds(game.CurrentPlayer))
                    {
                        error = "Electronic Defense Suite ship upgrade is not installed.";
                        RollbackTokens();
                        RollbackResources();
                        return false;
                    }
                    if (game.CurrentPlayer.Fuel < 1)
                    {
                        error = "Electronic Defense Suite requires 1 Fuel to Evade Reaver Cutter.";
                        RollbackTokens();
                        RollbackResources();
                        return false;
                    }
                    if (!FlightEvade.CanMove(game, game.CurrentPlayer, choice.EvadeToSectorId!, out error))
                    {
                        RollbackTokens();
                        RollbackResources();
                        return false;
                    }

                    game.CurrentPlayer.Fuel -= 1;
                    if (!FlightEvade.TryMove(game, game.CurrentPlayer, choice.EvadeToSectorId!, out error))
                    {
                        game.CurrentPlayer.Fuel += 1;
                        RollbackTokens();
                        RollbackResources();
                        return false;
                    }

                    game.PendingNavDraws.Clear();
                    game.FullBurnRangeRemaining = 0;
                    outcome = FlightOutcome.Evade;
                    stopped = true;
                }
                else if (!ReaverContact.TryApplyImmediate(
                    game,
                    rng!,
                    choice!.EvadeToSectorId!,
                    out reaverContact,
                    out error,
                    choice.Kill))
                {
                    if (game.PendingChoice != null)
                    {
                        // KillVictim / MedFoam suspend: keep Cutter move + costs; finish via TryResumeMidNavReaver*.
                        _session.MidNavReaverDrawn = drawn;
                        _session.MidNavReaverOption = option;
                        _session.MidNavReaverChoice = choice;
                        return false;
                    }
                    RollbackTokens();
                    RollbackResources();
                    return false;
                }
                else
                {
                    game.PendingNavDraws.Clear();
                    game.FullBurnRangeRemaining = 0;
                    outcome = FlightOutcome.Evade;
                    stopped = true;
                }
            }
            else if (triggersCorvetteContact)
            {
                game.CurrentPlayer.SectorId = drawn.SectorId;
                if (!CorvetteContact.TryApplyImmediate(
                    game,
                    out corvetteContact,
                    out error,
                    choice?.CorvetteContact))
                {
                    RollbackTokens();
                    RollbackResources();
                    return false;
                }
                game.PendingEncounter = null;
                game.PendingEncounterSectorId = null;
                game.PendingNavDraws.Clear();
                game.FullBurnRangeRemaining = 0;
                outcome = FlightOutcome.FullStop;
                stopped = true;
            }
            else if (outcome == FlightOutcome.FullStop)
            {
                game.CurrentPlayer.SectorId = drawn.SectorId;
                game.PendingNavDraws.Clear();
                game.FullBurnRangeRemaining = 0;
            }
            else if (outcome == FlightOutcome.Evade)
            {
                game.CurrentPlayer.SectorId = drawn.SectorId;
                if (!FlightEvade.TryMove(game, game.CurrentPlayer, choice!.EvadeToSectorId!, out error))
                {
                    RollbackTokens();
                    RollbackResources();
                    return false;
                }
                game.PendingNavDraws.Clear();
                game.FullBurnRangeRemaining = 0;
            }

            var crewKilled = 0;
            var warrantsIssued = 0;
            var fuelLost = 0;
            var cashGained = 0;
            var goodsLoaded = 0;
            var moralDisgruntled = 0;
            var disgruntledCleared = 0;
            var contrabandSeized = 0;
            var fugitivesSeized = 0;
            var goodsSeized = 0;
            if (check != null)
            {
                if (!TryApplySkillBandEffects(
                    game,
                    player,
                    bandText,
                    bandEffects,
                    choice,
                    rng ?? new SystemRng(),
                    out crewKilled,
                    out warrantsIssued,
                    out fuelLost,
                    out cashGained,
                    out goodsLoaded,
                    out goodsSeized,
                    out error))
                {
                    RollbackTokens();
                    RollbackResources();
                    return false;
                }
            }

            if (!TryApplyOptionMicroEffects(
                game,
                drawn,
                player,
                option,
                choice,
                skillCheckPresent: check != null,
                ref warrantsIssued,
                out moralDisgruntled,
                out disgruntledCleared,
                out contrabandSeized,
                out fugitivesSeized,
                out var optionGoodsLoaded,
                out error))
            {
                RollbackTokens();
                RollbackResources();
                return false;
            }
            if (check == null)
                goodsLoaded = optionGoodsLoaded;

            if (IsSalvageOpResolution(drawn.Card, option))
            {
                TryApplyAfterSalvageBonuses(
                    game, player, rng ?? new SystemRng(0), choice, ref cashGained, ref goodsLoaded, out error);
                if (error != null)
                {
                    RollbackTokens();
                    RollbackResources();
                    return false;
                }
            }

            game.Decks!.For(drawn.Region).ResolveIntoDiscard(drawn.Card);
            FaceUp = null;
            ClearFrozenKillSkill();
            // Prefs LastSkill strip: result confirmed and this Nav move ended — clear before
            // Emissions / next Full Burn hop so prior roll chrome does not linger.
            ClearLastSkill();
            ClearSkillResultConfirm();

            if (!TryOfferEmissionsRecyclerFuel(game, player, drawn, choice, out error))
            {
                // Card already discarded; roll back is not needed — choice suspends mid-Fly.
                return false;
            }

            // Director's Cut Keep Flying: may move again up to Drive Core max Range.
            if (!stopped)
                FlyAction.TryOfferFullBurnHopChoice(game, out _);
            SoloStoryRules.AfterTableSettled(game);

            if (game.PendingChoice != null
                && string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.MagGrapplerUpgrade,
                    StringComparison.Ordinal))
            {
                error = game.PendingChoice.Prompt;
                return false;
            }

            resolution = new NavResolution(
                drawn,
                option,
                outcome,
                stopped,
                check,
                reaverContact,
                corvetteContact,
                crewKilled: crewKilled,
                warrantsIssued: warrantsIssued,
                fuelLost: fuelLost,
                cashGained: cashGained,
                goodsLoaded: goodsLoaded,
                moralDisgruntled: moralDisgruntled,
                disgruntledCleared: disgruntledCleared,
                contrabandSeized: contrabandSeized,
                fugitivesSeized: fugitivesSeized,
                goodsSeized: goodsSeized);
            return true;
        }

        /// <summary>
        /// Emissions Recycler: two Big Black in a row while Full Burning → may take 1 Fuel once per Fly.
        /// Decoy Nav Sat treats Reaver/Alliance movers as Big Black (<paramref name="treatAsBigBlack"/>).
        /// </summary>
        private static bool TryOfferEmissionsRecyclerFuel(
            GameState game,
            PlayerState player,
            DrawnNav drawn,
            NavResolveChoice? choice,
            out string? error,
            bool treatAsBigBlack = false)
        {
            error = null;
            var isBigBlack = treatAsBigBlack
                || string.Equals(
                    drawn.Card.Type, "The Big Black", StringComparison.OrdinalIgnoreCase)
                || string.Equals(drawn.Card.Name, "The Big Black", StringComparison.OrdinalIgnoreCase);

            if (!isBigBlack)
            {
                game.ConsecutiveBigBlackNavThisFly = 0;
                return true;
            }

            game.ConsecutiveBigBlackNavThisFly++;
            if (game.ConsecutiveBigBlackNavThisFly < 2)
                return true;
            if (game.EmissionsFuelTakenThisFly)
                return true;
            if (!AbilityDispatcher.HasTakeFuelOnDoubleBigBlack(game, player, AbilityContext.Flying))
                return true;
            if (!HoldSpace.Fits(player, addFuel: 1))
                return true;

            if (choice?.TakeEmissionsFuel != null)
            {
                game.ConsecutiveBigBlackNavThisFly = 0;
                if (choice.TakeEmissionsFuel.Value)
                {
                    player.Fuel++;
                    game.EmissionsFuelTakenThisFly = true;
                }
                return true;
            }

            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.EmissionsFuel,
                options: new[] { EmissionsFuelOptions.TakeFuel, EmissionsFuelOptions.Decline },
                prompt: "Emissions Recycler: take 1 Fuel after two Big Black Nav cards?");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            error = pending.Prompt;
            return false;
        }

        private static bool TryApplyAlertTokenEffects(
            GameState game,
            DrawnNav drawn,
            string details,
            out string? error)
        {
            error = null;
            if (!ContainsPlaceAlert(details))
                return true;

            if (Contains(details, "Place Reaver Token"))
            {
                game.Tokens = game.Tokens.PlaceAlertToken(drawn.SectorId, AlertTokenKind.Reaver);
            }

            if (Contains(details, "Place Alliance Alert Token in this Sector")
                || Contains(details, "Place an Alliance Alert Token in this Sector"))
            {
                game.Tokens = game.Tokens.PlaceAlertToken(drawn.SectorId, AlertTokenKind.Alliance);
            }

            if (Contains(details, "Place an Alliance Alert Token in all Sectors adjacent")
                || Contains(details, "Place an Alliance Alert Token in all adjacent")
                || Contains(details, "Place Alliance Alert Token in all adjacent"))
            {
                foreach (var neighbor in game.Map.Neighbors(drawn.SectorId))
                    game.Tokens = game.Tokens.PlaceAlertToken(neighbor, AlertTokenKind.Alliance);
            }

            if (Contains(details, "Place an Alliance Alert Token in every Sector occupied by an Outlaw Ship"))
            {
                foreach (var player in game.Players)
                {
                    if (AlertTokenRules.IsOutlawShip(player))
                        game.Tokens = game.Tokens.PlaceAlertToken(player.SectorId, AlertTokenKind.Alliance);
                }
            }

            return true;
        }

        private static bool ContainsPlaceAlert(string details) =>
            Contains(details, "Place Reaver Token")
            || Contains(details, "Place Alliance Alert Token")
            || Contains(details, "Place an Alliance Alert Token");

        public bool TryAutoResolve(
            GameState game,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null,
            NavResolveChoice? choice = null)
        {
            resolution = null;
            var drawn = DrawNext(game);
            // Corvette protects against Reaver Cutter Nav even when the card has multiple options.
            if (IsReaverCutterCardProtectedByCorvette(game, drawn))
                return TryResolve(game, 0, out resolution, out error, rng, choice);
            if (drawn.Card.Options.Count != 1)
            {
                error = "Card requires an option choice.";
                return false;
            }
            if (SkillCheck.TryParse(drawn.Card.Options[0].Details, out _) && rng == null)
            {
                error = "Card requires an option choice.";
                return false;
            }
            return TryResolve(game, 0, out resolution, out error, rng, choice);
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.NavPayOrDecline"/>: pay → spend and Keep Flying;
        /// decline → Full Stop with Parts kept (printed Otherwise).
        /// </summary>
        public bool TryResumeNavPayOrDecline(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.NavPayOrDecline,
                    StringComparison.Ordinal))
            {
                error = "No Nav pay-or-decline choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingNavPayOptionIndex;
            if (optionIndex < 0
                && game.PendingChoice.ContextId != null
                && TryParseNavPayContext(game.PendingChoice.ContextId, out _, out var fromContext))
            {
                optionIndex = fromContext;
            }
            if (optionIndex < 0)
            {
                error = "Nav pay-or-decline context is missing the option index.";
                return false;
            }

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            var pay = string.Equals(
                submission.SelectedOptionId,
                NavPayOrDeclineOptions.Pay,
                StringComparison.Ordinal);

            var choice = _session.PendingNavPayResolveChoice ?? new NavResolveChoice();
            choice.PayNavCost = pay;
            _session.PendingNavPayOptionIndex = -1;
            _session.PendingNavPayResolveChoice = null;
            return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.KillVictim"/> on a Nav skill-band Kill N.
        /// Merges victim ids and re-enters resolve with the frozen skill band.
        /// </summary>
        public bool TryResumeKillVictims(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.KillVictim,
                    StringComparison.Ordinal))
            {
                error = "No kill-victim choice is pending.";
                return false;
            }
            if (!CrewKill.TryParseKillCount(game.PendingChoice.ContextId, out var count))
            {
                error = "Kill-victim context is missing the kill count.";
                return false;
            }

            var optionIndex = _session.PendingKillOptionIndex;
            if (optionIndex < 0)
            {
                error = "Nav kill-victim context is missing the option index.";
                return false;
            }

            var choice = _session.PendingKillResolveChoice ?? new NavResolveChoice();
            if (!CrewKill.TryMergeVictimSubmission(
                    game.CurrentPlayer, count, submission, choice.Kill, out var merged, out error))
                return false;
            choice.Kill = merged;

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            _session.PendingKillOptionIndex = -1;
            _session.PendingKillResolveChoice = null;
            _session.ResumingKillVictims = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingKillVictims = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.BribeAmount"/> on a marked Negotiate Nav test.
        /// </summary>
        public bool TryResumeBribeAmount(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.BribeAmount,
                    StringComparison.Ordinal))
            {
                error = "No bribe-amount choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingBribeOptionIndex;
            if (optionIndex < 0
                && game.PendingChoice.ContextId != null
                && TryParseNavPayContext(game.PendingChoice.ContextId, out _, out var fromContext))
            {
                optionIndex = fromContext;
            }
            if (optionIndex < 0)
            {
                error = "Nav bribe context is missing the option index.";
                return false;
            }

            var choice = _session.PendingBribeResolveChoice ?? new NavResolveChoice();
            if (!SkillCheck.TryMergeBribeSubmission(
                    game.CurrentPlayer, submission, choice.SkillCheck, out var merged, out error))
                return false;
            choice.SkillCheck = merged;

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            _session.PendingBribeOptionIndex = -1;
            _session.PendingBribeResolveChoice = null;
            _session.ResumingBribeOrMedFoam = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingBribeOrMedFoam = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.SkillReroll"/> on a Nav skill test
        /// (Kaylee / Zoe / Inara may). FAQ 4.1 p.8 — always suspend.
        /// </summary>
        public bool TryResumeSkillReroll(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.SkillReroll,
                    StringComparison.Ordinal))
            {
                error = "No skill re-roll choice is pending.";
                return false;
            }
            if (_session.PendingRerollResult == null)
            {
                error = "Skill re-roll context is missing the first roll.";
                return false;
            }

            var optionIndex = _session.PendingRerollOptionIndex;
            if (optionIndex < 0)
            {
                error = "Nav skill re-roll context is missing the option index.";
                return false;
            }

            var choice = _session.PendingRerollResolveChoice ?? new NavResolveChoice();
            if (!SkillCheck.TryMergeSkillRerollSubmission(
                    submission, choice.SkillCheck, out var merged, out error))
                return false;
            choice.SkillCheck = merged;

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            _session.PendingRerollOptionIndex = -1;
            _session.PendingRerollResolveChoice = null;
            _session.ResumingBribeOrMedFoam = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingBribeOrMedFoam = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.DiscardToReroll"/> on a Nav Fight test.
        /// </summary>
        public bool TryResumeDiscardToReroll(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.DiscardToReroll,
                    StringComparison.Ordinal))
            {
                error = "No discard-to-reroll choice is pending.";
                return false;
            }
            if (_session.PendingRerollResult == null)
            {
                error = "Discard-to-reroll context is missing the first roll.";
                return false;
            }

            var optionIndex = _session.PendingRerollOptionIndex;
            if (optionIndex < 0)
            {
                error = "Nav discard-to-reroll context is missing the option index.";
                return false;
            }

            var choice = _session.PendingRerollResolveChoice ?? new NavResolveChoice();
            var gearId = game.PendingChoice.ContextId;
            if (!SkillCheck.TryMergeDiscardToRerollSubmission(
                    submission, gearId, choice.SkillCheck, out var merged, out error))
                return false;
            choice.SkillCheck = merged;

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            _session.PendingRerollOptionIndex = -1;
            _session.PendingRerollResolveChoice = null;
            _session.ResumingBribeOrMedFoam = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingBribeOrMedFoam = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.MedFoamDiscard"/> on a Nav skill-band Kill N.
        /// </summary>
        public bool TryResumeMedFoam(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.MedFoamDiscard,
                    StringComparison.Ordinal))
            {
                error = "No Med Foam choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingKillOptionIndex;
            if (optionIndex < 0)
            {
                error = "Nav Med Foam context is missing the option index.";
                return false;
            }

            var choice = _session.PendingKillResolveChoice ?? new NavResolveChoice();
            if (!CrewKill.TryMergeMedFoamSubmission(submission, choice.Kill, out var merged, out error))
                return false;
            choice.Kill = merged;

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            _session.PendingKillOptionIndex = -1;
            _session.PendingKillResolveChoice = null;
            _session.ResumingKillVictims = true;
            _session.ResumingBribeOrMedFoam = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingKillVictims = false;
                _session.ResumingBribeOrMedFoam = false;
            }
        }

        /// <summary>
        /// Resume mid-Nav Reaver Cutter Contact after KillVictim / MedFoam PendingChoice.
        /// </summary>
        public bool TryResumeMidNavReaverKillVictims(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out NavResolution? resolution,
            out string? error)
        {
            resolution = null;
            if (_session.MidNavReaverDrawn == null || _session.MidNavReaverOption == null)
            {
                error = "No mid-Nav Reaver Contact is pending.";
                return false;
            }

            if (!ReaverContact.TryResumeKillVictims(game, submission, rng, out var reaverContact, out error))
                return false; // may open MedFoam

            return FinishMidNavReaver(game, reaverContact!, out resolution, out error);
        }

        /// <summary>
        /// Resume mid-Nav Reaver Cutter Contact after MedFoam PendingChoice.
        /// </summary>
        public bool TryResumeMidNavReaverMedFoam(
            GameState game,
            ChoiceSubmission submission,
            IRng rng,
            out NavResolution? resolution,
            out string? error)
        {
            resolution = null;
            if (_session.MidNavReaverDrawn == null || _session.MidNavReaverOption == null)
            {
                error = "No mid-Nav Reaver Contact is pending.";
                return false;
            }

            if (!ReaverContact.TryResumeMedFoam(game, submission, rng, out var reaverContact, out error))
                return false;

            return FinishMidNavReaver(game, reaverContact!, out resolution, out error);
        }

        private bool FinishMidNavReaver(
            GameState game,
            ReaverContactResult reaverContact,
            out NavResolution? resolution,
            out string? error)
        {
            error = null;
            var drawn = _session.MidNavReaverDrawn!;
            var option = _session.MidNavReaverOption!;
            _session.MidNavReaverDrawn = null;
            _session.MidNavReaverOption = null;
            _session.MidNavReaverChoice = null;

            if (FaceUp != null
                && string.Equals(FaceUp.Card.Id, drawn.Card.Id, System.StringComparison.OrdinalIgnoreCase))
            {
                game.Decks!.For(drawn.Region).ResolveIntoDiscard(drawn.Card);
                FaceUp = null;
            }

            ClearLastSkill();
            resolution = new NavResolution(
                drawn,
                option,
                FlightOutcome.Evade,
                stopped: true,
                skillCheck: null,
                reaverContact: reaverContact);
            return true;
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.GoodsMix"/>: merge fuel/parts/cargo/contraband
        /// (or stash keep) into <see cref="NavResolveChoice"/> and re-enter <see cref="TryResolve"/>.
        /// Blue Sun: "you may choose which type of Goods you'd like to Load."
        /// </summary>
        public bool TryResumeGoodsMix(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.GoodsMix,
                    System.StringComparison.Ordinal))
            {
                error = "No Goods mix choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingGoodsMixOptionIndex;
            var contextId = game.PendingChoice.ContextId ?? "";
            var chooserId = game.PendingChoice.PlayerId;
            var choice = _session.PendingGoodsMixResolveChoice ?? new NavResolveChoice();

            if (!TryMergeGoodsMixSubmission(contextId, submission, choice, out error))
                return false;

            if (!game.TrySubmitChoice(chooserId, submission, out _, out error))
                return false;

            _session.PendingGoodsMixOptionIndex = -1;
            _session.PendingGoodsMixResolveChoice = null;
            _session.ResumingGoodsMix = true;
            _session.ResumingKillVictims = _session.FrozenSkillReady; // reuse frozen skill band on re-enter
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingGoodsMix = false;
                _session.ResumingKillVictims = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.NavFakeIdSalvage"/>: use FAKE ID → Load 3 Cargo;
        /// Otherwise → Load 3 Contraband and Warrant Issued.
        /// </summary>
        public bool TryResumeFakeIdSalvage(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.NavFakeIdSalvage,
                    StringComparison.Ordinal))
            {
                error = "No Regulated Salvage FAKE ID choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingFakeIdSalvageOptionIndex;
            if (optionIndex < 0)
            {
                error = "FAKE ID salvage context is missing the option index.";
                return false;
            }

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            var useFakeId = string.Equals(
                submission.SelectedOptionId,
                NavFakeIdSalvageOptions.UseFakeId,
                StringComparison.Ordinal);
            if (!useFakeId
                && !string.Equals(
                    submission.SelectedOptionId,
                    NavFakeIdSalvageOptions.Otherwise,
                    StringComparison.Ordinal))
            {
                error = "Select use-fake-id or otherwise for Regulated Salvage.";
                return false;
            }

            var choice = _session.PendingFakeIdSalvageResolveChoice ?? new NavResolveChoice();
            choice.UseFakeIdSalvage = useFakeId;
            _session.PendingFakeIdSalvageOptionIndex = -1;
            _session.PendingFakeIdSalvageResolveChoice = null;
            _session.ResumingFakeIdSalvage = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingFakeIdSalvage = false;
            }
        }

        private bool TrySuspendFakeIdSalvage(
            GameState game,
            int optionIndex,
            NavResolveChoice? choice,
            out string? error)
        {
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.NavFakeIdSalvage,
                contextId: FaceUp?.Card.Id ?? "nav_regulated-salvage",
                options: new[] { NavFakeIdSalvageOptions.UseFakeId, NavFakeIdSalvageOptions.Otherwise },
                prompt: "FAKE ID: Load 3 Cargo, or Otherwise Load 3 Contraband and Warrant Issued?");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingFakeIdSalvageOptionIndex = optionIndex;
            _session.PendingFakeIdSalvageResolveChoice = choice;
            return true;
        }

        private static bool NeedsFakeIdSalvageChoice(
            GameState game,
            PlayerState player,
            string? details,
            NavResolveChoice? choice)
        {
            if (!IsFakeIdSalvageBranch(details ?? ""))
                return false;
            if (choice?.UseFakeIdSalvage != null)
                return false;
            return MisbehaveResolver.HasTag(game, player, "Fake ID");
        }

        private static bool IsFakeIdSalvageBranch(string text) =>
            Contains(text, "If you have FAKE ID") && Contains(text, "Otherwise");

        private bool TrySuspendGoodsMix(
            GameState game,
            int optionIndex,
            NavResolveChoice? choice,
            string contextId,
            string prompt,
            out string? error)
        {
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.GoodsMix,
                contextId: contextId,
                prompt: prompt);
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingGoodsMixOptionIndex = optionIndex;
            _session.PendingGoodsMixResolveChoice = choice;
            return true;
        }

        private static bool TryMergeGoodsMixSubmission(
            string contextId,
            ChoiceSubmission submission,
            NavResolveChoice choice,
            out string? error)
        {
            error = null;
            if (GoodsMixContexts.TryParseOpportunityBuy(contextId, out var sellsContraband))
            {
                return TryMergeOpportunityBuySubmission(sellsContraband, submission, choice, out error);
            }

            if (submission.Values == null || submission.Values.Count < 2)
            {
                error = "Goods mix requires Values counts.";
                return false;
            }

            if (GoodsMixContexts.TryParseStashKeep(contextId, out _))
            {
                if (submission.Values.Count < 2
                    || !int.TryParse(submission.Values[0], out var contra)
                    || !int.TryParse(submission.Values[1], out var fugi))
                {
                    error = "Stash keep Values must be contraband, fugitives counts.";
                    return false;
                }
                choice.KeepInStashContraband = contra;
                choice.KeepInStashFugitives = fugi;
                return true;
            }

            if (submission.Values.Count < 4
                || !int.TryParse(submission.Values[0], out var fuel)
                || !int.TryParse(submission.Values[1], out var parts)
                || !int.TryParse(submission.Values[2], out var cargo)
                || !int.TryParse(submission.Values[3], out var contra2))
            {
                error = "Goods mix Values must be fuel, parts, cargo, contraband counts.";
                return false;
            }

            if (GoodsMixContexts.TryParseLoad(contextId, out _))
            {
                choice.LoadGoodsFuel = fuel;
                choice.LoadGoodsParts = parts;
                choice.LoadGoodsCargo = cargo;
                choice.LoadGoodsContraband = contra2;
                return true;
            }

            if (GoodsMixContexts.TryParseSeize(contextId, out _))
            {
                choice.SeizeGoodsFuel = fuel;
                choice.SeizeGoodsParts = parts;
                choice.SeizeGoodsCargo = cargo;
                choice.SeizeGoodsContraband = contra2;
                return true;
            }

            if (GoodsMixContexts.TryParseLose(contextId, out _))
            {
                choice.SeizeGoodsFuel = fuel;
                choice.SeizeGoodsParts = parts;
                choice.SeizeGoodsCargo = cargo;
                choice.SeizeGoodsContraband = contra2;
                return true;
            }

            error = "Unknown Goods mix context.";
            return false;
        }

        private static bool TryMergeOpportunityBuySubmission(
            bool sellsContraband,
            ChoiceSubmission submission,
            NavResolveChoice choice,
            out string? error)
        {
            error = null;
            var declined = submission.Accepted == false
                || string.Equals(
                    submission.SelectedOptionId,
                    NavDiscardGrabOptions.Decline,
                    StringComparison.OrdinalIgnoreCase)
                || string.Equals(submission.Value, NavDiscardGrabOptions.Decline, StringComparison.OrdinalIgnoreCase);
            if (declined)
            {
                choice.BuyFuel = 0;
                choice.BuyParts = 0;
                choice.BuyCargo = 0;
                choice.BuyContraband = 0;
                return true;
            }

            if (submission.Values == null || submission.Values.Count < 4
                || !int.TryParse(submission.Values[0], out var fuel)
                || !int.TryParse(submission.Values[1], out var parts)
                || !int.TryParse(submission.Values[2], out var cargo)
                || !int.TryParse(submission.Values[3], out var contra))
            {
                error = "Opportunity buy Values must be fuel, parts, cargo, contraband counts.";
                return false;
            }

            if (fuel < 0 || parts < 0 || cargo < 0 || contra < 0)
            {
                error = "Opportunity buy counts cannot be negative.";
                return false;
            }

            if (sellsContraband && cargo > 0)
            {
                error = "Rogue Trader does not sell Cargo.";
                return false;
            }
            if (!sellsContraband && contra > 0)
            {
                error = "Freighter Convoy does not sell Contraband.";
                return false;
            }

            choice.BuyFuel = fuel;
            choice.BuyParts = parts;
            choice.BuyCargo = cargo;
            choice.BuyContraband = contra;
            return true;
        }

        /// <summary>
        /// Blue Sun Goods mix / Customs stash keep / Seize Goods — suspend when thin hooks unset.
        /// </summary>
        private static bool NeedsGoodsMixChoice(
            PlayerState player,
            string? bandText,
            string? optionDetails,
            NavResolveChoice? choice,
            bool skillCheckPresent,
            out string contextId,
            out string prompt)
        {
            contextId = "";
            prompt = "";

            // Skill-band Load N Goods / Seize / Lose|Discard Goods
            if (skillCheckPresent && !string.IsNullOrWhiteSpace(bandText))
            {
                if (TryNeedsLoadGoods(player, bandText!, choice, out contextId, out prompt))
                    return true;
                if (TryNeedsLoseOrDiscardGoods(player, bandText!, choice, out contextId, out prompt))
                    return true;
                if (TryNeedsSeizeGoods(player, bandText!, choice, out contextId, out prompt))
                    return true;
            }

            var text = optionDetails ?? "";
            if (!skillCheckPresent)
            {
                if (TryNeedsLoadGoods(player, text, choice, out contextId, out prompt))
                    return true;
            }

            if (IsCustomsStashSeize(text)
                && TryNeedsStashKeep(player, choice, out contextId, out prompt))
                return true;

            if (TryNeedsSeizeGoods(player, text, choice, out contextId, out prompt))
                return true;

            if (skillCheckPresent
                && !string.IsNullOrWhiteSpace(bandText)
                && TryNeedsSeizeGoods(player, bandText!, choice, out contextId, out prompt))
                return true;

            return false;
        }

        private static bool TryNeedsLoadGoods(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out string contextId,
            out string prompt)
        {
            contextId = "";
            prompt = "";
            if (Contains(text, "If you have FAKE ID") && Contains(text, "Otherwise"))
                return false;
            if (Contains(text, "Load no Goods"))
                return false;
            var goods = LoadGoodsCount.Match(text);
            if (!goods.Success)
                return false;
            var n = int.Parse(goods.Groups[1].Value);
            if (n <= 0)
                return false;
            var sum = (choice?.LoadGoodsFuel ?? 0)
                + (choice?.LoadGoodsParts ?? 0)
                + (choice?.LoadGoodsCargo ?? 0)
                + (choice?.LoadGoodsContraband ?? 0);
            if (sum == n)
                return false;
            if (sum != 0)
                return false; // invalid partial — CanApply will error
            contextId = GoodsMixContexts.Load(n);
            prompt = $"Choose a mix of {n} Goods (Fuel/Parts/Cargo/Contraband).";
            return true;
        }

        private static bool TryNeedsSeizeGoods(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out string contextId,
            out string prompt)
        {
            contextId = "";
            prompt = "";
            var match = SeizeGoodsNotInStash.Match(text);
            if (!match.Success)
                return false;
            var n = int.Parse(match.Groups[1].Value);
            var unprotected = GoodsTokensNotInStash(player);
            var toSeize = System.Math.Min(n, unprotected);
            if (toSeize <= 0)
                return false;
            var choiceFuel = choice?.SeizeGoodsFuel ?? -1;
            var choiceParts = choice?.SeizeGoodsParts ?? -1;
            var choiceCargo = choice?.SeizeGoodsCargo ?? -1;
            var choiceContra = choice?.SeizeGoodsContraband ?? -1;
            if (choiceFuel >= 0 || choiceParts >= 0 || choiceCargo >= 0 || choiceContra >= 0)
                return false;
            contextId = GoodsMixContexts.Seize(toSeize);
            prompt = $"Choose which {toSeize} Goods not in Stash are seized.";
            return true;
        }

        private static bool TryNeedsLoseOrDiscardGoods(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out string contextId,
            out string prompt)
        {
            contextId = "";
            prompt = "";
            var match = LoseOrDiscardGoods.Match(text);
            if (!match.Success)
                return false;
            var n = int.Parse(match.Groups[1].Value);
            var available = player.Fuel + player.Parts + player.Cargo + player.Contraband;
            var toLose = System.Math.Min(n, available);
            if (toLose <= 0)
                return false;
            var choiceFuel = choice?.SeizeGoodsFuel ?? -1;
            var choiceParts = choice?.SeizeGoodsParts ?? -1;
            var choiceCargo = choice?.SeizeGoodsCargo ?? -1;
            var choiceContra = choice?.SeizeGoodsContraband ?? -1;
            if (choiceFuel >= 0 || choiceParts >= 0 || choiceCargo >= 0 || choiceContra >= 0)
                return false;
            contextId = GoodsMixContexts.Lose(toLose);
            prompt = $"Choose which {toLose} Goods to lose or discard.";
            return true;
        }

        private static bool TryNeedsStashKeep(
            PlayerState player,
            NavResolveChoice? choice,
            out string contextId,
            out string prompt)
        {
            contextId = "";
            prompt = "";
            var choiceContra = choice?.KeepInStashContraband ?? -1;
            var choiceFug = choice?.KeepInStashFugitives ?? -1;
            if (choiceContra >= 0 || choiceFug >= 0)
                return false;
            var stash = System.Math.Max(0, player.StashHold);
            var total = player.Contraband + player.Fugitives;
            var keep = System.Math.Min(total, stash);
            if (keep <= 0)
                return false;
            // Real choice when both types are present and keep doesn't force a single type.
            if (player.Contraband <= 0 || player.Fugitives <= 0)
                return false;
            if (keep >= total)
                return false;
            contextId = GoodsMixContexts.StashKeep(keep);
            prompt = $"Choose which {keep} Contraband/Fugitives remain in Stash.";
            return true;
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.SectorDestination"/>: merge sector id(s)
        /// into <see cref="NavResolveChoice"/> and re-enter <see cref="TryResolve"/>.
        /// </summary>
        public bool TryResumeSectorDestination(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.SectorDestination,
                    StringComparison.Ordinal))
            {
                error = "No sector destination choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingSectorOptionIndex;
            var contextId = game.PendingChoice.ContextId ?? "";
            var chooserId = game.PendingChoice.PlayerId;
            var choice = _session.PendingSectorResolveChoice ?? new NavResolveChoice();

            if (!TryMergeSectorDestinationSubmission(contextId, submission, choice, out error))
                return false;

            if (!game.TrySubmitChoice(chooserId, submission, out _, out error))
                return false;

            _session.PendingSectorOptionIndex = -1;
            _session.PendingSectorResolveChoice = null;
            _session.ResumingSectorDestination = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingSectorDestination = false;
            }
        }

        private bool TrySuspendSectorDestination(
            GameState game,
            string chooserPlayerId,
            string contextId,
            int optionIndex,
            NavResolveChoice? choice,
            IReadOnlyList<string>? options,
            string prompt,
            out string? error)
        {
            var pending = new PendingChoice(
                chooserPlayerId,
                PendingChoiceKinds.SectorDestination,
                contextId: contextId,
                options: options,
                prompt: prompt);
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingSectorOptionIndex = optionIndex;
            _session.PendingSectorResolveChoice = choice;
            return true;
        }

        private static bool TryMergeSectorDestinationSubmission(
            string contextId,
            ChoiceSubmission submission,
            NavResolveChoice choice,
            out string? error)
        {
            error = null;
            if (string.Equals(contextId, SectorDestinationContexts.ShipNudge, StringComparison.Ordinal))
            {
                if (submission.Values == null || submission.Values.Count < 2
                    || string.IsNullOrWhiteSpace(submission.Values[0])
                    || string.IsNullOrWhiteSpace(submission.Values[1]))
                {
                    error = "Ship nudge requires Values = [via sector, destination sector].";
                    return false;
                }
                choice.ShipNudgeViaSectorId = submission.Values[0];
                choice.ShipNudgeToSectorId = submission.Values[1];
                return true;
            }

            var sectorId = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(sectorId))
            {
                error = "A destination sector id is required.";
                return false;
            }

            if (string.Equals(contextId, SectorDestinationContexts.CruiserPatrol, StringComparison.Ordinal)
                || string.Equals(contextId, SectorDestinationContexts.AllianceEntanglements, StringComparison.Ordinal)
                || SectorDestinationContexts.TryParseSafeHarbor(contextId, out _))
            {
                choice.AllianceCruiserToSectorId = sectorId;
                return true;
            }

            if (string.Equals(contextId, SectorDestinationContexts.ReaverCutter, StringComparison.Ordinal))
            {
                choice.ReaverCutterToSectorId = sectorId;
                return true;
            }

            if (string.Equals(contextId, SectorDestinationContexts.OperativeCorvette, StringComparison.Ordinal))
            {
                choice.OperativeCorvetteToSectorId = sectorId;
                return true;
            }

            if (SectorDestinationContexts.IsEvade(contextId))
            {
                choice.EvadeToSectorId = sectorId;
                return true;
            }

            error = $"Unknown sector destination context '{contextId}'.";
            return false;
        }

        private static bool NeedsShipNudgeChoice(
            GameState game,
            DrawnNav drawn,
            string? details,
            NavResolveChoice? choice,
            out string prompt)
        {
            prompt = "Player to the right: choose a two-Sector path (via + destination).";
            if (!Contains(details ?? "", "move your ship two Sectors"))
                return false;
            return choice == null
                || string.IsNullOrWhiteSpace(choice.ShipNudgeViaSectorId)
                || string.IsNullOrWhiteSpace(choice.ShipNudgeToSectorId);
        }

        private static bool NeedsSectorDestinationChoice(
            GameState game,
            DrawnNav drawn,
            NavOption option,
            NavResolveChoice? choice,
            out string contextId,
            out string chooserPlayerId,
            out IReadOnlyList<string>? options,
            out string prompt)
        {
            contextId = "";
            chooserPlayerId = game.CurrentPlayer.Id;
            options = null;
            prompt = "Choose a destination sector.";
            var type = drawn.Card.Type ?? "";
            var name = drawn.Card.Name ?? "";
            var id = drawn.Card.Id ?? "";
            var details = option.Details ?? "";

            if (IsNamedAllianceCruiserCard(drawn.Card)
                && HavenRules.NeedsSafeHarborRedirect(
                    game, drawn.SectorId, choice?.AllianceCruiserToSectorId))
            {
                contextId = SectorDestinationContexts.SafeHarbor(drawn.SectorId);
                chooserPlayerId = game.PlayerToTheRightOf(game.CurrentPlayer.Id).Id;
                options = HavenRules.EligibleSafeHarborRedirects(game, drawn.SectorId);
                prompt = "Safe Harbor: player to the right places the Cruiser in an adjacent Sector.";
                return true;
            }

            if (IsCruiserPatrolCard(id, name)
                && string.IsNullOrWhiteSpace(choice?.AllianceCruiserToSectorId))
            {
                contextId = SectorDestinationContexts.CruiserPatrol;
                chooserPlayerId = game.PlayerToTheRightOf(game.CurrentPlayer.Id).Id;
                options = EligibleCruiserPatrolDestinations(game);
                prompt = "Player to the right: move the Alliance Cruiser within Alliance Space.";
                return true;
            }

            if (IsAllianceEntanglementsCard(id, name)
                && string.IsNullOrWhiteSpace(choice?.AllianceCruiserToSectorId))
            {
                contextId = SectorDestinationContexts.AllianceEntanglements;
                chooserPlayerId = game.CurrentPlayer.Id;
                options = EligibleAllianceEntanglementsDestinations(game, details);
                prompt = "Choose an Alliance Sector for the Cruiser.";
                return true;
            }

            if (type.Equals("Operative's Corvette", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(choice?.OperativeCorvetteToSectorId))
            {
                contextId = SectorDestinationContexts.OperativeCorvette;
                chooserPlayerId = DetailsChoosePlayerToTheRight(details)
                    ? game.PlayerToTheRightOf(game.CurrentPlayer.Id).Id
                    : game.CurrentPlayer.Id;
                options = EligibleCorvetteDestinations(game, drawn, details);
                prompt = DetailsChoosePlayerToTheRight(details)
                    ? "Player to the right: choose a Sector for the Operative's Corvette."
                    : "Choose a Sector for the Operative's Corvette.";
                return true;
            }

            if (type.Equals("Reaver Cutter", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("Reaver Cutter", StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(choice?.ReaverCutterToSectorId)
                && !MovesCutterToDrawSector(details))
            {
                contextId = SectorDestinationContexts.ReaverCutter;
                chooserPlayerId = DetailsChoosePlayerToTheRight(details)
                    ? game.PlayerToTheRightOf(game.CurrentPlayer.Id).Id
                    : game.CurrentPlayer.Id;
                options = EligibleReaverCutterDestinations(
                    game, drawn, details, choice?.ReaverCutterIndex ?? 0);
                prompt = DetailsChoosePlayerToTheRight(details)
                    ? "Player to the right: choose a Sector for the Reaver Cutter."
                    : "Choose a Sector for the Reaver Cutter.";
                return true;
            }

            return false;
        }

        /// <summary>
        /// Legal Cruiser Patrol destinations (Alliance Space, 1..1+Rapid Response, Haven-safe).
        /// GF9 p.8: player to the right moves the Cruiser 1 Sector within Alliance Space.
        /// </summary>
        public static IReadOnlyList<string> EligibleCruiserPatrolDestinations(GameState game)
        {
            var from = game.Tokens.AllianceCruiserSectorId;
            if (string.IsNullOrEmpty(from))
                return Array.Empty<string>();

            var maxSectors = 1 + ActiveAlertRules.ExtraAllianceShipMove(game);
            var pathfinder = new Pathfinder(game.Map);
            var result = new List<string>();
            foreach (var sector in game.Map.Sectors.Values)
            {
                if (sector.NavRegion != NavRegion.Alliance)
                    continue;
                if (string.Equals(sector.Id, from, StringComparison.OrdinalIgnoreCase))
                    continue;
                var path = pathfinder.ShortestPath(from!, sector.Id);
                if (path == null)
                    continue;
                var distance = path.Count - 1;
                if (distance < 1 || distance > maxSectors)
                    continue;
                if (!HavenRules.CanChooseCruiserDestination(game, sector.Id, out _))
                    continue;
                result.Add(sector.Id);
            }
            return result;
        }

        /// <summary>
        /// Legal Alliance Entanglements destinations from the chosen option's printed details.
        /// </summary>
        public static IReadOnlyList<string> EligibleAllianceEntanglementsDestinations(
            GameState game,
            string details)
        {
            var result = new List<string>();
            foreach (var sector in game.Map.Sectors.Values)
            {
                if (sector.NavRegion != NavRegion.Alliance)
                    continue;
                if (RequiresUnoccupiedByFirefly(details) && HasFireflyInSector(game, sector.Id))
                    continue;
                if (RequiresOutlawShipInSector(details) && !HasOutlawShipInSector(game, sector.Id))
                    continue;
                if (!HavenRules.CanChooseCruiserDestination(game, sector.Id, out _))
                    continue;
                result.Add(sector.Id);
            }
            return result;
        }

        /// <summary>
        /// Legal Reaver Cutter destinations for a typed Reaver Nav option (FAQ 4.1 p.12 Alliance ban).
        /// </summary>
        public static IReadOnlyList<string> EligibleReaverCutterDestinations(
            GameState game,
            DrawnNav drawn,
            string details,
            int cutterIndex = 0)
        {
            var result = new List<string>();
            foreach (var sector in game.Map.Sectors.Values)
            {
                if (!TryValidateReaverDestination(
                        game, drawn, details, sector.Id, cutterIndex, out _))
                    continue;
                result.Add(sector.Id);
            }
            return result;
        }

        /// <summary>Legal Operative's Corvette destinations for a typed Corvette Nav option.</summary>
        public static IReadOnlyList<string> EligibleCorvetteDestinations(
            GameState game,
            DrawnNav drawn,
            string details)
        {
            var result = new List<string>();
            foreach (var sector in game.Map.Sectors.Values)
            {
                if (AlertTokenRules.IsReaverStartingZone(sector.Id))
                    continue;
                if (!TryValidateCorvetteDestination(game, drawn, details, sector.Id, out _))
                    continue;
                result.Add(sector.Id);
            }
            return result;
        }

        /// <summary>
        /// First hop of a Nav ship nudge (via sector) from the draw Sector.
        /// Printed: "The player to your right must move your ship two Sectors."
        /// </summary>
        public static IReadOnlyList<string> EligibleShipNudgeViaSectors(
            GameState game,
            string fromSectorId)
        {
            var player = game.CurrentPlayer;
            var saved = player.SectorId;
            player.SectorId = fromSectorId;
            var result = new List<string>();
            try
            {
                foreach (var neighborId in game.Map.Neighbors(fromSectorId))
                {
                    if (FlightEvade.CanMove(game, player, neighborId, out _))
                        result.Add(neighborId);
                }
            }
            finally
            {
                player.SectorId = saved;
            }
            return result;
        }

        /// <summary>
        /// Second hop of a Nav ship nudge. Destination may not return to the original draw Sector
        /// (prefs 2026-12-06: two sequential hops; second cannot return to origin).
        /// </summary>
        public static IReadOnlyList<string> EligibleShipNudgeDestSectors(
            GameState game,
            string fromSectorId,
            string viaSectorId)
        {
            var player = game.CurrentPlayer;
            var saved = player.SectorId;
            player.SectorId = viaSectorId;
            var result = new List<string>();
            try
            {
                foreach (var neighborId in game.Map.Neighbors(viaSectorId))
                {
                    if (string.Equals(neighborId, fromSectorId, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (FlightEvade.CanMove(game, player, neighborId, out _))
                        result.Add(neighborId);
                }
            }
            finally
            {
                player.SectorId = saved;
            }
            return result;
        }

        private static bool DetailsChoosePlayerToTheRight(string details) =>
            Contains(details, "Player to your right")
            || Contains(details, "player to your right")
            || Contains(details, "The player to your right");

        private bool TrySuspendNavPayOrDecline(
            GameState game,
            DrawnNav drawn,
            int optionIndex,
            NavResolveChoice? choice,
            out string? error)
        {
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.NavPayOrDecline,
                contextId: BuildNavPayContext(drawn.Card.Id, optionIndex),
                options: new[] { NavPayOrDeclineOptions.Pay, NavPayOrDeclineOptions.Decline },
                prompt: "Spend 1 Part to Keep Flying, or Full Stop?");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingNavPayOptionIndex = optionIndex;
            _session.PendingNavPayResolveChoice = choice;
            return true;
        }

        private void ClearFrozenKillSkill() => _session.ClearFrozenKillSkill();

        /// <summary>
        /// Structured skillCheck/bands preferred; else prose SkillCheck.TryParse (GF9 p.6 / Director's Cut p.14).
        /// </summary>
        private bool TryResolveOptionSkillCheck(
            GameState game,
            DrawnNav drawn,
            NavOption option,
            int optionIndex,
            PlayerState player,
            NavResolveChoice? choice,
            IRng? rng,
            ref FlightOutcome outcome,
            out SkillCheckResult? check,
            out string? bandText,
            out IReadOnlyList<NavEffect>? bandEffects,
            out string? error)
        {
            check = null;
            bandText = null;
            bandEffects = null;
            error = null;

            // Named Reaver Cutter Contact: Fight / Kill / Evade are applied by ReaverContact.TryApplyImmediate
            // (GF9 p.8), not as a Nav skill-band before the Cutter moves.
            if (IsImmediateReaverContactOption(option.Details ?? ""))
                return true;

            // Resume Nested Skill Test (Fight) without re-rolling the outer Talk / Negotiate.
            if (_session.NestedSkillTreeDetails != null)
            {
                if (outcome == FlightOutcome.Conditional)
                    outcome = FlightOutcome.FullStop;
                return TryResolveNestedSkillTree(
                    game,
                    player,
                    optionIndex,
                    _session.NestedSkillTreeDetails,
                    choice,
                    rng,
                    ref outcome,
                    out check,
                    out bandText,
                    out bandEffects,
                    out error);
            }

            SkillCheck? skillCheck = null;
            if (option.SkillCheck != null)
                skillCheck = option.SkillCheck.ToSkillCheck();
            else if (!SkillCheck.TryParse(option.Details, out skillCheck))
                return true;

            // FAQ 4.1 p.1: River Gifted after choosing the option, before the test.
            if (!TryEnsureNavGifted(
                    game, player, optionIndex, skillCheck, choice, rng,
                    out var giftedExtraSkill, out var giftedCrewIds, out error))
                return false;

            // GF9 p.6 / Cortland: choose Bribes before rolling when Bribes are allowed.
            skillCheck = SkillCheck.WithAbilityBribes(skillCheck, player);
            if (SkillCheck.NeedsBribeChoice(player, skillCheck, choice?.SkillCheck))
            {
                if (!SkillCheck.TrySuspendBribeChoice(
                        game,
                        player,
                        contextId: BuildNavPayContext(drawn.Card.Id, optionIndex),
                        out error))
                    return false;
                _session.PendingBribeOptionIndex = optionIndex;
                _session.PendingBribeResolveChoice = choice;
                error = "Choose how many Bribes to pay before rolling.";
                return false;
            }

            if (_session.PendingRerollResult != null
                && choice?.SkillCheck?.AcceptDiscardReroll is bool acceptDiscard)
            {
                if (acceptDiscard)
                {
                    var gearId = choice.SkillCheck.DiscardRerollGearId
                        ?? AbilityDispatcher.FindDiscardToRerollGear(
                            game, player, _session.PendingRerollResult.Check.Skill);
                    if (gearId == null
                        || !GearCarriage.TryDiscardGear(player, gearId, out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        return false;
                    }
                    check = _session.PendingRerollResult.Check.RerollKeepingBribes(
                        player, rng ?? new SystemRng(), _session.PendingRerollResult,
                        game, AbilityContext.Flying, onlyCrewIds: giftedCrewIds,
                        extraDice: giftedExtraSkill);
                }
                else
                    check = _session.PendingRerollResult;
                _session.PendingRerollResult = null;
                _session.PendingRerollOptionIndex = -1;
                _session.PendingRerollResolveChoice = null;
                RememberSkill(check);
            }
            else if (_session.PendingRerollResult != null && choice?.SkillCheck?.AcceptReroll is bool acceptReroll)
            {
                check = acceptReroll
                    ? _session.PendingRerollResult.Check.RerollKeepingBribes(
                        player, rng ?? new SystemRng(), _session.PendingRerollResult,
                        game, AbilityContext.Flying, onlyCrewIds: giftedCrewIds,
                        extraDice: giftedExtraSkill)
                    : _session.PendingRerollResult;
                _session.PendingRerollResult = null;
                RememberSkill(check);

                if (AbilityDispatcher.NeedsDiscardToRerollChoice(
                        game, player, check.Check.Skill, choice?.SkillCheck))
                {
                    var gearId = AbilityDispatcher.FindDiscardToRerollGear(
                        game, player, check.Check.Skill)!;
                    _session.PendingRerollResult = check;
                    _session.PendingRerollOptionIndex = optionIndex;
                    _session.PendingRerollResolveChoice = choice;
                    if (!SkillCheck.TrySuspendDiscardToReroll(game, player, gearId, out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        return false;
                    }
                    error = "Choose whether to discard gear to re-roll this Fight test.";
                    return false;
                }
            }
            else
            {
                if (!skillCheck.TryResolve(
                    player,
                    rng ?? new SystemRng(),
                    out check,
                    out error,
                    choice?.SkillCheck,
                    game,
                    AbilityContext.Flying,
                    onlyCrewIds: giftedCrewIds,
                    extraDice: giftedExtraSkill))
                    return false;

                RememberSkill(check);

                if (AbilityDispatcher.NeedsSkillRerollChoice(
                        player, skillCheck.Skill, choice?.SkillCheck))
                {
                    _session.PendingRerollResult = check;
                    _session.PendingRerollOptionIndex = optionIndex;
                    _session.PendingRerollResolveChoice = choice;
                    if (!SkillCheck.TrySuspendSkillReroll(
                            game,
                            player,
                            contextId: BuildNavPayContext(drawn.Card.Id, optionIndex),
                            out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        return false;
                    }
                    error = "Choose whether to re-roll this skill test.";
                    return false;
                }

                if (AbilityDispatcher.NeedsDiscardToRerollChoice(
                        game, player, skillCheck.Skill, choice?.SkillCheck))
                {
                    var gearId = AbilityDispatcher.FindDiscardToRerollGear(
                        game, player, skillCheck.Skill)!;
                    _session.PendingRerollResult = check;
                    _session.PendingRerollOptionIndex = optionIndex;
                    _session.PendingRerollResolveChoice = choice;
                    if (!SkillCheck.TrySuspendDiscardToReroll(game, player, gearId, out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        return false;
                    }
                    error = "Choose whether to discard gear to re-roll this Fight test.";
                    return false;
                }
            }

            if (outcome == FlightOutcome.Conditional)
                outcome = SkillCheck.OutcomeFor(option.Details, check!.Success);

            if (option.HasStructuredBands)
            {
                var band = NavBand.Pick(option.Bands, check!.Total);
                bandEffects = band?.Effects;
                bandText = !string.IsNullOrWhiteSpace(band?.Text)
                    ? band!.Text
                    : SkillCheck.BandText(option.Details, check.Total);
            }
            else
            {
                bandText = SkillCheck.BandText(option.Details, check!.Total);
                bandEffects = WrapSharedAsNav(ParseSharedEffectsFromText(bandText));
            }

            RememberSkill(check, bandText, setBand: true);

            // Nested Skill Tests wait until the outer result is confirmed (see TryResolve).
            if (string.IsNullOrWhiteSpace(bandText) || !IsNestedSkillTreeStub(bandText))
                _session.NestedSkillTreeDetails = null;

            return true;
        }

        /// <summary>
        /// Roll the Nested Skill Test printed in brackets / as a nested tree, then select its band.
        /// </summary>
        private bool TryResolveNestedSkillTree(
            GameState game,
            PlayerState player,
            int optionIndex,
            string nestedBandStub,
            NavResolveChoice? choice,
            IRng? rng,
            ref FlightOutcome outcome,
            out SkillCheckResult? check,
            out string? bandText,
            out IReadOnlyList<NavEffect>? bandEffects,
            out string? error)
        {
            check = null;
            bandText = null;
            bandEffects = null;
            error = null;

            var enteringNested = _session.NestedSkillTreeDetails == null;
            var nestedDetails = _session.NestedSkillTreeDetails
                ?? SkillCheck.UnwrapNestedSkillTree(nestedBandStub);
            _session.NestedSkillTreeDetails = nestedDetails;

            if (!SkillCheck.TryParse(nestedDetails, out var nestedSkill))
            {
                error = "Nested Skill Test could not be parsed.";
                _session.NestedSkillTreeDetails = null;
                return false;
            }

            // Nested Skill Test is a new Test — River Gifted rolls again (card: Before each Test).
            if (enteringNested)
                _session.ClearGifted();
            if (!TryEnsureNavGifted(
                    game, player, optionIndex, nestedSkill, choice, rng,
                    out var giftedExtraSkill, out var giftedCrewIds, out error))
                return false;

            nestedSkill = SkillCheck.WithAbilityBribes(nestedSkill, player);
            if (SkillCheck.NeedsBribeChoice(player, nestedSkill, choice?.SkillCheck))
            {
                if (!SkillCheck.TrySuspendBribeChoice(
                        game,
                        player,
                        contextId: BuildNavPayContext(FaceUp!.Card.Id, optionIndex),
                        out error))
                {
                    _session.NestedSkillTreeDetails = null;
                    return false;
                }
                _session.PendingBribeOptionIndex = optionIndex;
                _session.PendingBribeResolveChoice = choice;
                error = "Choose how many Bribes to pay before rolling.";
                return false;
            }

            if (_session.PendingRerollResult != null
                && choice?.SkillCheck?.AcceptDiscardReroll is bool acceptDiscard)
            {
                if (acceptDiscard)
                {
                    var gearId = choice.SkillCheck.DiscardRerollGearId
                        ?? AbilityDispatcher.FindDiscardToRerollGear(
                            game, player, _session.PendingRerollResult.Check.Skill);
                    if (gearId == null
                        || !GearCarriage.TryDiscardGear(player, gearId, out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        _session.NestedSkillTreeDetails = null;
                        return false;
                    }
                    check = _session.PendingRerollResult.Check.RerollKeepingBribes(
                        player, rng ?? new SystemRng(), _session.PendingRerollResult,
                        game, AbilityContext.Flying, onlyCrewIds: giftedCrewIds,
                        extraDice: giftedExtraSkill);
                }
                else
                    check = _session.PendingRerollResult;
                _session.PendingRerollResult = null;
                _session.PendingRerollOptionIndex = -1;
                _session.PendingRerollResolveChoice = null;
                RememberSkill(check);
            }
            else if (_session.PendingRerollResult != null && choice?.SkillCheck?.AcceptReroll is bool acceptReroll)
            {
                check = acceptReroll
                    ? _session.PendingRerollResult.Check.RerollKeepingBribes(
                        player, rng ?? new SystemRng(), _session.PendingRerollResult,
                        game, AbilityContext.Flying, onlyCrewIds: giftedCrewIds,
                        extraDice: giftedExtraSkill)
                    : _session.PendingRerollResult;
                _session.PendingRerollResult = null;
                RememberSkill(check);

                if (AbilityDispatcher.NeedsDiscardToRerollChoice(
                        game, player, check.Check.Skill, choice?.SkillCheck))
                {
                    var gearId = AbilityDispatcher.FindDiscardToRerollGear(
                        game, player, check.Check.Skill)!;
                    _session.PendingRerollResult = check;
                    _session.PendingRerollOptionIndex = optionIndex;
                    _session.PendingRerollResolveChoice = choice;
                    if (!SkillCheck.TrySuspendDiscardToReroll(game, player, gearId, out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        _session.NestedSkillTreeDetails = null;
                        return false;
                    }
                    error = "Choose whether to discard gear to re-roll this Fight test.";
                    return false;
                }
            }
            else
            {
                if (!nestedSkill.TryResolve(
                    player,
                    rng ?? new SystemRng(),
                    out check,
                    out error,
                    choice?.SkillCheck,
                    game,
                    AbilityContext.Flying,
                    onlyCrewIds: giftedCrewIds,
                    extraDice: giftedExtraSkill))
                {
                    _session.NestedSkillTreeDetails = null;
                    return false;
                }

                RememberSkill(check);

                if (AbilityDispatcher.NeedsSkillRerollChoice(
                        player, nestedSkill.Skill, choice?.SkillCheck))
                {
                    _session.PendingRerollResult = check;
                    _session.PendingRerollOptionIndex = optionIndex;
                    _session.PendingRerollResolveChoice = choice;
                    if (!SkillCheck.TrySuspendSkillReroll(
                            game,
                            player,
                            contextId: BuildNavPayContext(FaceUp!.Card.Id, optionIndex),
                            out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        _session.NestedSkillTreeDetails = null;
                        return false;
                    }
                    error = "Choose whether to re-roll this skill test.";
                    return false;
                }

                if (AbilityDispatcher.NeedsDiscardToRerollChoice(
                        game, player, nestedSkill.Skill, choice?.SkillCheck))
                {
                    var gearId = AbilityDispatcher.FindDiscardToRerollGear(
                        game, player, nestedSkill.Skill)!;
                    _session.PendingRerollResult = check;
                    _session.PendingRerollOptionIndex = optionIndex;
                    _session.PendingRerollResolveChoice = choice;
                    if (!SkillCheck.TrySuspendDiscardToReroll(game, player, gearId, out error))
                    {
                        _session.PendingRerollResult = null;
                        _session.PendingRerollOptionIndex = -1;
                        _session.PendingRerollResolveChoice = null;
                        _session.NestedSkillTreeDetails = null;
                        return false;
                    }
                    error = "Choose whether to discard gear to re-roll this Fight test.";
                    return false;
                }
            }

            bandText = SkillCheck.BandText(nestedDetails, check!.Total);
            bandEffects = WrapSharedAsNav(ParseSharedEffectsFromText(bandText));
            outcome = SkillCheck.OutcomeFor(nestedDetails, check.Success);
            RememberSkill(check, bandText, setBand: true);
            _session.NestedSkillTreeDetails = null;
            return true;
        }

        private static int PlannedSkillBandKillCount(
            string? bandText,
            IReadOnlyList<NavEffect>? bandEffects)
        {
            var structured = CardEffectApplicator.PlannedKillCount(ExtractShared(bandEffects));
            if (structured > 0)
                return structured;
            if (string.IsNullOrWhiteSpace(bandText) || IsNestedSkillTreeStub(bandText))
                return 0;
            var kill = KillCrewCount.Match(bandText);
            if (!kill.Success)
                return 0;
            return kill.Groups[1].Success ? int.Parse(kill.Groups[1].Value) : 1;
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.GiftedSkill"/> on a Nav Skill Test.
        /// FAQ 4.1 p.1: Gifted after the option, before the test.
        /// </summary>
        public bool TryResumeGiftedSkill(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.GiftedSkill,
                    StringComparison.Ordinal))
            {
                error = "No Gifted skill choice is pending.";
                return false;
            }

            if (!TryParseGiftedSkillOption(submission.SelectedOptionId, out var skill))
            {
                error = "Choose Fight, Tech, or Negotiate for River's Gifted roll.";
                return false;
            }

            var optionIndex = _session.PendingGiftedOptionIndex;
            if (optionIndex < 0)
            {
                error = "Nav Gifted context is missing the option index.";
                return false;
            }

            var choice = _session.PendingGiftedResolveChoice ?? new NavResolveChoice();
            choice.GiftedSkill = skill;

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            _session.PendingGiftedOptionIndex = -1;
            _session.PendingGiftedResolveChoice = null;
            _session.ResumingGifted = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingGifted = false;
            }
        }

        /// <summary>
        /// FAQ 4.1 p.1 / River card: Before each Test, roll Gifted.
        /// Band 1–2 Returns River to Ship for this test (her skills and carried Gear do not count).
        /// </summary>
        private bool TryEnsureNavGifted(
            GameState game,
            PlayerState player,
            int optionIndex,
            SkillCheck skillCheck,
            NavResolveChoice? choice,
            IRng? rng,
            out int extraSkill,
            out IReadOnlyCollection<string>? onlyCrewIds,
            out string? error)
        {
            extraSkill = 0;
            onlyCrewIds = GiftedCrewFilter(player);
            error = null;
            choice ??= new NavResolveChoice();

            if (_session.FrozenGifted != null)
            {
                if (_session.FrozenGifted.NeedsSkillChoice)
                {
                    if (choice.GiftedSkill == null)
                    {
                        if (!TrySuspendNavGiftedSkill(game, player, optionIndex, choice, out error))
                            return false;
                        error = "Choose a Skill for River's Gifted roll.";
                        return false;
                    }
                    _session.FrozenGifted = GiftedRoll.WithChosenSkill(
                        _session.FrozenGifted, choice.GiftedSkill.Value);
                }
                extraSkill = GiftedRoll.ExtraDiceFor(_session.FrozenGifted, skillCheck.Skill);
                onlyCrewIds = GiftedCrewFilter(player);
                return true;
            }

            if (!GiftedRoll.IsGiftedCrewOnJob(player))
                return true;

            var gifted = GiftedRoll.Roll(
                player,
                rng ?? new SystemRng(),
                choice.GiftedSkill,
                GiftedRoll.RiverTamName,
                AbilityContext.Flying);
            if (gifted.Outcome == GiftedOutcome.ReturnToShip)
            {
                _session.FrozenGifted = gifted;
                _session.GiftedRiverReturned = true;
                onlyCrewIds = GiftedCrewFilter(player);
                return true;
            }

            if (gifted.NeedsSkillChoice)
            {
                _session.FrozenGifted = gifted;
                if (!TrySuspendNavGiftedSkill(game, player, optionIndex, choice, out error))
                    return false;
                error = "Choose a Skill for River's Gifted roll.";
                return false;
            }

            _session.FrozenGifted = gifted;
            extraSkill = GiftedRoll.ExtraDiceFor(gifted, skillCheck.Skill);
            return true;
        }

        private IReadOnlyCollection<string>? GiftedCrewFilter(PlayerState player)
        {
            if (!_session.GiftedRiverReturned)
                return null;
            var ids = new List<string>();
            foreach (var member in player.Roster.Members)
            {
                if (string.Equals(member.Id, GiftedRoll.RiverTamId, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(member.Name, GiftedRoll.RiverTamName, StringComparison.OrdinalIgnoreCase))
                    continue;
                ids.Add(member.Id);
            }
            return ids;
        }

        private bool TrySuspendNavGiftedSkill(
            GameState game,
            PlayerState player,
            int optionIndex,
            NavResolveChoice choice,
            out string? error)
        {
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.GiftedSkill,
                contextId: BuildNavPayContext(FaceUp!.Card.Id, optionIndex),
                options: new[]
                {
                    GiftedSkillOptions.Fight,
                    GiftedSkillOptions.Tech,
                    GiftedSkillOptions.Negotiate
                },
                prompt: "River Gifted: choose Fight, Tech, or Negotiate.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingGiftedOptionIndex = optionIndex;
            _session.PendingGiftedResolveChoice = choice;
            return true;
        }

        private static bool TryParseGiftedSkillOption(string? optionId, out Skill skill)
        {
            skill = default;
            if (string.IsNullOrWhiteSpace(optionId))
                return false;
            if (string.Equals(optionId, GiftedSkillOptions.Fight, StringComparison.OrdinalIgnoreCase))
            {
                skill = Skill.Fight;
                return true;
            }
            if (string.Equals(optionId, GiftedSkillOptions.Tech, StringComparison.OrdinalIgnoreCase))
            {
                skill = Skill.Tech;
                return true;
            }
            if (string.Equals(optionId, GiftedSkillOptions.Negotiate, StringComparison.OrdinalIgnoreCase)
                || string.Equals(optionId, "Talk", StringComparison.OrdinalIgnoreCase))
            {
                skill = Skill.Talk;
                return true;
            }
            return false;
        }

        private static string BuildNavPayContext(string cardId, int optionIndex) =>
            $"{cardId}:{optionIndex}";

        private static bool TryParseNavPayContext(string contextId, out string cardId, out int optionIndex)
        {
            cardId = "";
            optionIndex = -1;
            var split = contextId.LastIndexOf(':');
            if (split <= 0 || split >= contextId.Length - 1)
                return false;
            cardId = contextId.Substring(0, split);
            return int.TryParse(contextId.Substring(split + 1), out optionIndex);
        }

        private static readonly Regex RequiresClause = new Regex(
            @"Requires\s*:?\s*([^.;]+?)(?=\s*(?:--|:|\.|$))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SpendAmount = new Regex(
            @"Spend\s+(\d+)\s+(Parts?|Fuel|Cargo)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoadingFugitives = new Regex(
            @"Loading\s+(\d+)\s+Fugitives",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MoralCrewNeed = new Regex(
            @"(\d+)\s+or more Moral Crew",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static bool TryApplyRequiresAndCosts(
            GameState game,
            string details,
            ref FlightOutcome outcome,
            NavResolveChoice? choice,
            out bool needsPayOrDecline,
            out string? error)
        {
            error = null;
            needsPayOrDecline = false;
            var player = game.CurrentPlayer;
            var text = details ?? "";
            var skipGenericFuelSpend = false;
            var skipGenericPartsSpend = false;

            // Nav Hazard: "If you have Pilot, Keep Flying. Otherwise: Spend 1 Fuel, Keep Flying."
            if (IsPilotOrSpendFuel(text))
            {
                skipGenericFuelSpend = true;
                if (!MisbehaveResolver.HasTag(game, player, "Pilot"))
                {
                    if (player.Fuel < 1)
                    {
                        error = "Not enough fuel.";
                        return false;
                    }
                    player.Fuel -= 1;
                }
            }

            // "Spend 1 Part to Keep Flying. Otherwise, Full Stop."
            // Printed pay-vs-decline: when Parts are available, suspend unless PayNavCost is set.
            if (IsSpendPartToKeepFlyingOtherwise(text))
            {
                skipGenericPartsSpend = true;
                if (player.Parts >= 1)
                {
                    if (choice?.PayNavCost == true)
                    {
                        player.Parts -= 1;
                        outcome = FlightOutcome.KeepFlying;
                    }
                    else if (choice?.PayNavCost == false)
                    {
                        outcome = FlightOutcome.FullStop;
                    }
                    else
                    {
                        needsPayOrDecline = true;
                        error = "Pay Nav cost or decline to Full Stop.";
                        return false;
                    }
                }
                else
                {
                    outcome = FlightOutcome.FullStop;
                }
            }

            if (!TryMeetRequires(game, player, text, choice, out var discardCrewId, out error))
                return false;

            if (!TryApplySpends(player, text, skipGenericFuelSpend, skipGenericPartsSpend, out error))
                return false;

            if (discardCrewId != null)
            {
                if (!player.Roster.TryDismiss(discardCrewId, out error))
                    return false;
            }

            // Entanglements etc.: Take $ outside skill bands. Skill-check Take $ is band-applied.
            if (Contains(text, "Take $") && !SkillCheck.TryParse(text, out _))
            {
                var take = Regex.Match(text, @"Take\s+\$(\d+)", RegexOptions.IgnoreCase);
                if (take.Success)
                    player.Cash += int.Parse(take.Groups[1].Value);
            }

            // Resource-gated Conditional (no skill check) is resolved above; leftover Conditional → Keep Flying.
            if (outcome == FlightOutcome.Conditional)
                outcome = FlightOutcome.KeepFlying;

            return true;
        }

        private static bool IsPilotOrSpendFuel(string details) =>
            Contains(details, "If you have Pilot")
            && Contains(details, "Otherwise")
            && Contains(details, "Spend 1 Fuel");

        private static bool IsSpendPartToKeepFlyingOtherwise(string details) =>
            Contains(details, "Spend 1 Part to Keep Flying")
            && Contains(details, "Otherwise")
            && Contains(details, "Full Stop");

        private static bool TryMeetRequires(
            GameState game,
            PlayerState player,
            string details,
            NavResolveChoice? choice,
            out string? discardCrewId,
            out string? error)
        {
            error = null;
            discardCrewId = null;
            var match = RequiresClause.Match(details);
            if (!match.Success)
                return true;

            var need = match.Groups[1].Value.Trim();

            if (Contains(need, "Pilot and Mechanic"))
            {
                if (!MisbehaveResolver.HasTag(game, player, "Pilot")
                    || !MisbehaveResolver.HasTag(game, player, "Mechanic"))
                {
                    error = "Requires Pilot and Mechanic.";
                    return false;
                }
                return true;
            }

            var moral = MoralCrewNeed.Match(need);
            if (moral.Success)
            {
                var n = int.Parse(moral.Groups[1].Value);
                if (player.Roster.MoralCount < n)
                {
                    error = $"Requires {n} or more Moral Crew.";
                    return false;
                }
                return true;
            }

            if (Contains(need, "Discarding 1 Crew") || Contains(need, "Discarding one Crew"))
            {
                if (choice == null || string.IsNullOrWhiteSpace(choice.DiscardCrewId))
                {
                    error = "Requires Discarding 1 Crew.";
                    return false;
                }
                var member = player.Roster.Find(choice.DiscardCrewId!);
                if (member == null)
                {
                    error = "That crew is not on the ship.";
                    return false;
                }
                if (member.IsLeader)
                {
                    error = "Cannot dismiss your Leader.";
                    return false;
                }
                discardCrewId = member.Id;
                return true;
            }

            var fugitives = LoadingFugitives.Match(need);
            if (fugitives.Success)
            {
                var n = int.Parse(fugitives.Groups[1].Value);
                if (!HoldSpace.Fits(player, addFugitives: n))
                {
                    error = $"Requires Loading {n} Fugitives (not enough hold space).";
                    return false;
                }
                // Actual load is a salvage effect (separate slice). Gate only.
                return true;
            }

            if (TryParseSolidNeed(need, out var contactName))
            {
                if (!HasSolidWith(game, player, contactName))
                {
                    error = $"Requires Solid {contactName}.";
                    return false;
                }
                return true;
            }

            // Single keyword / profession / gear (Pilot, Mechanic, Soldier, Medic, Fake ID, …)
            var tag = need.Trim().TrimEnd(':').Trim();
            if (!MisbehaveResolver.HasTag(game, player, tag))
            {
                error = $"Requires {tag}.";
                return false;
            }
            return true;
        }

        private static bool TryParseSolidNeed(string need, out string contactName)
        {
            contactName = "";
            var with = Regex.Match(need, @"Solid\s+with\s+(.+)$", RegexOptions.IgnoreCase);
            if (with.Success)
            {
                contactName = with.Groups[1].Value.Trim();
                return contactName.Length > 0;
            }
            var harken = Regex.Match(
                need,
                @"Solid(?:\s+Rep)?\s+(?:with\s+)?(Harken)\s*(?:Rep)?",
                RegexOptions.IgnoreCase);
            if (harken.Success)
            {
                contactName = "Harken";
                return true;
            }
            return false;
        }

        private static bool TryApplySpends(
            PlayerState player,
            string details,
            bool skipFuel,
            bool skipParts,
            out string? error)
        {
            error = null;
            foreach (Match match in SpendAmount.Matches(details))
            {
                var amount = int.Parse(match.Groups[1].Value);
                var kind = match.Groups[2].Value;
                if (kind.StartsWith("Part", StringComparison.OrdinalIgnoreCase))
                {
                    if (skipParts)
                        continue;
                    if (player.Parts < amount)
                    {
                        error = amount == 1 ? "Not enough parts." : $"Need {amount} Parts.";
                        return false;
                    }
                    player.Parts -= amount;
                }
                else if (kind.Equals("Fuel", StringComparison.OrdinalIgnoreCase))
                {
                    if (skipFuel)
                        continue;
                    if (player.Fuel < amount)
                    {
                        error = "Not enough fuel.";
                        return false;
                    }
                    player.Fuel -= amount;
                }
                else if (kind.Equals("Cargo", StringComparison.OrdinalIgnoreCase))
                {
                    if (player.Cargo < amount)
                    {
                        error = amount == 1 ? "Not enough cargo." : $"Need {amount} Cargo.";
                        return false;
                    }
                    player.Cargo -= amount;
                }
            }
            return true;
        }

        private static bool HasSolidWith(GameState game, PlayerState player, string contactName)
        {
            if (ActiveAlertRules.CountsAsSolidWith(game, player, contactName))
                return true;
            if (game.Contacts != null && game.Contacts.TryFindByName(contactName, out var contact))
            {
                if (ActiveAlertRules.CountsAsSolidWith(game, player, contact.Id)
                    || ActiveAlertRules.CountsAsSolidWith(game, player, contact.Name))
                    return true;
            }

            if (!ActiveAlertRules.IsHarken(contactName))
                return false;
            foreach (var id in player.SolidWith)
            {
                if (ActiveAlertRules.IsHarken(id)
                    && ActiveAlertRules.CountsAsSolidWith(game, player, id))
                    return true;
            }
            return false;
        }

        private static bool ApplyTokenMoves(
            GameState game,
            DrawnNav drawn,
            NavOption option,
            NavResolveChoice? choice,
            out bool triggersReaverContact,
            out bool triggersCorvetteContact,
            out string? error)
        {
            triggersReaverContact = false;
            triggersCorvetteContact = false;
            error = null;
            var type = drawn.Card.Type ?? "";
            if (type.Equals("Alliance Cruiser", System.StringComparison.OrdinalIgnoreCase)
                || IsNamedAllianceCruiserCard(drawn.Card))
            {
                return ApplyAllianceCruiserTypedCard(game, drawn, option, choice, out error);
            }

            if (type.Equals("Operative's Corvette", System.StringComparison.OrdinalIgnoreCase))
                return ApplyOperativeCorvetteCard(
                    game, drawn, option, choice, out triggersCorvetteContact, out error);

            if (!type.Equals("Reaver Cutter", System.StringComparison.OrdinalIgnoreCase))
                return true;

            return ApplyReaverCutterCard(game, drawn, option, choice, out triggersReaverContact, out error);
        }

        /// <summary>
        /// GF9 p.8 / Director's Cut p.17: named Alliance Cruiser snaps to the drawer;
        /// Alliance Entanglements — drawer moves the Cruiser; Cruiser Patrol — player to the right
        /// moves it 1 Sector within Alliance Space. Only the named card queues Contact / Full Stop.
        /// </summary>
        private static bool ApplyAllianceCruiserTypedCard(
            GameState game,
            DrawnNav drawn,
            NavOption option,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            if (IsNamedAllianceCruiserCard(drawn.Card))
            {
                // Safe Harbor: if the snap Sector is a Haven, player to the right places adjacent.
                if (!HavenRules.TryPlaceAllianceCruiser(
                    game,
                    drawn.SectorId,
                    choice?.AllianceCruiserToSectorId,
                    out error))
                    return false;
                var cruiserSector = game.Tokens.AllianceCruiserSectorId!;
                AllianceCruiserContact.SetHead(game, game.CurrentPlayer.Id, cruiserSector);
                game.BountyDeck?.CycleWantedList(game.RemovedFromPlay);
                game.AllianceAlertDeck?.DrawAndActivate();
                return true;
            }

            var name = drawn.Card.Name ?? "";
            var id = drawn.Card.Id ?? "";
            if (IsCruiserPatrolCard(id, name))
                return ApplyCruiserPatrol(game, choice, out error);
            if (IsAllianceEntanglementsCard(id, name))
                return ApplyAllianceEntanglements(game, option, choice, out error);

            error = $"Unknown Alliance Cruiser-type Nav card '{id}'.";
            return false;
        }

        private static bool IsNamedAllianceCruiserCard(NavCard card)
        {
            var id = card.Id ?? "";
            var name = card.Name ?? "";
            return id.Equals("nav_alliance-cruiser", System.StringComparison.OrdinalIgnoreCase)
                || name.Equals("Alliance Cruiser", System.StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCruiserPatrolCard(string id, string name) =>
            id.Equals("nav_cruiser-patrol", System.StringComparison.OrdinalIgnoreCase)
            || name.Equals("Cruiser Patrol", System.StringComparison.OrdinalIgnoreCase);

        private static bool IsAllianceEntanglementsCard(string id, string name) =>
            id.Equals("nav_alliance-entanglements", System.StringComparison.OrdinalIgnoreCase)
            || name.Equals("Alliance Entanglements", System.StringComparison.OrdinalIgnoreCase);

        private static bool ApplyCruiserPatrol(
            GameState game,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            var destination = choice?.AllianceCruiserToSectorId;
            if (string.IsNullOrWhiteSpace(destination))
            {
                error = "Cruiser Patrol requires a destination sector (player to the right).";
                return false;
            }

            var from = game.Tokens.AllianceCruiserSectorId;
            if (string.IsNullOrEmpty(from))
            {
                error = "Alliance Cruiser is not on the board.";
                return false;
            }

            if (!IsAllianceSpace(game, destination!))
            {
                error = "Cruiser Patrol destination must be within Alliance Space.";
                return false;
            }

            // AllianceAlert.tsv Rapid Response: "+1 extra Sector" on player Alliance-ship moves
            // (not Alliance Contact / named Cruiser snap).
            var maxSectors = 1 + ActiveAlertRules.ExtraAllianceShipMove(game);
            var path = new Pathfinder(game.Map).ShortestPath(from!, destination!);
            if (path == null)
            {
                error = "No path for Cruiser Patrol move.";
                return false;
            }

            var distance = path.Count - 1;
            if (distance < 1 || distance > maxSectors)
            {
                error = maxSectors == 1
                    ? "Cruiser Patrol must move the Cruiser 1 Sector."
                    : $"Cruiser Patrol must move the Cruiser 1 to {maxSectors} Sectors.";
                return false;
            }

            if (!HavenRules.CanChooseCruiserDestination(game, destination!, out error))
                return false;

            game.Tokens = game.Tokens.WithAllianceCruiser(destination);
            // FAQ 4.1 p.14: Outlaws in the Cruiser's new Sector resolve Contact before the flyer continues.
            AllianceCruiserContact.QueueForOutlawsInSector(game, destination!);
            return true;
        }

        private static bool ApplyAllianceEntanglements(
            GameState game,
            NavOption option,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            var destination = choice?.AllianceCruiserToSectorId;
            if (string.IsNullOrWhiteSpace(destination))
            {
                error = "Alliance Entanglements requires a destination sector.";
                return false;
            }

            if (!IsAllianceSpace(game, destination!))
            {
                error = "Alliance Entanglements destination must be an Alliance Sector.";
                return false;
            }

            var details = option.Details ?? "";
            if (RequiresUnoccupiedByFirefly(details) && HasFireflyInSector(game, destination!))
            {
                error = "Alliance Entanglements destination must not be occupied by a Firefly.";
                return false;
            }

            if (RequiresOutlawShipInSector(details) && !HasOutlawShipInSector(game, destination!))
            {
                error = "Alliance Entanglements destination must have an Outlaw Ship.";
                return false;
            }

            if (!HavenRules.CanChooseCruiserDestination(game, destination!, out error))
                return false;

            game.Tokens = game.Tokens.WithAllianceCruiser(destination);
            // FAQ 4.1 p.14: moving the Cruiser onto an Outlaw queues Contact (multi-seat interrupt).
            AllianceCruiserContact.QueueForOutlawsInSector(game, destination!);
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
                if (string.Equals(n, toSectorId, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool RequiresUnoccupiedByFirefly(string details) =>
            Contains(details, "not occupied by a Firefly");

        private static bool RequiresOutlawShipInSector(string details) =>
            Contains(details, "with an Outlaw Ship");

        private static bool HasFireflyInSector(GameState game, string sectorId)
        {
            foreach (var player in game.Players)
            {
                if (string.Equals(player.SectorId, sectorId, System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool HasOutlawShipInSector(GameState game, string sectorId)
        {
            foreach (var player in game.Players)
            {
                if (string.Equals(player.SectorId, sectorId, System.StringComparison.OrdinalIgnoreCase)
                    && AlertTokenRules.IsOutlawShip(player))
                    return true;
            }
            return false;
        }

        private static bool ApplyOperativeCorvetteCard(
            GameState game,
            DrawnNav drawn,
            NavOption option,
            NavResolveChoice? choice,
            out bool triggersCorvetteContact,
            out string? error)
        {
            triggersCorvetteContact = false;
            error = null;
            var destination = choice?.OperativeCorvetteToSectorId;
            if (string.IsNullOrWhiteSpace(destination))
            {
                error = "Operative's Corvette move requires a destination sector.";
                return false;
            }

            if (!TryValidateCorvetteDestination(game, drawn, option.Details ?? "", destination!, out error))
                return false;

            if (!game.Tokens.TryMoveOperativeCorvette(
                destination!,
                out var moved,
                out error,
                choice?.DriveOffReaverToSectorId))
                return false;

            game.Tokens = moved;

            // Contact when Corvette ends its move in an Outlaw Ship's Sector (current player).
            if (string.Equals(game.CurrentPlayer.SectorId, destination, System.StringComparison.OrdinalIgnoreCase)
                && AlertTokenRules.IsOutlawShip(game.CurrentPlayer))
            {
                game.PendingEncounter = TokenKind.OperativeCorvette;
                game.PendingEncounterSectorId = destination;
                triggersCorvetteContact = true;
            }
            return true;
        }

        private static bool TryValidateCorvetteDestination(
            GameState game,
            DrawnNav drawn,
            string details,
            string destination,
            out string? error)
        {
            error = null;
            if (!game.Map.TryGet(destination, out var sector))
            {
                error = $"Unknown sector '{destination}'.";
                return false;
            }

            // Corvette may enter Alliance, Border, or Rim Space (any map sector) — already true for our map.
            if (RequiresUnoccupied(details) && !IsUnoccupiedSector(game, destination))
            {
                error = "Operative's Corvette destination must be unoccupied.";
                return false;
            }

            if (RequiresPlanetary(details) && !sector.IsPlanetary && string.IsNullOrWhiteSpace(sector.Planet))
            {
                error = "Operative's Corvette destination must be a Planetary Sector.";
                return false;
            }

            if (RequiresAdjacentToDraw(details))
            {
                var adjacent = false;
                foreach (var n in game.Map.Neighbors(drawn.SectorId))
                {
                    if (string.Equals(n, destination, System.StringComparison.OrdinalIgnoreCase))
                    {
                        adjacent = true;
                        break;
                    }
                }
                if (!adjacent)
                {
                    error = "Operative's Corvette destination must be adjacent to your current location.";
                    return false;
                }
            }

            if (RequiresOneOrTwoSectors(details))
            {
                var from = game.Tokens.OperativeCorvetteSectorId;
                if (string.IsNullOrEmpty(from))
                {
                    error = "Operative's Corvette is not on the board.";
                    return false;
                }
                var path = new Pathfinder(game.Map).ShortestPath(from!, destination);
                if (path == null)
                {
                    error = "No path for Operative's Corvette move.";
                    return false;
                }
                // Printed 1–2; Rapid Response may add one extra Sector (Alliance Ship).
                var maxSectors = 2 + ActiveAlertRules.ExtraAllianceShipMove(game);
                var distance = path.Count - 1;
                if (distance < 1 || distance > maxSectors)
                {
                    error = maxSectors == 2
                        ? "Operative's Corvette must move 1 or 2 Sectors."
                        : $"Operative's Corvette must move 1 to {maxSectors} Sectors.";
                    return false;
                }
            }

            return true;
        }

        private static bool IsUnoccupiedSector(GameState game, string sectorId)
        {
            if (game.Tokens.EncounterAt(sectorId).HasValue)
                return false;
            foreach (var player in game.Players)
            {
                if (string.Equals(player.SectorId, sectorId, System.StringComparison.OrdinalIgnoreCase))
                    return false;
            }
            return true;
        }

        private static bool RequiresUnoccupied(string details) =>
            Contains(details, "unoccupied");

        private static bool RequiresPlanetary(string details) =>
            Contains(details, "Planetary Sector");

        private static bool RequiresAdjacentToDraw(string details) =>
            Contains(details, "adjacent to your current location");

        private static bool RequiresOneOrTwoSectors(string details) =>
            Contains(details, "1 or 2 Sectors") || Contains(details, "1 or 2 sectors");

        /// <summary>
        /// Kalidasa / Director's Cut: Reaver Cutter Nav while moving into the Corvette's Sector
        /// is cancelled; reshuffle normally.
        /// </summary>
        private static bool IsReaverCutterCardProtectedByCorvette(GameState game, DrawnNav drawn)
        {
            var type = drawn.Card.Type ?? "";
            var name = drawn.Card.Name ?? "";
            if (!type.Equals("Reaver Cutter", System.StringComparison.OrdinalIgnoreCase)
                && !name.Equals("Reaver Cutter", System.StringComparison.OrdinalIgnoreCase))
                return false;
            var corvette = game.Tokens.OperativeCorvetteSectorId;
            return corvette != null
                && string.Equals(corvette, drawn.SectorId, System.StringComparison.OrdinalIgnoreCase);
        }

        private static bool ApplyReaverCutterCard(
            GameState game,
            DrawnNav drawn,
            NavOption option,
            NavResolveChoice? choice,
            out bool triggersReaverContact,
            out string? error)
        {
            triggersReaverContact = false;
            error = null;
            var details = option.Details ?? "";
            var cardName = drawn.Card.Name ?? "";

            // Named "Reaver Cutter" Nav Card: Cutter moves to the draw sector; Contact if that option applies.
            if (cardName.Equals("Reaver Cutter", System.StringComparison.OrdinalIgnoreCase))
            {
                if (!game.Tokens.TryMoveReaverCutter(
                    drawn.SectorId,
                    out var moved,
                    out error,
                    choice?.ReaverCutterIndex ?? 0,
                    leaveReaverAlertToken: game.UseAlertTokens))
                {
                    // Already occupied by a Reaver: do not move another; still resolve Contact if applicable.
                    // Blue Sun Alert Token note — also matches "already occupied by a Reaver ship".
                    if (game.Tokens.EncounterAt(drawn.SectorId) != TokenKind.ReaverCutter)
                        return false;
                    error = null;
                }
                else
                {
                    game.Tokens = moved;
                }

                if (IsImmediateReaverContactOption(details))
                    triggersReaverContact = true;
                return true;
            }

            // Other Reaver Cutter-type cards (Hunt / Dead Ahead / Bait / Orbit): move without Contact.
            // "If the Cutter moves into your Sector as a result of 'Reavers on the Hunt', do not resolve Reaver Contact yet."
            var destination = choice?.ReaverCutterToSectorId;
            if (string.IsNullOrWhiteSpace(destination) && MovesCutterToDrawSector(details))
                destination = drawn.SectorId;
            if (string.IsNullOrWhiteSpace(destination))
            {
                error = "Reaver Cutter move requires a destination sector.";
                return false;
            }

            var cutterIndex = choice?.ReaverCutterIndex ?? 0;
            if (!TryValidateReaverDestination(game, drawn, details, destination!, cutterIndex, out error))
                return false;

            if (!game.Tokens.TryMoveReaverCutter(
                destination!,
                out var updated,
                out error,
                cutterIndex,
                leaveReaverAlertToken: game.UseAlertTokens))
                return false;
            game.Tokens = updated;
            return true;
        }

        /// <summary>
        /// Enforces printed Reaver Nav destination constraints (mirror of Corvette validators).
        /// FAQ 4.1 p.12: Reaver Ships may never move into Alliance Space; if no legal
        /// Border/Rim destination exists, do not move (caller must not invent a fallback).
        /// </summary>
        private static bool TryValidateReaverDestination(
            GameState game,
            DrawnNav drawn,
            string details,
            string destination,
            int cutterIndex,
            out string? error)
        {
            error = null;
            if (!game.Map.TryGet(destination, out var sector))
            {
                error = $"Unknown sector '{destination}'.";
                return false;
            }

            // FAQ 4.1: "Reaver Ships may never move into Alliance Space, for any reason."
            if (sector.NavRegion == NavRegion.Alliance)
            {
                error = "Reaver Ships may never move into Alliance Space.";
                return false;
            }

            if (RequiresUnoccupiedByFirefly(details) && HasFireflyInSector(game, destination))
            {
                error = "Reaver destination must not be occupied by a Firefly.";
                return false;
            }

            if (RequiresPlanetary(details) && !sector.IsPlanetary && string.IsNullOrWhiteSpace(sector.Planet))
            {
                error = "Reaver destination must be a Planetary Sector.";
                return false;
            }

            if (RequiresAdjacentToDraw(details) && !AreAdjacent(game, drawn.SectorId, destination))
            {
                error = "Reaver destination must be adjacent to your current location.";
                return false;
            }

            if (RequiresBorderSectorOnly(details) && sector.NavRegion != NavRegion.Border)
            {
                error = "Reaver destination must be a Border Sector.";
                return false;
            }

            if (RequiresBorderOrRimSpace(details)
                && sector.NavRegion != NavRegion.Border
                && sector.NavRegion != NavRegion.Rim)
            {
                error = "Reaver destination must be in Border or Rim Space.";
                return false;
            }

            if (RequiresOneSectorMove(details))
            {
                if (cutterIndex < 0 || cutterIndex >= game.Tokens.ReaverCutterSectorIds.Count)
                {
                    error = "Invalid Reaver Cutter index.";
                    return false;
                }

                var from = game.Tokens.ReaverCutterSectorIds[cutterIndex];
                if (!AreAdjacent(game, from, destination))
                {
                    error = "Reaver Ship must move 1 Sector.";
                    return false;
                }

                if (sector.NavRegion != NavRegion.Border && sector.NavRegion != NavRegion.Rim)
                {
                    error = "Reaver destination must be in Border or Rim Space.";
                    return false;
                }
            }

            return true;
        }

        private static bool RequiresBorderSectorOnly(string details) =>
            Contains(details, "any Border Sector")
            || (Contains(details, "Border Sector")
                && !Contains(details, "Rim")
                && !Contains(details, "Planetary Sector"));

        private static bool RequiresBorderOrRimSpace(string details) =>
            Contains(details, "Border or Rim Space")
            || Contains(details, "within Border or Rim Space")
            || Contains(details, "in Border or Rim Space");

        private static bool RequiresOneSectorMove(string details) =>
            Contains(details, "1 Sector within") || Contains(details, "1 sector within");

        private static bool IsImmediateReaverContactOption(string details) =>
            Contains(details, "Kill all Passengers")
            && (Contains(details, "Fight 8") || Contains(details, "Fight 8;"));

        /// <summary>
        /// Snap the Cutter onto the drawer (named Reaver Cutter / Reaver Bait evade option).
        /// FAQ 4.1 p.13 Dead Ahead: "adjacent to your current location" is a destination pick,
        /// not a move onto the draw Sector — the substring "to your current location" must not match.
        /// </summary>
        private static bool MovesCutterToDrawSector(string details)
        {
            // Dead Ahead printed dest is adjacent, not the player's own Sector.
            if (Contains(details, "adjacent to your current location"))
                return false;
            return Contains(details, "to your current location")
                || Contains(details, "to your Sector")
                || Contains(details, "to your sector");
        }

        private static readonly Regex KillCrewCount = new Regex(
            @"Kill\s+(?:(\d+)|a)\s+Crew",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoseOrDiscardFuel = new Regex(
            @"(?:Lose|Discard)\s+(\d+)\s+Fuel",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoseOrDiscardGoods = new Regex(
            @"(?:Lose|Discard)\s+(\d+)\s+Goods",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex DiscardShipUpgradeCount = new Regex(
            @"Discard\s+(\d+)\s+Ship Upgrade",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TakeCash = new Regex(
            @"Take\s+\$(\d+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TakeParts = new Regex(
            @"Take\s+\$\d+\s+and\s+(\d+)\s+Parts|Take\s+(\d+)\s+Parts",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoadGoodsCount = new Regex(
            @"Load\s+(\d+)\s+Goods",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoadTypedGoods = new Regex(
            @"Load\s+(\d+)\s+(Cargo|Contraband|Parts?|Fuel)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoadUpToTyped = new Regex(
            @"Load\s+up\s+to\s+(\d+)\s+(Cargo|Contraband|Parts?|Fuel)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex LoadFuelNoLimit = new Regex(
            @"Load\s+Fuel\s*,?\s*no\s+limit",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SeizeGoodsNotInStash = new Regex(
            @"(\d+)\s+Goods\s+not\s+in\s+Stash\s+are\s+seized",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        /// <summary>
        /// Nested [Fight COP] trees: do not apply Kill/Warrant text without rolling the nested test.
        /// </summary>
        private static bool IsNestedSkillTreeStub(string? bandText) =>
            SkillCheck.IsNestedSkillTree(bandText);

        private static bool CanApplySkillBandEffects(
            GameState game,
            PlayerState player,
            string? bandText,
            IReadOnlyList<NavEffect>? bandEffects,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(bandText) && (bandEffects == null || bandEffects.Count == 0))
                return true;
            if (!string.IsNullOrWhiteSpace(bandText) && IsNestedSkillTreeStub(bandText))
                return true;

            var shared = ResolveSharedBandEffects(bandText, bandEffects);
            var context = NavSharedContext(choice);
            if (!CardEffectApplicator.CanApply(player, shared, context, out error))
                return false;

            var text = bandText ?? "";
            if (!HasTypedSharedLoad(shared)
                && !TryPlanGoodsLoad(player, text, choice, out _, out _, out _, out _, out _, out error))
                return false;

            if (!HasSharedEffect(shared, CardEffectType.LoadParts))
            {
                var parts = PlannedTakeParts(text);
                if (parts > 0 && !HoldSpace.Fits(player, addParts: parts)
                    && !context.SkipLoadIfNoSpace)
                {
                    error = "Not enough cargo/stash space for Parts.";
                    return false;
                }
            }

            if (!TryPlanGoodsSeize(player, text, choice, out _, out _, out _, out _, out _, out error,
                    LocalCount(bandEffects, NavLocalEffectType.SeizeGoodsNotInStash)))
                return false;

            if (!TryPlanLoseOrDiscardGoods(player, text, choice, out _, out _, out _, out _, out _, out error))
                return false;

            if (!CanApplyDiscardShipUpgrade(player, text, choice, out error))
                return false;

            if (!CanApplyDiscardGrab(game, player, text, choice, optional: false, out error))
                return false;

            return true;
        }

        private static bool CanApplyOptionMicroEffects(
            GameState game,
            DrawnNav drawn,
            PlayerState player,
            NavOption option,
            NavResolveChoice? choice,
            bool skillCheckPresent,
            out string? error)
        {
            error = null;
            var text = option.Details ?? "";
            if (IsCustomsStashSeize(text)
                && !TryPlanCustomsStashKeep(player, choice, out _, out _, out error))
                return false;

            var shared = option.HasStructuredEffects
                ? FilterOptionSharedEffects(option.Effects, skillCheckPresent)
                : ParseSharedOptionMicroEffects(text, skillCheckPresent, player, choice);
            var context = NavSharedContext(choice);
            if (!CardEffectApplicator.CanApply(player, shared, context, out error))
                return false;

            // Skill-band Loads are validated in CanApplySkillBandEffects; avoid double-parse.
            if (!skillCheckPresent
                && !HasTypedSharedLoad(shared)
                && !TryPlanGoodsLoad(player, text, choice, out _, out _, out _, out _, out _, out error))
                return false;

            if (!CanApplyBuyOnTheGo(player, text, choice, out error))
                return false;

            if (!CanApplySellParts(player, text, choice, out error))
                return false;

            if (!skillCheckPresent
                && !CanApplyDiscardGrab(game, player, text, choice, optional: true, out error))
                return false;

            if (!CanApplyShipNudge(game, drawn, text, choice, out error))
                return false;

            return true;
        }

        private static bool TryApplySkillBandEffects(
            GameState game,
            PlayerState player,
            string? bandText,
            IReadOnlyList<NavEffect>? bandEffects,
            NavResolveChoice? choice,
            IRng rng,
            out int crewKilled,
            out int warrantsIssued,
            out int fuelLost,
            out int cashGained,
            out int goodsLoaded,
            out int goodsSeized,
            out string? error)
        {
            crewKilled = 0;
            warrantsIssued = 0;
            fuelLost = 0;
            cashGained = 0;
            goodsLoaded = 0;
            goodsSeized = 0;
            error = null;
            if (string.IsNullOrWhiteSpace(bandText) && (bandEffects == null || bandEffects.Count == 0))
                return true;
            if (!string.IsNullOrWhiteSpace(bandText) && IsNestedSkillTreeStub(bandText))
                return true;

            var text = bandText ?? "";
            var shared = ResolveSharedBandEffects(bandText, bandEffects);
            var context = NavSharedContext(choice);
            if (!CardEffectApplicator.TryApply(
                    game, player, shared, rng, context, out var sharedResult, out error))
                return false;

            crewKilled = sharedResult.CrewKilled;
            warrantsIssued = sharedResult.WarrantsIssued;
            cashGained = sharedResult.CashGained;
            goodsLoaded = sharedResult.GoodsLoaded;

            // Nav-only adapters: fuel lose, Goods seize, discard grab.
            // Prefer structured NavLocalEffectType when present (S5); else prose regex.
            // Take/Load Parts and Load N Goods go through shared when parsed.
            var structuredFuel = LocalCount(bandEffects, NavLocalEffectType.LoseFuel);
            if (structuredFuel != null)
            {
                fuelLost = System.Math.Min(structuredFuel.Value, player.Fuel);
                player.Fuel -= fuelLost;
            }
            else
            {
                var fuel = LoseOrDiscardFuel.Match(text);
                if (fuel.Success)
                {
                    var n = int.Parse(fuel.Groups[1].Value);
                    fuelLost = System.Math.Min(n, player.Fuel);
                    player.Fuel -= fuelLost;
                }
            }

            if (!HasSharedEffect(shared, CardEffectType.LoadParts))
            {
                var parts = PlannedTakeParts(text);
                if (parts > 0 && HoldSpace.Fits(player, addParts: parts))
                    player.Parts += parts;
            }

            // Typed Load Cargo/Contraband/Parts/Goods already applied via shared when present.
            if (!HasTypedSharedLoad(shared)
                && TryPlanGoodsLoad(
                    player,
                    text,
                    choice,
                    out var addFuel,
                    out var addParts,
                    out var addCargo,
                    out var addContra,
                    out var loaded,
                    out _))
            {
                player.Fuel += addFuel;
                player.Parts += addParts;
                player.Cargo += addCargo;
                player.Contraband += addContra;
                goodsLoaded += loaded;
            }

            var structuredSeize = LocalCount(bandEffects, NavLocalEffectType.SeizeGoodsNotInStash);
            if (TryPlanGoodsSeize(
                player,
                text,
                choice,
                out var seizeFuel,
                out var seizeParts,
                out var seizeCargo,
                out var seizeContra,
                out var seized,
                out _,
                structuredSeize))
            {
                player.Fuel -= seizeFuel;
                player.Parts -= seizeParts;
                player.Cargo -= seizeCargo;
                player.Contraband -= seizeContra;
                goodsSeized = seized;
            }

            if (TryPlanLoseOrDiscardGoods(
                player,
                text,
                choice,
                out var loseFuel,
                out var loseParts,
                out var loseCargo,
                out var loseContra,
                out var lost,
                out _))
            {
                player.Fuel -= loseFuel;
                player.Parts -= loseParts;
                player.Cargo -= loseCargo;
                player.Contraband -= loseContra;
                goodsSeized += lost;
            }

            TryApplyDiscardShipUpgrade(player, text, choice);
            TryApplyDiscardGrab(game, player, text, choice, optional: false);
            return true;
        }

        /// <summary>
        /// Option-level Moral / free-text Warrant / Customs stash seize / Salvage Load /
        /// Opportunity buy-sell / discard grabs / range / ship-nudge / fuel-coupling
        /// (not skill-band text). When a skill check is present, Warrant Issued and Load are
        /// band-only to avoid double-issue / double-load.
        /// </summary>
        private static bool TryApplyOptionMicroEffects(
            GameState game,
            DrawnNav drawn,
            PlayerState player,
            NavOption option,
            NavResolveChoice? choice,
            bool skillCheckPresent,
            ref int warrantsIssued,
            out int moralDisgruntled,
            out int disgruntledCleared,
            out int contrabandSeized,
            out int fugitivesSeized,
            out int goodsLoaded,
            out string? error)
        {
            moralDisgruntled = 0;
            disgruntledCleared = 0;
            contrabandSeized = 0;
            fugitivesSeized = 0;
            goodsLoaded = 0;
            error = null;
            var text = option.Details ?? "";

            var shared = option.HasStructuredEffects
                ? FilterOptionSharedEffects(option.Effects, skillCheckPresent)
                : ParseSharedOptionMicroEffects(text, skillCheckPresent, player, choice);
            if (shared.Count > 0)
            {
                var context = NavSharedContext(choice);
                if (!CardEffectApplicator.TryApply(
                        game,
                        player,
                        shared,
                        rng: new SystemRng(),
                        context,
                        out var sharedResult,
                        out error))
                    return false;
                warrantsIssued += sharedResult.WarrantsIssued;
                moralDisgruntled += sharedResult.MoralDisgruntled;
                disgruntledCleared += sharedResult.DisgruntledCleared;
                goodsLoaded += sharedResult.GoodsLoaded;
            }

            if (IsCustomsStashSeize(text)
                && TryPlanCustomsStashKeep(player, choice, out var keepContra, out var keepFug, out _))
            {
                // FAQ 4.1 p.14 component class: seize Fugitive Tokens only — not Bound bounty cards.
                contrabandSeized = player.Contraband - keepContra;
                fugitivesSeized = player.Fugitives - keepFug;
                player.Contraband = keepContra;
                player.Fugitives = keepFug;
            }

            if (!skillCheckPresent
                && !HasTypedSharedLoad(shared)
                && TryPlanGoodsLoad(
                    player,
                    text,
                    choice,
                    out var addFuel,
                    out var addParts,
                    out var addCargo,
                    out var addContra,
                    out var loaded,
                    out _))
            {
                player.Fuel += addFuel;
                player.Parts += addParts;
                player.Cargo += addCargo;
                player.Contraband += addContra;
                goodsLoaded += loaded;
            }

            TryApplyBuyOnTheGo(player, text, choice);
            TryApplySellParts(player, text, choice);
            if (!skillCheckPresent)
                TryApplyDiscardGrab(game, player, text, choice, optional: true);
            TryApplyRangeBonus(game, drawn, player, text);
            TryApplyFuelCoupling(game, player, text);
            TryApplyShipNudge(game, drawn, text, choice);
            return true;
        }

        private static CardEffectContext NavSharedContext(NavResolveChoice? choice) =>
            new CardEffectContext(
                CardEffectSource.Nav,
                choice?.Kill,
                enforceHoldSpace: true,
                skipLoadIfNoSpace: true,
                loadGoodsFuel: choice?.LoadGoodsFuel ?? 0,
                loadGoodsParts: choice?.LoadGoodsParts ?? 0,
                loadGoodsCargo: choice?.LoadGoodsCargo ?? 0,
                loadGoodsContraband: choice?.LoadGoodsContraband ?? 0,
                loadAmount: choice != null && choice.LoadAmount >= 0
                    ? choice.LoadAmount
                    : (int?)null);

        private static IReadOnlyList<CardEffect> ResolveSharedBandEffects(
            string? bandText,
            IReadOnlyList<NavEffect>? bandEffects)
        {
            var shared = ExtractShared(bandEffects);
            if (shared.Count > 0)
                return shared;
            return ParseSharedEffectsFromText(bandText);
        }

        private static IReadOnlyList<NavEffect> WrapSharedAsNav(IReadOnlyList<CardEffect> shared)
        {
            if (shared == null || shared.Count == 0)
                return Array.Empty<NavEffect>();
            var list = new List<NavEffect>(shared.Count);
            foreach (var effect in shared)
                list.Add(NavEffect.Of(effect));
            return list;
        }

        private static IReadOnlyList<CardEffect> ExtractShared(IReadOnlyList<NavEffect>? effects)
        {
            if (effects == null || effects.Count == 0)
                return Array.Empty<CardEffect>();
            var list = new List<CardEffect>();
            foreach (var effect in effects)
            {
                if (effect.Shared != null)
                    list.Add(effect.Shared);
            }
            return list;
        }

        private static int? LocalCount(IReadOnlyList<NavEffect>? effects, NavLocalEffectType type)
        {
            if (effects == null)
                return null;
            foreach (var effect in effects)
            {
                if (effect.Is(type))
                    return effect.Count;
            }
            return null;
        }

        private static bool HasTypedSharedLoad(IReadOnlyList<CardEffect> effects)
        {
            foreach (var effect in effects)
            {
                if (effect.Type == CardEffectType.LoadCargo
                    || effect.Type == CardEffectType.LoadContraband
                    || effect.Type == CardEffectType.LoadParts
                    || effect.Type == CardEffectType.LoadGoods
                    || effect.Type == CardEffectType.LoadUpTo)
                    return true;
            }
            return false;
        }

        private static bool HasSharedEffect(IReadOnlyList<CardEffect> effects, CardEffectType type)
        {
            foreach (var effect in effects)
            {
                if (effect.Type == type)
                    return true;
            }
            return false;
        }

        private static IReadOnlyList<CardEffect> FilterOptionSharedEffects(
            IReadOnlyList<NavEffect> effects,
            bool skillCheckPresent)
        {
            // When a skill check is present, Warrant / typed Load / Kill / TakeCash are band-only.
            var filtered = new List<CardEffect>();
            foreach (var effect in effects)
            {
                if (effect.Shared == null)
                    continue;
                if (skillCheckPresent
                    && (effect.Type == CardEffectType.WarrantIssued
                        || effect.Type == CardEffectType.LoadCargo
                        || effect.Type == CardEffectType.LoadContraband
                        || effect.Type == CardEffectType.LoadParts
                        || effect.Type == CardEffectType.LoadGoods
                        || effect.Type == CardEffectType.LoadUpTo
                        || effect.Type == CardEffectType.TakeCash
                        || effect.Type == CardEffectType.KillCrew))
                    continue;
                filtered.Add(effect.Shared);
            }
            return filtered;
        }

        /// <summary>
        /// Intersection effects both Nav and Misbehave apply — parsed from band / option prose
        /// when structured overlays are absent.
        /// </summary>
        private static IReadOnlyList<CardEffect> ParseSharedEffectsFromText(string? text)
        {
            var effects = new List<CardEffect>();
            if (string.IsNullOrWhiteSpace(text) || IsNestedSkillTreeStub(text))
                return effects;

            if (Contains(text!, "Warrant Issued"))
                effects.Add(new CardEffect(CardEffectType.WarrantIssued));

            var kill = KillCrewCount.Match(text!);
            if (kill.Success)
            {
                var count = kill.Groups[1].Success ? int.Parse(kill.Groups[1].Value) : 1;
                effects.Add(new CardEffect(CardEffectType.KillCrew, count));
            }

            var cash = TakeCash.Match(text!);
            if (cash.Success)
                effects.Add(new CardEffect(CardEffectType.TakeCash, int.Parse(cash.Groups[1].Value)));

            var goods = LoadGoodsCount.Match(text!);
            if (goods.Success)
                effects.Add(new CardEffect(CardEffectType.LoadGoods, int.Parse(goods.Groups[1].Value)));

            var takeParts = PlannedTakeParts(text!);
            if (takeParts > 0)
                effects.Add(new CardEffect(CardEffectType.LoadParts, takeParts));

            // Load up to N typed (before exact Load N, which does not match "up to").
            foreach (System.Text.RegularExpressions.Match m in LoadUpToTyped.Matches(text!))
            {
                var n = int.Parse(m.Groups[1].Value);
                if (!CardEffectParsing.TryParseLoadKind(m.Groups[2].Value, out var upToKind))
                    continue;
                effects.Add(new CardEffect(CardEffectType.LoadUpTo, n, upToKind));
            }

            // Typed Load Cargo / Contraband / Parts (exact N).
            foreach (System.Text.RegularExpressions.Match m in LoadTypedGoods.Matches(text!))
            {
                var n = int.Parse(m.Groups[1].Value);
                var kind = m.Groups[2].Value;
                if (kind.Equals("Cargo", System.StringComparison.OrdinalIgnoreCase))
                    effects.Add(new CardEffect(CardEffectType.LoadCargo, n));
                else if (kind.Equals("Contraband", System.StringComparison.OrdinalIgnoreCase))
                    effects.Add(new CardEffect(CardEffectType.LoadContraband, n));
                else if (kind.StartsWith("Part", System.StringComparison.OrdinalIgnoreCase)
                         && takeParts == 0)
                    effects.Add(new CardEffect(CardEffectType.LoadParts, n));
            }

            if (IsDisgruntleMoral(text!))
                effects.Add(new CardEffect(CardEffectType.DisgruntleMoral));

            if (Contains(text!, "Remove Disgruntled from all Moral Crew")
                && !Contains(text!, "Remove Disgruntled from all Crew"))
                effects.Add(new CardEffect(CardEffectType.ClearDisgruntledMoral));
            else if (Contains(text!, "Remove Disgruntled from all Crew"))
                effects.Add(new CardEffect(CardEffectType.ClearDisgruntled));

            return effects;
        }

        private static IReadOnlyList<CardEffect> ParseSharedOptionMicroEffects(
            string text,
            bool skillCheckPresent,
            PlayerState player,
            NavResolveChoice? choice)
        {
            var effects = new List<CardEffect>();
            if (IsDisgruntleMoral(text))
                effects.Add(new CardEffect(CardEffectType.DisgruntleMoral));

            if (Contains(text, "Remove Disgruntled from all Moral Crew")
                && !Contains(text, "Remove Disgruntled from all Crew"))
                effects.Add(new CardEffect(CardEffectType.ClearDisgruntledMoral));
            else if (Contains(text, "Remove Disgruntled from all Crew"))
                effects.Add(new CardEffect(CardEffectType.ClearDisgruntled));

            if (!skillCheckPresent && ShouldIssueWarrant(text, player, choice))
                effects.Add(new CardEffect(CardEffectType.WarrantIssued));

            // Option-level "Load up to N Parts" (Hollowed Out Space-Liner) — not skill-band Loads.
            if (!skillCheckPresent)
            {
                foreach (System.Text.RegularExpressions.Match m in LoadUpToTyped.Matches(text))
                {
                    var n = int.Parse(m.Groups[1].Value);
                    if (!CardEffectParsing.TryParseLoadKind(m.Groups[2].Value, out var upToKind))
                        continue;
                    effects.Add(new CardEffect(CardEffectType.LoadUpTo, n, upToKind));
                }
            }

            return effects;
        }

        private static bool IsDisgruntleMoral(string text) =>
            Contains(text, "Moral Crew become Disgruntled")
            || Contains(text, "Disgruntle all Moral Crew")
            || Contains(text, "All Moral Crew are Disgruntled");

        private static bool IsCustomsStashSeize(string text) =>
            Contains(text, "not in your Stash are seized")
            || (Contains(text, "Contraband")
                && Contains(text, "Fugitives")
                && Contains(text, "not in your Stash")
                && Contains(text, "seized"));

        private static bool ShouldIssueWarrant(string text, PlayerState player, NavResolveChoice? choice)
        {
            if (!Contains(text, "Warrant Issued"))
                return false;
            // Regulated Salvage: Warrant only on Otherwise (not when using FAKE ID cargo path).
            if (IsFakeIdSalvageBranch(text))
                return choice?.UseFakeIdSalvage == false;
            if (Contains(text, "If you are an Outlaw Ship"))
                return AlertTokenRules.IsOutlawShip(player);
            return true;
        }

        private static bool TryPlanCustomsStashKeep(
            PlayerState player,
            NavResolveChoice? choice,
            out int keepContraband,
            out int keepFugitives,
            out string? error)
        {
            error = null;
            keepContraband = 0;
            keepFugitives = 0;
            var stash = System.Math.Max(0, player.StashHold);
            var total = player.Contraband + player.Fugitives;
            var keep = System.Math.Min(total, stash);

            var choiceContra = choice?.KeepInStashContraband ?? -1;
            var choiceFug = choice?.KeepInStashFugitives ?? -1;
            if (choiceContra >= 0 || choiceFug >= 0)
            {
                keepContraband = System.Math.Max(0, choiceContra);
                keepFugitives = System.Math.Max(0, choiceFug);
                if (keepContraband > player.Contraband || keepFugitives > player.Fugitives)
                {
                    error = "Stash keep exceeds Contraband or Fugitives on board.";
                    return false;
                }
                if (keepContraband + keepFugitives != keep)
                {
                    error = $"Customs stash keep must total {keep} (StashHold {stash}).";
                    return false;
                }
                return true;
            }

            // Auto-pack: protect Contraband first, then Fugitives (Corvette-style free rearrange).
            keepContraband = System.Math.Min(player.Contraband, keep);
            keepFugitives = keep - keepContraband;
            return true;
        }

        private static bool TryPlanGoodsSeize(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out int seizeFuel,
            out int seizeParts,
            out int seizeCargo,
            out int seizeContra,
            out int seized,
            out string? error,
            int? structuredCount = null)
        {
            seizeFuel = 0;
            seizeParts = 0;
            seizeCargo = 0;
            seizeContra = 0;
            seized = 0;
            error = null;

            int n;
            if (structuredCount != null)
            {
                n = structuredCount.Value;
            }
            else
            {
                var match = SeizeGoodsNotInStash.Match(text);
                if (!match.Success)
                    return true;
                n = int.Parse(match.Groups[1].Value);
            }

            var unprotected = GoodsTokensNotInStash(player);
            var toSeize = System.Math.Min(n, unprotected);
            if (toSeize <= 0)
                return true;

            var choiceFuel = choice?.SeizeGoodsFuel ?? -1;
            var choiceParts = choice?.SeizeGoodsParts ?? -1;
            var choiceCargo = choice?.SeizeGoodsCargo ?? -1;
            var choiceContra = choice?.SeizeGoodsContraband ?? -1;
            if (choiceFuel >= 0 || choiceParts >= 0 || choiceCargo >= 0 || choiceContra >= 0)
            {
                seizeFuel = System.Math.Max(0, choiceFuel);
                seizeParts = System.Math.Max(0, choiceParts);
                seizeCargo = System.Math.Max(0, choiceCargo);
                seizeContra = System.Math.Max(0, choiceContra);
                var sum = seizeFuel + seizeParts + seizeCargo + seizeContra;
                if (sum != toSeize)
                {
                    error = $"Seize {toSeize} Goods requires a Goods composition choice totaling {toSeize}.";
                    return false;
                }
                if (seizeFuel > player.Fuel
                    || seizeParts > player.Parts
                    || seizeCargo > player.Cargo
                    || seizeContra > player.Contraband)
                {
                    error = "Seize Goods exceeds tokens on board.";
                    return false;
                }
                if (!CanRemoveFromUnprotected(player, seizeFuel, seizeParts, seizeCargo, seizeContra))
                {
                    error = "Cannot seize Goods protected in Stash.";
                    return false;
                }
                seized = toSeize;
                return true;
            }

            AutoSeizeUnprotectedGoods(
                player,
                toSeize,
                out seizeFuel,
                out seizeParts,
                out seizeCargo,
                out seizeContra);
            seized = seizeFuel + seizeParts + seizeCargo + seizeContra;
            return true;
        }

        /// <summary>
        /// Lose/Discard N Goods (nested Fight bands): any Fuel/Parts/Cargo/Contraband mix totaling N.
        /// </summary>
        private static bool TryPlanLoseOrDiscardGoods(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out int loseFuel,
            out int loseParts,
            out int loseCargo,
            out int loseContra,
            out int lost,
            out string? error)
        {
            loseFuel = 0;
            loseParts = 0;
            loseCargo = 0;
            loseContra = 0;
            lost = 0;
            error = null;

            var match = LoseOrDiscardGoods.Match(text);
            if (!match.Success)
                return true;

            var n = int.Parse(match.Groups[1].Value);
            var available = player.Fuel + player.Parts + player.Cargo + player.Contraband;
            var toLose = System.Math.Min(n, available);
            if (toLose <= 0)
                return true;

            var choiceFuel = choice?.SeizeGoodsFuel ?? -1;
            var choiceParts = choice?.SeizeGoodsParts ?? -1;
            var choiceCargo = choice?.SeizeGoodsCargo ?? -1;
            var choiceContra = choice?.SeizeGoodsContraband ?? -1;
            if (choiceFuel >= 0 || choiceParts >= 0 || choiceCargo >= 0 || choiceContra >= 0)
            {
                loseFuel = System.Math.Max(0, choiceFuel);
                loseParts = System.Math.Max(0, choiceParts);
                loseCargo = System.Math.Max(0, choiceCargo);
                loseContra = System.Math.Max(0, choiceContra);
                var sum = loseFuel + loseParts + loseCargo + loseContra;
                if (sum != toLose)
                {
                    error = $"Lose/Discard {toLose} Goods requires a Goods composition totaling {toLose}.";
                    return false;
                }
                if (loseFuel > player.Fuel
                    || loseParts > player.Parts
                    || loseCargo > player.Cargo
                    || loseContra > player.Contraband)
                {
                    error = "Lose/Discard Goods exceeds tokens on board.";
                    return false;
                }
                lost = toLose;
                return true;
            }

            // Auto order when thin hook unset and no PendingChoice path (tests with empty choice).
            AutoLoseGoods(player, toLose, out loseFuel, out loseParts, out loseCargo, out loseContra);
            lost = loseFuel + loseParts + loseCargo + loseContra;
            return true;
        }

        private static void AutoLoseGoods(
            PlayerState player,
            int count,
            out int fuel,
            out int parts,
            out int cargo,
            out int contra)
        {
            fuel = 0;
            parts = 0;
            cargo = 0;
            contra = 0;
            var remaining = count;
            var takeFuel = System.Math.Min(remaining, player.Fuel);
            fuel = takeFuel;
            remaining -= takeFuel;
            var takeParts = System.Math.Min(remaining, player.Parts);
            parts = takeParts;
            remaining -= takeParts;
            var takeCargo = System.Math.Min(remaining, player.Cargo);
            cargo = takeCargo;
            remaining -= takeCargo;
            contra = System.Math.Min(remaining, player.Contraband);
        }

        private static bool NeedsDiscardShipUpgradeChoice(
            PlayerState player,
            string? bandText,
            NavResolveChoice? choice)
        {
            if (string.IsNullOrWhiteSpace(bandText))
                return false;
            var match = DiscardShipUpgradeCount.Match(bandText);
            if (!match.Success)
                return false;
            var n = int.Parse(match.Groups[1].Value);
            if (n <= 0 || player.ShipUpgrades.Count == 0)
                return false; // "if able"
            if (!string.IsNullOrWhiteSpace(choice?.DiscardShipUpgradeId))
                return false;
            // Single upgrade: auto-pick in apply path; only suspend when the player must choose.
            return player.ShipUpgrades.Count > 1 || n > 1;
        }

        private bool TrySuspendDiscardShipUpgrade(
            GameState game,
            int optionIndex,
            NavResolveChoice? choice,
            out string? error)
        {
            var options = new List<string>(game.CurrentPlayer.ShipUpgrades);
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.DiscardShipUpgrade,
                contextId: "1",
                options: options,
                prompt: "Choose which Ship Upgrade to discard.");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingDiscardShipUpgradeOptionIndex = optionIndex;
            _session.PendingDiscardShipUpgradeResolveChoice = choice;
            return true;
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.DiscardShipUpgrade"/>.
        /// </summary>
        public bool TryResumeDiscardShipUpgrade(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.DiscardShipUpgrade,
                    StringComparison.Ordinal))
            {
                error = "No Ship Upgrade discard choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingDiscardShipUpgradeOptionIndex;
            if (optionIndex < 0)
            {
                error = "Discard Ship Upgrade context is missing the option index.";
                return false;
            }

            var upgradeId = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(upgradeId)
                || game.PendingChoice.Options == null
                || !ContainsOption(game.PendingChoice.Options, upgradeId!))
            {
                error = "Choose a legal Ship Upgrade to discard.";
                return false;
            }

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            var choice = _session.PendingDiscardShipUpgradeResolveChoice ?? new NavResolveChoice();
            choice.DiscardShipUpgradeId = upgradeId;
            _session.PendingDiscardShipUpgradeOptionIndex = -1;
            _session.PendingDiscardShipUpgradeResolveChoice = null;
            _session.ResumingDiscardShipUpgrade = true;
            _session.ResumingKillVictims = _session.FrozenSkillReady;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingDiscardShipUpgrade = false;
                _session.ResumingKillVictims = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.NavDiscardGrab"/>.
        /// FAQ 4.1: Drive Cores are not Ship Upgrades — Options never include cores.
        /// </summary>
        public bool TryResumeDiscardGrab(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.NavDiscardGrab,
                    StringComparison.Ordinal))
            {
                error = "No discard-pile grab choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingDiscardGrabOptionIndex;
            if (optionIndex < 0)
            {
                error = "Discard-pile grab context is missing the option index.";
                return false;
            }

            var selected = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(selected)
                || game.PendingChoice.Options == null
                || !ContainsOption(game.PendingChoice.Options, selected!))
            {
                error = "Choose a legal discard-pile card, or Decline.";
                return false;
            }

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            var choice = _session.PendingDiscardGrabResolveChoice ?? new NavResolveChoice();
            if (string.Equals(selected, NavDiscardGrabOptions.Decline, StringComparison.OrdinalIgnoreCase))
            {
                choice.DeclineDiscardGrab = true;
                choice.TakeFromDiscardCardId = null;
            }
            else
            {
                choice.TakeFromDiscardCardId = selected;
                choice.DeclineDiscardGrab = false;
            }

            _session.PendingDiscardGrabOptionIndex = -1;
            _session.PendingDiscardGrabResolveChoice = null;
            _session.ResumingDiscardGrab = true;
            _session.ResumingKillVictims = _session.FrozenSkillReady;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingDiscardGrab = false;
                _session.ResumingKillVictims = false;
            }
        }

        /// <summary>
        /// Resume after <see cref="PendingChoiceKinds.NavSellParts"/>.
        /// Printed: "You may sell up to 3 Parts for $500 per Part."
        /// </summary>
        public bool TryResumeSellParts(
            GameState game,
            ChoiceSubmission submission,
            out NavResolution? resolution,
            out string? error,
            IRng? rng = null)
        {
            resolution = null;
            error = null;
            if (FaceUp == null)
            {
                error = "No Nav card is face up.";
                return false;
            }
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.NavSellParts,
                    StringComparison.Ordinal))
            {
                error = "No sell-Parts choice is pending.";
                return false;
            }

            var optionIndex = _session.PendingSellPartsOptionIndex;
            if (optionIndex < 0)
            {
                error = "Sell Parts context is missing the option index.";
                return false;
            }

            var selected = submission.SelectedOptionId ?? submission.Value;
            if (string.IsNullOrWhiteSpace(selected)
                || game.PendingChoice.Options == null
                || !ContainsOption(game.PendingChoice.Options, selected!))
            {
                error = "Choose how many Parts to sell, or Decline.";
                return false;
            }

            int sell;
            if (string.Equals(selected, NavSellPartsOptions.Decline, StringComparison.OrdinalIgnoreCase))
                sell = 0;
            else if (!int.TryParse(selected, out sell) || sell < 0)
            {
                error = "Sell Parts choice must be Decline or a count.";
                return false;
            }

            if (!game.TrySubmitChoice(game.CurrentPlayer.Id, submission, out _, out error))
                return false;

            var choice = _session.PendingSellPartsResolveChoice ?? new NavResolveChoice();
            choice.SellParts = sell;

            _session.PendingSellPartsOptionIndex = -1;
            _session.PendingSellPartsResolveChoice = null;
            _session.ResumingSellParts = true;
            try
            {
                return TryResolve(game, optionIndex, out resolution, out error, rng, choice);
            }
            finally
            {
                _session.ResumingSellParts = false;
            }
        }

        private static bool ContainsOption(IReadOnlyList<string> options, string id)
        {
            foreach (var option in options)
            {
                if (string.Equals(option, id, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        private static bool CanApplyDiscardShipUpgrade(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            var match = DiscardShipUpgradeCount.Match(text);
            if (!match.Success)
                return true;
            var n = int.Parse(match.Groups[1].Value);
            if (n <= 0 || player.ShipUpgrades.Count == 0)
                return true; // if able
            if (player.ShipUpgrades.Count == 1)
                return true;
            if (string.IsNullOrWhiteSpace(choice?.DiscardShipUpgradeId))
            {
                error = "Choose which Ship Upgrade to discard.";
                return false;
            }
            foreach (var id in player.ShipUpgrades)
            {
                if (string.Equals(id, choice!.DiscardShipUpgradeId, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            error = "Chosen Ship Upgrade is not installed.";
            return false;
        }

        private static void TryApplyDiscardShipUpgrade(
            PlayerState player,
            string text,
            NavResolveChoice? choice)
        {
            var match = DiscardShipUpgradeCount.Match(text);
            if (!match.Success)
                return;
            var n = int.Parse(match.Groups[1].Value);
            if (n <= 0 || player.ShipUpgrades.Count == 0)
                return;

            if (!string.IsNullOrWhiteSpace(choice?.DiscardShipUpgradeId))
            {
                for (var i = 0; i < player.ShipUpgrades.Count; i++)
                {
                    if (string.Equals(
                            player.ShipUpgrades[i],
                            choice!.DiscardShipUpgradeId,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        player.ShipUpgrades.RemoveAt(i);
                        return;
                    }
                }
            }

            // Single upgrade or auto: discard the first installed.
            if (player.ShipUpgrades.Count > 0)
                player.ShipUpgrades.RemoveAt(0);
        }

        /// <summary>
        /// Director's Cut Piracy: Goods = Fuel, Parts, Cargo, Contraband. Free rearrange into Stash;
        /// stash capacity uses Hold packing (2 Fuel/Parts per space).
        /// </summary>
        private static int GoodsTokensNotInStash(PlayerState player)
        {
            var total = player.Fuel + player.Parts + player.Cargo + player.Contraband;
            return System.Math.Max(0, total - MaxGoodsProtectedInStash(player));
        }

        private static int MaxGoodsProtectedInStash(PlayerState player)
        {
            var stash = System.Math.Max(0, player.StashHold);
            if (stash == 0)
                return 0;

            var half = player.Fuel + player.Parts;
            var halfProtected = System.Math.Min(half, stash * HoldSpace.FuelOrPartsPerHold);
            var slotsUsedByHalf = (halfProtected + HoldSpace.FuelOrPartsPerHold - 1) / HoldSpace.FuelOrPartsPerHold;
            var fullSlotsLeft = stash - slotsUsedByHalf;
            var fullProtected = System.Math.Min(
                player.Cargo + player.Contraband,
                System.Math.Max(0, fullSlotsLeft));
            return halfProtected + fullProtected;
        }

        private static void AutoSeizeUnprotectedGoods(
            PlayerState player,
            int toSeize,
            out int seizeFuel,
            out int seizeParts,
            out int seizeCargo,
            out int seizeContra)
        {
            UnprotectedGoods(player, out var openFuel, out var openParts, out var openCargo, out var openContra);
            seizeFuel = 0;
            seizeParts = 0;
            seizeCargo = 0;
            seizeContra = 0;
            var remaining = toSeize;
            // Prefer seizing full-slot Goods first (Contraband, Cargo), then Parts, then Fuel.
            Take(ref remaining, openContra, ref seizeContra);
            Take(ref remaining, openCargo, ref seizeCargo);
            Take(ref remaining, openParts, ref seizeParts);
            Take(ref remaining, openFuel, ref seizeFuel);
        }

        private static void UnprotectedGoods(
            PlayerState player,
            out int openFuel,
            out int openParts,
            out int openCargo,
            out int openContra)
        {
            var stash = System.Math.Max(0, player.StashHold);
            var half = player.Fuel + player.Parts;
            var halfProtected = System.Math.Min(half, stash * HoldSpace.FuelOrPartsPerHold);
            var slotsUsedByHalf = (halfProtected + HoldSpace.FuelOrPartsPerHold - 1) / HoldSpace.FuelOrPartsPerHold;
            var fullSlotsLeft = System.Math.Max(0, stash - slotsUsedByHalf);
            var protectContra = System.Math.Min(player.Contraband, fullSlotsLeft);
            fullSlotsLeft -= protectContra;
            var protectCargo = System.Math.Min(player.Cargo, fullSlotsLeft);
            // Split half-protection across Fuel then Parts.
            var protectFuel = System.Math.Min(player.Fuel, halfProtected);
            var protectParts = System.Math.Min(player.Parts, halfProtected - protectFuel);
            openFuel = player.Fuel - protectFuel;
            openParts = player.Parts - protectParts;
            openCargo = player.Cargo - protectCargo;
            openContra = player.Contraband - protectContra;
        }

        private static void Take(ref int remaining, int available, ref int taken)
        {
            if (remaining <= 0 || available <= 0)
                return;
            taken = System.Math.Min(remaining, available);
            remaining -= taken;
        }

        private static bool CanRemoveFromUnprotected(
            PlayerState player,
            int seizeFuel,
            int seizeParts,
            int seizeCargo,
            int seizeContra)
        {
            if (seizeFuel < 0 || seizeParts < 0 || seizeCargo < 0 || seizeContra < 0)
                return false;
            UnprotectedGoods(player, out var openFuel, out var openParts, out var openCargo, out var openContra);
            return seizeFuel <= openFuel
                && seizeParts <= openParts
                && seizeCargo <= openCargo
                && seizeContra <= openContra;
        }

        private static int PlannedTakeParts(string text)
        {
            var match = TakeParts.Match(text);
            if (!match.Success)
                return 0;
            if (match.Groups[1].Success)
                return int.Parse(match.Groups[1].Value);
            if (match.Groups[2].Success)
                return int.Parse(match.Groups[2].Value);
            return 0;
        }

        private static bool TryPlanGoodsLoad(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out int addFuel,
            out int addParts,
            out int addCargo,
            out int addContra,
            out int loaded,
            out string? error)
        {
            addFuel = 0;
            addParts = 0;
            addCargo = 0;
            addContra = 0;
            loaded = 0;
            error = null;

            // Regulated Salvage: FAKE ID may Load 3 Cargo; Otherwise Load 3 Contraband (+ Warrant elsewhere).
            if (IsFakeIdSalvageBranch(text))
            {
                if (choice?.UseFakeIdSalvage == null)
                {
                    error = "Choose whether to use FAKE ID for Regulated Salvage.";
                    return false;
                }
                if (choice.UseFakeIdSalvage == true)
                    AssignTypedLoad("Cargo", 3, ref addFuel, ref addParts, ref addCargo, ref addContra);
                else
                    AssignTypedLoad("Contraband", 3, ref addFuel, ref addParts, ref addCargo, ref addContra);
                if (!HoldSpace.TryExplain(
                    player,
                    out error,
                    addFuel: addFuel,
                    addParts: addParts,
                    addCargo: addCargo,
                    addContraband: addContra))
                    return false;
                loaded = 3;
                return true;
            }

            if (Contains(text, "Load no Goods"))
                return true;

            var goods = LoadGoodsCount.Match(text);
            if (goods.Success)
            {
                var n = int.Parse(goods.Groups[1].Value);
                if (n <= 0)
                    return true;
                addFuel = choice?.LoadGoodsFuel ?? 0;
                addParts = choice?.LoadGoodsParts ?? 0;
                addCargo = choice?.LoadGoodsCargo ?? 0;
                addContra = choice?.LoadGoodsContraband ?? 0;
                var sum = addFuel + addParts + addCargo + addContra;
                if (sum != n)
                {
                    error = $"Load {n} Goods requires a Goods composition choice totaling {n}.";
                    return false;
                }
                if (!HoldSpace.TryExplain(
                    player,
                    out error,
                    addFuel: addFuel,
                    addParts: addParts,
                    addCargo: addCargo,
                    addContraband: addContra))
                    return false;
                loaded = n;
                return true;
            }

            // Load-up-to typed goods are shared CardEffectType.LoadUpTo (prose + overlays).

            if (LoadFuelNoLimit.IsMatch(text))
            {
                var requested = choice?.LoadAmount ?? -1;
                var count = requested < 0
                    ? MaxTypedLoad(player, "Fuel", int.MaxValue)
                    : requested;
                if (count < 0)
                {
                    error = "Load Fuel, no limit requires a non-negative LoadAmount.";
                    return false;
                }
                addFuel = count;
                if (!HoldSpace.TryExplain(player, out error, addFuel: addFuel))
                    return false;
                loaded = count;
                return true;
            }

            var typed = LoadTypedGoods.Match(text);
            if (!typed.Success)
                return true;

            var exact = int.Parse(typed.Groups[1].Value);
            var exactKind = NormalizeLoadKind(typed.Groups[2].Value);
            AssignTypedLoad(exactKind, exact, ref addFuel, ref addParts, ref addCargo, ref addContra);

            if (!HoldSpace.TryExplain(
                player,
                out error,
                addFuel: addFuel,
                addParts: addParts,
                addCargo: addCargo,
                addContraband: addContra))
                return false;
            loaded = exact;
            return true;
        }

        private static string NormalizeLoadKind(string kind)
        {
            if (kind.Equals("Part", StringComparison.OrdinalIgnoreCase)
                || kind.Equals("Parts", StringComparison.OrdinalIgnoreCase))
                return "Parts";
            if (kind.Equals("Fuel", StringComparison.OrdinalIgnoreCase))
                return "Fuel";
            if (kind.Equals("Cargo", StringComparison.OrdinalIgnoreCase))
                return "Cargo";
            return "Contraband";
        }

        private static void AssignTypedLoad(
            string kind,
            int count,
            ref int addFuel,
            ref int addParts,
            ref int addCargo,
            ref int addContra)
        {
            if (kind.Equals("Fuel", StringComparison.OrdinalIgnoreCase))
                addFuel = count;
            else if (kind.Equals("Parts", StringComparison.OrdinalIgnoreCase))
                addParts = count;
            else if (kind.Equals("Cargo", StringComparison.OrdinalIgnoreCase))
                addCargo = count;
            else
                addContra = count;
        }

        /// <summary>
        /// Max additional tokens of one Goods type that still Fit, capped by <paramref name="max"/>.
        /// Fuel/Parts share half-slots (2 per hold); Cargo/Contraband use full slots.
        /// </summary>
        private static int MaxTypedLoad(PlayerState player, string kind, int max)
        {
            if (max <= 0)
                return 0;
            var lo = 0;
            var hi = max == int.MaxValue ? 64 : max;
            // Grow upper bound for no-limit Fuel until it no longer Fits.
            if (max == int.MaxValue)
            {
                while (TypedLoadFits(player, kind, hi) && hi < 10_000)
                    hi *= 2;
                if (TypedLoadFits(player, kind, hi))
                    return hi;
            }

            var best = 0;
            while (lo <= hi)
            {
                var mid = lo + (hi - lo) / 2;
                if (TypedLoadFits(player, kind, mid))
                {
                    best = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }
            return System.Math.Min(best, max == int.MaxValue ? best : max);
        }

        private static bool TypedLoadFits(PlayerState player, string kind, int count)
        {
            if (count <= 0)
                return true;
            var addFuel = 0;
            var addParts = 0;
            var addCargo = 0;
            var addContra = 0;
            AssignTypedLoad(kind, count, ref addFuel, ref addParts, ref addCargo, ref addContra);
            return HoldSpace.Fits(
                player,
                addFuel: addFuel,
                addParts: addParts,
                addCargo: addCargo,
                addContraband: addContra);
        }

        private static readonly Regex BuyFuelPartsContra = new Regex(
            @"You may buy Fuel for \$(\d+),\s*Parts for \$(\d+)\s+or up to (\d+) Contraband for \$(\d+) each",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex BuyFuelPartsCargo = new Regex(
            @"You may purchase Fuel for \$(\d+),\s*Parts for \$(\d+)\s+and up to (\d+) Cargo for \$(\d+) each",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex SellPartsUpTo = new Regex(
            @"You may sell up to (\d+) Parts for \$(\d+) per Part",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TakeCryBabyDiscard = new Regex(
            @"take one\s+""Cry Baby""\s+card from any Supply Deck discard pile",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TakeCrewAnyDiscard = new Regex(
            @"take 1 Crew Card from any discard pile",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TakeUpgradeAnyDiscard = new Regex(
            @"Take 1 Ship Upgrade from any discard pile",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex TakeCrewNamedDiscard = new Regex(
            @"Take 1 Crew from ([A-Za-z][A-Za-z\s]*?)(?:'s)? Discard Pile",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex MoralRangeBonus = new Regex(
            @"Add 1 to the Range of this Fly Action for each Moral Crew",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static readonly Regex PlanetaryRangeBonus = new Regex(
            @"\+(\d+) to Ship's Range this turn",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static bool BuyOnTheGoSpecified(NavResolveChoice? choice) =>
            choice != null
            && (choice.BuyFuel >= 0
                || choice.BuyParts >= 0
                || choice.BuyCargo >= 0
                || choice.BuyContraband >= 0);

        private static bool NeedsBuyOnTheGoChoice(
            string? details,
            NavResolveChoice? choice,
            out string prompt,
            out string contextId)
        {
            prompt = "";
            contextId = "";
            var text = details ?? "";
            var contra = BuyFuelPartsContra.Match(text);
            var cargo = BuyFuelPartsCargo.Match(text);
            if (!contra.Success && !cargo.Success)
                return false;
            if (BuyOnTheGoSpecified(choice))
                return false;
            var sellsContraband = contra.Success;
            contextId = GoodsMixContexts.OpportunityBuy(sellsContraband);
            prompt = sellsContraband
                ? "You may buy Fuel, Parts, or Contraband — choose amounts, or Decline."
                : "You may purchase Fuel, Parts, or Cargo — choose amounts, or Decline.";
            return true;
        }

        private bool TrySuspendSellParts(
            GameState game,
            int optionIndex,
            NavResolveChoice? choice,
            string prompt,
            IReadOnlyList<string> options,
            out string? error)
        {
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.NavSellParts,
                contextId: FaceUp?.Card.Id,
                options: options,
                prompt: prompt);
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingSellPartsOptionIndex = optionIndex;
            _session.PendingSellPartsResolveChoice = choice;
            return true;
        }

        private static bool NeedsSellPartsChoice(
            PlayerState player,
            string? details,
            NavResolveChoice? choice,
            out string prompt,
            out IReadOnlyList<string> options)
        {
            prompt = "";
            options = Array.Empty<string>();
            var match = SellPartsUpTo.Match(details ?? "");
            if (!match.Success)
                return false;
            if (choice != null && choice.SellParts >= 0)
                return false;
            var cap = int.Parse(match.Groups[1].Value);
            var maxSell = System.Math.Min(cap, System.Math.Max(0, player.Parts));
            var list = new List<string> { NavSellPartsOptions.Decline };
            for (var n = 1; n <= maxSell; n++)
                list.Add(n.ToString());
            options = list;
            prompt = "You may sell Parts — choose a count, or Decline.";
            return true;
        }

        private bool TrySuspendDiscardGrab(
            GameState game,
            int optionIndex,
            NavResolveChoice? choice,
            string? text,
            string prompt,
            out string? error)
        {
            var kind = ParseDiscardGrab(text ?? "", out var planetHint);
            var options = new List<string>(ListLegalDiscardGrabIds(game, game.CurrentPlayer, kind, planetHint));
            if (IsOptionalDiscardGrab(text ?? ""))
                options.Insert(0, NavDiscardGrabOptions.Decline);
            var pending = new PendingChoice(
                game.CurrentPlayer.Id,
                PendingChoiceKinds.NavDiscardGrab,
                contextId: FaceUp?.Card.Id,
                options: options,
                prompt: prompt);
            if (!game.TrySetPendingChoice(pending, out error))
                return false;
            _session.PendingDiscardGrabOptionIndex = optionIndex;
            _session.PendingDiscardGrabResolveChoice = choice;
            return true;
        }

        private static bool NeedsDiscardGrabChoice(
            GameState game,
            PlayerState player,
            string? text,
            NavResolveChoice? choice,
            out string prompt)
        {
            prompt = "";
            var details = text ?? "";
            if (choice?.DeclineDiscardGrab == true)
                return false;
            if (!string.IsNullOrWhiteSpace(choice?.TakeFromDiscardCardId))
                return false;
            var kind = ParseDiscardGrab(details, out var planetHint);
            if (kind == DiscardGrabKind.None)
                return false;
            var legal = ListLegalDiscardGrabIds(game, player, kind, planetHint);
            if (legal.Count == 0)
                return false;
            prompt = IsOptionalDiscardGrab(details)
                ? "You may take a card from a discard pile — choose one, or Decline."
                : "Take 1 card from a discard pile.";
            return true;
        }

        private static bool IsOptionalDiscardGrab(string text) =>
            Contains(text, "You may");

        private static IReadOnlyList<string> ListLegalDiscardGrabIds(
            GameState game,
            PlayerState player,
            DiscardGrabKind kind,
            string? planetHint)
        {
            var ids = new List<string>();
            if (game.SupplyDecks == null || kind == DiscardGrabKind.None)
                return ids;
            IEnumerable<SupplyMarket> markets = game.SupplyDecks.Markets;
            if (!string.IsNullOrWhiteSpace(planetHint)
                && game.SupplyDecks.TryGet(planetHint!, out var one))
                markets = new[] { one };

            foreach (var market in markets)
            {
                foreach (var card in market.Discard)
                {
                    if (kind == DiscardGrabKind.CryBaby
                        && !string.Equals(card.Name, "Cry Baby", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if ((kind == DiscardGrabKind.CrewAny || kind == DiscardGrabKind.CrewPlanet)
                        && card.Kind != SupplyKind.Crew)
                        continue;
                    if (kind == DiscardGrabKind.UpgradeAny && card.Kind != SupplyKind.ShipUpgrade)
                        continue;
                    if (!CanReceiveDiscardCard(game, player, card, market.Planet, out _))
                        continue;
                    if (!ids.Exists(id => string.Equals(id, card.Id, StringComparison.OrdinalIgnoreCase)))
                        ids.Add(card.Id);
                }
            }
            return ids;
        }

        private static bool CanApplyBuyOnTheGo(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            if (!TryPlanBuyOnTheGo(player, text, choice, out _, out _, out _, out _, out _, out error))
                return false;
            return true;
        }

        private static bool TryPlanBuyOnTheGo(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out int buyFuel,
            out int buyParts,
            out int buyCargo,
            out int buyContra,
            out int cost,
            out string? error)
        {
            buyFuel = 0;
            buyParts = 0;
            buyCargo = 0;
            buyContra = 0;
            cost = 0;
            error = null;

            var contra = BuyFuelPartsContra.Match(text);
            var cargo = BuyFuelPartsCargo.Match(text);
            if (!contra.Success && !cargo.Success)
                return true;

            buyFuel = choice == null || choice.BuyFuel < 0 ? 0 : choice.BuyFuel;
            buyParts = choice == null || choice.BuyParts < 0 ? 0 : choice.BuyParts;
            buyCargo = choice == null || choice.BuyCargo < 0 ? 0 : choice.BuyCargo;
            buyContra = choice == null || choice.BuyContraband < 0 ? 0 : choice.BuyContraband;

            int fuelPrice;
            int partsPrice;
            int unitPrice;
            int unitCap;
            bool isContra;
            if (contra.Success)
            {
                fuelPrice = int.Parse(contra.Groups[1].Value);
                partsPrice = int.Parse(contra.Groups[2].Value);
                unitCap = int.Parse(contra.Groups[3].Value);
                unitPrice = int.Parse(contra.Groups[4].Value);
                isContra = true;
                if (buyCargo > 0)
                {
                    error = "Rogue Trader does not sell Cargo.";
                    return false;
                }
                if (buyContra > unitCap)
                {
                    error = $"May buy at most {unitCap} Contraband.";
                    return false;
                }
            }
            else
            {
                fuelPrice = int.Parse(cargo.Groups[1].Value);
                partsPrice = int.Parse(cargo.Groups[2].Value);
                unitCap = int.Parse(cargo.Groups[3].Value);
                unitPrice = int.Parse(cargo.Groups[4].Value);
                isContra = false;
                if (buyContra > 0)
                {
                    error = "Freighter Convoy does not sell Contraband.";
                    return false;
                }
                if (buyCargo > unitCap)
                {
                    error = $"May buy at most {unitCap} Cargo.";
                    return false;
                }
            }

            var units = isContra ? buyContra : buyCargo;
            cost = buyFuel * fuelPrice + buyParts * partsPrice + units * unitPrice;
            if (cost == 0)
                return true;
            if (player.Cash < cost)
            {
                error = $"Need ${cost}, have ${player.Cash}.";
                return false;
            }
            if (!HoldSpace.TryExplain(
                player,
                out error,
                addFuel: buyFuel,
                addParts: buyParts,
                addCargo: buyCargo,
                addContraband: buyContra))
                return false;
            return true;
        }

        private static void TryApplyBuyOnTheGo(PlayerState player, string text, NavResolveChoice? choice)
        {
            if (!TryPlanBuyOnTheGo(
                player,
                text,
                choice,
                out var buyFuel,
                out var buyParts,
                out var buyCargo,
                out var buyContra,
                out var cost,
                out _))
                return;
            if (cost == 0 && buyFuel == 0 && buyParts == 0 && buyCargo == 0 && buyContra == 0)
                return;
            player.Cash -= cost;
            player.Fuel += buyFuel;
            player.Parts += buyParts;
            player.Cargo += buyCargo;
            player.Contraband += buyContra;
        }

        private static bool CanApplySellParts(
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            var match = SellPartsUpTo.Match(text);
            if (!match.Success)
                return true;
            var cap = int.Parse(match.Groups[1].Value);
            var sell = choice == null || choice.SellParts < 0 ? 0 : choice.SellParts;
            if (sell > cap)
            {
                error = $"May sell at most {cap} Parts.";
                return false;
            }
            if (sell > player.Parts)
            {
                error = "Not enough Parts to sell.";
                return false;
            }
            return true;
        }

        private static void TryApplySellParts(PlayerState player, string text, NavResolveChoice? choice)
        {
            var match = SellPartsUpTo.Match(text);
            if (!match.Success)
                return;
            var price = int.Parse(match.Groups[2].Value);
            var sell = choice == null || choice.SellParts < 0 ? 0 : choice.SellParts;
            if (sell <= 0)
                return;
            player.Parts -= sell;
            player.Cash += sell * price;
        }

        private enum DiscardGrabKind
        {
            None,
            CryBaby,
            CrewAny,
            UpgradeAny,
            CrewPlanet
        }

        private static DiscardGrabKind ParseDiscardGrab(string text, out string? planetHint)
        {
            planetHint = null;
            if (TakeCryBabyDiscard.IsMatch(text))
                return DiscardGrabKind.CryBaby;
            if (TakeUpgradeAnyDiscard.IsMatch(text))
                return DiscardGrabKind.UpgradeAny;
            if (TakeCrewAnyDiscard.IsMatch(text))
                return DiscardGrabKind.CrewAny;
            var named = TakeCrewNamedDiscard.Match(text);
            if (named.Success)
            {
                var raw = named.Groups[1].Value.Trim();
                if (raw.EndsWith("'s", StringComparison.OrdinalIgnoreCase))
                    planetHint = raw.Substring(0, raw.Length - 2).Trim();
                else if (raw.EndsWith("s'", StringComparison.OrdinalIgnoreCase))
                    planetHint = raw.Substring(0, raw.Length - 2).Trim();
                else
                    planetHint = raw;
                return DiscardGrabKind.CrewPlanet;
            }
            return DiscardGrabKind.None;
        }

        private static bool CanApplyDiscardGrab(
            GameState game,
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            bool optional,
            out string? error)
        {
            error = null;
            var kind = ParseDiscardGrab(text, out var planetHint);
            if (kind == DiscardGrabKind.None)
                return true;

            if (choice?.DeclineDiscardGrab == true)
                return true;

            var cardId = choice?.TakeFromDiscardCardId;
            if (string.IsNullOrWhiteSpace(cardId))
            {
                // Unset id: PendingChoice suspends when legal cards exist. No cards → skip.
                if (!AnyMatchingDiscardAvailable(game, kind, planetHint))
                    return true;
                var legal = ListLegalDiscardGrabIds(game, player, kind, planetHint);
                if (legal.Count == 0)
                    return true;
                error = "Discard-pile grab requires TakeFromDiscardCardId.";
                return false;
            }

            if (game.SupplyDecks == null)
            {
                error = "Supply decks have not been loaded.";
                return false;
            }

            if (!TryResolveDiscardCard(
                game,
                choice,
                planetHint,
                cardId!,
                kind,
                out var market,
                out var card,
                out error))
                return false;

            return CanReceiveDiscardCard(game, player, card, market.Planet, out error);
        }

        private static bool AnyMatchingDiscardAvailable(
            GameState game,
            DiscardGrabKind kind,
            string? planetHint)
        {
            if (game.SupplyDecks == null)
                return false;
            IEnumerable<SupplyMarket> markets = game.SupplyDecks.Markets;
            if (!string.IsNullOrWhiteSpace(planetHint)
                && game.SupplyDecks.TryGet(planetHint!, out var one))
                markets = new[] { one };

            foreach (var market in markets)
            {
                foreach (var card in market.Discard)
                {
                    if (kind == DiscardGrabKind.CryBaby
                        && string.Equals(card.Name, "Cry Baby", StringComparison.OrdinalIgnoreCase))
                        return true;
                    if ((kind == DiscardGrabKind.CrewAny || kind == DiscardGrabKind.CrewPlanet)
                        && card.Kind == SupplyKind.Crew)
                        return true;
                    if (kind == DiscardGrabKind.UpgradeAny && card.Kind == SupplyKind.ShipUpgrade)
                        return true;
                }
            }
            return false;
        }

        private static void TryApplyDiscardGrab(
            GameState game,
            PlayerState player,
            string text,
            NavResolveChoice? choice,
            bool optional)
        {
            var kind = ParseDiscardGrab(text, out var planetHint);
            if (kind == DiscardGrabKind.None)
                return;
            if (choice?.DeclineDiscardGrab == true)
                return;
            var cardId = choice?.TakeFromDiscardCardId;
            if (string.IsNullOrWhiteSpace(cardId))
                return;
            if (game.SupplyDecks == null)
                return;
            if (!TryResolveDiscardCard(
                game,
                choice,
                planetHint,
                cardId!,
                kind,
                out var market,
                out var card,
                out _))
                return;
            if (!CanReceiveDiscardCard(game, player, card, market.Planet, out _))
                return;
            if (!market.TryTakeFromDiscard(card.Id, out var taken))
                return;
            GiveDiscardCard(game, player, taken, market.Planet);
        }

        private static bool TryResolveDiscardCard(
            GameState game,
            NavResolveChoice? choice,
            string? planetHint,
            string cardId,
            DiscardGrabKind kind,
            out SupplyMarket market,
            out SupplyCard card,
            out string? error)
        {
            market = null!;
            card = null!;
            error = null;
            var planet = choice?.TakeFromDiscardPlanet ?? planetHint;

            if (!string.IsNullOrWhiteSpace(planet))
            {
                if (!game.SupplyDecks!.TryGet(planet!, out market))
                {
                    error = $"Unknown Supply planet '{planet}'.";
                    return false;
                }
                if (!market.TryFindInDiscard(cardId, out card))
                {
                    error = $"'{cardId}' is not in {market.Planet}'s discard pile.";
                    return false;
                }
            }
            else if (!game.SupplyDecks!.TryFindInAnyDiscard(cardId, out market, out card))
            {
                error = $"'{cardId}' is not in any Supply discard pile.";
                return false;
            }

            if (kind == DiscardGrabKind.CryBaby
                && !string.Equals(card.Name, "Cry Baby", StringComparison.OrdinalIgnoreCase))
            {
                error = "Damaged Spy Satellite requires a Cry Baby card.";
                return false;
            }
            if ((kind == DiscardGrabKind.CrewAny || kind == DiscardGrabKind.CrewPlanet)
                && card.Kind != SupplyKind.Crew)
            {
                error = "Expected a Crew card from the discard pile.";
                return false;
            }
            if (kind == DiscardGrabKind.UpgradeAny && card.Kind != SupplyKind.ShipUpgrade)
            {
                error = "Expected a Ship Upgrade from the discard pile.";
                return false;
            }
            return true;
        }

        private static bool CanReceiveDiscardCard(
            GameState game,
            PlayerState player,
            SupplyCard card,
            string planet,
            out string? error)
        {
            error = null;
            switch (card.Kind)
            {
                case SupplyKind.Crew:
                    if (player.Roster.Count >= player.Roster.MaxCrew)
                    {
                        error = $"Roster is full ({player.Roster.MaxCrew}).";
                        return false;
                    }
                    if (game.Crew == null || !game.Crew.TryGet(card.Id, out _))
                    {
                        error = $"Crew card '{card.Id}' is not in the catalog.";
                        return false;
                    }
                    return true;
                case SupplyKind.ShipUpgrade:
                    return true;
                default:
                    error = $"Cannot take '{card.Kind}' via this Nav discard grab.";
                    return false;
            }
        }

        private static void GiveDiscardCard(GameState game, PlayerState player, SupplyCard card, string planet)
        {
            switch (card.Kind)
            {
                case SupplyKind.Crew:
                    if (game.Crew != null && game.Crew.TryGet(card.Id, out var crew))
                    {
                        if (player.Roster.TryHire(crew, out _))
                        {
                            DeceptiveCrew.AfterHired(game, crew.Name);
                            if (crew.Wanted)
                                ActiveAlertRules.OnWantedCrewHired(game, planet);
                        }
                    }
                    break;
                case SupplyKind.ShipUpgrade:
                    ShipUpgradeApply.Install(game, player, card.Id);
                    break;
            }
        }

        private static void TryApplyRangeBonus(
            GameState game,
            DrawnNav drawn,
            PlayerState player,
            string text)
        {
            if (MoralRangeBonus.IsMatch(text))
            {
                game.FlyRangeBonusThisAction += System.Math.Max(0, player.Roster.MoralCount);
                return;
            }

            var planetary = PlanetaryRangeBonus.Match(text);
            if (!planetary.Success)
                return;
            if (!game.Map.TryGet(drawn.SectorId, out var sector) || !sector.IsPlanetary)
                return;
            game.FlyRangeBonusThisAction += int.Parse(planetary.Groups[1].Value);
        }

        private static void TryApplyFuelCoupling(GameState game, PlayerState player, string text)
        {
            if (!Contains(text, "Discard 1 Fuel for each additional Sector"))
                return;
            game.DiscardFuelPerExtraSectorThisFly = true;
            // Remaining queued Full Burn sectors are "additional" after Keep Flying.
            var extra = game.PendingNavDraws.Count;
            if (extra <= 0)
                return;
            var lost = System.Math.Min(extra, player.Fuel);
            player.Fuel -= lost;
        }

        private static bool CanApplyShipNudge(
            GameState game,
            DrawnNav drawn,
            string text,
            NavResolveChoice? choice,
            out string? error)
        {
            error = null;
            if (!Contains(text, "move your ship two Sectors"))
                return true;
            if (choice == null
                || string.IsNullOrWhiteSpace(choice.ShipNudgeViaSectorId)
                || string.IsNullOrWhiteSpace(choice.ShipNudgeToSectorId))
            {
                error = "Ship nudge requires a two-Sector path (via + destination).";
                return false;
            }
            return TryValidateShipNudgePath(
                game,
                drawn.SectorId,
                choice.ShipNudgeViaSectorId!,
                choice.ShipNudgeToSectorId!,
                out error);
        }

        private static void TryApplyShipNudge(
            GameState game,
            DrawnNav drawn,
            string text,
            NavResolveChoice? choice)
        {
            if (!Contains(text, "move your ship two Sectors"))
                return;
            if (choice == null
                || string.IsNullOrWhiteSpace(choice.ShipNudgeViaSectorId)
                || string.IsNullOrWhiteSpace(choice.ShipNudgeToSectorId))
                return;
            if (!TryValidateShipNudgePath(
                game,
                drawn.SectorId,
                choice.ShipNudgeViaSectorId!,
                choice.ShipNudgeToSectorId!,
                out _))
                return;

            // Two Mosey-like hops from the Nav draw Sector; no Nav draws for the nudge.
            var player = game.CurrentPlayer;
            player.SectorId = drawn.SectorId;
            if (!FlightEvade.TryMove(game, player, choice.ShipNudgeViaSectorId!, out _))
                return;
            FlightEvade.TryMove(game, player, choice.ShipNudgeToSectorId!, out _);
        }

        private static bool TryValidateShipNudgePath(
            GameState game,
            string fromSectorId,
            string viaSectorId,
            string toSectorId,
            out string? error)
        {
            if (string.Equals(toSectorId, fromSectorId, StringComparison.OrdinalIgnoreCase))
            {
                error = "Ship nudge destination cannot return to the original Sector.";
                return false;
            }

            var player = game.CurrentPlayer;
            var saved = player.SectorId;
            player.SectorId = fromSectorId;
            var ok = FlightEvade.CanMove(game, player, viaSectorId, out error);
            if (ok)
            {
                player.SectorId = viaSectorId;
                ok = FlightEvade.CanMove(game, player, toSectorId, out error);
            }
            player.SectorId = saved;
            return ok;
        }

        /// <summary>
        /// Nav card type Breakdown (or Moral Compass/Breakdown). Full Tune-Up ignores these.
        /// </summary>
        private static bool IsBreakdownNavCard(NavCard card)
        {
            var type = card.Type ?? "";
            return type.IndexOf("Breakdown", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>
        /// Salvage Op resolution: card type Salvage Op and the chosen option is a salvage path
        /// (not a pure Keep Flying escape). Onboard Chop Shop triggers after these.
        /// </summary>
        private static bool IsSalvageOpResolution(NavCard card, NavOption option)
        {
            var type = card.Type ?? "";
            if (type.IndexOf("Salvage Op", StringComparison.OrdinalIgnoreCase) < 0)
                return false;
            var details = option.Details ?? "";
            if (Contains(details, "Salvage Op") || Contains(details, "SALVAGE OP"))
                return true;
            // Skill-band salvage (e.g. "Fight 7 Salvage Op; …") without Keep-Flying-only escape.
            if (Contains(details, "Salvage") && !IsKeepFlyingOnlyOption(details))
                return true;
            return false;
        }

        private static bool IsKeepFlyingOnlyOption(string details)
        {
            var trimmed = details.Trim();
            return trimmed.Equals("--Keep Flying.", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("Keep Flying.", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("--Keep Flying", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("Keep Flying", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Onboard Chop Shop: After any Salvage Op, take $500 and Load 1 Contraband.
        /// Mag-Grappler: After Salvage Ops, Tech 8 → take 1 Ship Upgrade from any discard.
        /// </summary>
        private static void TryApplyAfterSalvageBonuses(
            GameState game,
            PlayerState player,
            IRng rng,
            NavResolveChoice? choice,
            ref int cashGained,
            ref int goodsLoaded,
            out string? error)
        {
            error = null;
            var chop = AbilityDispatcher.FindAfterSalvageCashAndContraband(game, player);
            if (chop != null)
            {
                var cash = chop.Amount > 0 ? chop.Amount : 500;
                player.Cash += cash;
                cashGained += cash;
                if (HoldSpace.Fits(player, addContraband: 1))
                {
                    player.Contraband++;
                    goodsLoaded++;
                }
            }

            if (!MagGrapplerAction.TryAfterSalvage(
                    game, player, rng, out _, out _, out error,
                    takeUpgradeId: choice?.MagGrapplerUpgradeId))
            {
                error ??= "Mag-Grappler Salvage bonus failed.";
            }
        }

        private static bool Contains(string text, string value) =>
            text.IndexOf(value, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
