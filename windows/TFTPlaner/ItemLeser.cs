using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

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
    public bool IstWerkzeug(string bild) => _nach.GetValueOrDefault(bild)?.Art == "werkzeug";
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

public sealed record ItemStand(IReadOnlyList<ItemTraeger> Traeger, IReadOnlyList<string> Lager, bool Kampf = false, int Balken = 0, bool ImSpiel = true)
{
    public IReadOnlyList<int> Sterne { get; init; } = [];
}

public sealed class ItemLeser
{
    private const int Breite = 1920, Hoehe = 1080, Kante = 22, Grob = 11;
    private const double Mindest = 0.70, MindestLager = 0.80, MindestTafel = 0.75;

    private sealed record Muster(string Bild, bool Werkzeug, float[] Fein, float[] Farbe, float[] Klein);
    private readonly record struct Fund(string Bild, double Wert, double X, double Y);

    private readonly List<Muster> _muster = [];

    public sealed class Pixel(Farbpunkt[] roh, int b, int h)
    {
        public int B => b;
        public int H => h;

        public static Pixel Aus(Pixelbild bild)
        {
            return new Pixel(bild.Punkte.ToArray(), bild.Width, bild.Height);
        }

        public Farbpunkt Punkt(int x, int y) => roh[y * b + x];
        public int Summe(int x, int y) { var c = roh[y * b + x]; return c.R + c.G + c.B; }
        public bool Innen(int x, int y) => x >= 0 && y >= 0 && x < b && y < h;
        public bool Gruen(int x, int y) { var c = roh[y * b + x]; return c.G > 110 && c.G * 2 > c.R * 3 && c.G * 2 > c.B * 3; }
        public bool Rot(int x, int y) { var c = roh[y * b + x]; return c.R > 105 && c.R * 2 > c.G * 5 && c.R * 2 > c.B * 5; }
        public bool RotBalken(int x, int y) { var c = roh[y * b + x]; return c.R > 95 && c.R * 2 > c.G * 5 && c.R * 2 > c.B * 5; }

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
            if (Pixelbild.LadeWebp(pfad(e.Bild)) is not { } bild) continue;
            using (bild)
            using (var gleich = bild.Skaliert(132, 132))
            {
                var px = Pixel.Aus(gleich);
                var roh = px.Feld(6, 6, 120, Kante)!;
                if (Genormt(roh) is { } f && Genormt(roh, true) is { } farbe && Genormt(px.Feld(6, 6, 120, Grob)!) is { } k)
                    _muster.Add(new Muster(e.Bild, e.Art == "werkzeug", f, farbe, k));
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

    private Fund? Suche(Pixel px, double x, double y, double seite, int spiel, bool lager = false)
    {
        var kandidaten = new List<(float Wert, Muster M, double X, double Y)>();
        for (int dy = -spiel; dy <= spiel; dy++)
            for (int dx = -spiel; dx <= spiel; dx++)
            {
                if (px.Feld(x + dx, y + dy, seite, Grob) is not { } roh || Genormt(roh) is not { } f) continue;
                foreach (var m in _muster)
                    if ((lager || !m.Werkzeug) && Gleich(f, m.Klein) is > 0.45f and var w) kandidaten.Add((w, m, x + dx, y + dy));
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

    private static int? Sterne(Pixel px, int bx, int by, bool rot = false)
    {
        if (bx < 24 || by < 8 || !px.Innen(bx + 60, by + 10)) return null;
        bool Gold(int x, int y) { var c = px.Punkt(x, y); return c.R > 130 && c.G > 110 && c.B * 4 < c.G * 3; }
        int rand = Enumerable.Range(1, 4).Max(d => Enumerable.Range(0, 60).Count(i => px.Summe(bx + i, by - d) < 150));
        bool Farbig(int x, int y) => rot ? px.RotBalken(x, y) : px.Gruen(x, y);
        int gruen = Enumerable.Range(0, 60).Count(i => Farbig(bx + i, by + 1)), dick = Enumerable.Range(0, 17).Count(i => Farbig(bx + i, by + 8));
        if (rand < 55 && gruen < 55 || gruen < 17 || dick >= 12) return null;
        int silber = 0, gold = 0, dunkel = 0;
        for (int y = by - 6; y <= by + 8; y++)
            for (int x = bx - 21; x <= bx - 4; x++)
            {
                var c = px.Punkt(x, y);
                if (c.R + c.G + c.B < 130) dunkel++;
                else if (c.R > 130 && c.G > 110 && c.G * 5 > c.R * 4 && c.B * 4 < c.G * 3) gold++;
                else if (c.G > 110 && c.B >= c.R && c.B * 5 < c.R * 8 && Math.Abs(c.B - c.G) < 40) silber++;
            }
        if (silber >= 42) return dunkel < 138 ? 2 : null;
        int rahmen = 0, kupfer = 0;
        for (int y = by - 5; y <= by - 2; y++)
            for (int x = bx; x <= bx + 6; x++)
                if (Gold(x, y)) rahmen++;
        if (gold >= 30 && silber < 30 && rahmen >= 6 && !(Gold(bx - 21, by - 6) && Gold(bx - 21, by + 8))) return 3;
        for (int y = by - 1; y <= by + 7; y++)
            for (int x = bx - 12; x <= bx - 5; x++)
                if (px.Punkt(x, y) is { R: > 60 } c && c.R * 4 > c.B * 5) kupfer++;
        return gruen >= 30 && kupfer >= (rand >= 55 && gruen >= 55 ? 12 : 25) ? 1 : null;
    }

    public readonly record struct Ausruestung(int? Sterne, IReadOnlyList<string> Items, int Unbekannt);

    public Ausruestung LiesAusruestung(Pixel px, int x, int y, bool rot)
    {
        int? sterne = Sterne(px, x, y, rot) ?? Sterne(px, x, y + 1, rot) ?? Sterne(px, x, y + 2, rot);
        if (sterne == 3 && SattesGold(px, x, y) < 4) sterne = 1;
        var items = new List<string>();
        double xx = x - 8, yy = y + 13;
        bool fest = false;
        int unbekannt = 0, offen = 0;
        for (int platz = 0; platz < 3; platz++)
        {
            if (Suche(px, xx, yy, 23.5, fest ? 1 : 4) is { Wert: >= Mindest } f)
            {
                items.Add(f.Bild);
                unbekannt += offen;
                (xx, yy, fest, offen) = (f.X, f.Y, true, 0);
            }
            else if (Rahmen(px, xx - 1, yy - 1)) { unbekannt += offen + 1; offen = 0; }
            else offen++;
            xx += 25.8;
        }
        return new Ausruestung(sterne, items, unbekannt);
    }

    public (List<string> Items, int Unklar) LiesFelder(Pixel px, IEnumerable<(double X, double Y, double Seite)> felder)
    {
        var items = new List<string>();
        int unklar = 0;
        foreach (var (x, y, seite) in felder)
        {
            if (px.Feld(x + seite * 0.15, y + seite * 0.15, seite * 0.7, 8) is not { } innen) continue;
            float m = innen.Average();
            if (m < 30 && innen.Max() < 60) continue;
            if (Suche(px, x, y, seite, 3, true) is { Wert: >= MindestTafel } f) items.Add(f.Bild);
            else unklar++;
        }
        return (items, unklar);
    }

    private static int SattesGold(Pixel px, int x, int y)
    {
        int n = 0;
        for (int yy = Math.Max(0, y - 6); yy < Math.Min(px.H, y + 9); yy++)
            for (int xx = Math.Max(0, x - 34); xx < Math.Max(1, x - 3); xx++)
                if (px.Punkt(xx, yy) is { R: > 170, G: > 135 } c && c.B * 2 < c.G) n++;
        return n;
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

    public ItemStand? Lesen(Pixelbild bild, NormRect inhalt)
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
                if (Suche(px, 32.5 + 57.0 * spalte - 18.5, 283.5 + 54.0 * reihe - 18.5, 37, 4, true) is { Wert: >= MindestLager } f) lager.Add(f.Bild);
        return new ItemStand(traeger, lager, kampf, gruene.Count)
        {
            Sterne = kampf ? [] : gruene.Where(p => p.Y <= 660).Select(p => Sterne(px, p.X, p.Y) ?? Sterne(px, p.X, p.Y + 1) ?? Sterne(px, p.X, p.Y + 2)).OfType<int>().ToList()
        };
    }

    public static string Buchstabe(int i) => ((char)('A' + i)).ToString();

    public static Pixelbild? Bogen(Pixelbild bild, NormRect inhalt, IReadOnlyList<Traeger> traeger)
    {
        if (traeger.Count == 0) return null;
        const int zelle = 175, h = 220, band = 34;
        var ganz = new Pixelbild(1400, h + band, new Farbpunkt(255, 255, 255));
        for (int i = 0; i < Math.Min(8, traeger.Count); i++)
        {
            var t = traeger[i];
            var feld = new NormRect((t.X - 30) / Breite, (t.Y - 6) / Hoehe, 124.0 / Breite, 156.0 / Hoehe);
            using var teil = Bank.Schnitt(bild, inhalt, feld, zelle - 4, h);
            if (teil is not null)
            {
                ganz.Zeichne(teil, i * zelle + 2, 0);
            }
            Bank.Schreibe(ganz, Bank.Buchstaben[i], i * zelle + 78, h + 4, 4);
        }
        return ganz;
    }
}
