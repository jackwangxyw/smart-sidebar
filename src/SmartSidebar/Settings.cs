using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSidebar;

public enum Side { Right, Left }

/// <summary>What the mouse wheel does over the music bubble.</summary>
public enum MusicWheel { Scrub, Volume }

/// <summary>In the order the strip has them at first.</summary>
public enum ItemId { Music, Claude, Codex, System, Shelf, Timer }

/// <param name="Up">0 = bottom of the screen, 1 = top.</param>
/// <param name="Monitor">A <see cref="Screen.Id"/>, or null to follow Windows' primary monitor.</param>
/// <param name="Order">The strip from top to bottom. Items it leaves out come last.</param>
/// <param name="Off">Items that are turned off.</param>
/// <param name="Folders">Folders the shelf shows new files from, besides Downloads and screenshots.</param>
/// <param name="Shelf">Files kept on the shelf.</param>
/// <param name="RingSeconds">How long the timer rings. 0 = until hovered.</param>
/// <param name="BarWidth">The closed bar, in pixels at 100% scale.</param>
public sealed record Settings(Side Side = Side.Right, double Up = 0.5, string? Monitor = null, bool HideForFullscreen = true,
    ItemId[]? Order = null, ItemId[]? Off = null, bool Downloads = true, bool Screenshots = true, string[]? Folders = null, string[]? Shelf = null,
    double RingSeconds = 15, bool Sound = true, bool BigMusic = false, MusicWheel MusicWheel = MusicWheel.Scrub, double BarWidth = Settings.DefaultBarWidth, double BarLength = Settings.DefaultBarLength)
{
    public const double DefaultBarWidth = 6, DefaultBarLength = 130, ThinnestBar = 4, ThickestBar = 12, ShortestBar = 80, LongestBar = 260;

    /// <summary>Every item exactly once, from top to bottom.</summary>
    [JsonIgnore] public ItemId[] FullOrder => [.. (Order ?? []).Union(Enum.GetValues<ItemId>())];

    public bool IsOn(ItemId item) => Off?.Contains(item) != true;
    public Settings Turn(ItemId item, bool on) => this with { Off = [.. (Off ?? []).Except([item]), .. on ? Array.Empty<ItemId>() : [item]] };

    public Settings MoveItem(ItemId item, int to)
    {
        var order = FullOrder.Except([item]).ToList();
        order.Insert(Math.Clamp(to, 0, order.Count), item);
        return this with { Order = [.. order] };
    }


    /// <summary>Where everything that isn't a setting goes.</summary>
    public static readonly string Data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartSidebar");
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SmartSidebar", "settings.json");

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.General)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    /// <param name="damaged">The file couldn't be used. It now sits next to the old place as settings.damaged.json.</param>
    public static Settings Load(string path, out bool damaged)
    {
        damaged = false;
        if (!File.Exists(path)) return new();
        try
        {
            if (JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) is { Up: >= 0 and <= 1, RingSeconds: >= 0, BarWidth: >= ThinnestBar and <= ThickestBar, BarLength: >= ShortestBar and <= LongestBar } settings
                && settings.Folders?.Contains(null!) != true && settings.Shelf?.Contains(null!) != true) return settings;
        }
        catch (JsonException) { }
        damaged = true;
        File.Move(path, Path.ChangeExtension(path, ".damaged.json"), overwrite: true);
        return new();
    }

    /// <returns>False when the file can't be replaced, for example while another program has it open.</returns>
    public bool Save(string path)
    {
        try { Write(path, JsonSerializer.Serialize(this, Json)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // Written next to the real file and swapped in, so a crash halfway can't damage it.
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".new";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, overwrite: true);
    }
}
