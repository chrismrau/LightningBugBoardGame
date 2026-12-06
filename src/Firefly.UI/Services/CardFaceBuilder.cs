using Firefly.Core.Cards;
using Firefly.Core.State;

namespace Firefly.UI.Services;

/// <summary>
/// Builds <see cref="CardFaceView"/> from kernel catalogs + Option B art URLs.
/// Shared by Buy/Deal Consider inspect and the ship sheet.
/// </summary>
public static class CardFaceBuilder
{
    public static CardFaceView? TryBuild(GameState game, CardInspectRequest request) =>
        TryBuild(game, request.Kind, request.Id);

    public static CardFaceView? TryBuild(GameState game, CardFaceKind kind, string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        return kind switch
        {
            CardFaceKind.Crew => FromCrew(game, id),
            CardFaceKind.Gear => FromGear(game, id),
            CardFaceKind.DriveCore => FromDriveCore(game, id),
            CardFaceKind.ShipUpgrade => FromShipUpgrade(game, id),
            CardFaceKind.Job => FromJob(game, id),
            CardFaceKind.Nav => FromNav(game, id),
            CardFaceKind.Misbehave => FromMisbehave(game, id),
            CardFaceKind.Bounty => FromBounty(game, id),
            CardFaceKind.Alert => FromAlert(game, id),
            CardFaceKind.Contact => FromContact(game, id),
            _ => null
        };
    }

    /// <summary>Resolve a Supply market card into the matching face kind.</summary>
    public static CardFaceView? FromSupply(GameState game, string supplyCardId)
    {
        if (game.Supply == null || !game.Supply.TryGet(supplyCardId, out var card))
            return null;

        return card.Kind switch
        {
            SupplyKind.Crew => FromCrew(game, card.Id),
            SupplyKind.Gear => FromGear(game, card.Id, printedCost: card.Cost),
            SupplyKind.DriveCore => FromDriveCore(game, card.Id, printedCost: card.Cost),
            SupplyKind.ShipUpgrade => FromShipUpgrade(game, card.Id, printedCost: card.Cost),
            _ => null
        };
    }

    public static CardFaceView? FromCrew(GameState game, string id)
    {
        CrewCard? crew = null;
        if (game.Crew != null && game.Crew.TryGet(id, out var fromCrew))
            crew = fromCrew;
        else if (game.Leaders != null && game.Leaders.TryGet(id, out var fromLeader))
            crew = fromLeader;

        if (crew == null)
            return null;

        var badges = new List<string>();
        if (crew.IsLeader) badges.Add("Leader");
        if (crew.Moral) badges.Add("Moral");
        if (crew.Wanted) badges.Add("Wanted");

        return new CardFaceView
        {
            Kind = CardFaceKind.Crew,
            Id = crew.Id,
            Title = crew.Name,
            Subtitle = crew.IsLeader ? "Leader" : "Crew",
            PortraitUrl = CardArtUrls.Crew(crew.Id),
            Cost = crew.Cost,
            ShowSkills = true,
            Fight = crew.Fight,
            Tech = crew.Tech,
            Talk = crew.Talk,
            Keywords = crew.Keywords,
            Professions = crew.Professions,
            Badges = badges,
            BodyText = crew.Description
        };
    }

    public static CardFaceView? FromGear(GameState game, string id, int? printedCost = null)
    {
        if (game.Gear == null || !game.Gear.TryGet(id, out var gear))
            return null;

        var cost = printedCost ?? SupplyCost(game, id);
        return new CardFaceView
        {
            Kind = CardFaceKind.Gear,
            Id = gear.Id,
            Title = gear.Name,
            Subtitle = "Gear",
            PortraitUrl = CardArtUrls.Gear(gear.Id),
            Cost = cost,
            ShowSkills = gear.Fight > 0 || gear.Tech > 0 || gear.Talk > 0,
            Fight = gear.Fight,
            Tech = gear.Tech,
            Talk = gear.Talk,
            Keywords = gear.Keywords,
            BodyText = gear.Description
        };
    }

    public static CardFaceView? FromDriveCore(GameState game, string id, int? printedCost = null)
    {
        if (game.DriveCores == null || !game.DriveCores.TryResolve(id, out var core))
            return null;

        var badges = new List<string>();
        if (core.Locked) badges.Add("Locked");
        if (!core.RequiresFuel) badges.Add("No fuel to initiate");
        if (core.IgnoreBreakdowns) badges.Add("Ignore Breakdowns");

        return new CardFaceView
        {
            Kind = CardFaceKind.DriveCore,
            Id = core.Id,
            Title = core.Name,
            Subtitle = $"Drive Core · Range {core.Range}",
            PortraitUrl = CardArtUrls.DriveCore(core.Id),
            Cost = printedCost ?? SupplyCost(game, id),
            Badges = badges,
            BodyText = core.Description,
            SecondaryText = $"Mosey up to {core.MoseyRange}"
        };
    }

