using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using PixelRect = SixLabors.ImageSharp.Rectangle;

namespace TFTPlaner;

public sealed record ItemEintrag(
    [property: JsonPropertyName("bild")] string Bild,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("art")] string Art,
    [property: JsonPropertyName("aus")] List<string>? Aus = null,
    [property: JsonPropertyName("stamm")] string? Stamm = null);

public sealed class ItemBuch(List<ItemEintrag> alle)
{
    private readonly Dictionary<string, ItemEintrag> _nach = alle.DistinctBy(e => e.Bild).ToDictionary(e => e.Bild);

    public IReadOnlyList<ItemEintrag> Alle => alle;
    public IReadOnlyList<string>? Rezept(string bild) => _nach.GetValueOrDefault(bild)?.Aus;
    public string Name(string bild) => _nach.GetValueOrDefault(bild)?.Name ?? bild;
    public string Namen(IEnumerable<string> bilder) => string.Join(", ", bilder.Select(Name));
    public string ZaehltAls(string bild) => _nach.GetValueOrDefault(bild)?.Stamm ?? bild;
    public bool IstKomponente(string bild) => _nach.GetValueOrDefault(bild)?.Art == "komponente";

    public static ItemBuch Load(string resourcesDir)
    {
        try { return new(JsonSerializer.Deserialize<List<ItemEintrag>>(File.ReadAllText(Path.Combine(resourcesDir, "items.json"))) ?? []); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new([]); }
    }
}

public sealed record ItemTraeger(double X, double Y, IReadOnlyList<string> Items, int Unbekannt = 0, int? Bankplatz = null)
{
    public int Anzahl => Items.Count + Unbekannt;
}

public sealed record ItemStand(IReadOnlyList<ItemTraeger> Traeger, IReadOnlyList<string> Lager, bool Kampf = false, int Balken = 0, bool ImSpiel = true);

public sealed class ItemLeser
{
    private const int Breite = 1920, Hoehe = 1080, Kante = 22, Grob = 11;
    private const double Mindest = 0.70, MindestLager = 0.80;

    private sealed record Muster(string Bild, float[] Fein, float[] Farbe, float[] Klein);
    private readonly record struct Fund(string Bild, double Wert, double X, double Y);

    private readonly List<Muster> _muster = [];

    private sealed class Pixel(Rgba32[] roh, int b, int h)
    {
        public static Pixel Aus(Image<Rgba32> bild)
        {
            var px = new Rgba32[bild.Width * bild.Height];
            bild.CopyPixelDataTo(px);
            return new Pixel(px, bild.Width, bild.Height);
        }

        public int Summe(int x, int y) { var c = roh[y * b + x]; return c.R + c.G + c.B; }
        public bool Innen(int x, int y) => x >= 0 && y >= 0 && x < b && y < h;
        public bool Gruen(int x, int y) { var c = roh[y * b + x]; return c.G > 110 && c.G * 2 > c.R * 3 && c.G * 2 > c.B * 3; }
        public bool Rot(int x, int y) { var c = roh[y * b + x]; return c.R > 105 && c.R * 2 > c.G * 5 && c.R * 2 > c.B * 5; }

        public float[]? Feld(double x, double y, double seite, int punkte)
        {
            if (x < 0 || y < 0 || x + seite >= b || y + seite >= h) return null;
            var v = new float[punkte * punkte * 3];
            double schritt = seite / punkte;
            for (int j = 0; j < punkte; j++)
            {
                int y0 = (int)(y + j * schritt), y1 = Math.Max(y0 + 1, (int)(y + (j + 1) * schritt));
                for (int i = 0; i < punkte; i++)
                {
                    int x0 = (int)(x + i * schritt), x1 = Math.Max(x0 + 1, (int)(x + (i + 1) * schritt));
                    int r = 0, g = 0, bl = 0;
                    for (int yy = y0; yy < y1; yy++)
                        for (int xx = x0; xx < x1; xx++) { var c = roh[yy * b + xx]; r += c.R; g += c.G; bl += c.B; }
                    float n = (y1 - y0) * (x1 - x0);
                    int o = (j * punkte + i) * 3;
                    v[o] = r / n; v[o + 1] = g / n; v[o + 2] = bl / n;
                }
            }
            return v;
        }
    }

