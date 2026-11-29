using System;
using System.Collections.Generic;
using Firefly.Core.Abilities;
using Firefly.Core.Cards;
using Firefly.Core.Map;
using Firefly.Core.State;

namespace Firefly.Core.Actions
{
    public sealed class BuyRequest
    {
        public int Fuel { get; set; }
        public int Parts { get; set; }

        /// <summary>
        /// GF9: ids taken from this planet's Supply discard into the Consider set (≤ MaxConsider with draws).
        /// </summary>
        public IList<string> ConsiderFromDiscard { get; set; } = new List<string>();

        /// <summary>
        /// GF9: face-down draws from the Supply deck into Consider. Irreversible — unbought go to discard.
        /// </summary>
        public int DrawCount { get; set; }

        /// <summary>
        /// Of the Considered cards (discard picks + draws), which to purchase (≤ MaxBuyCards; Dress → 3).
        /// </summary>
        public IList<string> BuyCardIds { get; set; } = new List<string>();

        /// <summary>
        /// Labor Contract: hire this crew id from the named Supply discard (any sector).
        /// </summary>
        public string? HireFromDiscardId { get; set; }
        /// <summary>Planet whose discard pile supplies <see cref="HireFromDiscardId"/>.</summary>
        public string? HireFromDiscardPlanet { get; set; }
        /// <summary>
        /// The Salesman: purchase this Upgrade/Drive id from any Supply discard at half price.
        /// </summary>
        public string? SalesmanPurchaseFromDiscardId { get; set; }
    }

    public sealed class BuyResult
    {
        public string Planet { get; }
        public int FuelBought { get; }
        public int PartsBought { get; }
        public int CashSpent { get; }
        public IReadOnlyList<SupplyCard> CardsBought { get; }
        public IReadOnlyList<SupplyCard> Considered { get; }
        public IReadOnlyList<SupplyCard> ReturnedToDiscard { get; }

        public BuyResult(
            string planet,
            int fuelBought,
            int partsBought,
            int cashSpent,
            IReadOnlyList<SupplyCard> cardsBought,
            IReadOnlyList<SupplyCard>? considered = null,
            IReadOnlyList<SupplyCard>? returnedToDiscard = null)
        {
            Planet = planet;
            FuelBought = fuelBought;
            PartsBought = partsBought;
            CashSpent = cashSpent;
            CardsBought = cardsBought;
            Considered = considered ?? Array.Empty<SupplyCard>();
            ReturnedToDiscard = returnedToDiscard ?? Array.Empty<SupplyCard>();
        }
    }

    /// <summary>
    /// Buy at a Supply planet. GF9 BBG p.8: Consider up to 3 from discard and/or face-down
    /// Supply draws (free mix); Buy up to 2 of those (Dress → 3); unbought → face-up discard.
    /// Fuel ($100) / Parts ($300) allowed on the same Buy at a Supply planet.
    /// </summary>
    public sealed class BuyAction
    {
        public const int FuelPrice = 100;
        public const int PartsPrice = 300;

        public bool TryBuy(
            GameState game,
            string playerId,
            BuyRequest request,
            out BuyResult? result,
            out string? error)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (!game.CanTakeAction(TurnAction.Buy, out error))
                return false;
            if (request == null)
            {
                error = "A buy request is required.";
                return false;
            }
            if (request.Fuel < 0 || request.Parts < 0)
            {
                error = "Cannot buy a negative amount.";
                return false;
            }
            if (request.DrawCount < 0)
            {
                error = "Draw count cannot be negative.";
                return false;
            }

            if (!game.Map.TryGet(player.SectorId, out var sector))
            {
                error = $"Unknown sector '{player.SectorId}'.";
                return false;
            }

            var hireDiscardId = request.HireFromDiscardId;
            var salesmanId = request.SalesmanPurchaseFromDiscardId;
            var remoteSpecial = !string.IsNullOrWhiteSpace(hireDiscardId)
                || !string.IsNullOrWhiteSpace(salesmanId);

            var planet = ShopPlanet(sector);
            SupplyMarket? market = null;
            if (!string.IsNullOrWhiteSpace(planet)
                && game.SupplyDecks != null
                && game.SupplyDecks.TryGet(planet, out market))
            {
                // local supply buy
            }
            else if (!remoteSpecial)
            {
                error = "Must be at a Supply planet to Buy.";
                return false;
            }

