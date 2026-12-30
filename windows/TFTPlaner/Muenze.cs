namespace TFTPlaner;

public readonly record struct MuenzFeld(int Ziffern, int X, int Y, int Breite, int Hoehe, bool Null = false);

public static class Muenze
{
    public static readonly NormRect Feld = new(0.4685, 0.8105, 0.085, 0.0445);

    private static readonly int[] Stufen = [165, 110, 75];

    private readonly record struct Teil(int Links, int Rechts, int Oben, int Unten)
    {
        public int Hoehe => Unten - Oben + 1;
    }

    public static NormRect ImStreifen
    {
        get
        {
            var s = SerieLeser.Streifen;
            return new((Feld.X - s.X) / s.W, (Feld.Y - s.Y) / s.H, Feld.W / s.W, Feld.H / s.H);
        }
    }

    public static MuenzFeld? Finde(Pixelbild bild)
    {
        int b = bild.Width, h = bild.Height;
        if (b <= 24 || h <= 12) return null;
        var punkte = bild.Punkte.ToArray();
        foreach (int stufe in Stufen)
            if (Finde(b, h, punkte, stufe) is { } fund) return fund;
        return null;
    }

    private static int Hell(Farbpunkt p) => Math.Max(p.R, Math.Max(p.G, p.B));

    private static MuenzFeld? Finde(int b, int h, Farbpunkt[] punkte, int stufe)
    {
        var hell = Array.ConvertAll(punkte, p => Hell(p) > stufe && (Hell(p) - Math.Min(p.R, Math.Min(p.G, p.B))) * 25 < 7 * Hell(p));
        int grau = Math.Max(90, stufe * 3 / 5);
        var teile = Verbunden(Ziffern(b, h, hell), h, (x, y) => Hell(punkte[y * b + x]) > grau);
        MuenzFeld? feld = null;
        double beste = 0;
        for (int i = 0; i < teile.Count; i++)
        {
            var t = teile[i];
            int hoch = t.Hoehe, bis = t.Rechts, n = 1, oben = t.Oben, unten = t.Unten;
            foreach (var w in teile.Skip(i + 1))
            {
                if (Math.Abs(w.Oben - t.Oben) * 4 > hoch || Math.Abs(w.Unten - t.Unten) * 4 > hoch || w.Rechts <= bis) continue;
                if ((w.Links - bis) * 5 > hoch * 4 || n == 3) break;
                (bis, n, oben, unten) = (w.Rechts, n + 1, Math.Min(oben, w.Oben), Math.Max(unten, w.Unten));
            }
            int von = t.Links - hoch * 3 / 2, ende = t.Links - hoch / 6, breite = bis - t.Links + 1;
            if (von < 0 || bis >= b - 1 || breite * 10 < 3 * hoch || breite > n * hoch) continue;
            int Zahl(int links, int rechts, Func<int, bool> da)
            {
                int summe = 0;
                for (int y = t.Oben; y <= t.Unten; y++)
                    for (int x = links; x < rechts; x++)
                        if (da(y * b + x)) summe++;
                return summe;
            }
            int neben = Math.Min(b, bis + 2), rest = Math.Max(neben, Math.Min(b, bis + 1 + hoch * 4 / 5));
            if (Zahl(neben, rest, k => hell[k]) * 12 > (rest - neben) * hoch || Zahl(t.Links - hoch * 2 / 5, t.Links - 1, k => hell[k]) * 12 > (hoch * 2 / 5 - 1) * hoch) continue;
            int grund = Math.Min(b, bis + 1 + hoch / 3);
            if (Zahl(von, grund, k => Hell(punkte[k]) < 72) * 4 < (grund - von) * hoch) continue;
            int gold = Zahl(von, ende, k => punkte[k] is var p && p.R * 2 > stufe && p.R >= p.G && p.G >= p.B && (p.R - p.B) * 4 > p.R);
            double anteil = gold / (double)((ende - von) * hoch);
            if (gold * 5 < (ende - von) * hoch || anteil <= beste) continue;
            beste = anteil;
            feld = new(n, t.Links, oben, breite, unten - oben + 1, n == 1 && IstNull(t, b, hell));
        }
        return feld;
    }

