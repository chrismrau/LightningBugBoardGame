using System.Collections.Generic;
using Firefly.Core.Actions;
using Firefly.Core.Cards;
using Firefly.Core.Data;
using Firefly.Core.Map;
using Firefly.Core.State;
using Xunit;

namespace Firefly.Core.Tests
{
    /// <summary>
    /// Slice E — remaining Nav thin-hook choices.
    /// Printed "You may" always offers Decline (prefs). FAQ 4.1: Drive Cores are not Ship Upgrades.
    /// Customs: "Contraband &amp; Fugitives not in your Stash are seized."
    /// Mag-Grappler (Supplies.tsv): "8+ Take 1 Ship Upgrade from any discard pile."
    /// </summary>
    public class NavThinHookChoiceTests
    {
        private const string Persephone = "alliance-lux-r1-01";
        private const string Pelorum = "alliance-lux-r1-02";

        [Fact]
        public void Rogue_Trader_unset_buy_suspends_GoodsMix_with_Decline_resume()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            player.Cash = 2000;
            player.Fuel = 0;
            player.Contraband = 0;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_a-rogue-trader"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out var suspendErr));
            Assert.Contains("Decline", suspendErr);
            Assert.Equal(PendingChoiceKinds.GoodsMix, game.PendingChoice!.Kind);
            Assert.True(GoodsMixContexts.TryParseOpportunityBuy(game.PendingChoice.ContextId, out var contra));
            Assert.True(contra);
            Assert.NotNull(resolver.FaceUp);

            Assert.True(
                resolver.TryResumeGoodsMix(
                    game,
                    new ChoiceSubmission
                    {
                        Values = new List<string> { "1", "1", "0", "2" }
                    },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(2000 - 200 - 300 - 800, player.Cash);
            Assert.Equal(1, player.Fuel);
            Assert.Equal(2, player.Contraband);
            Assert.Null(game.PendingChoice);
        }

        [Fact]
        public void Rogue_Trader_thin_hook_buy_skips_suspend()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            player.Cash = 2000;
            player.Fuel = 0;
            player.Parts = 0;
            player.Contraband = 0;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_a-rogue-trader"));
            resolver.DrawNext(game);

            var choice = new NavResolveChoice { BuyFuel = 1, BuyParts = 1, BuyContraband = 2 };
            Assert.True(NavSkillTestResolve.TryResolve(resolver, game, 0, out var resolution, out var error, choice: choice), error);
            Assert.Null(game.PendingChoice);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(1, player.Fuel);
        }

        [Fact]
        public void Freighter_Convoy_unset_purchase_suspends_then_Decline_keeps_flying()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            player.Cash = 1500;
            var cash = player.Cash;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_freighter-convoy"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.True(GoodsMixContexts.TryParseOpportunityBuy(game.PendingChoice!.ContextId, out var contra));
            Assert.False(contra);