            if (market != null)
            {
                var buyBlock = ActiveAlertRules.BuyBlockReason(game, player, planet!);
                if (buyBlock != null)
                {
                    error = buyBlock;
                    return false;
                }
            }

            var discardIds = request.ConsiderFromDiscard ?? new List<string>();
            var buyIds = request.BuyCardIds ?? new List<string>();
            var shopping = discardIds.Count > 0 || request.DrawCount > 0 || buyIds.Count > 0;

            if (request.Fuel == 0 && request.Parts == 0 && !shopping
                && string.IsNullOrWhiteSpace(hireDiscardId)
                && string.IsNullOrWhiteSpace(salesmanId))
            {
                error = "Buy must purchase at least one item or Consider Supply cards.";
                return false;
            }

            if (!string.IsNullOrWhiteSpace(hireDiscardId))
            {
                return TryHireFromDiscard(game, player, request, out result, out error);
            }

            if (!string.IsNullOrWhiteSpace(salesmanId))
            {
                return TrySalesmanPurchase(game, player, request, out result, out error);
            }

            if (market == null)
            {
                error = "Must be at a Supply planet to Buy.";
                return false;
            }

            if (!shopping)
                return TryFuelPartsOnly(game, player, market, planet!, request, out result, out error);

            return TryConsiderAndBuy(game, player, market, planet!, request, discardIds, buyIds, out result, out error);
        }

        /// <summary>
        /// Completes a Buy when the Consider set was already removed from the market
        /// (hotseat staging: discard takes + irreversible deck draws).
        /// Unbought cards return to the discard pile.
        /// </summary>
        public bool TryBuyFromConsidered(
            GameState game,
            string playerId,
            SupplyMarket market,
            IReadOnlyList<SupplyCard> considered,
            BuyRequest request,
            out BuyResult? result,
            out string? error)
        {
            result = null;
            var player = game.GetPlayer(playerId);
            if (!ReferenceEquals(player, game.CurrentPlayer))
            {
                error = $"It is not {player.Name}'s turn.";
                return false;
            }
            if (!game.CanTakeAction(TurnAction.Buy, out error))
                return false;
            if (request == null)
            {
                error = "A buy request is required.";
                return false;
            }
            if (request.Fuel < 0 || request.Parts < 0)
            {
                error = "Cannot buy a negative amount.";
                return false;
            }
            if (considered == null)
            {
                error = "A Consider set is required.";
                return false;
            }
            if (considered.Count > BuyActionDefaults.MaxConsider)
            {
                error = $"May Consider at most {BuyActionDefaults.MaxConsider} Supply card(s).";
                return false;
            }

            var planet = market.Planet;
            var buyBlock = ActiveAlertRules.BuyBlockReason(game, player, planet);
            if (buyBlock != null)
            {
                error = buyBlock;
                return false;
            }

            var buyIds = request.BuyCardIds ?? new List<string>();
            // Staged cards stay with the caller on failure so hotseat can retry.
            return CommitConsideredBuy(
                game, player, market, planet, considered, buyIds, request.Fuel, request.Parts,
                restoreOnFailure: false,
                out result, out error);
        }

        private static bool TryFuelPartsOnly(
            GameState game,
            PlayerState player,
            SupplyMarket market,
            string planet,
            BuyRequest request,
            out BuyResult? result,
            out string? error)
        {
            result = null;
            var cost = request.Fuel * FuelPrice + request.Parts * PartsPrice;
            if (player.Cash < cost)
            {
                error = $"Need ${cost}, have ${player.Cash}.";
                return false;
            }
            if (!HoldSpace.TryExplain(player, out error, addFuel: request.Fuel, addParts: request.Parts))
                return false;

            player.Cash -= cost;
            player.Fuel += request.Fuel;
            player.Parts += request.Parts;

            if (!game.TryConsumeAction(TurnAction.Buy, out error))
                return false;

            result = new BuyResult(planet, request.Fuel, request.Parts, cost, Array.Empty<SupplyCard>());
            return true;
        }