    public ItemLeser(ItemBuch buch, Func<string, string> pfad)
    {
        foreach (var e in buch.Alle)
        {
            if (Bank.LadeWebp(pfad(e.Bild)) is not { } bild) continue;
            using (bild)
            {
                bild.Mutate(c => c.Resize(132, 132));
                var px = Pixel.Aus(bild);
                var roh = px.Feld(6, 6, 120, Kante)!;
                if (Genormt(roh) is { } f && Genormt(roh, true) is { } farbe && Genormt(px.Feld(6, 6, 120, Grob)!) is { } k)
                    _muster.Add(new Muster(e.Bild, f, farbe, k));
            }
        }
    }

    private static float[]? Genormt(float[] v, bool jeFarbe = false)
    {
        var m = new float[3];
        for (int i = 0; i < v.Length; i++) m[i % 3] += v[i];
        for (int c = 0; c < 3; c++) m[c] /= v.Length / 3;
        if (!jeFarbe) m[0] = m[1] = m[2] = (m[0] + m[1] + m[2]) / 3;
        float q = 0;
        for (int i = 0; i < v.Length; i++) { float d = v[i] - m[i % 3]; q += d * d; }
        float n = MathF.Sqrt(q);
        if (n / MathF.Sqrt(v.Length) <= 7) return null;
        var aus = new float[v.Length];
        for (int i = 0; i < v.Length; i++) aus[i] = (v[i] - m[i % 3]) / n;
        return aus;
    }

