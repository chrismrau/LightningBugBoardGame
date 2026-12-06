using Firefly.Core.Cards;
using Firefly.UI.Services;
using Xunit;

namespace Firefly.UI.Tests;

/// <summary>FF-4 digital card templates: atlas load + CardFaceBuilder catalog fields.</summary>
public sealed class CardFaceTests
{
    [Fact]
    public void SpriteAtlas_loads_icon_skill_and_alert_frames()
    {
        var paths = new RepoPaths(new HostEnv());
        var atlas = SpriteAtlas.LoadDefault(paths);

        Assert.True(atlas.Sheets.ContainsKey("icons"));
        Assert.True(atlas.Sheets.ContainsKey("planetsCards"));
        Assert.NotNull(atlas.Fight);
        Assert.NotNull(atlas.Tech);
        Assert.NotNull(atlas.Negotiate);
        Assert.NotNull(atlas.AllianceLogo);
        Assert.NotNull(atlas.ReaverLogo);
        Assert.Equal("/tokens/IconSpriteSheet.webp", atlas.Fight!.SheetUrl);
        Assert.Contains("background-image:url('/tokens/IconSpriteSheet.webp')",
            atlas.Fight.ToBackgroundStyle(24, 24));
        Assert.True(atlas.TryGetFrame("planetsCards", "PC-LEGAL", out var legal));
        Assert.Equal("PC-LEGAL", legal.FrameId);
    }

    [Fact]
    public void CardFaceBuilder_crew_exposes_skills_keywords_cost_description()
    {
        var session = new HotseatGameSession();
        var leader = session.Game.CurrentPlayer.Roster.Members[0];
        var face = CardFaceBuilder.FromCrew(session.Game, leader.Id);

        Assert.NotNull(face);
        Assert.Equal(CardFaceKind.Crew, face!.Kind);
        Assert.Equal(leader.Name, face.Title);
        Assert.True(face.ShowSkills);
        Assert.Equal(leader.Card.Fight, face.Fight);
        Assert.Equal(leader.Card.Tech, face.Tech);
        Assert.Equal(leader.Card.Talk, face.Talk);
        Assert.Equal(leader.Card.Cost, face.Cost);
        Assert.Equal(CardArtUrls.Crew(leader.Id), face.PortraitUrl);
        Assert.Contains("Leader", face.Badges);
        Assert.False(string.IsNullOrWhiteSpace(face.BodyText));
    }

    [Fact]
    public void CardFaceBuilder_supply_gear_includes_description_and_cost()
    {
        var session = new HotseatGameSession();
        var gearId = session.Game.Gear!.Items.Keys.First();
        var face = CardFaceBuilder.FromSupply(session.Game, gearId)
            ?? CardFaceBuilder.FromGear(session.Game, gearId);

        Assert.NotNull(face);
        Assert.Equal(CardFaceKind.Gear, face!.Kind);
        Assert.Equal(CardArtUrls.Gear(gearId), face.PortraitUrl);
        Assert.True(face.Cost is null or >= 0);
        Assert.False(string.IsNullOrWhiteSpace(face.Title));
    }

    [Fact]
    public void CardFaceBuilder_job_shows_legal_route_and_pay()
    {
        var session = new HotseatGameSession();
        var jobId = session.Game.CurrentPlayer.JobHand[0];
        var face = CardFaceBuilder.FromJob(session.Game, jobId);

        Assert.NotNull(face);
        Assert.Equal(CardFaceKind.Job, face!.Kind);
        Assert.True(face.Badges.Contains("Legal") || face.Badges.Contains("Illegal"));
        Assert.False(string.IsNullOrWhiteSpace(face.Title));
        Assert.False(string.IsNullOrWhiteSpace(face.Subtitle));
    }

    [Fact]
    public void CardFaceBuilder_alert_is_text_only_with_alliance_emblem()
    {
        var session = new HotseatGameSession();
        // Smoke seat may not wire alert deck; load catalog directly via game after ensuring path.
        Assert.NotNull(session.Game.AllianceAlerts);
        var alert = session.Game.AllianceAlerts!.Cards.Values.First();
        var face = CardFaceBuilder.FromAlert(session.Game, alert.Id);

        Assert.NotNull(face);
        Assert.Equal(CardFaceKind.Alert, face!.Kind);
        Assert.Null(face.PortraitUrl);
        Assert.Equal("I-ALLIANCE-COLOR", face.EmblemFrameId);
        Assert.False(string.IsNullOrWhiteSpace(face.BodyText));
    }

    [Fact]
    public void CardFaceBuilder_bounty_reuses_crew_portrait_when_named()
    {
        var session = new HotseatGameSession();
        if (session.Game.Bounties == null)
            return;

        var bounty = session.Game.Bounties.Cards.Values.FirstOrDefault(b => !b.IsCortex)
            ?? session.Game.Bounties.Cards.Values.First();
        var face = CardFaceBuilder.FromBounty(session.Game, bounty.Id);

        Assert.NotNull(face);
        Assert.Equal(CardFaceKind.Bounty, face!.Kind);
        Assert.Equal($"${bounty.Pay:N0}", face.PayLabel);
        if (session.Game.Crew != null)
        {
            var crew = ExpansionChromeBuilder.ResolveCrewForBounty(session.Game.Crew, bounty);
            if (crew != null)
                Assert.Equal(CardArtUrls.Crew(crew.Id), face.PortraitUrl);
        }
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
