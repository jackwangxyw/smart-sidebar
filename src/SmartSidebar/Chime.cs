using System.IO;
using System.Media;
using System.Text;

namespace SmartSidebar;

/// <summary>Three rising notes, the same as in the mockup.</summary>
static class Chime
{
    static readonly SoundPlayer Player = new(new MemoryStream(Wave()));

    public static void Play() { Player.Stream!.Position = 0; Player.Play(); }

    public static byte[] Wave()
    {
        const int rate = 44100;
        double[] notes = [659.3, 880, 1108.7];
        var samples = new short[(int)(rate * 1.25)];
        for (int i = 0; i < samples.Length; i++)
        {
            double sum = 0;
            for (int n = 0; n < notes.Length; n++)
            {
                double t = (double)i / rate - 0.02 - n * 0.12;
                if (t is < 0 or > 0.95) continue;
                double loud = t < 0.01 ? 0.16 * t / 0.01 : 0.16 * Math.Pow(0.0005 / 0.16, Math.Min(1, (t - 0.01) / 0.89));
                sum += loud * Math.Sin(2 * Math.PI * notes[n] * t);
            }
            samples[i] = (short)(sum * short.MaxValue);
        }
        var file = new MemoryStream();
        using var w = new BinaryWriter(file);
        int bytes = samples.Length * 2;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
        foreach (short s in samples) w.Write(s);
        return file.ToArray();
    }
}
