using System.Collections.Generic;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    public sealed class DealRequest
    {
        public string ContactName { get; set; } = "";

        /// <summary>
        /// GF9: ids taken from this Contact's discard into the Consider set (≤ ConsiderLimit with draws).
        /// </summary>
        public IList<string> ConsiderFromDiscard { get; set; } = new List<string>();

        /// <summary>
        /// GF9: face-down draws from the Contact deck into Consider. Irreversible — unkept go face-up to discard.
        /// </summary>
        public int DrawCount { get; set; }

        /// <summary>
        /// Of the Considered jobs (discard picks + draws), which to accept into the Job hand (≤ MaxKeepFromConsider).
        /// </summary>
        public IList<string> KeepFromConsidered { get; set; } = new List<string>();

        public int SellContraband { get; set; }
        public int SellCargo { get; set; }
        /// <summary>
        /// Bree Black Market Ties: Parts to sell to a Solid Contact ($300 each).
        /// Null when Bree can sell → PendingChoiceKinds.DealSellParts; non-null skips suspend.
        /// </summary>
        public int? SellParts { get; set; }
        public bool ClearWarrants { get; set; }
        /// <summary>FAQ 4.1 Amnon Travel Hub: load as part of Deal when Solid.</summary>
        public int LoadPassengers { get; set; }
        public int LoadFugitives { get; set; }
        /// <summary>Kalidasa: buy Contraband from Fanty when Solid. Blue Sun: buy Cargo from Harrow when Solid.</summary>
        public int BuyContraband { get; set; }
        public int BuyCargo { get; set; }
        /// <summary>
        /// FAQ 4.1: when Solid with Harken, buy Fuel for $100 each while Dealing with Harken.
        /// </summary>
        public int BuyFuel { get; set; }
        /// <summary>
        /// Universal Encyclopedia: reorder top Misbehave ids (first = new top). Empty = skip.
        /// </summary>
        public IList<string> MisbehaveReorderIds { get; set; } = new List<string>();
    }

    public sealed class DealResult
    {
        public ContactCard Contact { get; }
        public bool Considered { get; }
        /// <summary>Face-down Contact deck draws that entered the Consider set.</summary>
        public IReadOnlyList<JobCard> Drawn { get; }
        public IReadOnlyList<JobCard> KeptFromConsider { get; }
        /// <summary>Discard-sourced jobs that were accepted into the Job hand.</summary>
        public IReadOnlyList<JobCard> TakenFromDiscard { get; }
        /// <summary>Unaccepted Considered jobs returned face-up to the Contact discard.</summary>
        public IReadOnlyList<JobCard> ReturnedToDiscard { get; }
        public int ContrabandSold { get; }
        public int CargoSold { get; }
        public int PartsSold { get; }
        public int CashFromSales { get; }
        public bool WarrantsCleared { get; }
        public int PassengersLoaded { get; }
        public int FugitivesLoaded { get; }
        public int ContrabandBought { get; }
        public int CargoBought { get; }
        public int FuelBought { get; }
        public int CashSpentBuying { get; }

        public DealResult(
            ContactCard contact,
            bool considered,
            IReadOnlyList<JobCard> drawn,
            IReadOnlyList<JobCard> keptFromConsider,
            IReadOnlyList<JobCard> takenFromDiscard,
            int contrabandSold,
            int cargoSold,
            int cashFromSales,
            bool warrantsCleared,
            int passengersLoaded = 0,
            int fugitivesLoaded = 0,
            int contrabandBought = 0,
            int cargoBought = 0,
            int cashSpentBuying = 0,
            int fuelBought = 0,
            int partsSold = 0,
            IReadOnlyList<JobCard>? returnedToDiscard = null)
        {
            Contact = contact;
            Considered = considered;
            Drawn = drawn;
            KeptFromConsider = keptFromConsider;
            TakenFromDiscard = takenFromDiscard;
            ReturnedToDiscard = returnedToDiscard ?? System.Array.Empty<JobCard>();
            ContrabandSold = contrabandSold;
            CargoSold = cargoSold;
            PartsSold = partsSold;
            CashFromSales = cashFromSales;
            WarrantsCleared = warrantsCleared;
            PassengersLoaded = passengersLoaded;
            FugitivesLoaded = fugitivesLoaded;
            ContrabandBought = contrabandBought;
            CargoBought = cargoBought;
            CashSpentBuying = cashSpentBuying;
            FuelBought = fuelBought;
        }
    }

    /// <summary>
    /// Deal with a Contact. GF9 BBG p.12: Consider up to 3 Jobs from discard and/or
    /// face-down Contact draws (free mix; Fine Hat / Solid Patience → 4); accept up to 2;
    /// unaccepted → face-up discard. Contact discards are public anytime (browse ≠ Action).
    /// </summary>
    public sealed class DealAction
    {
        private DealRequest? _pendingSellPartsRequest;

        public bool TryDeal(
            GameState game,
            string playerId,
            DealRequest request,
            out DealResult? result,
            out string? error)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (!game.CanTakeAction(TurnAction.Deal, out error))
                return false;
            if (game.Contacts == null || game.Jobs == null || game.ContactDecks == null)
            {
                error = "Contact and job decks are not loaded.";
                return false;
            }
            if (request == null || string.IsNullOrWhiteSpace(request.ContactName))
            {
                error = "A contact is required.";
                return false;
            }
            if (!game.Contacts.TryFindByName(request.ContactName, out var contact))
            {
                error = $"Unknown contact '{request.ContactName}'.";
                return false;
            }
            if (contact.IsHiggins && player.Roster.HasName("Jayne"))
            {
                error = "Higgins will not Deal while Jayne is in the crew.";
                return false;
            }
            if (ActiveAlertRules.BlocksDealWith(game, contact.Name))
            {
                error = $"Alliance Audit: cannot Deal with {contact.Name} until the Alert moves.";
                return false;
            }

            var atLocation = IsAtContact(game, player, contact);
            if (!CanReachContact(game, player, contact, atLocation, out error))
                return false;
            if (!game.ContactDecks.TryGet(contact.Name, out var deck))
            {
                error = $"No job deck for {contact.Name}.";
                return false;
            }

            var remote = !atLocation;
            var sellPartsRequested = request.SellParts ?? 0;
            if (remote && (request.SellContraband > 0 || request.SellCargo > 0 || sellPartsRequested > 0
                || request.ClearWarrants
                || request.LoadPassengers > 0 || request.LoadFugitives > 0
                || request.BuyContraband > 0 || request.BuyCargo > 0 || request.BuyFuel > 0))
            {
                error = "Selling, buying goods, Amnon loading, and Badger's warrant wipe require being in the Contact's sector.";
                return false;
            }

            // Bree: May sell Parts to any Solid Contact for $300 (Supplies.tsv).
            // FAQ 4.1 p.8 — may abilities suspend via PendingChoice when unset.
            if (NeedsBreeSellPartsChoice(game, player, contact, remote, request))
            {
                if (!TrySuspendBreeSellParts(game, player, contact, request, out error))
                    return false;
                error = "Choose how many Parts to sell to this Solid Contact.";
                return false;
            }

            if (request.DrawCount < 0)
            {
                error = "Draw count cannot be negative.";
                return false;
            }

            var discardIds = request.ConsiderFromDiscard ?? new List<string>();
            var keepIds = request.KeepFromConsidered ?? new List<string>();
            var limit = ConsiderLimit(player, contact, remote);
            var considerTotal = discardIds.Count + request.DrawCount;
            if (considerTotal > limit)
            {
                error = $"May consider at most {limit} job(s) with this Contact.";
                return false;
            }

            // FAQ 4.1: Cortex Uplink remote — Consider a single face-down Job only (no discard).
            if (remote
                && player.Deal.ConsiderTopCardFromAnyContact
                && !player.IsSolidWith(contact.Id)
                && discardIds.Count > 0)
            {
                error = "Cortex Uplink only allows Considering the top face-down Job (no discard picks).";
                return false;
            }

            if (!TryApplyMisbehaveReorder(game, player, request, out error))
                return false;

            var considered = new List<JobCard>();
            var fromDiscard = new List<JobCard>();
            var drawn = new List<JobCard>();

            var seenDiscard = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var id in discardIds)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    ReturnConsideredToDiscard(deck, considered);
                    error = "A Job card id is required.";
                    return false;
                }
                if (!seenDiscard.Add(id))
                {
                    ReturnConsideredToDiscard(deck, considered);
                    error = $"Cannot Consider '{id}' twice.";
                    return false;
                }
                if (!deck.TryTakeFromDiscard(id, out var job))
                {
                    ReturnConsideredToDiscard(deck, considered);
                    error = $"Job '{id}' is not in {contact.Name}'s discard pile.";
                    return false;
                }
                fromDiscard.Add(job);
                considered.Add(job);
            }

            for (var i = 0; i < request.DrawCount; i++)
            {
                var batch = deck.DrawConsider(1);
                if (batch.Count == 0)
                {
                    // Draws are irreversible — already-taken Consider cards go face-up to discard.
                    ReturnConsideredToDiscard(deck, considered);
                    error = $"{contact.Name}'s job deck does not have enough cards to draw.";
                    return false;
                }
                drawn.Add(batch[0]);
                considered.Add(batch[0]);
            }

            return CommitConsideredDeal(
                game,
                player,
                contact,
                deck,
                considered,
                drawn,
                fromDiscard,
                keepIds,
                request,
                sellPartsRequested,
                restoreOnFailure: true,
                out result,
                out error);
        }

        /// <summary>
        /// Completes a Deal when the Consider set was already removed from the Contact deck
        /// (hotseat staging: discard takes + irreversible deck draws).
        /// Unkept cards return face-up to the discard pile.
        /// </summary>
        public bool TryDealFromConsidered(
            GameState game,
            string playerId,
            ContactDeck deck,
            ContactCard contact,
            IReadOnlyList<JobCard> considered,
            IReadOnlyList<JobCard> drawn,
            IReadOnlyList<JobCard> fromDiscard,
            DealRequest request,
            out DealResult? result,
            out string? error)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (!game.CanTakeAction(TurnAction.Deal, out error))
                return false;
            if (request == null)
            {
                error = "A deal request is required.";
                return false;
            }
            if (considered == null)
            {
                error = "A Consider set is required.";
                return false;
            }

            var atLocation = IsAtContact(game, player, contact);
            var remote = !atLocation;
            var limit = ConsiderLimit(player, contact, remote);
            if (considered.Count > limit)
            {
                error = $"May consider at most {limit} job(s) with this Contact.";
                return false;
            }

            var sellPartsRequested = request.SellParts ?? 0;
            if (remote && (request.SellContraband > 0 || request.SellCargo > 0 || sellPartsRequested > 0
                || request.ClearWarrants
                || request.LoadPassengers > 0 || request.LoadFugitives > 0
                || request.BuyContraband > 0 || request.BuyCargo > 0 || request.BuyFuel > 0))
            {
                error = "Selling, buying goods, Amnon loading, and Badger's warrant wipe require being in the Contact's sector.";
                return false;
            }

            if (NeedsBreeSellPartsChoice(game, player, contact, remote, request))
            {
                if (!TrySuspendBreeSellParts(game, player, contact, request, out error))
                    return false;
                error = "Choose how many Parts to sell to this Solid Contact.";
                return false;
            }

            if (!TryApplyMisbehaveReorder(game, player, request, out error))
                return false;

            var keepIds = request.KeepFromConsidered ?? new List<string>();
            // Staged cards stay with the caller on failure so hotseat can retry.
            return CommitConsideredDeal(
                game,
                player,
                contact,
                deck,
                considered,
                drawn ?? System.Array.Empty<JobCard>(),
                fromDiscard ?? System.Array.Empty<JobCard>(),
                keepIds,
                request,
                sellPartsRequested,
                restoreOnFailure: false,
                out result,
                out error);
        }

        private bool CommitConsideredDeal(
            GameState game,
            PlayerState player,
            ContactCard contact,
            ContactDeck deck,
            IReadOnlyList<JobCard> considered,
            IReadOnlyList<JobCard> drawn,
            IReadOnlyList<JobCard> fromDiscard,
            IList<string> keepIds,
            DealRequest request,
            int sellPartsRequested,
            bool restoreOnFailure,
            out DealResult? result,
            out string? error)
        {
            result = null;
            var considering = considered.Count > 0;
            var maxKeep = player.Deal.MaxKeepFromConsider;

            void FailRestore()
            {
                if (restoreOnFailure)
                    ReturnConsideredToDiscard(deck, considered);
            }

            if (keepIds.Count > 0 && !considering)
            {
                error = "Cannot keep jobs that were not Considered.";
                return false;
            }
            if (keepIds.Count > maxKeep)
            {
                FailRestore();
                error = $"May take at most {maxKeep} jobs from those considered.";
                return false;
            }

            var kept = new List<JobCard>();
            var seenKeep = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var id in keepIds)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    FailRestore();
                    error = "A Job card id is required.";
                    return false;
                }
                if (!seenKeep.Add(id))
                {
                    FailRestore();
                    error = "Cannot keep the same considered job twice.";
                    return false;
                }

                JobCard? match = null;
                foreach (var job in considered)
                {
                    if (string.Equals(job.Id, id, System.StringComparison.OrdinalIgnoreCase))
                    {
                        match = job;
                        break;
                    }
                }
                if (match == null)
                {
                    FailRestore();
                    error = $"Job '{id}' was not among the considered cards.";
                    return false;
                }
                kept.Add(match);
            }

            if (player.JobHand.Count + kept.Count > player.JobHandLimit)
            {
                FailRestore();
                error = $"Job hand is full ({player.JobHandLimit}).";
                return false;
            }

            if (request.SellContraband < 0 || request.SellCargo < 0 || sellPartsRequested < 0)
            {
                FailRestore();
                error = "Cannot sell a negative quantity.";
                return false;
            }
            if (request.SellCargo > 0 && ActiveAlertRules.BlocksSellCargo(game))
            {
                FailRestore();
                error = "Enhanced Inspection: you may not Sell Cargo to Contacts.";
                return false;
            }
            if (request.SellContraband > player.Contraband || request.SellCargo > player.Cargo
                || sellPartsRequested > player.Parts)
            {
                FailRestore();
                error = "Not enough cargo, contraband, or Parts to sell.";
                return false;
            }
            if ((request.SellContraband > 0 && contact.SellPrices?.Contraband == null) ||
                (request.SellCargo > 0 && contact.SellPrices?.Cargo == null))
            {
                FailRestore();
                error = $"{contact.Name} does not buy that good.";
                return false;
            }

            var partsPrice = AbilityDispatcher.SellPartsToSolidContactPrice(player);
            if (sellPartsRequested > 0)
            {
                if (!AbilityDispatcher.HasSellPartsToSolidContact(player))
                {
                    FailRestore();
                    error = "Bree is required to sell Parts to a Contact.";
                    return false;
                }
                if (!ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                {
                    FailRestore();
                    error = "May only sell Parts to a Solid Contact.";
                    return false;
                }
            }

            var cash = 0;
            if (request.SellContraband > 0)
                cash += request.SellContraband * contact.SellPrices!.Contraband!.Value;
            if (request.SellCargo > 0)
                cash += request.SellCargo * contact.SellPrices!.Cargo!.Value;
            if (sellPartsRequested > 0)
                cash += sellPartsRequested * partsPrice;

            var warrantsCleared = false;
            if (request.ClearWarrants)
            {
                if (!contact.IsBadger || !ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                {
                    FailRestore();
                    error = "Only a Solid Deal with Badger can clear warrants.";
                    return false;
                }
                if (player.Cash + cash < DealActionDefaults.BadgerWarrantClearCost)
                {
                    FailRestore();
                    error = "Not enough cash to clear warrants with Badger.";
                    return false;
                }
            }

            if (request.LoadPassengers < 0 || request.LoadFugitives < 0
                || request.BuyContraband < 0 || request.BuyCargo < 0 || request.BuyFuel < 0)
            {
                FailRestore();
                error = "Cannot load or buy a negative quantity.";
                return false;
            }

            // FAQ 4.1 p.6: Solid Amnon — load Passengers/Fugitives as part of Deal.
            if (request.LoadPassengers > 0 || request.LoadFugitives > 0)
            {
                if (!contact.IsAmnon || !ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                {
                    FailRestore();
                    error = "Only a Solid Deal with Amnon Duul can load Passengers and Fugitives.";
                    return false;
                }
            }

            var buyCost = 0;
            if (request.BuyContraband > 0)
            {
                if (!contact.IsFanty || !ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                {
                    FailRestore();
                    error = "Only a Solid Deal with Fanty & Mingo can buy Contraband.";
                    return false;
                }
                buyCost += request.BuyContraband * ContactSolidBenefits.FantyBuyContrabandPrice;
            }
            if (request.BuyCargo > 0)
            {
                if (!contact.IsHarrow || !ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                {
                    FailRestore();
                    error = "Only a Solid Deal with Lord Harrow can buy Cargo.";
                    return false;
                }
                buyCost += request.BuyCargo * ContactSolidBenefits.HarrowBuyCargoPrice;
            }
            // FAQ 4.1: "When you're Solid with Harken, the Alliance Cruiser becomes a
            // refueling station. You may purchase as much Fuel as you'd like from Harken
            // for $100 each, when Dealing with Harken." Price from Contacts.json buyPrices.
            if (request.BuyFuel > 0)
            {
                if (!contact.IsHarken || !ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                {
                    FailRestore();
                    error = "Only a Solid Deal with Harken can buy Fuel.";
                    return false;
                }
                if (contact.BuyPrices?.Fuel == null)
                {
                    FailRestore();
                    error = "Harken has no printed Fuel buy price.";
                    return false;
                }
                buyCost += request.BuyFuel * contact.BuyPrices.Fuel.Value;
            }
            if ((request.LoadPassengers > 0 || request.LoadFugitives > 0
                    || request.BuyContraband > 0 || request.BuyCargo > 0 || request.BuyFuel > 0)
                && !HoldSpace.TryExplain(
                    player,
                    out var buyHoldError,
                    addFuel: request.BuyFuel,
                    addCargo: request.BuyCargo,
                    addContraband: request.BuyContraband,
                    addPassengers: request.LoadPassengers,
                    addFugitives: request.LoadFugitives))
            {
                FailRestore();
                error = buyHoldError;
                return false;
            }
            if (buyCost > 0 && player.Cash + cash - (request.ClearWarrants ? DealActionDefaults.BadgerWarrantClearCost : 0) < buyCost)
            {
                FailRestore();
                error = "Not enough cash to buy goods from this Contact.";
                return false;
            }

            // GF9: Any unaccepted Job Cards are placed face up in the discard pile.
            var returned = new List<JobCard>();
            foreach (var job in considered)
            {
                if (ContainsId(kept, job.Id))
                    continue;
                deck.MoveToDiscard(job);
                returned.Add(job);
            }

            foreach (var job in kept)
                player.JobHand.Add(job.Id);

            var keptFromDiscard = new List<JobCard>();
            foreach (var job in fromDiscard)
            {
                if (ContainsId(kept, job.Id))
                    keptFromDiscard.Add(job);
            }

            player.Contraband -= request.SellContraband;
            player.Cargo -= request.SellCargo;
            player.Parts -= sellPartsRequested;
            player.Cash += cash;

            if (request.ClearWarrants)
            {
                player.Cash -= DealActionDefaults.BadgerWarrantClearCost;
                player.Warrants = 0;
                warrantsCleared = true;
            }

            player.Passengers += request.LoadPassengers;
            player.Fugitives += request.LoadFugitives;
            player.Contraband += request.BuyContraband;
            player.Cargo += request.BuyCargo;
            player.Fuel += request.BuyFuel;
            player.Cash -= buyCost;

            _pendingSellPartsRequest = null;
            game.TryConsumeAction(TurnAction.Deal, out _);
            result = new DealResult(
                contact,
                considering,
                drawn is List<JobCard> drawnList ? drawnList : new List<JobCard>(drawn),
                kept,
                keptFromDiscard,
                request.SellContraband,
                request.SellCargo,
                cash,
                warrantsCleared,
                request.LoadPassengers,
                request.LoadFugitives,
                request.BuyContraband,
                request.BuyCargo,
                buyCost,
                request.BuyFuel,
                sellPartsRequested,
                returned);
            error = null;
            return true;
        }

        private static bool TryApplyMisbehaveReorder(
            GameState game,
            PlayerState player,
            DealRequest request,
            out string? error)
        {
            var reorder = request.MisbehaveReorderIds;
            if (reorder == null || reorder.Count == 0)
            {
                error = null;
                return true;
            }

            var reorderMax = player.Deal.ReorderMisbehaveTop;
            if (reorderMax <= 0)
                reorderMax = AbilityDispatcher.DealReorderMisbehaveAmount(game, player);
            if (reorderMax <= 0)
            {
                error = "Universal Encyclopedia is required to reorder Misbehave cards.";
                return false;
            }
            if (game.Misbehave == null)
            {
                error = "Misbehave deck is not loaded.";
                return false;
            }
            var peeked = game.Misbehave.PeekTop(reorderMax);
            if (reorder.Count != peeked.Count)
            {
                error = $"Misbehave reorder expects {peeked.Count} card id(s).";
                return false;
            }
            return game.Misbehave.TryReorderTop(reorder, out error);
        }

        private static void ReturnConsideredToDiscard(ContactDeck deck, IReadOnlyList<JobCard> considered)
        {
            foreach (var job in considered)
                deck.MoveToDiscard(job);
        }

        /// <summary>
        /// Resume after Bree DealSellParts PendingChoice.
        /// <see cref="ChoiceSubmission.Amount"/> = Parts to sell (0 = decline).
        /// </summary>
        public bool TryResumeDealSellParts(
            GameState game,
            ChoiceSubmission submission,
            out DealResult? result,
            out string? error)
        {
            result = null;
            if (game.PendingChoice == null
                || !string.Equals(
                    game.PendingChoice.Kind,
                    PendingChoiceKinds.DealSellParts,
                    System.StringComparison.Ordinal))
            {
                error = "No Deal sell-Parts choice is pending.";
                return false;
            }
            if (_pendingSellPartsRequest == null)
            {
                error = "Deal sell-Parts resume state is missing.";
                return false;
            }

            var amount = submission.Amount;
            if (amount == null
                && !string.IsNullOrWhiteSpace(submission.SelectedOptionId)
                && int.TryParse(submission.SelectedOptionId, out var parsed))
                amount = parsed;
            if (amount == null)
            {
                error = "Parts amount is required (0 or more).";
                return false;
            }
            if (amount < 0)
            {
                error = "Cannot sell a negative quantity of Parts.";
                return false;
            }

            var player = game.GetPlayer(game.PendingChoice.PlayerId);
            if (amount > player.Parts)
            {
                error = "Not enough Parts to sell.";
                return false;
            }

            if (!game.TrySubmitChoice(game.PendingChoice.PlayerId, submission, out _, out error))
                return false;

            _pendingSellPartsRequest.SellParts = amount;
            var request = _pendingSellPartsRequest;
            _pendingSellPartsRequest = null;
            return TryDeal(game, player.Id, request, out result, out error);
        }

        private static bool NeedsBreeSellPartsChoice(
            GameState game,
            PlayerState player,
            ContactCard contact,
            bool remote,
            DealRequest request)
        {
            if (request.SellParts != null)
                return false;
            if (remote)
                return false;
            if (!AbilityDispatcher.HasSellPartsToSolidContact(player))
                return false;
            if (!ContactSolidBenefits.CountsAsSolidWith(game, player, contact))
                return false;
            return player.Parts > 0;
        }

        private bool TrySuspendBreeSellParts(
            GameState game,
            PlayerState player,
            ContactCard contact,
            DealRequest request,
            out string? error)
        {
            var price = AbilityDispatcher.SellPartsToSolidContactPrice(player);
            var pending = new PendingChoice(
                player.Id,
                PendingChoiceKinds.DealSellParts,
                contextId: contact.Name,
                options: null,
                prompt: $"Sell how many Parts to {contact.Name} for ${price} each (0–{player.Parts})?");
            if (!game.TrySetPendingChoice(pending, out error))
                return false;

            _pendingSellPartsRequest = request;
            return true;
        }

        public static int ConsiderLimit(PlayerState player, ContactCard contact, bool remote)
        {
            // Cortex Uplink remote consider is overridden when Solid with the Contact
            // (Mr. Universe any-sector Deal still uses full Solid consider limits).
            if (remote && player.Deal.ConsiderTopCardFromAnyContact && !player.IsSolidWith(contact.Id))
                return DealActionDefaults.CortexUplinkConsider;

            var limit = DealActionDefaults.BaseConsider;
            if (contact.IsPatience && player.IsSolidWith(contact.Id))
                limit = DealActionDefaults.PatienceSolidConsider;
            if (player.Deal.ConsiderUpTo.HasValue && player.Deal.ConsiderUpTo.Value > limit)
                limit = player.Deal.ConsiderUpTo.Value;
            limit += player.Deal.ExtraConsider;
            if (limit < 0)
                limit = 0;
            return limit;
        }

        public static bool CanReachContact(
            GameState game,
            PlayerState player,
            ContactCard contact,
            bool atLocation,
            out string? error)
        {
            error = null;
            if (atLocation)
                return true;
            if (contact.IsMrUniverse && player.IsSolidWith(contact.Id))
                return true;
            // Cortex Uplink (modifier or live gear query).
            if (player.Deal.ConsiderTopCardFromAnyContact
                || AbilityDispatcher.HasConsiderTopAnyContact(game, player))
                return true;
            // Universal Encyclopedia.
            if (player.Deal.ReorderMisbehaveTop > 0
                || AbilityDispatcher.HasDealReorderMisbehave(game, player))
                return true;
            // Fess: remote Deal only with the named Contact (Higgins).
            var named = player.Deal.NamedRemoteContact
                ?? AbilityDispatcher.FindDealWithNamedContact(player);
            if (!string.IsNullOrWhiteSpace(named) && ContactMatchesName(contact, named))
                return true;
            // Legacy remote Deal without a named-contact restriction.
            if (player.Deal.CanDealFromAnySector && string.IsNullOrWhiteSpace(named))
                return true;

            error = contact.IsHarken
                ? "Harken can only be Dealt with on the Alliance Cruiser."
                : $"Must be in {contact.Name}'s sector to Deal.";
            return false;
        }

        private static bool ContactMatchesName(ContactCard contact, string name)
        {
            if (contact.Name.Equals(name, System.StringComparison.OrdinalIgnoreCase))
                return true;
            if (contact.Id.Equals(name, System.StringComparison.OrdinalIgnoreCase))
                return true;
            if (name.Equals("Higgins", System.StringComparison.OrdinalIgnoreCase) && contact.IsHiggins)
                return true;
            return contact.Id.IndexOf(name.Replace(" ", "-"), System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static bool IsAtContact(GameState game, PlayerState player, ContactCard contact)
        {
            if (contact.IsHarken)
                return !string.IsNullOrEmpty(game.Tokens.AllianceCruiserSectorId)
                    && game.Tokens.AllianceCruiserSectorId == player.SectorId;

            return !string.IsNullOrEmpty(contact.Planet)
                && game.Map.TryResolveName(contact.Planet, out var sector)
                && sector.Id == player.SectorId;
        }

        private static bool ContainsId(List<JobCard> jobs, string id)
        {
            foreach (var job in jobs)
            {
                if (job.Id == id)
                    return true;
            }
            return false;
        }
    }
}
