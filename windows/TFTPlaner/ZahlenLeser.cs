namespace TFTPlaner;

public sealed class ZahlenLeser(IReadOnlyList<IReadOnlyList<double>> vorlagen)
{
    public const int Spalten = 8, Zeilen = 12, Punkte = Spalten * Zeilen;
    private const double Schwelle = .62;

    private readonly record struct Glyphe(int Start, int Stop, int Ziffer, double Wert, int Hoehe);

    public int? Hp(ItemLeser.Pixel px, int y, bool eigen) =>
        (eigen ? Zahl(px, 1782, 1826, y - 12, y + 13, 11, 19) : Zahl(px, 1822, 1853, y - 8, y + 9, 6, 12, (1844, 1852))) is int w ? Math.Max(0, w) : null;

    public int? Level(ItemLeser.Pixel px, int y, bool eigen) => Zahl(px, 1889, 1919, y + (eigen ? 26 : 18), y + (eigen ? 44 : 36), 6, 12);

    public static bool? Sieg(ItemLeser.Pixel px, int y, bool eigen) => (eigen ? MarkeIch(px, y) : Marke(px, y)) switch { 'g' => true, 'r' => false, _ => null };

    public static char Marke(ItemLeser.Pixel px, int y)
    {
        if (y + 10 < 0 || y + 29 > px.H || 1849 > px.B) return ' ';
        int weiss = 0, gruen = 0, rot = 0;
        for (int yy = y + 10; yy < y + 29; yy++)
            for (int x = 1828; x < 1849; x++)
            {
                var c = px.Punkt(x, yy);
                int hoch = Math.Max(c.R, Math.Max(c.G, c.B)), tief = Math.Min(c.R, Math.Min(c.G, c.B));
                if (tief > 150 && hoch - tief < 45) weiss++;
                if (c.G > 130 && c.G - c.R > 60) gruen++;
                if (c.R > 120 && c.R - c.G > 60 && c.R - c.B > 40) rot++;
            }
        return gruen >= 12 && gruen > weiss && gruen > rot ? 'g' : rot >= 12 && rot > weiss ? 'r' : weiss >= 28 ? 'w' : ' ';
    }

    public static char MarkeIch(ItemLeser.Pixel px, int y)
    {
        if (y + 20 < 0 || y + 46 > px.H || 1830 > px.B) return ' ';
        int gruen = 0, rot = 0;
        for (int yy = y + 20; yy < y + 46; yy++)
            for (int x = 1790; x < 1830; x++)
            {
                var c = px.Punkt(x, yy);
                if (c.G > 130 && c.G - c.R > 60 && c.G - c.B > 15) gruen++;
                if (c.R > 150 && c.R - c.G > 80 && c.R - c.B > 60) rot++;
            }
        return gruen >= 20 && gruen > rot ? 'g' : rot >= 20 ? 'r' : ' ';
    }

