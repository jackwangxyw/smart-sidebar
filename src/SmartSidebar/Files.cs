using System.IO;
using System.Windows.Media;

namespace SmartSidebar;

/// <summary>How a file without a picture looks on the shelf.</summary>
static class Files
{
    static readonly Color[] Colors = [Ui.Rgb(0x8fd0ff), Ui.Rgb(0xb9f0a8), Ui.Rgb(0xffb3d1), Ui.Rgb(0xd7dce4), Ui.Rgb(0xc9b6ff)];

    /// <summary>PDF, STEP, or FILE when there is no usable extension.</summary>
    public static string Label(string path)
    {
        if (Directory.Exists(path)) return "DIR";
        string type = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return type.Length is > 0 and <= 5 ? type : "FILE";
    }

    public static Color Color(string path) => Label(path) switch
    {
        "PDF" => Ui.Rgb(0xff7d6b),
        "ZIP" or "7Z" or "RAR" or "DIR" => Ui.Rgb(0xf3cf6b),
        "XLSX" or "CSV" or "XLS" => Ui.Rgb(0x7fdc9c),
        "STEP" or "STP" => Ui.Rgb(0x8fd0ff),
        var type => Colors[type.Sum(c => c) % Colors.Length],
    };
}
