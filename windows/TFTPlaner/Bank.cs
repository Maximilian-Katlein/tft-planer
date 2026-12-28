using System.IO;
using System.Text.RegularExpressions;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using PixelRect = SixLabors.ImageSharp.Rectangle;
using WpfSize = System.Windows.Size;

namespace TFTPlaner;

public readonly record struct NormRect(double X, double Y, double W, double H)
{
    public static readonly NormRect Full = new(0, 0, 1, 1);
    public NormRect Within(NormRect whole) => new(whole.X + X * whole.W, whole.Y + Y * whole.H, W * whole.W, H * whole.H);
}

public static class SpielFeld
{
    public static NormRect Inhalt(double width, double height)
    {
        double sides = width / Math.Max(1, height);
        double k = sides > 16.0 / 9 * 1.01 ? 16.0 / 9 / sides : 1;
        return new NormRect((1 - k) / 2, 0, k, 1);
    }

    public static NormRect Runde(double width, double height) => new NormRect(0.354, 0, 0.19, 0.056).Within(Inhalt(width, height));

    public static (BoardTrapez Trapez, bool Manuell, NormRect? Bezug) Lege(BoardTrapez jetzt, bool manuell, NormRect? bezug, NormRect flaeche)
    {
        var automatisch = BoardTrapez.Standard().PlacedOn(flaeche);
        if (!manuell || jetzt.DistanceTo(automatisch) < 0.02) return (automatisch, false, null);
        return (bezug is { } alt && alt != flaeche ? jetzt.Moved(alt, flaeche) : jetzt, true, flaeche);
    }

    public static BoardTrapez PlacedOn(this BoardTrapez t, NormRect r) => t.Map(p => new NormPunkt(r.X + p.X * r.W, r.Y + p.Y * r.H));

    public static BoardTrapez Moved(this BoardTrapez t, NormRect a, NormRect b) =>
        a.W <= 0 || a.H <= 0 ? t : t.Map(p => new NormPunkt(b.X + (p.X - a.X) / a.W * b.W, b.Y + (p.Y - a.Y) / a.H * b.H));

    public static double DistanceTo(this BoardTrapez a, BoardTrapez b) =>
        a.Corners.Zip(b.Corners).Max(p => Math.Max(Math.Abs(p.First.X - p.Second.X), Math.Abs(p.First.Y - p.Second.Y)));
}

public sealed record Verkauf(int Platz, string Unit, string Grund)
{
    public string Zeile(AppLanguage lang) =>
        (Unit.Length == 0 ? $"{Lang.T("Bankplatz", "Bench slot", lang)} {Platz}" : $"{Unit} ({Lang.T("Platz", "slot", lang)} {Platz})")
        + (Grund.Length > 0 ? ", " + Grund : "");

    public string Marke(AppLanguage lang) =>
        Unit.Length == 0 ? Lang.T("Verkaufen", "Sell", lang) : $"{Lang.T("Verkaufen", "Sell", lang)} {Unit}";
}

public sealed record BankPlatz(string Unit, int Sicher)
{
    private static readonly Regex Muster = new(@"^(.*?)[\s:]+([0-9]{1,3})%?$", RegexOptions.Compiled);

    public bool Fremd => TextUtil.Key(Unit) == "fremd";

    public static BankPlatz Parse(string text) =>
        Muster.Match(text.Trim()) is { Success: true } m ? new(m.Groups[1].Value, int.Parse(m.Groups[2].Value)) : new(text, 0);
}

public sealed class Einkauf
{
    private readonly HashSet<string> _gekauft = [];
    private List<string> _shop = [];
    private List<string> _zuletzt = [];

    public IReadOnlySet<string> Gekauft => _gekauft;

    private static List<string> Ohne(List<string> a, List<string> b)
    {
        var rest = a.ToList();
        foreach (var n in b) rest.Remove(n);
        return rest;
    }

    public void Neu(IEnumerable<string> namen)
    {
        var jetzt = namen.Order(StringComparer.Ordinal).ToList();
        if (jetzt.Count == 0 || jetzt.SequenceEqual(_shop)) return;
        var weg = Ohne(_shop, jetzt);
        var dazu = Ohne(jetzt, _shop);
        _shop = jetzt;
        if (dazu.Count == 0)
        {
            _zuletzt = weg.Where(n => !_gekauft.Contains(n)).ToList();
            _gekauft.UnionWith(weg);
            return;
        }
        if (weg.Count == 0 && Ohne(dazu, _zuletzt).Count == 0) _gekauft.ExceptWith(dazu);
        _zuletzt = [];
    }
}

