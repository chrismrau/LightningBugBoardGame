using System.Collections.Generic;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;

namespace Firefly.Core.Actions
{
    /// <summary>
    /// In-flight Nav resolve resume state: frozen skill band, nested Skill Test stub,
    /// kill / bribe / re-roll holds, and other PendingChoice option indexes.
    /// Behavior stays on <see cref="NavResolver"/>; this type only holds the snapshot
    /// so suspend/resume can re-enter without re-rolling.
    /// </summary>
    public sealed class NavResolveSession
    {
        /// <summary>Option index waiting on <see cref="PendingChoiceKinds.NavPayOrDecline"/>.</summary>
        public int PendingNavPayOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingNavPayResolveChoice { get; set; }

        /// <summary>Kill-victim / Med Foam suspend: re-enter resolve with frozen skill band.</summary>
        public bool ResumingKillVictims { get; set; }
        public bool ResumingBribeOrMedFoam { get; set; }
        public bool ResumingSectorDestination { get; set; }
        public int PendingKillOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingKillResolveChoice { get; set; }
        public int PendingBribeOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingBribeResolveChoice { get; set; }
        /// <summary>First skill roll held while skillReroll PendingChoice is open.</summary>
        public SkillCheckResult? PendingRerollResult { get; set; }
        public int PendingRerollOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingRerollResolveChoice { get; set; }
        public int PendingSectorOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingSectorResolveChoice { get; set; }
        public bool FrozenSkillReady { get; set; }
        public SkillCheckResult? FrozenSkillCheck { get; set; }
        public string? FrozenBandText { get; set; }
        public IReadOnlyList<NavEffect>? FrozenBandEffects { get; set; }
        public FlightOutcome FrozenOutcome { get; set; }

        /// <summary>
        /// Mid-Nav Reaver Cutter Contact suspended for KillVictim / MedFoam; token moves already applied.
        /// </summary>
        public DrawnNav? MidNavReaverDrawn { get; set; }
        public NavOption? MidNavReaverOption { get; set; }
        public NavResolveChoice? MidNavReaverChoice { get; set; }
        public bool ResumingGoodsMix { get; set; }
        public int PendingGoodsMixOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingGoodsMixResolveChoice { get; set; }
        public bool ResumingFakeIdSalvage { get; set; }
        public int PendingFakeIdSalvageOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingFakeIdSalvageResolveChoice { get; set; }
        public bool ResumingDiscardShipUpgrade { get; set; }
        public int PendingDiscardShipUpgradeOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingDiscardShipUpgradeResolveChoice { get; set; }
        public bool ResumingDiscardGrab { get; set; }
        public int PendingDiscardGrabOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingDiscardGrabResolveChoice { get; set; }
        public bool ResumingSellParts { get; set; }
        public int PendingSellPartsOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingSellPartsResolveChoice { get; set; }
        /// <summary>Skill Test rolled; waiting for the player to confirm the printed result.</summary>
        public bool ResumingSkillResult { get; set; }
        public bool SkillResultConfirmed { get; set; }
        public int PendingSkillResultOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingSkillResultResolveChoice { get; set; }
        /// <summary>Printed result the player confirmed (keep-flying / full-stop / evade / nested).</summary>
        public string? ConfirmedSkillResultOption { get; set; }
        /// <summary>
        /// Outer Talk/Negotiate finished; Nested Skill Test (Fight …) in progress / awaiting reroll.
        /// Director's Cut Kalidasa Nested Skill Tests.
        /// </summary>
        public string? NestedSkillTreeDetails { get; set; }

        /// <summary>River Gifted result held across Nav PendingChoice resumes (FAQ 4.1 p.1).</summary>
        public GiftedRollResult? FrozenGifted { get; set; }
        /// <summary>Gifted 1–2: River Returned to Ship for this Nav Skill Test.</summary>
        public bool GiftedRiverReturned { get; set; }
        public int PendingGiftedOptionIndex { get; set; } = -1;
        public NavResolveChoice? PendingGiftedResolveChoice { get; set; }
        public bool ResumingGifted { get; set; }

        /// <summary>
        /// True while a Nav PendingChoice resume is re-entering <see cref="NavResolver.TryResolve"/>.
        /// </summary>
        public bool IsResuming =>
            ResumingKillVictims
            || ResumingBribeOrMedFoam
            || ResumingSectorDestination
            || ResumingGoodsMix
            || ResumingFakeIdSalvage
            || ResumingDiscardShipUpgrade
            || ResumingDiscardGrab
            || ResumingSellParts
            || ResumingSkillResult
            || ResumingGifted;

        public void FreezeSkill(
            SkillCheckResult? check,
            string? bandText,
            IReadOnlyList<NavEffect>? bandEffects,
            FlightOutcome outcome)
        {
            FrozenSkillReady = true;
            FrozenSkillCheck = check;
            FrozenBandText = bandText;
            FrozenBandEffects = bandEffects;
            FrozenOutcome = outcome;
        }

        public void HoldKillResume(int optionIndex, NavResolveChoice? choice)
        {
            PendingKillOptionIndex = optionIndex;
            PendingKillResolveChoice = choice;
        }

        /// <summary>
        /// Drop frozen skill / kill / re-roll holds after the band is applied or a freeze fails.
        /// Leaves nested / other PendingChoice indexes as the resolver did before this extract.
        /// </summary>
        public void ClearFrozenKillSkill()
        {
            FrozenSkillReady = false;
            FrozenSkillCheck = null;
            FrozenBandText = null;
            FrozenBandEffects = null;
            FrozenOutcome = FlightOutcome.KeepFlying;
            PendingKillOptionIndex = -1;
            PendingKillResolveChoice = null;
            PendingRerollResult = null;
            PendingRerollOptionIndex = -1;
            PendingRerollResolveChoice = null;
            ClearGifted();
        }

        public void ClearGifted()
        {
            FrozenGifted = null;
            GiftedRiverReturned = false;
            PendingGiftedOptionIndex = -1;
            PendingGiftedResolveChoice = null;
        }
    }
}
