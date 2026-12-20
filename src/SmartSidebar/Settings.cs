using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSidebar;

public enum Side { Right, Left }

/// <param name="Up">0 = bottom of the screen, 1 = top.</param>
/// <param name="Monitor">A <see cref="Screen.Id"/>, or null to follow Windows' primary monitor.</param>
public sealed record Settings(Side Side = Side.Right, double Up = 0.5, string? Monitor = null)
{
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
            if (JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) is { Up: >= 0 and <= 1 } settings) return settings;
        }
        catch (JsonException) { }
        damaged = true;
        File.Move(path, Path.ChangeExtension(path, ".damaged.json"), overwrite: true);
        return new();
    }

    // Written next to the real file and swapped in, so a crash halfway can't damage it.
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + ".new";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Json));
        File.Move(temporary, path, overwrite: true);
    }
}