    public int? Zahl(ItemLeser.Pixel px, int x0, int x1, int y0, int y1, int hmin, int hmax, (int Von, int Bis)? rechts = null)
    {
        if (x0 < 0 || y0 < 0 || x1 > px.B || y1 > px.H || x1 <= x0 || y1 <= y0) return null;
        int b = x1 - x0, h = y1 - y0, n = b * h;
        var t = new double[n];
        Span<int> haeufig = stackalloc int[256];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < b; x++)
            {
                var c = px.Punkt(x0 + x, y0 + y);
                int tief = Math.Min(c.R, Math.Min(c.G, c.B));
                t[y * b + x] = tief;
                haeufig[tief]++;
            }
        double hoch = Perzentil(haeufig, n, 99), niedrig = Perzentil(haeufig, n, 30);
        if (hoch - niedrig < 70) return null;
        double grenze = niedrig + .5 * (hoch - niedrig);
        var marke = new int[n];
        var glyphen = new List<Glyphe>();
        var striche = new List<int>();
        var offen = new Stack<int>();
        int nummer = 0;
        for (int start = 0; start < n; start++)
        {
            if (t[start] <= grenze || marke[start] != 0) continue;
            marke[start] = ++nummer;
            offen.Push(start);
            int links = b, rechtsRand = 0, oben = h, unten = 0;
            while (offen.Count > 0)
            {
                int p = offen.Pop(), px0 = p % b, py0 = p / b;
                links = Math.Min(links, px0);
                rechtsRand = Math.Max(rechtsRand, px0 + 1);
                oben = Math.Min(oben, py0);
                unten = Math.Max(unten, py0 + 1);
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int qx = px0 + dx, qy = py0 + dy;
                        if (qx < 0 || qy < 0 || qx >= b || qy >= h) continue;
                        int q = qy * b + qx;
                        if (marke[q] != 0 || t[q] <= grenze) continue;
                        marke[q] = nummer;
                        offen.Push(q);
                    }
            }
            int ch = unten - oben, cw = rechtsRand - links;
            if (ch <= 4 && cw is >= 2 and <= 8 && cw >= ch)
            {
                striche.Add(rechtsRand);
                continue;
            }
            if (ch < hmin || ch > hmax || cw > ch * 1.15 || rechtsRand == b || links == 0) continue;
            var feld = new double[ch * cw];
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int p = (oben + y) * b + links + x;
                    feld[y * cw + x] = marke[p] == nummer || marke[p] == 0 ? Math.Clamp((t[p] - niedrig) / (hoch - niedrig), 0, 1) : 0;
                }
            var muster = Norm(feld, cw, ch);
            int ziffer = 0;
            double bester = double.MinValue;
            for (int d = 0; d < vorlagen.Count; d++)
            {
                double summe = 0;
                var v = vorlagen[d];
                for (int i = 0; i < Punkte; i++) summe += v[i] * muster[i];
                if (summe > bester) (ziffer, bester) = (d, summe);
            }
            if (bester > Schwelle) glyphen.Add(new Glyphe(links, rechtsRand, ziffer, bester, ch));
        }
        glyphen.Sort((a, c) => a.Start != c.Start ? a.Start.CompareTo(c.Start) : a.Stop != c.Stop ? a.Stop.CompareTo(c.Stop) : a.Ziffer.CompareTo(c.Ziffer));
        var kette = new List<Glyphe>();
        for (int i = glyphen.Count - 1; i >= 0; i--)
        {
            var z = glyphen[i];
            if (kette.Count > 0 && !(kette[^1].Start - z.Stop >= 0 && kette[^1].Start - z.Stop <= Math.Max(3, z.Hoehe * .35))) break;
            kette.Add(z);
        }
        kette.Reverse();
        if (kette.Count is 0 or > 3) return null;
        if (rechts is { } r && (kette[^1].Stop + x0 < r.Von || kette[^1].Stop + x0 > r.Bis)) return null;
        int wert = 0;
        foreach (var z in kette) wert = wert * 10 + z.Ziffer;
        if (striche.Any(e => kette[0].Start - e is >= -1 and <= 5)) wert = -wert;
        return wert <= 100 && (kette.Count < 2 || kette[0].Ziffer != 0) ? wert : null;
    }

    private static double Perzentil(ReadOnlySpan<int> haeufig, int n, double prozent)
    {
        double stelle = prozent / 100 * (n - 1);
        int unten = (int)Math.Floor(stelle);
        double a = AnStelle(haeufig, unten), b = AnStelle(haeufig, Math.Min(n - 1, unten + 1));
        return a + (stelle - unten) * (b - a);
    }

    private static int AnStelle(ReadOnlySpan<int> haeufig, int index)
    {
        int summe = 0;
        for (int w = 0; w < haeufig.Length; w++)
        {
            summe += haeufig[w];
            if (summe > index) return w;
        }
        return haeufig.Length - 1;
    }

    public static double[] Norm(IReadOnlyList<double> v, int w, int h)
    {
        var q = new double[Punkte];
        double breit = Math.Min(Spalten, Math.Max(1.0, w * (double)Zeilen / h)), rand = (Spalten - breit) / 2;
        for (int j = 0; j < Zeilen; j++)
            for (int i = 0; i < Spalten; i++)
            {
                double y0 = j * (double)h / Zeilen, y1 = (j + 1) * (double)h / Zeilen;
                double x0 = Math.Max(0, (i - rand) * h / Zeilen), x1 = Math.Min(w, (i + 1 - rand) * h / Zeilen);
                if (x1 <= x0) continue;
                double summe = 0;
                for (int y = (int)y0; y < Math.Min(h, (int)Math.Ceiling(y1)); y++)
                    for (int x = (int)x0; x < Math.Min(w, (int)Math.Ceiling(x1)); x++)
                        summe += v[y * w + x] * (Math.Min(y + 1, y1) - Math.Max(y, y0)) * (Math.Min(x + 1, x1) - Math.Max(x, x0));
                q[j * Spalten + i] = summe / ((y1 - y0) * ((double)h / Zeilen));
            }
        double mittel = q.Average(), laenge = 0;
        for (int i = 0; i < Punkte; i++)
        {
            q[i] -= mittel;
            laenge += q[i] * q[i];
        }
        laenge = Math.Sqrt(laenge);
        if (laenge > 0)
            for (int i = 0; i < Punkte; i++) q[i] /= laenge;
        return q;
    }
}