public sealed record BankStand(bool[] Balken, double[][] Signatur)
{
    public bool BalkenSichtbar => Balken.Contains(true);
    public List<int>? Belegt => BalkenSichtbar ? Enumerable.Range(1, Balken.Length).Where(i => Balken[i - 1]).ToList() : null;
}

public sealed record BankBild(Image<Rgba32> Streifen, BankStand Stand);

public static class Bank
{
    public const int Anzahl = 9;
    public const double Abstand = 0.1159;
    private const double MaxAbstand = 0.2;
    public const int MinFremd = 70;
    private const int Spalten = 14;
    private static readonly DecoderOptions NurWebp = new() { Configuration = new Configuration(new WebpConfigurationModule()), SkipMetadata = true };
    private static readonly NormRect Feld = new(0.18, 0.625, 0.57, 0.14);
    private static readonly NormRect Ausschnitt = new(0.17, 0.615, 0.59, 0.158);
    private static readonly string[][] Ziffern =
    [
        ["  #  ", " ##  ", "  #  ", "  #  ", "  #  ", "  #  ", " ### "],
        [" ### ", "#   #", "    #", "   # ", "  #  ", " #   ", "#####"],
        [" ### ", "#   #", "    #", "  ## ", "    #", "#   #", " ### "],
        ["   # ", "  ## ", " # # ", "#  # ", "#####", "   # ", "   # "],
        ["#####", "#    ", "#### ", "    #", "    #", "#   #", " ### "],
        [" ### ", "#    ", "#    ", "#### ", "#   #", "#   #", " ### "],
        ["#####", "    #", "   # ", "  #  ", "  #  ", "  #  ", "  #  "],
        [" ### ", "#   #", "#   #", " ### ", "#   #", "#   #", " ### "],
        [" ### ", "#   #", "#   #", " ####", "    #", "    #", " ### "]
    ];
    public static readonly string[][] Buchstaben =
    [
        [" ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"],
        ["#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### "],
        [" ### ", "#   #", "#    ", "#    ", "#    ", "#   #", " ### "],
        ["#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### "],
        ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####"],
        ["#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    "],
        [" ### ", "#   #", "#    ", "# ###", "#   #", "#   #", " ### "],
        ["#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #"]
    ];

    public static double U(int platz) => -0.004 + Abstand * (platz - 1);

    public static NormPunkt Punkt(int platz, double v = 1.229)
    {
        var p = BoardTrapez.Standard().Project(U(platz), v, new WpfSize(1, 1));
        return new NormPunkt(p.X, p.Y);
    }

    public static Image<Rgba32>? Schnitt(Image<Rgba32> bild, NormRect inhalt, NormRect teil, int breite, int? hoehe = null)
    {
        var r = teil.Within(inhalt).Within(new NormRect(0, 0, bild.Width, bild.Height));
        var px = PixelRect.FromLTRB((int)Math.Floor(r.X), (int)Math.Floor(r.Y), (int)Math.Ceiling(r.X + r.W), (int)Math.Ceiling(r.Y + r.H));
        px.Intersect(bild.Bounds);
        if (px.Width < 2 || px.Height < 2) return null;
        int h = hoehe ?? Math.Max(1, breite * px.Height / px.Width);
        return bild.Clone(c => c.Crop(px).Resize(breite, h, KnownResamplers.Triangle));
    }