    private static float Gleich(float[] a, float[] b)
    {
        var va = MemoryMarshal.Cast<float, Vector<float>>(a);
        var vb = MemoryMarshal.Cast<float, Vector<float>>(b);
        var summe = Vector<float>.Zero;
        for (int i = 0; i < va.Length; i++) summe += va[i] * vb[i];
        float s = Vector.Sum(summe);
        for (int i = va.Length * Vector<float>.Count; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    private Fund? Suche(Pixel px, double x, double y, double seite, int spiel)
    {
        var kandidaten = new List<(float Wert, Muster M, double X, double Y)>();
        for (int dy = -spiel; dy <= spiel; dy++)
            for (int dx = -spiel; dx <= spiel; dx++)
            {
                if (px.Feld(x + dx, y + dy, seite, Grob) is not { } roh || Genormt(roh) is not { } f) continue;
                foreach (var m in _muster)
                    if (Gleich(f, m.Klein) is > 0.45f and var w) kandidaten.Add((w, m, x + dx, y + dy));
            }
        Fund? bester = null;
        foreach (var k in kandidaten.OrderByDescending(k => k.Wert).Take(24))
        {
            if (px.Feld(k.X, k.Y, seite, Kante) is not { } roh || Genormt(roh) is not { } f || Genormt(roh, true) is not { } c || Gleich(c, k.M.Farbe) <= 0.55f) continue;
            double w = Gleich(f, k.M.Fein);
            if (w > (bester?.Wert ?? 0)) bester = new Fund(k.M.Bild, w, k.X, k.Y);
        }
        return bester;
    }

    private static List<(int X, int Y)> Balken(Pixel px)
    {
        var funde = new List<(int X, int Y)>();
        for (int y = 290; y < 765; y++)
            for (int x = 200; x < 1560;)
            {
                if (!px.Gruen(x, y) || px.Gruen(x - 1, y)) { x++; continue; }
                int ende = x, luecke = 0, n = 0;
                for (; ende < 1600 && luecke < 3; ende++)
                    if (px.Gruen(ende, y)) { n++; luecke = 0; } else luecke++;
                int x0 = x, y0 = y;
                if (n >= 18 && ende - x <= 80)
                {
                    int i = funde.FindIndex(f => Math.Abs(f.X - x0) < 40 && Math.Abs(f.Y - y0) < 14);
                    if (i < 0) funde.Add((x, y));
                    else if (y - funde[i].Y <= 2 && x < funde[i].X - 1) funde[i] = (x, y);
                }
                x = ende;
            }
        return funde;
    }

    private static int RoteBalken(Pixel px)
    {
        var funde = new List<(int X, int Y)>();
        for (int y = 130; y < 660; y++)
            for (int x = 400; x < 1500;)
            {
                if (!px.Rot(x, y)) { x++; continue; }
                int ende = x;
                while (ende < 1510 && (px.Rot(ende, y) || px.Rot(ende + 1, y))) ende++;
                int n = ende - x, mitte = x + n / 2, x0 = x, y0 = y;
                if (n is >= 18 and <= 80 && px.Rot(mitte, y + 1) && px.Rot(mitte, y + 2) && !px.Rot(mitte, y - 6) && !px.Rot(mitte, y + 8)
                    && !funde.Any(f => Math.Abs(f.X - x0) < 60 && Math.Abs(f.Y - y0) < 14)) funde.Add((x, y));
                x = ende + 1;
            }
        return funde.Count;
    }

    private static bool LagerSichtbar(Pixel px)
    {
        int dunkel = 0;
        for (int reihe = 0; reihe < 10; reihe++)
            foreach (int d in new[] { -27, 27 })
                if (px.Summe(32, (int)(283.5 + 54.0 * reihe) + d) < 190) dunkel++;
        return dunkel >= 16;
    }

    private static bool Rahmen(Pixel px, double x, double y)
    {
        int dunkel = 0, n = 0;
        for (int i = 0; i < 24; i++)
            foreach (var (xx, yy) in new[] { ((int)x + i, (int)y), ((int)x + i, (int)y + 25), ((int)x, (int)y + i) })
            {
                if (!px.Innen(xx, yy)) continue;
                n++;
                if (px.Summe(xx, yy) < 120) dunkel++;
            }
        if (dunkel / (double)Math.Max(1, n) <= 0.8 || px.Feld(x + 4, y + 4, 17, 8) is not { } innen) return false;
        float m = innen.Average(), q = innen.Sum(w => (w - m) * (w - m));
        return m > 45 && MathF.Sqrt(q / innen.Length) > 25;
    }

    public ItemStand? Lesen(Image<Rgba32> bild, NormRect inhalt)
    {
        using var teil = Bank.Schnitt(bild, inhalt, NormRect.Full, Breite, Hoehe);
        if (teil is null) return null;
        var px = Pixel.Aus(teil);
        var gruene = Balken(px);
        bool kampf = RoteBalken(px) >= 2, sichtbar = LagerSichtbar(px);
        if (!sichtbar || gruene.Count > 24) return new ItemStand([], [], kampf, gruene.Count, false);
        var traeger = new List<ItemTraeger>();
        foreach (var p in kampf ? [] : gruene)
        {
            var items = new List<string>();
            int unbekannt = 0;
            double x = p.X - 8, y = p.Y + 13;
            for (int platz = 0; platz < 3; platz++)
            {
                var f = Suche(px, x, y, 23.5, platz == 0 ? 4 : 1);
                if (f is { Wert: >= Mindest } g && (platz > 0 || (Math.Abs(g.X - p.X + 8.5) <= 1.5 && Math.Abs(g.Y - p.Y - 12) <= 1.5)))
                {
                    items.Add(g.Bild);
                    (x, y) = (g.X + 25.8, g.Y);
                }
                else if (Rahmen(px, x - 1, y - 1)) { unbekannt++; x += 25.8; }
                else break;
            }
            if (items.Count == 0 && unbekannt == 0) continue;
            int? bankplatz = p.Y > 660 ? Enumerable.Range(1, Bank.Anzahl).MinBy(i => Math.Abs(Bank.Punkt(i).X * 1920 - p.X - 30)) : null;
            traeger.Add(new ItemTraeger(p.X, p.Y, items, unbekannt, bankplatz));
        }
        var lager = new List<string>();
        for (int spalte = 0; spalte < 2; spalte++)
            for (int reihe = 0; reihe < 10; reihe++)
                if (Suche(px, 32.5 + 57.0 * spalte - 18.5, 283.5 + 54.0 * reihe - 18.5, 37, 4) is { Wert: >= MindestLager } f) lager.Add(f.Bild);
        return new ItemStand(traeger, lager, kampf, gruene.Count);
    }

    public static string Buchstabe(int i) => ((char)('A' + i)).ToString();

    public static Image<Rgba32>? Bogen(Image<Rgba32> bild, NormRect inhalt, IReadOnlyList<Traeger> traeger)
    {
        if (traeger.Count == 0) return null;
        const int zelle = 175, h = 220, band = 34;
        var ganz = new Image<Rgba32>(1400, h + band, new Rgba32(255, 255, 255));
        for (int i = 0; i < Math.Min(8, traeger.Count); i++)
        {
            var t = traeger[i];
            var feld = new NormRect((t.X - 30) / Breite, (t.Y - 6) / Hoehe, 124.0 / Breite, 156.0 / Hoehe);
            using var teil = Bank.Schnitt(bild, inhalt, feld, zelle - 4, h);
            if (teil is not null)
            {
                var ort = new SixLabors.ImageSharp.Point(i * zelle + 2, 0);
                ganz.Mutate(c => c.DrawImage(teil, ort, 1f));
            }
            Bank.Schreibe(ganz, Bank.Buchstaben[i], i * zelle + 78, h + 4, 4);
        }
        return ganz;
    }
}
