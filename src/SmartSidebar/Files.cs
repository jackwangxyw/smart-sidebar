using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SmartSidebar;

/// <summary>How a file looks on the shelf.</summary>
static class Files
{
    static readonly Color[] Colors = [Ui.Rgb(0x8fd0ff), Ui.Rgb(0xb9f0a8), Ui.Rgb(0xffb3d1), Ui.Rgb(0xd7dce4), Ui.Rgb(0xc9b6ff)];

    /// <summary>PDF, STEP, or FILE when there is no usable extension.</summary>
    public static string Label(string path)
    {
        if (Directory.Exists(path)) return "DIR";
        string type = Path.GetFileNameWithoutExtension(path).Length == 0 ? "" : Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        return type.Length is > 0 and <= 5 ? type : "FILE";
    }

    /// <summary>The whole path for a drive, which has no name.</summary>
    public static string FolderName(string folder) => Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)) is { Length: > 0 } name ? name : folder;

    public static Color Color(string path) => Label(path) switch
    {
        "PDF" => Ui.Rgb(0xff7d6b),
        "ZIP" or "7Z" or "RAR" or "DIR" => Ui.Rgb(0xf3cf6b),
        "XLSX" or "CSV" or "XLS" => Ui.Rgb(0x7fdc9c),
        "STEP" or "STP" => Ui.Rgb(0x8fd0ff),
        var type => Colors[type.Sum(c => c) % Colors.Length],
    };

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory { [PreserveSig] int GetImage(System.Drawing.Size size, uint flags, out nint bitmap); }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint context, in Guid id, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, [MarshalAs(UnmanagedType.LPWStr)] out string? path);

    /// <summary>The same picture Explorer shows, or null for files that only have an icon. Can run on any thread.</summary>
    public static ImageSource? Thumbnail(string path)
    {
        if (SHCreateItemFromParsingName(path, 0, typeof(IShellItemImageFactory).GUID, out var item) != 0 || item == null) return null;
        try
        {
            if (item.GetImage(new(162, 162), 0x8, out nint bitmap) != 0) return null; // 0x8 = no icons
            try
            {
                var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                picture.Freeze();
                return picture;
            }
            finally { DeleteObject(bitmap); }
        }
        finally { Marshal.ReleaseComObject(item); }
    }

    static string? Known(string id) => SHGetKnownFolderPath(new Guid(id), 0, 0, out string? path) == 0 ? path : null;
    public static string? Downloads => Known("374DE290-123F-4565-9164-39C4925E467B");
    public static string? Screenshots => Known("B7BEDE81-DF94-4682-A7D8-57A52620B86F");
}
