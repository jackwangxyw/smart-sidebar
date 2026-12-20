using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SmartSidebar;

static class Cover
{
    static readonly Color Plain = Ui.Rgb(0xe3e5e9);

    /// <summary>The cover's strongest color, bright enough to read on black. Light gray when it has no real color.</summary>
    /// <param name="pixels">Blue, green, red, alpha.</param>
    public static Color Accent(byte[] pixels)
    {
        // Every pixel votes for its hue, colorful ones count more. The winning twelfth of the color wheel is averaged.
        var votes = new (double Weight, double R, double G, double B)[12];
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            double b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], max = Math.Max(r, Math.Max(g, b)), spread = max - Math.Min(r, Math.Min(g, b));
            if (spread == 0) continue;
            double hue = max == r ? (g - b) / spread + 6 : max == g ? (b - r) / spread + 2 : (r - g) / spread + 4, weight = spread / 255 * (spread / max);
            ref var v = ref votes[(int)Math.Round(hue * 2) % 12];
            v = (v.Weight + weight, v.R + r * weight, v.G + g * weight, v.B + b * weight);
        }
        var best = votes.MaxBy(v => v.Weight);
        if (best.Weight < 0.02 * pixels.Length / 4 || best.Weight == 0) return Plain;

        double top = Math.Max(best.R, Math.Max(best.G, best.B)), red = best.R / top, green = best.G / top, blue = best.B / top; // as bright as this hue gets
        double light = 0.2126 * red + 0.7152 * green + 0.0722 * blue, white = light < 0.3 ? (0.3 - light) / (1 - light) : 0;
        byte Mix(double c) => (byte)Math.Round((c + (1 - c) * white) * 255);
        return Color.FromRgb(Mix(red), Mix(green), Mix(blue));
    }

    /// <summary>Reads a picture, no bigger than the big bubble needs. Can run on any thread.</summary>
    /// <returns>Null if it can't be read.</returns>
    public static (ImageSource Picture, Color Accent)? Read(Stream from)
    {
        var picture = new BitmapImage();
        picture.BeginInit();
        picture.CacheOption = BitmapCacheOption.OnLoad;
        picture.DecodePixelWidth = 484;
        picture.StreamSource = from;
        try { picture.EndInit(); }
        catch (Exception e) when (e is NotSupportedException or FileFormatException or ArgumentException or OverflowException or System.Runtime.InteropServices.COMException) { return null; } // what WPF throws for broken pictures and unknown formats
        picture.Freeze();
        var small = new FormatConvertedBitmap(new TransformedBitmap(picture, new ScaleTransform(48.0 / picture.PixelWidth, 48.0 / picture.PixelHeight)), PixelFormats.Bgra32, null, 0);
        var pixels = new byte[small.PixelWidth * small.PixelHeight * 4];
        small.CopyPixels(pixels, small.PixelWidth * 4, 0);
        return (picture, Accent(pixels));
    }
}