    public static CardFaceView? FromShipUpgrade(GameState game, string id, int? printedCost = null)
    {
        if (game.ShipUpgradeCatalog == null || !game.ShipUpgradeCatalog.TryGet(id, out var upgrade))
            return null;

        return new CardFaceView
        {
            Kind = CardFaceKind.ShipUpgrade,
            Id = upgrade.Id,
            Title = upgrade.Name,
            Subtitle = "Ship Upgrade",
            PortraitUrl = CardArtUrls.ShipUpgrade(upgrade.Id),
            Cost = printedCost ?? SupplyCost(game, id),
            BodyText = upgrade.Description
        };
    }

    public static CardFaceView? FromJob(GameState game, string id)
    {
        if (game.Jobs == null || !game.Jobs.TryGet(id, out var job))
            return null;

        var badges = new List<string>();
        if (job.Legal) badges.Add("Legal");
        else badges.Add("Illegal");
        if (job.Immoral) badges.Add("Immoral");
        if (!string.IsNullOrWhiteSpace(job.JobType)) badges.Add(job.JobType!);

        var pay = job.PayBase != null
            ? $"${job.PayBase:N0}"
            : (string.IsNullOrWhiteSpace(job.PayRaw) ? null : job.PayRaw);

        var bodyParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(job.Description))
            bodyParts.Add(job.Description!);
        if (!string.IsNullOrWhiteSpace(job.Special))
            bodyParts.Add(job.Special!);
        if (!string.IsNullOrWhiteSpace(job.Bonus))
            bodyParts.Add($"Bonus: {job.Bonus}");

