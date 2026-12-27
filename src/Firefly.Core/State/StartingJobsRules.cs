using System;
using System.Collections.Generic;
using Firefly.Core.Cards;

namespace Firefly.Core.State
{
    /// <summary>
    /// Starting Jobs deal + discard.
    /// Standard Game Set Up step 6: "Deal each player a Job Card from Harken, Badger,
    /// Amnon Duul, Patience, &amp; Niska. Players may discard any, or all, of these Starting
    /// Jobs. Players must discard down to their Max Hand size of 3."
    /// FAQ 4.1 p.4: "During Game Setup, you may discard any of your starting Jobs you
    /// don't want to undertake."
    /// Director's Cut p.13: "During Set Up, players may discard any Job they don't want
    /// to undertake and must discard down to 3 cards."
    /// Story Cards take precedence (Standard Game Set Up header).
    /// </summary>
    public static class StartingJobsRules
    {
        public const string DiscardPrompt =
            "Discard starting Jobs down to 3. You may discard any, or all, of these Starting Jobs.";

        public static StartingJobsPlan PlanFor(GameState game)
        {
            var setup = game.Setup ?? throw new InvalidOperationException("Game has no Setup card.");
            return StartingJobsPlan.Resolve(setup, game.Scenario);
        }

        public static void Deal(GameState game)
        {
            if (game.ContactDecks == null || game.Jobs == null)
                return;

            var plan = PlanFor(game);
            if (plan.DealNone)
                return;

            // fromContactsOnly / oneFromEachContact: one Job from each listed Contact.
            // Wanted Men: "Starting Jobs may only be drawn from Patience, Badger, Niska,
            // Mr. Universe and Fanty & Mingo." Standard Set Up still deals one from each.
            DealOneFromEach(game, ContactsFor(plan, fallbackStandard: true));
        }

        /// <summary>
        /// Kernel-test default: keep dealt Jobs down to Max Hand by dropping from the end.
        /// Interactive play uses <see cref="TrySuspendNextDiscard"/> instead.
        /// </summary>
        public static void AutoDiscardDownToLimit(GameState game)
        {
            if (game.Jobs == null || game.ContactDecks == null)
                return;

            foreach (var player in game.Players)
            {
                while (player.JobHand.Count > player.JobHandLimit)
                {
                    var last = player.JobHand[player.JobHand.Count - 1];
                    player.JobHand.RemoveAt(player.JobHand.Count - 1);
                    DiscardJobToContactPile(game, last);
                }
            }
        }

        public static bool TrySuspendNextDiscard(GameState game, out string? error)
        {
            error = null;
            foreach (var player in game.Players)
            {
                if (player.StartingJobsDiscarded)
                    continue;
                if (player.JobHand.Count == 0)
                {
                    player.StartingJobsDiscarded = true;
                    continue;
                }

                var pending = new PendingChoice(
                    player.Id,
                    PendingChoiceKinds.StartingJobDiscard,
                    contextId: player.Id,
                    options: null,
                    prompt: DiscardPrompt);
                if (!game.TrySetPendingChoice(pending, out error))
                    return false;
                return true;
            }

            return false;
        }

        public static bool OwnsPendingChoice(GameState game) =>
            game.PendingChoice != null
            && string.Equals(
                game.PendingChoice.Kind,
                PendingChoiceKinds.StartingJobDiscard,
                StringComparison.Ordinal);

        /// <summary>
        /// <see cref="ChoiceSubmission.Values"/> = Job ids to keep (0–Max Hand).
        /// Unkept starting Jobs go to their Contact discard piles.
        /// </summary>
        public static bool TryResume(
            GameState game,
            ChoiceSubmission submission,
            out string? error)
        {
            error = null;
            if (!OwnsPendingChoice(game) || game.PendingChoice == null)
            {
                error = "No starting Job discard is pending.";
                return false;
            }

            var playerId = game.PendingChoice.PlayerId;
            var player = game.GetPlayer(playerId);
            var keep = ReadKeepIds(submission);
            if (!TryValidateKeep(player, keep, out error))
                return false;

            if (!game.TrySubmitChoice(playerId, submission, out _, out error))
                return false;

            ApplyKeep(game, player, keep);
            player.StartingJobsDiscarded = true;

            if (TrySuspendNextDiscard(game, out error))
                return true;

            if (game.PendingChoice != null)
                return true;

            GameSetup.FinishDeferredSetup(game);
            return true;
        }

