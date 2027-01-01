namespace TFTPlaner;

public sealed record GegnerFigur(int X, int Y, bool Rot, int Row, int Col, double Abstand, int Fuellung);

public static class GegnerLeser
{
    public readonly record struct Balken(int X, int Y, int Laenge);

    private readonly record struct Rasterfeld(bool Rot, int Row, int Col, double X, double Y);

    private static readonly Rasterfeld[] Raster = BaueRaster();

    private static Rasterfeld[] BaueRaster()
    {
        var trapez = BoardTrapez.Standard();
        var felder = new List<Rasterfeld>();
        for (int r = -4; r < 4; r++)
            for (int c = 0; c < 7; c++)
            {
                double m = r >= 0 ? 0.042 : r == -1 ? 0.03 : 0.025, k = r >= 0 ? -31.5 : -27;
                double u = (c + 0.5 + (r % 2 == 0 ? 0 : 0.5)) / 7.5, v = (r + 0.5) / 4;
                var (x, y) = Punkt(trapez, u, v);
                felder.Add(new Rasterfeld(r < 0, r < 0 ? -1 - r : r, r < 0 ? 6 - c : c, x + k + m * (x - 961), y - (r is 2 or 3 or -2 ? 64 : 68)));
            }
        return [.. felder];
    }

    public static (double X, double Y) Punkt(BoardTrapez t, double u, double v)
    {
        NormPunkt ol = t.TopLeft, or = t.TopRight, ul = t.BottomLeft, ur = t.BottomRight;
        double ax = or.X - ur.X, ay = or.Y - ur.Y, bx = ul.X - ur.X, by = ul.Y - ur.Y;
        double sx = ol.X - or.X + ur.X - ul.X, sy = ol.Y - or.Y + ur.Y - ul.Y;
        double det = ax * by - bx * ay;
        double g = Math.Abs(det) < 1e-9 ? 0 : (sx * by - bx * sy) / det;
        double h = Math.Abs(det) < 1e-9 ? 0 : (ax * sy - sx * ay) / det;
        double w = Math.Max(0.05, g * u + h * v + 1);
        double x = ((or.X - ol.X + g * or.X) * u + (ul.X - ol.X + h * ul.X) * v + ol.X) / w;
        double y = ((or.Y - ol.Y + g * or.Y) * u + (ul.Y - ol.Y + h * ul.Y) * v + ol.Y) / w;
        return (x * 1920, y * 1080);
    }

    public static List<Balken> Lebensbalken(ItemLeser.Pixel px, bool rot)
    {
        const int x0 = 330, x1 = 1580;
        var funde = new List<Balken>();
        bool Farbig(int x, int y) => rot ? px.RotBalken(x, y) : px.Gruen(x, y);
        for (int y = 75; y < 765; y++)
        {
            int x = x0;
            while (x < x1)
            {
                if (!Farbig(x, y)) { x++; continue; }
                int ende = x + 1, letzte = x;
                while (ende < x1 && ende - letzte <= 3 + 1)
                {
                    if (Farbig(ende, y)) letzte = ende;
                    ende++;
                }
                int n = letzte + 1 - x;
                if (n is >= 5 and <= 82 && Echt(px, rot, x, y, n) && !Belegt(funde, x, y)) funde.Add(new Balken(x, y, n));
                x = letzte + 2;
            }
        }
        return funde;
    }

    private static bool Belegt(List<Balken> funde, int x, int y)
    {
        foreach (var f in funde)
            if (Math.Abs(f.X - x) < 45 && Math.Abs(f.Y - y) < 12) return true;
        return false;
    }

    private static bool Echt(ItemLeser.Pixel px, bool rot, int x, int y, int n)
    {
        int oben = 0;
        for (int s = x - 2; s < x + 66; s++)
            for (int r = y - 4; r < y; r++)
                if (px.Summe(s, r) < 200) { oben++; break; }
        if (oben / 68.0 <= 0.75) return false;
        int links = 0;
        for (int r = y; r < y + 4; r++)
            for (int s = x - 6; s < x - 1; s++)
                if (px.Summe(s, r) < 200) links++;
        if (links / 20.0 < 0.3) return false;
        int voll = 0;
        for (int r = y; r < y + 4; r++)
            for (int s = x; s < x + n; s++)
                if (rot ? px.RotBalken(s, r) : px.Gruen(s, r)) voll++;
        return voll / (double)(4 * n) >= 0.7;
    }

