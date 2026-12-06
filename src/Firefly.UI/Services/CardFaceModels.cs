namespace Firefly.UI.Services;

/// <summary>Digital card face kinds for FF-4 templates (Option B plates + chrome).</summary>
public enum CardFaceKind
{
    Crew,
    Gear,
    DriveCore,
    ShipUpgrade,
    Job,
    Nav,
    Misbehave,
    Bounty,
    Alert,
    Contact
}

/// <summary>Request to open the shared card inspect surface.</summary>
public sealed record CardInspectRequest(CardFaceKind Kind, string Id);

/// <summary>One labeled block on multi-option decks (Nav / Misbehave).</summary>
public sealed record CardFaceSection(string Title, string Body, string? Outcome = null);

/// <summary>
/// Shared inspect view-model: skills, keywords, cost, ability text — not title+price only.
/// Contacts / ship boards stay full-scan exceptions elsewhere; Alert is text+chrome only.
/// </summary>
public sealed class CardFaceView
{
    public required CardFaceKind Kind { get; init; }
    public required string Id { get; init; }
    public required string Title { get; init; }
    public string? Subtitle { get; init; }
    public string? PortraitUrl { get; init; }
    public bool TextOnly => string.IsNullOrEmpty(PortraitUrl) && Kind is CardFaceKind.Alert or CardFaceKind.Job or CardFaceKind.Nav or CardFaceKind.Misbehave;
    public int? Cost { get; init; }
    public string? PayLabel { get; init; }
    public bool ShowSkills { get; init; }
    public int Fight { get; init; }
    public int Tech { get; init; }
    public int Talk { get; init; }
    public IReadOnlyList<string> Keywords { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Professions { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Badges { get; init; } = Array.Empty<string>();
    public string? BodyText { get; init; }
    public string? SecondaryText { get; init; }
    public string? PickupLabel { get; init; }
    public string? DropoffLabel { get; init; }
    public IReadOnlyList<CardFaceSection> Sections { get; init; } = Array.Empty<CardFaceSection>();
    /// <summary>Atlas frame id on the icons sheet (e.g. I-ALLIANCE-COLOR).</summary>
    public string? EmblemFrameId { get; init; }
    public string KindLabel => Kind switch
    {
        CardFaceKind.Crew => "Crew",
        CardFaceKind.Gear => "Gear",
        CardFaceKind.DriveCore => "Drive Core",
        CardFaceKind.ShipUpgrade => "Ship Upgrade",
        CardFaceKind.Job => "Job",
        CardFaceKind.Nav => "Nav",
        CardFaceKind.Misbehave => "Misbehave",
        CardFaceKind.Bounty => "Bounty",
        CardFaceKind.Alert => "Alliance Alert",
        CardFaceKind.Contact => "Contact",
        _ => Kind.ToString()
    };
}
