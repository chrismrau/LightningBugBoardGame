using Firefly.Core.State;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>
/// P4 own ship sheet: live GameState → hold packing / crew / jobs / cash for smoke seat.
/// </summary>
public sealed class ShipSheetTests
{
    [Fact]
    public void Session_can_assign_onboard_gear_to_crew()
    {
        // FAQ 4.1 p.2: carried Gear Skill Points count; Onboard Gear does not.
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        player.Gear.Add("gear_kaylees-reprogrammer");
        Assert.Equal(0, player.TechBonus);
        Assert.True(session.TryAssignGear(
            "gear_kaylees-reprogrammer", player.Roster.Leader!.Id, out var error), error);
        Assert.Equal(2, player.TechBonus);
        Assert.True(session.TryUnassignGear("gear_kaylees-reprogrammer", out error), error);
        Assert.Equal(0, player.TechBonus);
    }

    [Fact]
    public void Smoke_setup_sheet_shows_Serenity_hold_crew_cash()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        var sheet = ShipSheetBuilder.From(session.Game, player);

        Assert.Equal("ship_serenity", sheet.ShipId);
        Assert.Equal("Serenity", sheet.ShipName);
        Assert.Equal(3000, sheet.Cash);
        Assert.Equal(6, sheet.Fuel);
        Assert.Equal(2, sheet.Parts);
        Assert.Equal(0, sheet.Warrants);
        Assert.Equal(HotseatGameSession.DefaultStartSectorId, sheet.HavenSectorId);
        Assert.Equal(HotseatGameSession.DefaultStartSectorId, sheet.SectorId);

        Assert.Equal(8, sheet.CargoHoldCells.Count);
        Assert.Equal(4, sheet.StashCells.Count);
        Assert.Empty(sheet.FuelOnlyStashCells);
        Assert.Equal(4, sheet.UsedGeneralHolds);
        Assert.Equal(12, sheet.GeneralHoldSlots);

        // 6 fuel + 2 parts → 4 general cells (HoldSpace: up to 2 fuel/parts per space).
        var filledCargo = sheet.CargoHoldCells.Count(c => c.Kind != HoldCellKind.Empty);
        Assert.Equal(4, filledCargo);
        Assert.All(sheet.StashCells, c => Assert.Equal(HoldCellKind.Empty, c.Kind));

        Assert.Single(sheet.Crew);
        var leader = sheet.Crew[0];
        Assert.True(leader.IsLeader);
        Assert.False(leader.Disgruntled);
        Assert.False(leader.Wanted);
        Assert.Null(leader.WantedTokenUrl);
        Assert.Equal("Malcolm", leader.Name);
        Assert.Equal("leader_malcolm", leader.Id);

        Assert.Equal(3, sheet.JobHand.Count);
        Assert.Empty(sheet.ActiveJobs);
        Assert.Empty(sheet.SolidWith);

        Assert.Equal("drive-core_radion-accelerator-mark-i", sheet.DriveCore.Id);
        Assert.Equal(5, sheet.DriveCore.Range);
        Assert.True(sheet.DriveCore.RequiresFuel);
        Assert.Equal(3, sheet.UpgradeSlotsFilled.Count);
        Assert.All(sheet.UpgradeSlotsFilled, u => Assert.True(u.Empty));