    public static BankStand? Lesen(Image<Rgba32> bild, NormRect inhalt)
    {
        int b = (int)(Feld.W * 1920), h = (int)(Feld.H * 1080);
        using var teil = Schnitt(bild, inhalt, Feld, b, h);
        if (teil is null) return null;
        var px = new Rgba32[b * h];
        teil.CopyPixelDataTo(px);

        var balken = new bool[Anzahl];
        var signatur = new double[Anzahl][];
        for (int platz = 1; platz <= Anzahl; platz++)
        {
            var p = Punkt(platz);
            int mx = (int)((p.X - Feld.X) * 1920), my = (int)((p.Y - Feld.Y) * 1080);
            int laengste = 0;
            for (int y = Math.Max(0, my - 92); y < Math.Clamp(my - 27, 1, h); y++)
            {
                int lauf = 0;
                for (int x = Math.Max(0, mx - 50); x < Math.Min(b, mx + 55); x++)
                {
                    var c = px[y * b + x];
                    lauf = c.G > 110 && c.G > c.R * 1.5 && c.G > c.B * 1.5 ? lauf + 1 : 0;
                    laengste = Math.Max(laengste, lauf);
                }
            }
            balken[platz - 1] = laengste >= 30;

            var topf = new double[64];
            double n = 0;
            for (int y = Math.Max(0, my - 29); y < Math.Min(h, my + 41); y++)
                for (int x = Math.Max(0, mx - 42); x < Math.Min(b, mx + 42); x++)
                {
                    var c = px[y * b + x];
                    topf[(c.R >> 6) * 16 + (c.G >> 6) * 4 + (c.B >> 6)]++;
                    n++;
                }
            signatur[platz - 1] = topf.Select(t => t / Math.Max(1, n)).ToArray();
        }
        return new BankStand(balken, signatur);
    }

    public static double Unterschied(double[] a, double[] b) => a.Zip(b).Sum(p => Math.Abs(p.First - p.Second)) / 2;

    public static bool Unveraendert(int platz, BankStand vorher, BankStand jetzt)
    {
        int i = platz - 1;
        if (i < 0 || i >= vorher.Signatur.Length || i >= jetzt.Signatur.Length) return false;
        if (i < vorher.Balken.Length && i < jetzt.Balken.Length && vorher.Balken[i] && jetzt.BalkenSichtbar && !jetzt.Balken[i]) return false;
        return Unterschied(vorher.Signatur[i], jetzt.Signatur[i]) < MaxAbstand;
    }

    public static Image<Rgba32>? Streifen(Image<Rgba32> bild, NormRect inhalt)
    {
        const int breite = 1400, band = 46, punkt = 5, jeReihe = 5;
        double halb = (Punkt(2).X - Punkt(1).X) / 2;
        NormRect Reihe(int erster, int plaetze) => new(Punkt(erster).X - halb, Ausschnitt.Y, halb * 2 * plaetze, Ausschnitt.H);
        using var oben = Schnitt(bild, inhalt, Reihe(1, jeReihe), breite);
        if (oben is null) return null;
        int h = oben.Height;
        using var unten = Schnitt(bild, inhalt, Reihe(jeReihe + 1, Anzahl - jeReihe), breite * (Anzahl - jeReihe) / jeReihe, h);
        if (unten is null) return null;
        var ganz = new Image<Rgba32>(breite, 2 * (h + band), new Rgba32(255, 255, 255));
        ganz.Mutate(c => c.DrawImage(oben, new SixLabors.ImageSharp.Point(0, 0), 1f).DrawImage(unten, new SixLabors.ImageSharp.Point(0, h + band), 1f));
        for (int platz = 1; platz <= Anzahl; platz++)
        {
            int reihe = (platz - 1) / jeReihe;
            double mitte = Punkt(platz).X - Punkt(reihe * jeReihe + 1).X + halb;
            int links = (int)(mitte / (halb * 2 * jeReihe) * breite) - 12;
            int y0 = reihe * (h + band) + h + 6;
            Schreibe(ganz, Ziffern[platz - 1], links, y0, punkt);
        }
        return ganz;
    }

    public static void Schreibe(Image<Rgba32> ganz, string[] zeichen, int links, int oben, int punkt)
    {
        for (int zy = 0; zy < 7 * punkt; zy++)
            for (int zx = 0; zx < 5 * punkt; zx++)
            {
                int x = links + zx, y = oben + zy;
                if (zeichen[zy / punkt][zx / punkt] == '#' && x >= 0 && x < ganz.Width && y < ganz.Height) ganz[x, y] = new Rgba32(191, 0, 26);
            }
    }

    public static Image<Rgba32>? LadeWebp(string pfad)
    {
        try { return SixLabors.ImageSharp.Image.Load<Rgba32>(NurWebp, pfad); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ImageFormatException) { return null; }
    }

    public static Image<Rgba32> Untereinander(Image<Rgba32> a, Image<Rgba32> b)
    {
        var ganz = new Image<Rgba32>(Math.Max(a.Width, b.Width), a.Height + b.Height, new Rgba32(255, 255, 255));
        ganz.Mutate(c => c.DrawImage(a, new SixLabors.ImageSharp.Point(0, 0), 1f).DrawImage(b, new SixLabors.ImageSharp.Point(0, a.Height), 1f));
        return ganz;
    }

