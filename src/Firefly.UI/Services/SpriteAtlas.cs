using System.Text.Json;

namespace Firefly.UI.Services;

/// <summary>
/// Machine-readable sprite sheet frames (<c>Data/Atlases/SpriteSheets.json</c>).
/// Used by Option B card templates for skill / alert / job chrome crops.
/// </summary>
public sealed class SpriteAtlas
{
    private readonly Dictionary<string, SpriteSheetView> _sheets;

    public IReadOnlyDictionary<string, SpriteSheetView> Sheets => _sheets;

    public SpriteAtlas(IEnumerable<SpriteSheetView> sheets)
    {
        _sheets = new Dictionary<string, SpriteSheetView>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in sheets)
            _sheets[sheet.Id] = sheet;
    }

    public bool TryGetFrame(string sheetId, string frameId, out SpriteFrameView frame)
    {
        frame = default!;
        if (!_sheets.TryGetValue(sheetId, out var sheet))
            return false;
        return sheet.Frames.TryGetValue(frameId, out frame!);
    }

    public SpriteFrameView? Fight => Frame("icons", "I-FIGHT");
    public SpriteFrameView? Tech => Frame("icons", "I-TECH");
    public SpriteFrameView? Negotiate => Frame("icons", "I-NEGOTIATE");
    public SpriteFrameView? AllianceLogo => Frame("icons", "I-ALLIANCE-COLOR");
    public SpriteFrameView? ReaverLogo => Frame("icons", "I-REAVER");
    public SpriteFrameView? Showdown => Frame("icons", "I-SHOWDOWN");

    public SpriteFrameView? Frame(string sheetId, string frameId) =>
        TryGetFrame(sheetId, frameId, out var frame) ? frame : null;

    public static SpriteAtlas LoadDefault(RepoPaths paths) =>
        LoadFromFile(ResolveAtlasPath(paths));

    public static SpriteAtlas LoadFromFile(string path)
    {
        if (!File.Exists(path))
            return new SpriteAtlas(Array.Empty<SpriteSheetView>());

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("sheets", out var sheetsNode))
            return new SpriteAtlas(Array.Empty<SpriteSheetView>());

        var sheets = new List<SpriteSheetView>();
        foreach (var prop in sheetsNode.EnumerateObject())
        {
            var node = prop.Value;
            var id = node.TryGetProperty("id", out var idNode)
                ? idNode.GetString() ?? prop.Name
                : prop.Name;
            var url = node.TryGetProperty("url", out var urlNode) ? urlNode.GetString() ?? "" : "";
            var width = node.TryGetProperty("width", out var wNode) ? wNode.GetInt32() : 0;
            var height = node.TryGetProperty("height", out var hNode) ? hNode.GetInt32() : 0;
            var frames = new Dictionary<string, SpriteFrameView>(StringComparer.OrdinalIgnoreCase);
            if (node.TryGetProperty("frames", out var framesNode))
            {
                foreach (var frameProp in framesNode.EnumerateObject())
                {
                    var f = frameProp.Value;
                    var x = f.GetProperty("x").GetInt32();
                    var y = f.GetProperty("y").GetInt32();
                    var fw = f.GetProperty("w").GetInt32();
                    var fh = f.GetProperty("h").GetInt32();
                    var label = f.TryGetProperty("label", out var l) ? l.GetString() : null;
                    frames[frameProp.Name] = new SpriteFrameView(id, url, width, height, frameProp.Name, x, y, fw, fh, label);
                }
            }

            sheets.Add(new SpriteSheetView(id, url, width, height, frames));
        }

        return new SpriteAtlas(sheets);
    }

    private static string ResolveAtlasPath(RepoPaths paths)
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "Data", "Atlases", "SpriteSheets.json"),
            Path.Combine(paths.Root, "Data", "Atlases", "SpriteSheets.json"),
            Path.Combine(paths.Root, "data", "Atlases", "SpriteSheets.json")
        };
        foreach (var path in candidates)
        {
            if (File.Exists(path))
                return path;
        }
        return candidates[^1];
    }
}

public sealed class SpriteSheetView
{
    public string Id { get; }
    public string Url { get; }
    public int Width { get; }
    public int Height { get; }
    public IReadOnlyDictionary<string, SpriteFrameView> Frames { get; }

    public SpriteSheetView(
        string id,
        string url,
        int width,
        int height,
        IReadOnlyDictionary<string, SpriteFrameView> frames)
    {
        Id = id;
        Url = url;
        Width = width;
        Height = height;
        Frames = frames;
    }
}

/// <summary>One crop rectangle on a sprite sheet, ready for CSS background-position sizing.</summary>
public sealed class SpriteFrameView
{
    public string SheetId { get; }
    public string SheetUrl { get; }
    public int SheetWidth { get; }
    public int SheetHeight { get; }
    public string FrameId { get; }
    public int X { get; }
    public int Y { get; }
    public int Width { get; }
    public int Height { get; }
    public string? Label { get; }

    public SpriteFrameView(
        string sheetId,
        string sheetUrl,
        int sheetWidth,
        int sheetHeight,
        string frameId,
        int x,
        int y,
        int width,
        int height,
        string? label)
    {
        SheetId = sheetId;
        SheetUrl = sheetUrl;
        SheetWidth = sheetWidth;
        SheetHeight = sheetHeight;
        FrameId = frameId;
        X = x;
        Y = y;
        Width = width;
        Height = height;
        Label = label;
    }

    /// <summary>Inline CSS for a sized crop via background-image.</summary>
    public string ToBackgroundStyle(int displayWidth, int displayHeight)
    {
        if (Width <= 0 || Height <= 0 || SheetWidth <= 0 || SheetHeight <= 0)
            return "";

        var scaleX = (double)displayWidth / Width;
        var scaleY = (double)displayHeight / Height;
        var bgW = SheetWidth * scaleX;
        var bgH = SheetHeight * scaleY;
        var posX = -(X * scaleX);
        var posY = -(Y * scaleY);
        return
            $"width:{displayWidth}px;height:{displayHeight}px;" +
            $"background-image:url('{SheetUrl}');" +
            $"background-size:{bgW:0.##}px {bgH:0.##}px;" +
            $"background-position:{posX:0.##}px {posY:0.##}px;" +
            "background-repeat:no-repeat;";
    }
}
