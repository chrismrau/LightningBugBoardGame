using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    public class BuyTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Santo = "alliance-qin-shi-huang-r1-01";

        private static SupplyCard Gear(string id = "gear_test-pistol", int cost = 200) =>
            new SupplyCard(id, "Test Pistol", cost, SupplyKind.Gear, Planet("Persephone"));

        private static SupplyCard Crew(string id, int cost = 200) =>
            new SupplyCard(id, id, cost, SupplyKind.Crew, Planet("Persephone"));

        private static SupplyCard Upgrade(string id = "upgrade_crybaby", int cost = 400) =>
            new SupplyCard(id, "Cry Baby", cost, SupplyKind.ShipUpgrade, Planet("Persephone"));

        private static IReadOnlyDictionary<string, int> Planet(string name) =>
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [name] = 1 };

        /// <summary>Seed discard (print Priming / returns) — Buy shops discard + deck, not FaceUp.</summary>
        private static GameState NewGame(
            string sectorId = Persephone,
            int cash = 2000,
            IEnumerable<SupplyCard>? marketCards = null)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var player = new PlayerState("p1", "Mal", sectorId, cash: cash, fuel: 3, parts: 0);
            var game = new GameState(map, new[] { player });
            game.Crew = CrewCatalog.LoadDefault();
            var cards = new List<SupplyCard>(marketCards ?? new[] { Gear(), Upgrade() });
            game.Supply = new SupplyCatalog(cards);
            var market = new SupplyMarket("Persephone", Array.Empty<SupplyCard>());
            foreach (var card in cards)
                market.Discard.Add(card);
            game.SupplyDecks = new SupplyDecks(new[] { market });
            return game;
        }

        [Fact]
        public void Default_supply_catalog_includes_gear_and_crew()
        {
            var catalog = SupplyCatalog.LoadDefault();
            Assert.True(catalog.Cards.Count > 50);
            Assert.Contains(catalog.Cards.Values, c => c.Kind == SupplyKind.Gear && c.CopiesAt("Persephone") > 0);
            Assert.Contains(catalog.Cards.Values, c => c.Kind == SupplyKind.Crew && c.CopiesAt("Silverhold") > 0);
            Assert.Contains(catalog.Cards.Values, c => c.Kind == SupplyKind.ShipUpgrade);
        }

        [Fact]
        public void Priming_seeds_discard_not_a_FaceUp_shop()
        {
            var decks = SupplyDecks.FromCatalog(SupplyCatalog.LoadDefault(), new SystemRng(3));
            Assert.True(decks.TryGet("Persephone", out var market));
            market.PrimeToDiscard(3);
            Assert.Equal(3, market.Discard.Count);
            Assert.Empty(market.FaceUp);
        }

        [Fact]
        public void Cannot_buy_away_from_a_supply_planet()
        {
            var game = NewGame(Santo);
            var buy = new BuyAction();
            Assert.False(buy.TryBuy(game, "p1", new BuyRequest { Fuel = 1 }, out _, out var error));
            Assert.Contains("Supply planet", error);
        }

        [Fact]
        public void Fuel_and_parts_use_standard_prices()
        {
            var game = NewGame(cash: 1000);
            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest { Fuel = 2, Parts = 1 }, out var result, out var error), error);
            Assert.Equal(500, result!.CashSpent);
            Assert.Equal(5, game.CurrentPlayer.Fuel);
            Assert.Equal(1, game.CurrentPlayer.Parts);
            Assert.Equal(500, game.CurrentPlayer.Cash);
            Assert.True(game.ActionWasUsed(TurnAction.Buy));
        }

        [Fact]
        public void Can_buy_gear_from_discard_via_Consider()
        {
            var gear = Gear("gear_pistol", 200);
            var game = NewGame(cash: 200, marketCards: new[] { gear });
            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest
            {
                ConsiderFromDiscard = { gear.Id },
                BuyCardIds = { gear.Id }
            }, out var result, out var error), error);
            Assert.Single(result!.CardsBought);
            Assert.Equal(SupplyKind.Gear, result.CardsBought[0].Kind);
            Assert.Contains(gear.Id, game.CurrentPlayer.Gear);
            Assert.Equal(0, game.CurrentPlayer.Cash);
            Assert.True(game.SupplyDecks!.TryGet("Persephone", out var market));
            Assert.DoesNotContain(market.Discard, c => c.Id == gear.Id);
        }

        [Fact]
        public void Can_buy_crew_and_ship_upgrades_in_the_same_action()
        {
            var kaylee = Crew("crew_kaylee", 200);
            var crybaby = Upgrade("upgrade_crybaby", 400);
            var game = NewGame(cash: 700, marketCards: new[] { kaylee, crybaby, Gear() });
            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest
            {
                Fuel = 1,
                ConsiderFromDiscard = { kaylee.Id, crybaby.Id },
                BuyCardIds = { kaylee.Id, crybaby.Id }
            }, out var result, out var error), error);
            Assert.Equal(700, result!.CashSpent);
            Assert.Equal(1, game.CurrentPlayer.Roster.Count);
            Assert.True(game.CurrentPlayer.Roster.HasName("Kaylee"));
            Assert.Contains(crybaby.Id, game.CurrentPlayer.ShipUpgrades);
        }

        [Fact]
        public void Rejects_a_card_that_is_not_in_discard_or_drawn()
        {
            var game = NewGame(marketCards: new[] { Gear() });
            var buy = new BuyAction();
            Assert.False(buy.TryBuy(game, "p1", new BuyRequest
            {
                ConsiderFromDiscard = { "gear_missing" },
                BuyCardIds = { "gear_missing" }
            }, out _, out var error));
            Assert.Contains("discard", error);
        }

        [Fact]
        public void Rejects_when_the_player_cannot_afford_the_purchase()
        {
            var game = NewGame(cash: 150);
            var buy = new BuyAction();
            Assert.False(buy.TryBuy(game, "p1", new BuyRequest { Fuel = 1, Parts = 1 }, out _, out var error));
            Assert.Contains("Need $400", error);
            Assert.Equal(3, game.CurrentPlayer.Fuel);
        }

        [Fact]
        public void Unbought_Consider_cards_return_to_discard_including_deck_draws()
        {
            // GF9: Any unpurchased cards are placed face-up in the discard pile.
            var river = Gear("gear_river-standin", 100);
            var drawA = Gear("gear_draw_a", 100);
            var drawB = Gear("gear_draw_b", 100);
            var game = NewGame(cash: 200, marketCards: new[] { river });
            Assert.True(game.SupplyDecks!.TryGet("Persephone", out var market));
            market.Deck.Add(drawA);
            market.Deck.Add(drawB);

            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest
            {
                ConsiderFromDiscard = { river.Id },
                DrawCount = 2,
                BuyCardIds = { drawA.Id, drawB.Id }
            }, out var result, out var error), error);

            Assert.Equal(2, result!.CardsBought.Count);
            Assert.Contains(river.Id, result.ReturnedToDiscard.Select(c => c.Id));
            Assert.Contains(market.Discard, c => c.Id == river.Id);
            Assert.DoesNotContain(market.Discard, c => c.Id == drawA.Id);
            Assert.DoesNotContain(market.FaceUp, c => true); // no FaceUp shop refill
        }

        [Fact]
        public void Consider_need_not_fill_to_three()
        {
            var gear = Gear("gear_one", 100);
            var game = NewGame(cash: 100, marketCards: new[] { gear });
            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest
            {
                ConsiderFromDiscard = { gear.Id },
                BuyCardIds = { gear.Id }
            }, out var result, out var error), error);
            Assert.Single(result!.Considered);
            Assert.Single(result.CardsBought);
        }

        [Fact]
        public void Free_mix_discard_and_draws_capped_at_three()
        {
            var a = Gear("gear_a", 50);
            var b = Gear("gear_b", 50);
            var game = NewGame(cash: 50, marketCards: new[] { a, b });
            Assert.True(game.SupplyDecks!.TryGet("Persephone", out var market));
            market.Deck.Add(Gear("gear_c", 50));
            market.Deck.Add(Gear("gear_d", 50));

            var buy = new BuyAction();
            Assert.False(buy.TryBuy(game, "p1", new BuyRequest
            {
                ConsiderFromDiscard = { a.Id, b.Id },
                DrawCount = 2,
                BuyCardIds = { a.Id }
            }, out _, out var error));
            Assert.Contains("at most 3", error);
            Assert.Equal(2, market.Discard.Count); // discard picks restored on reject
        }

        [Fact]
        public void May_Consider_and_Buy_zero_cards()
        {
            var gear = Gear("gear_pass", 100);
            var game = NewGame(cash: 100, marketCards: new[] { gear });
            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest
            {
                ConsiderFromDiscard = { gear.Id }
            }, out var result, out var error), error);
            Assert.Empty(result!.CardsBought);
            Assert.Contains(gear.Id, result.ReturnedToDiscard.Select(c => c.Id));
            Assert.True(game.ActionWasUsed(TurnAction.Buy));
        }

        [Fact]
        public void Cannot_buy_twice_in_the_same_turn()
        {
            var game = NewGame(cash: 300);
            var buy = new BuyAction();
            Assert.True(buy.TryBuy(game, "p1", new BuyRequest { Fuel = 1 }, out _, out _));
            Assert.False(buy.TryBuy(game, "p1", new BuyRequest { Fuel = 1 }, out _, out var error));
            Assert.Contains("already used", error);
        }
    }
}