    public static Image<Rgba32> Bogen(Image<Rgba32> streifen, IReadOnlyList<string> portraits)
    {
        int zelle = streifen.Width / Spalten;
        var ganz = new Image<Rgba32>(streifen.Width, streifen.Height + (portraits.Count + Spalten - 1) / Spalten * zelle, new Rgba32(255, 255, 255));
        ganz.Mutate(c => c.DrawImage(streifen, new SixLabors.ImageSharp.Point(0, 0), 1f));
        for (int i = 0; i < portraits.Count; i++)
        {
            try
            {
                using var p = SixLabors.ImageSharp.Image.Load<Rgba32>(NurWebp, portraits[i]);
                p.Mutate(c => c.Resize(zelle - 6, zelle - 6));
                var ort = new SixLabors.ImageSharp.Point(i % Spalten * zelle + 3, streifen.Height + i / Spalten * zelle + 3);
                ganz.Mutate(c => c.DrawImage(p, ort, 1f));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ImageFormatException) { }
        }
        return ganz;
    }

    public static string Jpeg(Image<Rgba32> bild)
    {
        using var ms = new MemoryStream();
        bild.Save(ms, new JpegEncoder { Quality = 78 });
        return Convert.ToBase64String(ms.ToArray());
    }

    public static BankBild? Aufnahme(Image<Rgba32> bild, NormRect inhalt) =>
        Lesen(bild, inhalt) is { } stand && Streifen(bild, inhalt) is { } s ? new BankBild(s, stand) : null;

    public static Image<Rgba32> Angehaengt(Image<Rgba32> streifen, Image<Rgba32> bild)
    {
        const int b = 1440;
        int h = Math.Max(1, b * bild.Height / bild.Width), hs = Math.Max(1, b * streifen.Height / streifen.Width);
        using var oben = bild.Clone(c => c.Resize(b, h));
        using var unten = streifen.Clone(c => c.Resize(b, hs));
        var ganz = new Image<Rgba32>(b, h + hs);
        ganz.Mutate(c => c.DrawImage(oben, new SixLabors.ImageSharp.Point(0, 0), 1f).DrawImage(unten, new SixLabors.ImageSharp.Point(0, h), 1f));
        return ganz;
    }

    public static string Hinweis(BankStand? stand, IEnumerable<string> geschuetzt, IReadOnlyCollection<string> gekauft)
    {
        var z = new List<string> { "Das Bankbild zeigt deine Bank vergrößert, oben die Plätze 1 bis 5, darunter 6 bis 9. Die Zahl steht jeweils unter ihrem Platz." };
        if (stand?.Belegt is { } b) z.Add($"Belegt sind genau die Plätze {string.Join(", ", b)}.");
        if (gekauft.Count > 0) z.Add($"In dieser Partie gekauft, also am wahrscheinlichsten auf der Bank: {string.Join(", ", gekauft.Order(StringComparer.Ordinal))}.");
        z.Add($"Unter der Bank stehen die Portraits der Units, die noch gebraucht werden, von links nach rechts und Reihe für Reihe: {string.Join(", ", geschuetzt)}. Nie verkaufen.");
        return string.Join("\n", z);
    }

    public static List<Verkauf> Pruefe(IEnumerable<Verkauf> roh, IReadOnlyList<BankPlatz?> bank, IReadOnlySet<string> gekauft, IReadOnlySet<string> geschuetzt, BankStand stand, Func<string, string?> bekannt)
    {
        var gesehen = new HashSet<int>();
        return roh.Where(v =>
        {
            if (v.Platz is < 1 or > Anzahl || v.Platz > bank.Count || bank[v.Platz - 1] is not { } b) return false;
            var k = bekannt(v.Unit);
            if (k is not null && geschuetzt.Contains(k)) return false;
            if (b.Fremd)
            {
                if (b.Sicher < MinFremd) return false;
            }
            else if (k is null || bekannt(b.Unit) != k || b.Sicher < (gekauft.Contains(k) ? 40 : 75)) return false;
            if (stand.BalkenSichtbar && v.Platz <= stand.Balken.Length && !stand.Balken[v.Platz - 1]) return false;
            return gesehen.Add(v.Platz);
        }).Take(3).Select(v => bekannt(v.Unit) is null || bank[v.Platz - 1]!.Fremd ? v with { Unit = "" } : v).ToList();
    }
}
