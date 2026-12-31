using System.Text.RegularExpressions;
using PixelRect = System.Drawing.Rectangle;

namespace TFTPlaner;

public readonly record struct OcrStueck(string Text, double Links, double Rechts, double Y);

public static class ListenLeser
{
    public readonly record struct Lage(int Basis, int Eigen)
    {
        public int Mitte(int k) => Basis + 80 * k + (k == Eigen ? 6 : k > Eigen ? 12 : 0);
    }

    public readonly record struct Reihe(bool Marke, bool Punkte, bool Fahne);

    public static readonly PixelRect Liste = new(1560, 160, 300, 660);
    public static readonly PixelRect Namensfeld = new(200, 0, 1360, 620);

    private static readonly Regex Endzahl = new(@"\s+[0-9]{1,3}\z", RegexOptions.Compiled);

    public static Lage? Finde(ItemLeser.Pixel px)
    {
        const int von = 1826, bis = 1846, oben = 180, unten = 800;
        Span<int> gold = stackalloc int[unten - oben];
        for (int y = oben; y < unten; y++)
        {
            int n = 0;
            for (int x = von; x < bis; x++)
                if (Gold(px.Punkt(x, y))) n++;
            gold[y - oben] = n;
        }
        (double Wert, Lage Lage)? beste = null;
        for (int basis = 196; basis <= 208; basis++)
            for (int eigen = 0; eigen < 8; eigen++)
            {
                var lage = new Lage(basis, eigen);
                double summe = 0;
                for (int k = 0; k < 8; k++)
                {
                    if (k == eigen) continue;
                    int y = lage.Mitte(k) - oben;
                    summe += Math.Min(Kante(gold, y - 11), Kante(gold, y + 10)) / (double)(bis - von);
                }
                double wert = summe / 7;
                if (wert > (beste?.Wert ?? 0)) beste = (wert, lage);
            }
        return beste is { Wert: > 0.55 } b ? b.Lage : null;
    }

    private static int Kante(ReadOnlySpan<int> gold, int mitte)
    {
        int beste = 0;
        for (int z = mitte - 2; z <= mitte + 2; z++) beste = Math.Max(beste, gold[z]);
        return beste;
    }

    private static bool Gold(Farbpunkt c) => c.R > 85 && c.R - c.B > 35 && c.R >= c.G && c.G - c.B > 10;

    public static Reihe Zeile(ItemLeser.Pixel px, int y)
    {
        (int Weiss, int Dunkel, int Zeilen) beste = (-1, 0, 0);
        for (int dy = -1; dy <= 2; dy++)
        {
            int weiss = 0, dunkel = 0, zeilen = 0;
            for (int z = y + 19 + dy - 7; z <= y + 19 + dy + 7; z++)
            {
                int hier = 0;
                for (int x = 1831; x < 1850; x++)
                {
                    var c = px.Punkt(x, z);
                    int hoch = Math.Max(c.R, Math.Max(c.G, c.B)), tief = Math.Min(c.R, Math.Min(c.G, c.B));
                    if (tief > 140 && hoch - tief < 50) hier++;
                    if (hoch < 60) dunkel++;
                }
                weiss += hier;
                if (hier > 0) zeilen++;
            }
            if (weiss > beste.Weiss) beste = (weiss, dunkel, zeilen);
        }
        bool marke = beste.Weiss is >= 28 and <= 110 && beste.Zeilen >= 8 && beste.Dunkel > 90;
        return new Reihe(marke, !marke && beste.Weiss is >= 3 and <= 27 && beste.Zeilen <= 5 && beste.Dunkel > 170, beste.Dunkel > 170);
    }

    public static double? Restzeit(ItemLeser.Pixel px)
    {
        int hell = 0, rahmen = 0;
        for (int x = 742; x < 1176; x++)
        {
            int t = 0, d = 0;
            for (int y = 43; y < 54; y++)
            {
                var c = px.Punkt(x, y);
                if (c.G > 170 && c.B > 160 && c.R < 150) t++;
                else if (c.R < 45 && c.G < 45 && c.B < 45) d++;
            }
            if (t >= 4) hell++;
            else if (d >= 4) rahmen++;
        }
        return (hell + rahmen) / 434.0 > 0.85 ? hell / 434.0 : null;
    }

    public static List<List<Wort>> Zeilenweise(IEnumerable<HudZeile> gelesen, double breite, double hoehe)
    {
        var zeilen = new List<List<Wort>>();
        foreach (var z in gelesen)
        {
            if (!z.NurPosition) zeilen.Add([]);
            else if (zeilen.Count > 0 && z is { X: double x, Y: double y })
                zeilen[^1].Add(new Wort(z.Text, (x - z.Breite / 2) * breite, (y - z.Hoehe / 2) * hoehe, z.Breite * breite, z.Hoehe * hoehe));
        }
        return zeilen;
    }

    public static List<OcrStueck> Stuecke(IReadOnlyList<IReadOnlyList<Wort>> zeilen, double links, double oben)
    {
        var stuecke = new List<OcrStueck>();
        foreach (var zeile in zeilen)
        {
            var teil = new List<Wort>();
            void Schliesse()
            {
                if (teil.Count == 0) return;
                stuecke.Add(new OcrStueck(string.Join(" ", teil.Select(w => w.Text)), links + teil.Min(w => w.X), links + teil.Max(w => w.X + w.Breite),
                    oben + (teil.Min(w => w.Y) + teil.Max(w => w.Y + w.Hoehe)) / 2));
                teil.Clear();
            }
            foreach (var w in zeile.OrderBy(w => w.X))
            {
                if (teil.Count > 0 && teil[^1] is var v && w.X - (v.X + v.Breite) >= Math.Max(v.Hoehe, w.Hoehe) * 1.5) Schliesse();
                teil.Add(w);
            }
            Schliesse();
        }
        return stuecke;
    }

    public static List<ListenZeile> Zeilen(ItemLeser.Pixel px, Lage lage, IReadOnlyList<OcrStueck> worte, ZahlenLeser? zahlen = null)
    {
        var liste = new List<ListenZeile>(8);
        for (int k = 0; k < 8; k++)
        {
            double y = lage.Mitte(k);
            var hier = worte.Where(w => Math.Abs(w.Y - y) < 13).OrderBy(w => w.Links).ToList();
            var name = string.Join(" ", hier.Where(w => w.Links < 1812 && w.Text.Any(char.IsLetter)).Select(w => w.Text));
            var ende = hier.Where(w => w.Rechts > 1822).Select(w => Zahl(w.Text)).LastOrDefault(z => z is not null);
            name = Endzahl.Replace(name, "", 1).Trim();
            bool eigen = k == lage.Eigen;
            int mitte = lage.Mitte(k);
            int? hp = zahlen?.Hp(px, mitte, eigen) ?? (ende is <= 100 ? ende : null);
            int? level = zahlen?.Level(px, mitte, eigen) is int l && Math.Abs(l) is >= 1 and <= 10 ? Math.Abs(l) : null;
            liste.Add(new ListenZeile(name, hp, !eigen && Zeile(px, mitte).Marke, eigen, level, zahlen is null ? null : ZahlenLeser.Sieg(px, mitte, eigen)));
        }
        return liste;
    }

    private static int? Zahl(string text)
    {
        var teile = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return teile.Length > 0 && int.TryParse(string.Concat(teile[^1].Where(char.IsAsciiDigit)), out var wert) ? wert : null;
    }
}