    public static (int Row, int Col, double Abstand)? Feld(int x, int y, bool rot)
    {
        (int Row, int Col, double Abstand, double Hoch)? bestes = null;
        foreach (var f in Raster)
        {
            if (f.Rot != rot) continue;
            double dx = f.X - x, dy = f.Y - y, d = Math.Sqrt(dx * dx + dy * dy * 0.2025);
            if (d < (bestes?.Abstand ?? double.PositiveInfinity)) bestes = (f.Row, f.Col, d, Math.Abs(dy));
        }
        return bestes is { Abstand: < 34, Hoch: < 62 } b ? (b.Row, b.Col, b.Abstand) : null;
    }

    public readonly record struct Platz(int Row, int Col, int? Bank, double Abstand);

    public static List<Platz> Plaetze(double x, double y)
    {
        var trapez = BoardTrapez.Standard();
        double Weite(double px, double py) => Math.Sqrt(Math.Pow((px - x) / 58, 2) + Math.Pow((py - 24 - y) / 58, 2));
        var alle = new List<Platz>();
        for (int r = 0; r < StellungRegeln.Reihen; r++)
            for (int c = 0; c < StellungRegeln.Spalten; c++)
            {
                var (px, py) = Punkt(trapez, (c + 0.5 + (r % 2 == 0 ? 0 : 0.5)) / 7.5, (r + 0.5) / 4);
                alle.Add(new Platz(r, c, null, Weite(px, py)));
            }
        for (int i = 1; i <= Bank.Anzahl; i++)
        {
            var (px, py) = Punkt(trapez, Bank.U(i), Bank.Tiefe);
            alle.Add(new Platz(-1, -1, i, Weite(px - 17 + 4.5 * (i - 1), py)));
        }
        return alle.Where(p => p.Abstand < 1.35).OrderBy(p => p.Abstand).ToList();
    }

    public static List<GegnerFigur> Figuren(ItemLeser.Pixel px)
    {
        var figuren = new List<GegnerFigur>();
        foreach (bool rot in (ReadOnlySpan<bool>)[false, true])
            foreach (var b in Lebensbalken(px, rot))
                if (Feld(b.X, b.Y, rot) is { } feld)
                    figuren.Add(new GegnerFigur(b.X, b.Y, rot, feld.Row, feld.Col, feld.Abstand, b.Laenge));
        return figuren;
    }

    public static List<(GegnerFigur Figur, int Platz)> Bankfiguren(ItemLeser.Pixel px)
    {
        var plaetze = new Dictionary<int, (GegnerFigur Figur, double Abstand)>();
        foreach (var b in Lebensbalken(px, false))
        {
            if (b.Y < BankAb) continue;
            int platz = Enumerable.Range(1, Bank.Anzahl).MinBy(i => Math.Abs(BankX(i) - b.X));
            double abstand = Math.Abs(BankX(platz) - b.X);
            if (abstand >= BankNah || plaetze.TryGetValue(platz, out var alt) && alt.Abstand <= abstand) continue;
            plaetze[platz] = (new GegnerFigur(b.X, b.Y, false, -1, -1, abstand, b.Laenge), abstand);
        }
        return plaetze.OrderBy(p => p.Key).Select(p => (p.Value.Figur, p.Key)).ToList();
    }

    private const int BankAb = 656;
    private const double BankNah = 48;

    private static readonly double[] BankMitten = [.. Enumerable.Range(1, Bank.Anzahl).Select(i => Punkt(BoardTrapez.Standard(), Bank.U(i), Bank.Tiefe).X - 30)];

    private static double BankX(int platz) => BankMitten[platz - 1];

    public static bool Ruhig(IReadOnlyList<GegnerFigur> figuren)
    {
        var gruen = figuren.Where(f => !f.Rot).ToList();
        return gruen.Count(f => f.Abstand < 17) >= 0.8 * gruen.Count;
    }

    public static bool AufStart(IReadOnlyList<GegnerFigur> figuren)
    {
        var rot = figuren.Where(f => f.Rot).ToList();
        var gruen = figuren.Where(f => !f.Rot).ToList();
        static double Anteil(List<GegnerFigur> l, Func<GegnerFigur, bool> p) => l.Count(p) / (double)Math.Max(1, l.Count);
        return rot.Count >= 3 && gruen.Count >= 3 && Anteil(rot, f => f.Abstand < 17) >= 0.7 && Anteil(gruen, f => f.Abstand < 17) >= 0.7 && Anteil(rot, f => f.Fuellung >= 52) >= 0.7;
    }
}
