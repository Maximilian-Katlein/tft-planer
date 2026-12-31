using System.Buffers;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using SkiaSharp;
using PixelRect = System.Drawing.Rectangle;

namespace TFTPlaner;

[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct Farbpunkt(byte R, byte G, byte B, byte A = 255);

public enum Abtastung { Dreieck, Bikubisch, Lanczos }

public sealed class Pixelbild : IDisposable
{
    private const int MaxSeite = 4096;
    private Farbpunkt[]? _puffer;

    public int Width { get; }
    public int Height { get; }
    public PixelRect Bounds => new(0, 0, Width, Height);
    public Span<Farbpunkt> Punkte => (_puffer ?? throw new ObjectDisposedException(nameof(Pixelbild))).AsSpan(0, Width * Height);

    private Pixelbild(int breite, int hoehe)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(breite);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(hoehe);
        (Width, Height) = (breite, hoehe);
        _puffer = ArrayPool<Farbpunkt>.Shared.Rent(checked(breite * hoehe));
    }

    public Pixelbild(int breite, int hoehe, Farbpunkt grund) : this(breite, hoehe) => Punkte.Fill(grund);

    public Farbpunkt this[int x, int y]
    {
        get => Punkte[Stelle(x, y)];
        set => Punkte[Stelle(x, y)] = value;
    }

    private int Stelle(int x, int y) =>
        (uint)x < (uint)Width && (uint)y < (uint)Height ? y * Width + x : throw new ArgumentOutOfRangeException(nameof(x));

    public static Pixelbild AusBgrx(ReadOnlySpan<byte> bytes, int breite, int hoehe)
    {
        var bild = new Pixelbild(breite, hoehe);
        var ziel = bild.Punkte;
        for (int i = 0, o = 0; i < ziel.Length; i++, o += 4) ziel[i] = new Farbpunkt(bytes[o + 2], bytes[o + 1], bytes[o]);
        return bild;
    }

    public static Pixelbild? LadeWebp(string pfad)
    {
        try
        {
            using var daten = SKData.CreateCopy(File.ReadAllBytes(pfad));
            using var codec = SKCodec.Create(daten);
            if (codec is not { EncodedFormat: SKEncodedImageFormat.Webp } || codec.Info is not { Width: > 0 and <= MaxSeite, Height: > 0 and <= MaxSeite } info) return null;
            var bild = new Pixelbild(info.Width, info.Height);
            if (bild.MitZeiger((z, i) => codec.GetPixels(i, z)) == SKCodecResult.Success) return bild;
            bild.Dispose();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public Pixelbild Skaliert(int breite, int hoehe, Abtastung art = Abtastung.Bikubisch) => Ausschnitt(Bounds, breite, hoehe, art);

    public Pixelbild Ausschnitt(PixelRect teil, int breite, int hoehe, Abtastung art = Abtastung.Bikubisch)
    {
        if (teil.Width < 1 || teil.Height < 1 || !Bounds.Contains(teil)) throw new ArgumentOutOfRangeException(nameof(teil));
        var ziel = new Pixelbild(breite, hoehe);
        var aus = ziel.Punkte;
        var ein = Punkte;
        if (breite == teil.Width && hoehe == teil.Height)
        {
            for (int y = 0; y < hoehe; y++) ein.Slice((teil.Y + y) * Width + teil.X, breite).CopyTo(aus[(y * breite)..]);
            return ziel;
        }
        var (vonX, gewX, jeX) = Kern(teil.Width, breite, art);
        var (vonY, gewY, jeY) = Kern(teil.Height, hoehe, art);
        var zwischen = ArrayPool<Vector4>.Shared.Rent(checked(breite * teil.Height));
        var zeile = ArrayPool<Vector4>.Shared.Rent(Math.Max(breite, teil.Width));
        try
        {
            var z = zeile.AsSpan();
            for (int y = 0; y < teil.Height; y++)
            {
                var quelle = ein.Slice((teil.Y + y) * Width + teil.X, teil.Width);
                for (int x = 0; x < quelle.Length; x++)
                {
                    var c = quelle[x];
                    z[x] = c.A == 255 ? new Vector4(c.R, c.G, c.B, 255) : new Vector4(new Vector3(c.R, c.G, c.B) * (c.A / 255f), c.A);
                }
                var nach = zwischen.AsSpan(y * breite, breite);
                for (int x = 0; x < breite; x++)
                {
                    var g = gewX.AsSpan(x * jeX, jeX);
                    var werte = z.Slice(vonX[x], jeX);
                    var s = Vector4.Zero;
                    for (int i = 0; i < g.Length; i++) s += werte[i] * g[i];
                    nach[x] = s;
                }
            }
            for (int y = 0; y < hoehe; y++)
            {
                var summe = z[..breite];
                summe.Clear();
                for (int i = 0; i < jeY; i++)
                {
                    float g = gewY[y * jeY + i];
                    if (g == 0) continue;
                    var von = zwischen.AsSpan((vonY[y] + i) * breite, breite);
                    for (int x = 0; x < breite; x++) summe[x] += von[x] * g;
                }
                var nach = aus.Slice(y * breite, breite);
                for (int x = 0; x < breite; x++)
                {
                    var v = summe[x];
                    float a = v.W;
                    if (a <= 0) { nach[x] = default; continue; }
                    if (MathF.Abs(a - 255) > 0.01f) v *= 255 / a;
                    v = Vector4.Clamp(v + new Vector4(0.5f), Vector4.Zero, new Vector4(255));
                    nach[x] = new Farbpunkt((byte)v.X, (byte)v.Y, (byte)v.Z, (byte)Math.Clamp(a + 0.5f, 0, 255));
                }
            }
        }
        finally
        {
            ArrayPool<Vector4>.Shared.Return(zwischen);
            ArrayPool<Vector4>.Shared.Return(zeile);
        }
        return ziel;
    }

    public void Felder(PixelRect teil, int breite, int hoehe, ReadOnlySpan<PixelRect> felder, Span<Farbpunkt> ziel)
    {
        if (teil.Width < 1 || teil.Height < 1 || !Bounds.Contains(teil)) throw new ArgumentOutOfRangeException(nameof(teil));
        var (vonX, gewX, jeX) = Kern(teil.Width, breite, Abtastung.Dreieck);
        var (vonY, gewY, jeY) = Kern(teil.Height, hoehe, Abtastung.Dreieck);
        var ein = Punkte;
        var zeile = ArrayPool<Vector4>.Shared.Rent(Math.Max(breite, teil.Width));
        try
        {
            foreach (var feld in felder)
            {
                int oben = vonY[feld.Top], unten = vonY[feld.Bottom - 1] + jeY;
                int links = vonX[feld.Left], rechts = vonX[feld.Right - 1] + jeX;
                var zwischen = ArrayPool<Vector4>.Shared.Rent(checked(feld.Width * (unten - oben)));
                try
                {
                    var z = zeile.AsSpan();
                    for (int y = oben; y < unten; y++)
                    {
                        var quelle = ein.Slice((teil.Y + y) * Width + teil.X, teil.Width);
                        for (int x = links; x < rechts; x++)
                        {
                            var c = quelle[x];
                            z[x] = new Vector4(c.R, c.G, c.B, 255);
                        }
                        var nach = zwischen.AsSpan((y - oben) * feld.Width, feld.Width);
                        for (int x = 0; x < feld.Width; x++)
                        {
                            var g = gewX.AsSpan((feld.X + x) * jeX, jeX);
                            var werte = z.Slice(vonX[feld.X + x], jeX);
                            var s = Vector4.Zero;
                            for (int i = 0; i < g.Length; i++) s += werte[i] * g[i];
                            nach[x] = s;
                        }
                    }
                    for (int y = feld.Top; y < feld.Bottom; y++)
                    {
                        var summe = z[..feld.Width];
                        summe.Clear();
                        for (int i = 0; i < jeY; i++)
                        {
                            float g = gewY[y * jeY + i];
                            if (g == 0) continue;
                            var von = zwischen.AsSpan((vonY[y] + i - oben) * feld.Width, feld.Width);
                            for (int x = 0; x < von.Length; x++) summe[x] += von[x] * g;
                        }
                        var nach = ziel.Slice(y * breite + feld.X, feld.Width);
                        for (int x = 0; x < nach.Length; x++)
                        {
                            var v = Vector4.Clamp(summe[x] + new Vector4(0.5f), Vector4.Zero, new Vector4(255));
                            nach[x] = new Farbpunkt((byte)v.X, (byte)v.Y, (byte)v.Z);
                        }
                    }
                }
                finally { ArrayPool<Vector4>.Shared.Return(zwischen); }
            }
        }
        finally { ArrayPool<Vector4>.Shared.Return(zeile); }
    }

    private static (int[] Von, float[] Gewicht, int Je) Kern(int ein, int aus, Abtastung art)
    {
        double schritt = ein / (double)aus, skala = Math.Max(1, schritt);
        double radius = Math.Ceiling(skala * art switch { Abtastung.Dreieck => 1, Abtastung.Bikubisch => 2, _ => 3 });
        int je = Math.Min(ein, 2 * (int)radius + 1);
        var von = new int[aus];
        var gewicht = new float[aus * je];
        for (int i = 0; i < aus; i++)
        {
            double mitte = (i + 0.5) * schritt - 0.5;
            int links = Math.Max(0, (int)Math.Ceiling(mitte - radius)), rechts = Math.Min(ein - 1, (int)Math.Floor(mitte + radius));
            von[i] = Math.Min(links, ein - je);
            double summe = 0;
            for (int j = links; j <= rechts; j++) summe += Wert((j - mitte) / skala, art);
            for (int j = links; j <= rechts; j++) gewicht[i * je + j - von[i]] = (float)(Wert((j - mitte) / skala, art) / summe);
        }
        return (von, gewicht, je);
    }

    private static double Wert(double x, Abtastung art)
    {
        x = Math.Abs(x);
        static double Sinc(double v) => v < 1e-9 ? 1 : Math.Sin(Math.PI * v) / (Math.PI * v);
        return art switch
        {
            Abtastung.Dreieck => Math.Max(0, 1 - x),
            Abtastung.Bikubisch => x <= 1 ? (1.5 * x - 2.5) * x * x + 1 : x < 2 ? ((-0.5 * x + 2.5) * x - 4) * x + 2 : 0,
            _ => x < 3 ? Sinc(x) * Sinc(x / 3) : 0
        };
    }

    public void Zeichne(Pixelbild oben, int links, int hoch)
    {
        var teil = PixelRect.Intersect(Bounds, new PixelRect(links, hoch, oben.Width, oben.Height));
        if (teil.Width < 1 || teil.Height < 1) return;
        for (int y = teil.Top; y < teil.Bottom; y++)
        {
            var von = oben.Punkte.Slice((y - hoch) * oben.Width + teil.X - links, teil.Width);
            var nach = Punkte.Slice(y * Width + teil.X, teil.Width);
            for (int x = 0; x < von.Length; x++) nach[x] = von[x].A == 255 ? von[x] : Gemischt(von[x], nach[x]);
        }
    }

    private static Farbpunkt Gemischt(Farbpunkt o, Farbpunkt u)
    {
        float a = o.A / 255f, rest = u.A / 255f * (1 - a), ganz = a + rest;
        if (ganz <= 0) return default;
        byte M(byte p, byte q) => (byte)((p * a + q * rest) / ganz + 0.5f);
        return new Farbpunkt(M(o.R, u.R), M(o.G, u.G), M(o.B, u.B), (byte)(ganz * 255 + 0.5f));
    }

    public void Schreibe(string text, float x, float grundlinie, float groesse) => MitZeiger((zeiger, info) =>
    {
        using var flaeche = SKSurface.Create(info.WithAlphaType(SKAlphaType.Opaque), zeiger, info.RowBytes);
        using var schrift = SKTypeface.FromFamilyName("Arial", SKFontStyle.Bold);
        using var font = new SKFont(schrift, groesse);
        using var farbe = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        flaeche.Canvas.DrawText(text, x, grundlinie, SKTextAlign.Left, font, farbe);
        flaeche.Canvas.Flush();
        return true;
    });

    public byte[] Jpeg(int guete = 78) => Kodiert(SKEncodedImageFormat.Jpeg, guete);
    public byte[] Png() => Kodiert(SKEncodedImageFormat.Png, 100);

    private byte[] Kodiert(SKEncodedImageFormat format, int guete) => MitZeiger((zeiger, info) =>
    {
        using var karte = new SKPixmap(info, zeiger);
        using var daten = karte.Encode(format, guete) ?? throw new InvalidOperationException("Image could not be encoded.");
        return daten.ToArray();
    });

    private T MitZeiger<T>(Func<IntPtr, SKImageInfo, T> arbeit)
    {
        var griff = GCHandle.Alloc(_puffer ?? throw new ObjectDisposedException(nameof(Pixelbild)), GCHandleType.Pinned);
        try { return arbeit(griff.AddrOfPinnedObject(), new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Unpremul)); }
        finally { griff.Free(); }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _puffer, null) is { } p) ArrayPool<Farbpunkt>.Shared.Return(p);
    }
}