        Assert.Equal(CardArtUrls.ShipCard("ship_serenity"), sheet.ShipCardArtUrl);
        Assert.Equal(CardArtUrls.Crew("leader_malcolm"), leader.PortraitUrl);
    }

    [Fact]
    public void HoldPacker_fuel_only_stash_fills_before_general()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        player.FuelStash = 6;
        player.Fuel = 4;
        player.Parts = 0;
        player.CargoHold = 8;
        player.StashHold = 4;

        var packed = HoldPacker.Pack(player);
        Assert.Equal(6, packed.FuelOnly.Count);
        Assert.Equal(4, packed.FuelOnly.Count(c => c.Kind == HoldCellKind.Fuel));
        Assert.Equal(2, packed.FuelOnly.Count(c => c.Kind == HoldCellKind.Empty));
        Assert.All(packed.CargoHold, c => Assert.Equal(HoldCellKind.Empty, c.Kind));
        Assert.Equal(0, HoldSpace.UsedGeneral(player));
    }

    [Fact]
    public void HoldPacker_matches_HoldSpace_used_count()
    {
        var session = StartingJobsTestHelper.Ready();
        var player = session.Game.CurrentPlayer;
        player.Fuel = 3;
        player.Parts = 1;
        player.Cargo = 2;
        player.Contraband = 1;
        player.Passengers = 1;
        player.Fugitives = 1;

        var sheet = ShipSheetBuilder.From(session.Game, player);
        var filledGeneral =
            sheet.CargoHoldCells.Count(c => c.Kind != HoldCellKind.Empty)
            + sheet.StashCells.Count(c => c.Kind != HoldCellKind.Empty);

        Assert.Equal(HoldSpace.UsedGeneral(player), filledGeneral);
        Assert.Equal(HoldSpace.UsedGeneral(player), sheet.UsedGeneralHolds);
    }

    [Fact]
    public void PlayViewSnapshot_includes_ship_sheet()
    {
        var session = StartingJobsTestHelper.Ready();
        var snap = PlayViewSnapshot.From(session, session.Game.Map);
        Assert.Equal("Serenity", snap.ShipSheet.ShipName);
        Assert.Equal(snap.Cash, snap.ShipSheet.Cash);
        Assert.Equal(snap.Fuel, snap.ShipSheet.Fuel);
    }

    [Fact]
    public void Disgruntled_leader_is_visible_on_sheet()
    {
        var session = StartingJobsTestHelper.Ready();
        var leader = session.Game.CurrentPlayer.Roster.Leader!;
        leader.Disgruntled = true;

        var sheet = ShipSheetBuilder.From(session.Game, session.Game.CurrentPlayer);
        Assert.True(sheet.Crew[0].Disgruntled);
        Assert.True(sheet.Crew[0].IsLeader);
    }

    [Fact]
    public void Wanted_crew_and_leader_show_wanted_token_from_kernel_flag()
    {
        // C&P Wanted Crew Tokens (DC p.49): token on Wanted crew. Sheet reads kernel Wanted.
        var session = StartingJobsTestHelper.Ready();
        var game = session.Game;
        var player = game.CurrentPlayer;
        Assert.True(player.Roster.TryHire(game.Crew!.Get("crew_kaylee"), out _));
        Assert.True(player.Roster.TryHire(game.Crew.Get("crew_jayne"), out _));

        var kaylee = player.Roster.Find("crew_kaylee")!;
        Assert.False(kaylee.Wanted);
        kaylee.MarkWanted();
        player.Roster.Leader!.MarkWanted();

        var sheet = ShipSheetBuilder.From(game, player);
        var jayne = Assert.Single(sheet.Crew, c => c.Id == "crew_jayne");
        var kayleeRow = Assert.Single(sheet.Crew, c => c.Id == "crew_kaylee");
        var leader = Assert.Single(sheet.Crew, c => c.IsLeader);

        Assert.True(jayne.Wanted);
        Assert.Equal(TokenArtUrls.Wanted, jayne.WantedTokenUrl);
        Assert.True(kayleeRow.Wanted);
        Assert.Equal(TokenArtUrls.Wanted, kayleeRow.WantedTokenUrl);
        Assert.True(leader.Wanted);
        Assert.Equal(TokenArtUrls.Wanted, leader.WantedTokenUrl);
        Assert.Equal("/tokens/wanted.webp", TokenArtUrls.Wanted);

        var paths = new RepoPaths(new HostEnv());
        Assert.True(File.Exists(Path.Combine(paths.TokensDirectory, "wanted.webp")));
    }

    [Fact]
    public void Unwanted_crew_has_no_wanted_token_url()
    {
        var session = StartingJobsTestHelper.Ready();
        var game = session.Game;
        Assert.True(game.CurrentPlayer.Roster.TryHire(game.Crew!.Get("crew_kaylee"), out _));

        var sheet = ShipSheetBuilder.From(game, game.CurrentPlayer);
        var kaylee = Assert.Single(sheet.Crew, c => c.Id == "crew_kaylee");
        Assert.False(kaylee.Wanted);
        Assert.Null(kaylee.WantedTokenUrl);
        Assert.All(sheet.Crew.Where(c => !c.Wanted), c => Assert.Null(c.WantedTokenUrl));
    }

    [Fact]
    public void Bound_bounties_expose_one_CardFace_per_unique_bounty_no_count_fields()
    {
        // Prefs Bound presentation: CardFace / Crew portrait; no ×N badge (PBH Bound by Law).
        var session = StartingJobsTestHelper.Ready();
        session.StartNew(SmokeScenarios.DefaultId, useBountyDeck: true, seatCount: 1);
        StartingJobsTestHelper.KeepUpToLimit(session);
        var game = session.Game;
        var player = game.CurrentPlayer;

        // Seed two distinct Bound cards (sheet VM only — not a Work-action path).
        SeedBound(player, "bounty_helen", "Helen", "crew_helen");
        SeedBound(player, "bounty_billy", "Billy", "crew_billy");
        Assert.Equal(2, player.BoundBounties.Count);

        var sheet = ShipSheetBuilder.From(game, player);
        Assert.Equal(2, sheet.BoundBounties.Count);
        Assert.All(sheet.BoundBounties, b =>
        {
            Assert.False(string.IsNullOrWhiteSpace(b.BountyId));
            Assert.False(string.IsNullOrWhiteSpace(b.Name));
            Assert.NotNull(b.Face);
            Assert.Equal(CardFaceKind.Bounty, b.Face!.Kind);
            Assert.Equal(b.BountyId, b.Face.Id);
            Assert.Equal(b.Name, b.Face.Title);
            Assert.False(string.IsNullOrWhiteSpace(b.Face.PortraitUrl));
        });

        Assert.Contains(sheet.BoundBounties, b => b.BountyId == "bounty_helen");
        Assert.Contains(sheet.BoundBounties, b => b.BountyId == "bounty_billy");
        Assert.Equal(
            CardArtUrls.Crew("crew_helen"),
            sheet.BoundBounties.Single(b => b.BountyId == "bounty_helen").Face!.PortraitUrl);
    }

    private static void SeedBound(PlayerState player, string bountyId, string name, string crewId)
    {
        var bound = new BoundBounty(bountyId, name);
        bound.CrewIds.Add(crewId);
        player.BoundBounties.Add(bound);
    }

    private sealed class HostEnv : Microsoft.Extensions.Hosting.IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "Firefly.UI.Tests";
        public string ContentRootPath { get; set; } =
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Firefly.UI"));
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
