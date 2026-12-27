using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Expansion Nav cards and the Operative's Corvette enter play only with that expansion.
    /// Director's Cut p.4 / p.43–44; Kalidasa rulebook p.3–4.
    /// </summary>
    public class ExpansionNavDeckTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private static string NavPath => GameData.NavCardsPath;

        [Theory]
        [InlineData(false, false, 40, 40, 0)]
        [InlineData(true, false, 40, 40, 30)]
        [InlineData(false, true, 60, 60, 31)]
        [InlineData(true, true, 60, 60, 60)]
        public void Nav_deck_sizes_follow_active_expansions(
            bool blueSun,
            bool kalidasa,
            int alliance,
            int border,
            int rim)
        {
            var decks = NavCatalog.BuildDecks(
                NavPath,
                new SystemRng(7),
                useBlueSun: blueSun,
                useKalidasa: kalidasa);
            Assert.Equal(alliance, decks.Alliance.DrawCount);
            Assert.Equal(border, decks.Border.DrawCount);
            Assert.Equal(rim, decks.Rim.DrawCount);
        }

        [Fact]
        public void Kalidasa_off_keeps_Persistent_Pursuit_and_other_Corvette_Nav_out_of_decks()
        {
            var decks = NavCatalog.BuildDecks(
                NavPath,
                new SystemRng(8),
                useBlueSun: false,
                useKalidasa: false);
            AssertNoCorvetteNav(decks);

            var withBlueSun = NavCatalog.BuildDecks(
                NavPath,
                new SystemRng(8),
                useBlueSun: true,
                useKalidasa: false);
            AssertNoCorvetteNav(withBlueSun);
        }

        [Fact]
        public void Kalidasa_on_puts_Persistent_Pursuit_in_each_regional_deck()
        {
            var decks = NavCatalog.BuildDecks(
                NavPath,
                new SystemRng(9),
                useBlueSun: false,
                useKalidasa: true);
            Assert.Equal(4, decks.Alliance.CountCard("nav_persistent-pursuit"));
            Assert.Equal(4, decks.Border.CountCard("nav_persistent-pursuit"));
            Assert.Equal(4, decks.Rim.CountCard("nav_persistent-pursuit"));
        }

        [Fact]
        public void Setup_Kalidasa_off_leaves_Corvette_and_Persistent_Pursuit_out()
        {
            var game = GameSetup.Create(
                new[] { new PlayerSeat("p1", "Mal", Persephone) },
                new GameSetupOptions
                {
                    DealStartingJobs = false,
                    UseKalidasa = false,
                    UseOperativesCorvette = false,
                    Rng = new SystemRng(10)
                });

            Assert.False(game.UseKalidasa);
            Assert.Null(game.Tokens.OperativeCorvetteSectorId);
            AssertNoCorvetteNav(game.Decks!);
            Assert.Equal(40, game.Decks!.Alliance.DrawCount);
            Assert.Equal(40, game.Decks.Border.DrawCount);
        }

        [Fact]
        public void Setup_Kalidasa_on_places_Corvette_and_deals_Persistent_Pursuit()
        {
            var game = GameSetup.Create(
                new[] { new PlayerSeat("p1", "Mal", Persephone) },
                new GameSetupOptions
                {
                    DealStartingJobs = false,
                    UseKalidasa = true,
                    Rng = new SystemRng(11)
                });

            Assert.True(game.UseKalidasa);
            Assert.Equal(GameSetup.OperativeCorvetteStartSectorId, game.Tokens.OperativeCorvetteSectorId);
            Assert.Equal(4, game.Decks!.Alliance.CountCard("nav_persistent-pursuit"));
            Assert.Equal(4, game.Decks.Border.CountCard("nav_persistent-pursuit"));
            Assert.Equal(4, game.Decks.Rim.CountCard("nav_persistent-pursuit"));
        }

        [Fact]
        public void Legacy_Corvette_flag_still_enables_Kalidasa_cards_and_ship()
        {
            // Separate ship-only flag must not leave Kalidasa Nav cards in without the Corvette,
            // or the Corvette in without those cards.
            var game = GameSetup.Create(
                new[] { new PlayerSeat("p1", "Mal", Persephone) },
                new GameSetupOptions
                {
                    DealStartingJobs = false,
                    UseOperativesCorvette = true,
                    Rng = new SystemRng(12)
                });

            Assert.True(game.UseKalidasa);
            Assert.Equal(GameSetup.OperativeCorvetteStartSectorId, game.Tokens.OperativeCorvetteSectorId);
            Assert.Equal(4, game.Decks!.Border.CountCard("nav_persistent-pursuit"));
        }

        private static void AssertNoCorvetteNav(NavDecks decks)
        {
            foreach (var id in new[]
            {
                "nav_persistent-pursuit",
                "nav_hell-come-at-you-sideways",
                "nav_leave-no-ground-to-go-to"
            })
            {
                Assert.Equal(0, decks.Alliance.CountCard(id));
                Assert.Equal(0, decks.Border.CountCard(id));
                Assert.Equal(0, decks.Rim.CountCard(id));
            }
        }
    }
}