        public static IReadOnlyList<string> ContactsFor(StartingJobsPlan plan, bool fallbackStandard)
        {
            IReadOnlyList<string> source;
            if (plan.Contacts.Count > 0)
                source = plan.Contacts;
            else if (fallbackStandard)
                source = StartingJobsPlan.Standard.Contacts;
            else
                source = Array.Empty<string>();

            if (plan.ExcludeContacts.Count == 0)
                return source;

            var filtered = new List<string>();
            foreach (var name in source)
            {
                var excluded = false;
                foreach (var ban in plan.ExcludeContacts)
                {
                    if (ContactNames.EqualsName(name, ban))
                    {
                        excluded = true;
                        break;
                    }
                }
                if (!excluded)
                    filtered.Add(name);
            }
            return filtered;
        }

        private static void DealOneFromEach(GameState game, IReadOnlyList<string> contacts)
        {
            foreach (var player in game.Players)
            {
                player.StartingJobsDiscarded = false;
                foreach (var name in contacts)
                {
                    if (!game.ContactDecks!.TryGet(name, out var deck))
                        continue;
                    var drawn = deck.DrawConsider(1);
                    if (drawn.Count == 0)
                        continue;
                    player.JobHand.Add(drawn[0].Id);
                }
            }
        }

        private static List<string> ReadKeepIds(ChoiceSubmission submission)
        {
            var keep = new List<string>();
            if (submission.Values == null)
                return keep;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var id in submission.Values)
            {
                if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                    continue;
                keep.Add(id);
            }
            return keep;
        }

        private static bool TryValidateKeep(PlayerState player, IReadOnlyList<string> keep, out string? error)
        {
            error = null;
            if (keep.Count > player.JobHandLimit)
            {
                error = $"Keep at most {player.JobHandLimit} starting Jobs (Max Hand size).";
                return false;
            }

            var hand = new HashSet<string>(player.JobHand, StringComparer.Ordinal);
            foreach (var id in keep)
            {
                if (!hand.Contains(id))
                {
                    error = "Keep only Jobs from your starting hand.";
                    return false;
                }
            }

            return true;
        }

        private static void ApplyKeep(GameState game, PlayerState player, IReadOnlyList<string> keep)
        {
            var keepSet = new HashSet<string>(keep, StringComparer.Ordinal);
            var dealt = new List<string>(player.JobHand);
            player.JobHand.Clear();
            foreach (var id in dealt)
            {
                if (keepSet.Contains(id))
                    player.JobHand.Add(id);
                else
                    DiscardJobToContactPile(game, id);
            }
        }

        private static void DiscardJobToContactPile(GameState game, string jobId)
        {
            if (game.Jobs != null
                && game.Jobs.TryGet(jobId, out var job)
                && game.ContactDecks != null
                && game.ContactDecks.TryGet(job.ContactName, out var deck))
            {
                deck.MoveToDiscard(job);
            }
        }
    }

    /// <summary>
    /// Priming the Pump and Story setup wait until Starting Jobs are chosen
    /// (Standard Game Set Up steps 6 then 7).
    /// </summary>
    public sealed class DeferredSetupFinish
    {
        public int PrimeSupplyReveal { get; }
        public IDictionary<string, string>? HavenChoices { get; }
        public int? SoloGoalNumber { get; }
        public bool InteractiveBonusStartingCrew { get; }
        public IList<string>? BonusStartingCrewIds { get; }
        public bool InteractiveStartingLocationPick { get; }

        public DeferredSetupFinish(
            int primeSupplyReveal,
            IDictionary<string, string>? havenChoices,
            int? soloGoalNumber = null,
            bool interactiveBonusStartingCrew = false,
            IList<string>? bonusStartingCrewIds = null,
            bool interactiveStartingLocationPick = false)
        {
            PrimeSupplyReveal = primeSupplyReveal;
            HavenChoices = havenChoices;
            SoloGoalNumber = soloGoalNumber;
            InteractiveBonusStartingCrew = interactiveBonusStartingCrew;
            BonusStartingCrewIds = bonusStartingCrewIds;
            InteractiveStartingLocationPick = interactiveStartingLocationPick;
        }
    }
}