    private static List<Teil> Verbunden(List<Teil> teile, int h, Func<int, int, bool> da)
    {
        var aus = new List<Teil>();
        foreach (var w in teile)
        {
            if (aus.Count == 0 || aus[^1] is var t && (Math.Abs(w.Oben - t.Oben) * 4 > t.Hoehe || Math.Abs(w.Unten - t.Unten) * 4 > t.Hoehe || w.Rechts <= t.Rechts || (w.Rechts - t.Links + 1) * 20 > t.Hoehe * 17))
            {
                aus.Add(w);
                continue;
            }
            t = aus[^1];
            var ganz = new Teil(t.Links, w.Rechts, Math.Min(t.Oben, w.Oben), Math.Max(t.Unten, w.Unten));
            int rand = ganz.Hoehe * 3 / 10, von = Math.Min(t.Rechts, w.Links), bis = Math.Max(t.Rechts, w.Links);
            bool Da(int x, int oben, int unten) => Enumerable.Range(oben, unten - oben + 1).Any(y => da(x, y));
            if (Enumerable.Range(von, bis - von + 1).All(x => Da(x, Math.Max(0, ganz.Oben - 1), ganz.Oben + rand) && Da(x, ganz.Unten - rand, Math.Min(h - 1, ganz.Unten + 1)))) aus[^1] = ganz;
            else aus.Add(w);
        }
        return aus;
    }

    private static bool IstNull(Teil t, int b, bool[] hell)
    {
        int breit = t.Rechts - t.Links + 1, hoch = t.Hoehe;
        if (breit * 2 < hoch || breit < 5) return false;
        int von = t.Links + breit * 2 / 5, bis = t.Rechts - breit * 2 / 5;
        bool Da(int y, int links, int rechts) => Enumerable.Range(links, rechts - links + 1).Any(x => hell[y * b + x]);
        for (int y = t.Oben + hoch * 3 / 10; y <= t.Unten - hoch * 3 / 10; y++)
            if (Da(y, von, bis) || !Da(y, t.Links, von - 1) || !Da(y, bis + 1, t.Rechts)) return false;
        return true;
    }

    private static List<Teil> Ziffern(int b, int h, bool[] hell)
    {
        var offen = (bool[])hell.Clone();
        var teile = new List<Teil>();
        var stapel = new Stack<int>();
        for (int i = 0; i < offen.Length; i++)
        {
            if (!offen[i]) continue;
            offen[i] = false;
            stapel.Push(i);
            var t = new Teil(i % b, i % b, i / b, i / b);
            int n = 0;
            while (stapel.TryPop(out int k))
            {
                int x = k % b, y = k / b;
                n++;
                t = new(Math.Min(t.Links, x), Math.Max(t.Rechts, x), Math.Min(t.Oben, y), Math.Max(t.Unten, y));
                for (int v = Math.Max(0, y - 1); v <= Math.Min(h - 1, y + 1); v++)
                    for (int u = Math.Max(0, x - 1); u <= Math.Min(b - 1, x + 1); u++)
                    {
                        if (!offen[v * b + u]) continue;
                        offen[v * b + u] = false;
                        stapel.Push(v * b + u);
                    }
            }
            int hoch = t.Hoehe, breit = t.Rechts - t.Links + 1;
            if (hoch * 11 >= h * 3 && hoch * 2 <= h && breit * 20 <= hoch * 21 && breit * 8 >= hoch && n * 5 >= hoch * breit) teile.Add(t);
        }
        return [.. teile.OrderBy(t => t.Links).ThenBy(t => t.Rechts).ThenBy(t => t.Oben)];
    }

    public static bool Passt(int? gold, MuenzFeld feld) => gold is int g && g.ToString().Length == feld.Ziffern;

    public static int? Stimme(IEnumerable<string> worte, MuenzFeld feld) =>
        worte.Select(w => w.Replace("O", "0").Replace("o", "0")).Where(w => w.Length == feld.Ziffern && w.All(char.IsAsciiDigit))
            .GroupBy(int.Parse).OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => (int?)g.Key).FirstOrDefault();
}
