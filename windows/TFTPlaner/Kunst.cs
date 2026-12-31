using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace TFTPlaner;

public static class Kunst
{
    private static readonly ConcurrentDictionary<(string Pfad, int Breite), Lazy<Task<BitmapSource?>>> Speicher = new();

    public static string Pfad(DataStore store, string bild)
    {
        var gross = Path.Combine(store.ResourcesDir, "kunst", $"{bild}.webp");
        return File.Exists(gross) ? gross : store.ImagePath(bild);
    }

    public static async void Setze(Border ziel, DataStore store, string bild, int breite, Rect ausschnitt)
    {
        var laden = Speicher.GetOrAdd((Pfad(store, bild), breite), k => new Lazy<Task<BitmapSource?>>(() => Task.Run(() => Lade(k.Pfad, k.Breite)))).Value;
        if (await laden is { } quelle) ziel.Background = new ImageBrush(quelle) { Stretch = Stretch.UniformToFill, Viewbox = ausschnitt };
    }

    private static BitmapSource? Lade(string pfad, int breite)
    {
        try
        {
            using var roh = SKBitmap.Decode(pfad);
            if (roh is null) return null;
            int b = Math.Min(breite, roh.Width), h = Math.Max(1, roh.Height * b / roh.Width);
            using var bild = new SKBitmap(new SKImageInfo(b, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            if (!roh.ScalePixels(bild, new SKSamplingOptions(SKCubicResampler.Mitchell))) return null;
            var fertig = BitmapSource.Create(b, h, 96, 96, PixelFormats.Pbgra32, null, bild.GetPixels(), bild.RowBytes * h, bild.RowBytes);
            fertig.Freeze();
            return fertig;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