        return new CardFaceView
        {
            Kind = CardFaceKind.Job,
            Id = job.Id,
            Title = job.Name,
            Subtitle = job.ContactName,
            PayLabel = pay,
            Badges = badges,
            PickupLabel = FormatSite("Pick-up", job.PickupLocation, job.PickupDetails),
            DropoffLabel = FormatSite("Drop-off", job.DropoffLocation, job.DropoffDetails),
            BodyText = bodyParts.Count == 0 ? null : string.Join("\n\n", bodyParts)
        };
    }

    public static CardFaceView? FromNav(GameState game, string id)
    {
        if (game.Decks?.Catalog == null
            || !game.Decks.Catalog.Cards.TryGetValue(id, out var card))
            return null;

        var badges = new List<string>();
        if (!string.IsNullOrWhiteSpace(card.Type)) badges.Add(card.Type);
        if (card.IsReshuffle) badges.Add("Reshuffle");

        var sections = card.Options
            .Select(o => new CardFaceSection(
                string.IsNullOrWhiteSpace(o.Name) ? o.Outcome.ToString() : o.Name!,
                o.Details,
                o.Outcome.ToString()))
            .ToList();

        return new CardFaceView
        {
            Kind = CardFaceKind.Nav,
            Id = card.Id,
            Title = card.Name,
            Subtitle = "Nav",
            Badges = badges,
            Sections = sections
        };
    }

    public static CardFaceView? FromMisbehave(GameState game, string id)
    {
        if (game.MisbehaveCatalog == null || !game.MisbehaveCatalog.TryGet(id, out var card))
            return null;

        var badges = new List<string>();
        if (!string.IsNullOrWhiteSpace(card.Suit)) badges.Add(card.Suit!);
        if (!string.IsNullOrWhiteSpace(card.Keyword)) badges.Add(card.Keyword!);
        if (card.IsReshuffle) badges.Add("Reshuffle");
        if (card.Bribes) badges.Add("Bribes");
        if (card.Kosherized) badges.Add("Kosherized");

        var sections = card.Options
            .Select(o => new CardFaceSection(
                string.IsNullOrWhiteSpace(o.Name) ? "Option" : o.Name,
                o.Details))
            .ToList();

        return new CardFaceView
        {
            Kind = CardFaceKind.Misbehave,
            Id = card.Id,
            Title = card.Name,
            Subtitle = string.IsNullOrWhiteSpace(card.Ace) ? "Misbehave" : $"Ace · {card.Ace}",
            Badges = badges,
            SecondaryText = card.Other,
            Sections = sections
        };
    }

    public static CardFaceView? FromBounty(GameState game, string id)
    {
        if (game.Bounties == null || !game.Bounties.TryResolve(id, out var bounty))
            return null;

        string? portrait = null;
        if (game.Crew != null)
        {
            var crew = ExpansionChromeBuilder.ResolveCrewForBounty(game.Crew, bounty);
            if (crew != null)
                portrait = CardArtUrls.Crew(crew.Id);
        }

        var badges = new List<string> { bounty.IsCortex ? "Cortex Alert" : "Wanted" };
        if (bounty.Immoral) badges.Add("Immoral");
        if (bounty.BotchKill > 0) badges.Add($"Botch Kill {bounty.BotchKill}");

        return new CardFaceView
        {
            Kind = CardFaceKind.Bounty,
            Id = bounty.Id,
            Title = bounty.Name,
            Subtitle = "Bounty",
            PortraitUrl = portrait,
            PayLabel = $"${bounty.Pay:N0}",
            Badges = badges,
            PickupLabel = string.IsNullOrWhiteSpace(bounty.PickupPlanet) ? null : $"Pick-up · {bounty.PickupPlanet}",
            DropoffLabel = string.IsNullOrWhiteSpace(bounty.DropoffPlanet) ? null : $"Drop-off · {bounty.DropoffPlanet}",
            BodyText = bounty.Description,
            EmblemFrameId = "I-SHOWDOWN"
        };
    }

    public static CardFaceView? FromAlert(GameState game, string id)
    {
        AllianceAlertCard? alert = null;
        if (game.AllianceAlerts != null && game.AllianceAlerts.TryGet(id, out var fromCatalog))
            alert = fromCatalog;
        else if (game.AllianceAlertDeck?.Active != null
                 && string.Equals(game.AllianceAlertDeck.Active.Id, id, StringComparison.OrdinalIgnoreCase))
            alert = game.AllianceAlertDeck.Active;

        if (alert == null)
            return null;

        var badges = new List<string>();
        if (alert.SystemWide) badges.Add("System Wide");
        if (!string.IsNullOrWhiteSpace(alert.SourceLabel)) badges.Add(alert.SourceLabel!);

        var secondary = alert.SystemWideText?.Replace("\\n", "\n", StringComparison.Ordinal);

        return new CardFaceView
        {
            Kind = CardFaceKind.Alert,
            Id = alert.Id,
            Title = alert.Name,
            Subtitle = "Alliance Alert",
            Badges = badges,
            BodyText = alert.Detail,
            SecondaryText = secondary,
            EmblemFrameId = "I-ALLIANCE-COLOR"
        };
    }

    public static CardFaceView? FromContact(GameState game, string id)
    {
        if (game.Contacts == null)
            return null;

        ContactCard? contact = null;
        if (game.Contacts.TryGet(id, out var byId))
            contact = byId;
        else if (game.Contacts.TryFindByName(id, out var byName))
            contact = byName;

        if (contact == null)
            return null;

        return new CardFaceView
        {
            Kind = CardFaceKind.Contact,
            Id = contact.Id,
            Title = contact.Name,
            Subtitle = contact.Planet,
            PortraitUrl = CardArtUrls.Contact(contact.Id),
            BodyText = "Full printed Contact card scan (not Option B)."
        };
    }

    /// <summary>
    /// Best-effort face for a PendingChoice context token (card id, <c>id:option</c>,
    /// <c>bounty-board:…:id</c>, etc.). Returns null when no catalog entry matches.
    /// </summary>
    public static CardFaceView? TryBuildFromContext(GameState game, string? kind, string? contextId)
    {
        if (string.IsNullOrWhiteSpace(contextId))
            return null;

        foreach (var candidate in ContextIdCandidates(contextId))
        {
            var face =
                FromMisbehave(game, candidate)
                ?? FromNav(game, candidate)
                ?? FromJob(game, candidate)
                ?? FromBounty(game, candidate)
                ?? FromAlert(game, candidate)
                ?? FromCrew(game, candidate)
                ?? FromGear(game, candidate)
                ?? FromDriveCore(game, candidate)
                ?? FromShipUpgrade(game, candidate)
                ?? FromContact(game, candidate)
                ?? FromSupply(game, candidate);
            if (face != null)
                return face;
        }

        // Kind hint when ContextId alone is ambiguous / opaque.
        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (kind.Contains("alert", StringComparison.OrdinalIgnoreCase)
                && game.AllianceAlertDeck?.Active != null)
                return FromAlert(game, game.AllianceAlertDeck.Active.Id);
        }

        return null;
    }

    private static IEnumerable<string> ContextIdCandidates(string contextId)
    {
        yield return contextId;

        // Nav pay / bribe: "cardId:optionIndex"
        var lastColon = contextId.LastIndexOf(':');
        if (lastColon > 0)
            yield return contextId[..lastColon];

        // Bounty board: "bounty-board:confront:id" / "bounty-board:jump:id"
        if (contextId.StartsWith("bounty-board:", StringComparison.OrdinalIgnoreCase))
        {
            var parts = contextId.Split(':');
            if (parts.Length >= 3)
                yield return parts[^1];
        }
    }

    private static int? SupplyCost(GameState game, string id)
    {
        if (game.Supply != null && game.Supply.TryGet(id, out var card))
            return card.Cost;
        return null;
    }

    private static string? FormatSite(string label, string? location, string? details)
    {
        if (string.IsNullOrWhiteSpace(location) && string.IsNullOrWhiteSpace(details))
            return null;
        if (string.IsNullOrWhiteSpace(details))
            return $"{label} · {location}";
        if (string.IsNullOrWhiteSpace(location))
            return $"{label} · {details}";
        return $"{label} · {location} — {details}";
    }
}