            Assert.True(
                resolver.TryResumeGoodsMix(
                    game,
                    new ChoiceSubmission { Accepted = false },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(cash, player.Cash);
        }

        [Fact]
        public void Outbound_Colonists_unset_sell_suspends_with_Decline_option()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            player.Parts = 4;
            player.Cash = 0;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_outbound-colonists"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.Equal(PendingChoiceKinds.NavSellParts, game.PendingChoice!.Kind);
            Assert.Contains(NavSellPartsOptions.Decline, game.PendingChoice.Options!);
            Assert.Contains("3", game.PendingChoice.Options!);

            Assert.True(
                resolver.TryResumeSellParts(
                    game,
                    new ChoiceSubmission { SelectedOptionId = "3" },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(FlightOutcome.KeepFlying, resolution!.Outcome);
            Assert.Equal(1, player.Parts);
            Assert.Equal(1500, player.Cash);
        }

        [Fact]
        public void Damaged_Spy_Satellite_may_take_Cry_Baby_suspends_with_Decline()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            var cry = CryBabyCard();
            var market = new SupplyMarket("Persephone");
            market.Discard.Add(cry);
            game.SupplyDecks = new SupplyDecks(new[] { market });
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_damaged-spy-satellite"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 1, out _, out _));
            Assert.Equal(PendingChoiceKinds.NavDiscardGrab, game.PendingChoice!.Kind);
            Assert.Contains(cry.Id, game.PendingChoice.Options!);
            Assert.Contains(NavDiscardGrabOptions.Decline, game.PendingChoice.Options!);

            Assert.True(
                resolver.TryResumeDiscardGrab(
                    game,
                    new ChoiceSubmission { SelectedOptionId = NavDiscardGrabOptions.Decline },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.DoesNotContain(cry.Id, player.ShipUpgrades);
            Assert.Contains(cry, market.Discard);
        }

        [Fact]
        public void Damaged_Spy_Satellite_resume_takes_Cry_Baby()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            var cry = CryBabyCard();
            var market = new SupplyMarket("Persephone");
            market.Discard.Add(cry);
            game.SupplyDecks = new SupplyDecks(new[] { market });
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_damaged-spy-satellite"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 1, out _, out _));
            Assert.True(
                resolver.TryResumeDiscardGrab(
                    game,
                    new ChoiceSubmission { SelectedOptionId = cry.Id },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.Contains(cry.Id, player.ShipUpgrades);
            Assert.Empty(market.Discard);
        }

        [Fact]
        public void Objects_in_Space_unset_crew_grab_suspends_with_legal_Options()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            game.Crew = CrewCatalog.LoadDefault();
            var crewCard = ShepherdBookCard();
            var market = new SupplyMarket("Silverhold");
            market.Discard.Add(crewCard);
            game.SupplyDecks = new SupplyDecks(new[] { market });
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_objects-in-space"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.Equal(PendingChoiceKinds.NavDiscardGrab, game.PendingChoice!.Kind);
            Assert.Contains(crewCard.Id, game.PendingChoice.Options!);
            Assert.DoesNotContain(NavDiscardGrabOptions.Decline, game.PendingChoice.Options!);

            Assert.True(
                resolver.TryResumeDiscardGrab(
                    game,
                    new ChoiceSubmission { SelectedOptionId = crewCard.Id },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(FlightOutcome.FullStop, resolution!.Outcome);
            Assert.NotNull(player.Roster.Find("crew_shepherd-book"));
        }

        [Fact]
        public void Ship_Graveyard_success_unset_upgrade_suspends_Options_excluding_Drive_Core()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            Assert.True(player.Roster.TryHire(CrewCatalog.LoadDefault().Get("crew_kaylee"), out _));
            player.TechBonus = 8;
            var upgrade = CryBabyCard();
            var drive = new SupplyCard(
                "drive-core_mark-i",
                "Mark I",
                0,
                SupplyKind.DriveCore,
                new Dictionary<string, int> { ["Osiris"] = 1 });
            var market = new SupplyMarket("Osiris");
            market.Discard.Add(upgrade);
            market.Discard.Add(drive);
            game.SupplyDecks = new SupplyDecks(new[] { market });
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_ship-graveyard"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                0,
                out _,
                out _,
                ScriptedRng.FromDieFaces(6),
                new NavResolveChoice { SkillCheck = new SkillCheckChoice { AcceptReroll = false } }));
            Assert.Equal(PendingChoiceKinds.NavDiscardGrab, game.PendingChoice!.Kind);
            Assert.Contains(upgrade.Id, game.PendingChoice.Options!);
            Assert.DoesNotContain(drive.Id, game.PendingChoice.Options!);

            Assert.True(
                resolver.TryResumeDiscardGrab(
                    game,
                    new ChoiceSubmission { SelectedOptionId = upgrade.Id },
                    out var resolution,
                    out var error,
                    ScriptedRng.FromDieFaces(6)),
                error);
            Assert.True(resolution!.SkillCheck!.Success);
            Assert.Contains(upgrade.Id, player.ShipUpgrades);
            Assert.Contains(drive, market.Discard);
        }

        [Fact]
        public void Customs_stash_keep_still_suspends_GoodsMix()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            player.StashHold = 4;
            player.Contraband = 3;
            player.Fugitives = 3;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_customs-inspection"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 0, out _, out _));
            Assert.Equal(PendingChoiceKinds.GoodsMix, game.PendingChoice!.Kind);
            Assert.True(GoodsMixContexts.TryParseStashKeep(game.PendingChoice.ContextId, out var keep));
            Assert.Equal(4, keep);

            Assert.True(
                resolver.TryResumeGoodsMix(
                    game,
                    new ChoiceSubmission { Values = new List<string> { "3", "1" } },
                    out var resolution,
                    out var error),
                error);
            Assert.Equal(0, resolution!.ContrabandSeized);
            Assert.Equal(2, resolution.FugitivesSeized);
        }

        [Fact]
        public void MagGrappler_after_Nav_Salvage_two_upgrades_suspends_Options_not_Drive_Core()
        {
            var (game, resolver, player) = GameWithQueuedDraws(1);
            player.ShipUpgrades.Add(MagGrapplerAction.CardId);
            player.TechBonus = 8;
            var upgradeA = CryBabyCard();
            var upgradeB = new SupplyCard(
                "ship-upgrade_cargo-hold",
                "Cargo Hold",
                400,
                SupplyKind.ShipUpgrade,
                new Dictionary<string, int> { ["Persephone"] = 1 });
            var drive = new SupplyCard(
                "drive-core_mark-i",
                "Mark I",
                0,
                SupplyKind.DriveCore,
                new Dictionary<string, int> { ["Persephone"] = 1 });
            var market = new SupplyMarket("Persephone");
            market.Discard.Add(upgradeA);
            market.Discard.Add(upgradeB);
            market.Discard.Add(drive);
            game.SupplyDecks = new SupplyDecks(new[] { market });
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_damaged-spy-satellite"));
            resolver.DrawNext(game);

            // Decline Cry Baby grab, then Mag-Grappler Tech 8+ pick among upgrades.
            Assert.False(NavSkillTestResolve.TryResolve(resolver, 
                game,
                1,
                out _,
                out _,
                ScriptedRng.FromDieFaces(6),
                choice: new NavResolveChoice { DeclineDiscardGrab = true }));
            // DeclineDiscardGrab skips Cry Baby; Mag-Grappler should suspend.
            Assert.Equal(PendingChoiceKinds.MagGrapplerUpgrade, game.PendingChoice!.Kind);
            Assert.Contains(upgradeA.Id, game.PendingChoice.Options!);
            Assert.Contains(upgradeB.Id, game.PendingChoice.Options!);
            Assert.DoesNotContain(drive.Id, game.PendingChoice.Options!);
            Assert.Null(resolver.FaceUp);

            Assert.True(
                MagGrapplerAction.TryResumeUpgradePick(
                    game,
                    new ChoiceSubmission { SelectedOptionId = upgradeB.Id },
                    out var taken,
                    out var error),
                error);
            Assert.Equal(upgradeB.Id, taken);
            Assert.Contains(upgradeB.Id, player.ShipUpgrades);
            Assert.Contains(drive, market.Discard);
        }

        [Fact]
        public void Pay_or_decline_still_suspends_when_PayNavCost_unset()
        {
            var (game, resolver, player) = GameWithQueuedDraws(2);
            player.Parts = 1;
            game.Decks!.Alliance.PlaceOnTop(game.Decks.Catalog.Get("nav_first-rule-of-flying"));
            resolver.DrawNext(game);

            Assert.False(NavSkillTestResolve.TryResolve(resolver, game, 1, out _, out var error));
            Assert.Contains("Pay", error);
            Assert.Equal(PendingChoiceKinds.NavPayOrDecline, game.PendingChoice!.Kind);
            Assert.Equal(1, player.Parts);
        }

        private static SupplyCard CryBabyCard() =>
            new SupplyCard(
                "ship-upgrade_cry-baby",
                "Cry Baby",
                400,
                SupplyKind.ShipUpgrade,
                new Dictionary<string, int> { ["Persephone"] = 1 });

        private static SupplyCard ShepherdBookCard() =>
            new SupplyCard(
                "crew_shepherd-book",
                "Shepherd Book",
                200,
                SupplyKind.Crew,
                new Dictionary<string, int> { ["Silverhold"] = 1 });

        private static (GameState Game, NavResolver Resolver, PlayerState Player) GameWithQueuedDraws(int draws)
        {
            var map = SectorMap.LoadFromDirectory(GameData.MapDirectory);
            var decks = NavCatalog.BuildDecks(GameData.NavCardsPath, new SystemRng(3));
            var player = new PlayerState("p1", "Mal", Pelorum);
            var game = new GameState(map, new[] { player }, decks: decks);
            for (var i = 0; i < draws; i++)
                game.PendingNavDraws.Add(new PendingNavDraw(Pelorum, NavRegion.Alliance));
            return (game, new NavResolver(), player);
        }
    }
}