        private static bool TryConsiderAndBuy(
            GameState game,
            PlayerState player,
            SupplyMarket market,
            string planet,
            BuyRequest request,
            IList<string> discardIds,
            IList<string> buyIds,
            out BuyResult? result,
            out string? error)
        {
            result = null;
            var considerTotal = discardIds.Count + request.DrawCount;
            if (considerTotal > BuyActionDefaults.MaxConsider)
            {
                error = $"May Consider at most {BuyActionDefaults.MaxConsider} Supply card(s).";
                return false;
            }
            if (buyIds.Count > 0 && considerTotal == 0)
            {
                error = "Cannot Buy Supply cards that were not Considered.";
                return false;
            }

            var considered = new List<SupplyCard>();
            var takenFromDiscard = new List<SupplyCard>();

            var seenDiscard = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in discardIds)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    ReturnTaken(market, takenFromDiscard);
                    error = "A Supply card id is required.";
                    return false;
                }
                if (!seenDiscard.Add(id))
                {
                    ReturnTaken(market, takenFromDiscard);
                    error = $"Cannot Consider '{id}' twice.";
                    return false;
                }
                if (!market.TryTakeFromDiscard(id, out var fromDiscard))
                {
                    ReturnTaken(market, takenFromDiscard);
                    error = $"'{id}' is not in the {planet} discard pile.";
                    return false;
                }
                takenFromDiscard.Add(fromDiscard);
                considered.Add(fromDiscard);
            }

            for (var i = 0; i < request.DrawCount; i++)
            {
                if (!market.TryDraw(out var drawn))
                {
                    // Drawn cards are irreversible — unbought path is discard, not deck restore.
                    foreach (var card in considered)
                        market.Discard.Add(card);
                    error = $"Supply deck at {planet} does not have enough cards to draw.";
                    return false;
                }
                considered.Add(drawn);
            }

            return CommitConsideredBuy(
                game, player, market, planet, considered, buyIds, request.Fuel, request.Parts,
                restoreOnFailure: true,
                out result, out error);
        }

        private static bool CommitConsideredBuy(
            GameState game,
            PlayerState player,
            SupplyMarket market,
            string planet,
            IReadOnlyList<SupplyCard> considered,
            IList<string> buyIds,
            int fuel,
            int parts,
            bool restoreOnFailure,
            out BuyResult? result,
            out string? error)
        {
            result = null;

            void FailRestore()
            {
                if (restoreOnFailure)
                    ReturnAllToDiscard(market, considered);
            }

            var maxCards = AbilityDispatcher.BuySupplyCardsUpTo(game, player);
            if (maxCards <= 0)
                maxCards = BuyActionDefaults.MaxBuyCards;
            if (buyIds.Count > maxCards)
            {
                FailRestore();
                error = $"May Buy at most {maxCards} Supply card(s) per Buy Action.";
                return false;
            }

            var seenBuy = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var wanted = new List<SupplyCard>();
            foreach (var id in buyIds)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    FailRestore();
                    error = "A Supply card id is required.";
                    return false;
                }
                if (!seenBuy.Add(id))
                {
                    FailRestore();
                    error = $"Cannot buy '{id}' twice in the same action.";
                    return false;
                }

                SupplyCard? match = null;
                foreach (var card in considered)
                {
                    if (string.Equals(card.Id, id, StringComparison.OrdinalIgnoreCase))
                    {
                        match = card;
                        break;
                    }
                }
                if (match == null)
                {
                    FailRestore();
                    error = $"'{id}' was not among the Considered cards.";
                    return false;
                }
                wanted.Add(match);
            }

            var cost = fuel * FuelPrice + parts * PartsPrice;
            foreach (var card in wanted)
            {
                if (card.Kind == SupplyKind.Crew
                    && AbilityDispatcher.HasFreeHireCrew(player))
                    continue; // Nandi Heart of Gold: May Hire Crew at no cost.
                cost += CardBuyCost(game, player, card);
            }
            if (player.Cash < cost)
            {
                FailRestore();
                error = $"Need ${cost}, have ${player.Cash}.";
                return false;
            }
            if (!HoldSpace.TryExplain(player, out error, addFuel: fuel, addParts: parts))
            {
                FailRestore();
                return false;
            }

            foreach (var card in wanted)
            {
                if (card.Kind == SupplyKind.Crew && !CanHire(game, player, card, out error))
                {
                    FailRestore();
                    return false;
                }
                if (card.Kind == SupplyKind.DriveCore && !CanInstallDrive(game, player, card, out error))
                {
                    FailRestore();
                    return false;
                }
            }

            // Empty Consider + empty buy with no fuel/parts: allow only when something was Considered
            // (Buy 0 of Considered) or fuel/parts. Pure no-op already rejected by TryBuy.
            if (fuel == 0 && parts == 0 && wanted.Count == 0 && considered.Count == 0)
            {
                error = "Buy must purchase at least one item or Consider Supply cards.";
                return false;
            }

            player.Cash -= cost;
            player.Fuel += fuel;
            player.Parts += parts;

            var bought = new List<SupplyCard>();
            var boughtSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var card in wanted)
            {
                if (!TryGiveSupply(game, player, card, planet, out error))
                {
                    // Payment already taken; still discard remaining considered to avoid losing cards.
                    foreach (var leftover in considered)
                    {
                        if (!boughtSet.Contains(leftover.Id))
                            market.Discard.Add(leftover);
                    }
                    return false;
                }
                bought.Add(card);
                boughtSet.Add(card.Id);
            }

            var returned = new List<SupplyCard>();
            foreach (var card in considered)
            {
                if (boughtSet.Contains(card.Id))
                    continue;
                market.Discard.Add(card);
                returned.Add(card);
            }

            if (!game.TryConsumeAction(TurnAction.Buy, out error))
                return false;

            result = new BuyResult(planet, fuel, parts, cost, bought, considered, returned);
            return true;
        }

        private static void ReturnTaken(SupplyMarket market, List<SupplyCard> takenFromDiscard)
        {
            foreach (var card in takenFromDiscard)
                market.Discard.Add(card);
        }

        private static void ReturnAllToDiscard(SupplyMarket market, IReadOnlyList<SupplyCard> cards)
        {
            foreach (var card in cards)
                market.Discard.Add(card);
        }

        /// <summary>
        /// Labor Contract: Hire 1 Crew from a named Supply discard for free, any sector.
        /// </summary>
        private static bool TryHireFromDiscard(
            GameState game,
            PlayerState player,
            BuyRequest request,
            out BuyResult? result,
            out string? error)
        {
            result = null;
            var planet = request.HireFromDiscardPlanet;
            var crewId = request.HireFromDiscardId!;
            if (string.IsNullOrWhiteSpace(planet))
            {
                error = "Hire-from-discard requires a Supply planet name.";
                return false;
            }
            if (!AbilityDispatcher.HasHireFromSupplyDiscard(game, player, planet!))
            {
                error = $"No Labor Contract for {planet} discard hire.";
                return false;
            }
            if (game.SupplyDecks == null || !game.SupplyDecks.TryGet(planet!, out var market))
            {
                error = $"Unknown Supply planet '{planet}'.";
                return false;
            }
            if (!market.TryFindInDiscard(crewId, out var card) || card.Kind != SupplyKind.Crew)
            {
                error = $"Crew '{crewId}' is not in the {planet} discard pile.";
                return false;
            }
            if (!CanHire(game, player, card, out error))
                return false;
            if (!market.TryTakeFromDiscard(crewId, out var taken))
            {
                error = $"Could not take '{crewId}' from {planet} discard.";
                return false;
            }
            if (!TryGiveSupply(game, player, taken, planet!, out error))
                return false;
            if (!game.TryConsumeAction(TurnAction.Buy, out error))
                return false;
            result = new BuyResult(planet!, 0, 0, 0, new[] { taken });
            return true;
        }

        /// <summary>
        /// The Salesman: discard self to buy Upgrade/Drive from any discard at half price.
        /// </summary>
        private static bool TrySalesmanPurchase(
            GameState game,
            PlayerState player,
            BuyRequest request,
            out BuyResult? result,
            out string? error)
        {
            result = null;
            var salesman = AbilityDispatcher.FindDiscardBuyUpgradeHalf(player);
            if (salesman == null)
            {
                error = "The Salesman is not on the ship.";
                return false;
            }
            var cardId = request.SalesmanPurchaseFromDiscardId!;
            if (game.SupplyDecks == null
                || !game.SupplyDecks.TryFindInAnyDiscard(cardId, out var market, out var card))
            {
                error = $"'{cardId}' is not in any Supply discard pile.";
                return false;
            }
            if (card.Kind != SupplyKind.ShipUpgrade && card.Kind != SupplyKind.DriveCore)
            {
                error = "Salesman Wholesaler buys Ship Upgrades or Drive Cores only.";
                return false;
            }
            if (card.Kind == SupplyKind.DriveCore && !CanInstallDrive(game, player, card, out error))
                return false;

            var cost = HalfPrice(card.Cost);
            if (player.Cash < cost)
            {
                error = $"Need ${cost}, have ${player.Cash}.";
                return false;
            }
            if (!player.Roster.TryDismiss(salesman.Id, out error))
                return false;
            game.RemovedFromPlay.Add(salesman.Id);

            if (!market.TryTakeFromDiscard(cardId, out var taken))
            {
                error = $"Could not take '{cardId}' from discard.";
                return false;
            }
            player.Cash -= cost;
            var planet = market.Planet;
            if (!TryGiveSupply(game, player, taken, planet, out error))
                return false;
            if (!game.TryConsumeAction(TurnAction.Buy, out error))
                return false;
            result = new BuyResult(planet, 0, 0, cost, new[] { taken });
            return true;
        }

        public static int CardBuyCost(GameState game, PlayerState player, SupplyCard card)
        {
            var cost = card.Cost;
            if (card.Kind == SupplyKind.ShipUpgrade || card.Kind == SupplyKind.DriveCore)
            {
                if (AbilityDispatcher.HasHalfPriceDriveAndUpgrade(player))
                    return HalfPrice(cost);
            }
            if (card.Kind == SupplyKind.Gear
                && AbilityDispatcher.HasHalfPriceExplosiveFirearmGear(player)
                && game.Gear != null
                && game.Gear.TryGet(card.Id, out var gear)
                && (HasKeyword(gear, "Explosives") || HasKeyword(gear, "Firearm")))
            {
                return HalfPrice(cost);
            }
            return cost;
        }

        private static int HalfPrice(int cost) => cost / 2;

        private static bool HasKeyword(GearEntry gear, string keyword)
        {
            foreach (var k in gear.Keywords)
            {
                if (string.Equals(k, keyword, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static string? ShopPlanet(Sector sector)
        {
            if (!string.IsNullOrWhiteSpace(sector.Planet))
                return sector.Planet;
            return sector.DisplayName;
        }

        /// <summary>
        /// Grants a Supply card at no cost (Buy path after payment, or Blitz Strip Mining).
        /// </summary>
        public static bool TryGiveSupply(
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
                    if (game.Crew == null || !game.Crew.TryGet(card.Id, out var crew))
                    {
                        error = $"Crew card '{card.Id}' is not in the catalog.";
                        return false;
                    }
                    if (!player.Roster.TryHire(crew, out error))
                        return false;
                    DeceptiveCrew.AfterHired(game, crew.Name);
                    if (crew.Wanted)
                        ActiveAlertRules.OnWantedCrewHired(game, planet);
                    return true;
                case SupplyKind.Gear:
                    player.Gear.Add(card.Id);
                    return true;
                case SupplyKind.ShipUpgrade:
                    ShipUpgradeApply.Install(game, player, card.Id);
                    return true;
                case SupplyKind.DriveCore:
                    return InstallDrive(game, player, card, out error);
                default:
                    error = $"Unknown supply kind '{card.Kind}'.";
                    return false;
            }
        }

        private static bool CanHire(GameState game, PlayerState player, SupplyCard card, out string? error)
        {
            if (game.Crew == null || !game.Crew.TryGet(card.Id, out _))
            {
                error = $"Crew card '{card.Id}' is not in the catalog.";
                return false;
            }
            if (player.Roster.Count >= player.Roster.MaxCrew)
            {
                error = $"Roster is full ({player.Roster.MaxCrew}).";
                return false;
            }
            error = null;
            return true;
        }

        private static bool CanInstallDrive(GameState game, PlayerState player, SupplyCard card, out string? error)
        {
            var cores = game.DriveCores ?? DriveCoreCatalog.LoadDefault();
            if (!cores.TryResolve(card.Id, out _) && cores.FindByName(card.Name) == null)
            {
                error = $"Drive Core '{card.Id}' is not in the catalog.";
                return false;
            }
            if (!string.IsNullOrWhiteSpace(player.DriveCoreId)
                && cores.TryResolve(player.DriveCoreId, out var current)
                && current.Locked)
            {
                error = $"{current.Name} cannot be replaced.";
                return false;
            }
            error = null;
            return true;
        }

        private static bool InstallDrive(GameState game, PlayerState player, SupplyCard card, out string? error)
        {
            var cores = game.DriveCores ?? DriveCoreCatalog.LoadDefault();
            if (!cores.TryResolve(card.Id, out var core))
                core = cores.FindByName(card.Name)!;
            if (core == null)
            {
                error = $"Drive Core '{card.Id}' is not in the catalog.";
                return false;
            }
            if (!string.IsNullOrWhiteSpace(player.DriveCoreId)
                && cores.TryResolve(player.DriveCoreId, out var current)
                && current.Locked)
            {
                error = $"{current.Name} cannot be replaced.";
                return false;
            }
            player.ApplyDriveCore(core);
            error = null;
            return true;
        }
    }
}
