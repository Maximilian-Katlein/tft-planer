namespace TFTPlaner;

public readonly record struct TafelLage(int X, int Y, int Breite)
{
    public double Mass => Breite / 208.0;
}

public sealed record TafelFigur(string Unit, int Sterne, IReadOnlyList<string> Items, int Unklar = 0)
{
    public bool Gleich(TafelFigur? t) => t is not null && (Unit, Sterne, Unklar) == (t.Unit, t.Sterne, t.Unklar) && Items.SequenceEqual(t.Items);
}

public static class TafelLeser
{
    public const double Aehnlich = 0.75;
    private const int Links = 1650, Rechts = 1915, Oben = 480, Unten = 560, Luecke = 3, Mindest = 185, Hoechstens = 222, Sicher = 199, Voll = 208, Ende = 1898;

    public static readonly System.Drawing.Rectangle Suchfeld = new(Links, Oben - 6, Rechts - Links, Unten - Oben + 12);

    private static bool Strich(ItemLeser.Pixel px, int x, int y)
    {
        int h = px.Summe(x, y), o = px.Summe(x, y - 6), u = px.Summe(x, y + 5);
        return h is > 130 and < 215 && h - u > 55 && h - o > 55 && u < 130 && o < 130;
    }

    public static TafelLage? Finde(ItemLeser.Pixel px)
    {
        TafelLage? beste = null;
        double wert = 0;
        for (int y = Oben; y < Unten; y++)
        {
            int von = -1, zuletzt = -1, b0 = 0, b1 = -1, anzahl = 0;
            for (int x = Links; x < Rechts; x++)
            {
                if (!Strich(px, x, y)) continue;
                anzahl++;
                if (von < 0 || x - zuletzt > Luecke) von = x;
                zuletzt = x;
                if (x - von > b1 - b0) (b0, b1) = (von, x);
            }
            int breite = b1 - b0 + 1;
            if (anzahl < 150 || breite is < Mindest or > Hoechstens) continue;
            double tiefe = 0;
            for (int x = b0; x <= b1; x++) tiefe += px.Summe(x, y) - px.Summe(x, y + 5);
            tiefe /= breite;
            if (tiefe > wert) (beste, wert) = (breite >= Sicher ? new TafelLage(b0, y, breite) : new TafelLage(b1 >= Ende ? b1 + 1 - Voll : b0, y, Voll), tiefe);
        }
        return beste;
    }

    public static int Sterne(ItemLeser.Pixel px, TafelLage l)
    {
        double s = l.Mass;
        int mitte = l.X + l.Breite / 2, halb = (int)(28 * s), rand = (int)(46 * s), hoch = (int)Math.Round(6 * s);
        (int Stufe, int Zahl) beste = (0, 0);
        int Hell(int y) => Enumerable.Range(mitte - halb, halb * 2).Count(x => px.Innen(x, y) && px.Summe(x, y) > 200);
        for (int y0 = (int)(l.Y - 334 * s); y0 <= (int)(l.Y - 294 * s); y0++)
        {
            int silber = 0, gold = 0, bronze = 0, hell = 0;
            if (Hell(y0 - hoch - 2) > 5 || Hell(y0 + hoch + 2) > 5) continue;
            for (int y = y0 - hoch; y <= y0 + hoch; y++)
            {
                for (int x = mitte - rand; x < mitte + rand; x++)
                {
                    if (!px.Innen(x, y)) continue;
                    var c = px.Punkt(x, y);
                    if (x < mitte - halb || x >= mitte + halb)
                    {
                        if (c.R + c.G + c.B > 200) hell++;
                        continue;
                    }
                    if (c.G > 110 && c.B >= c.R && Math.Abs(c.B - c.G) < 45)
                    {
                        if (Math.Abs(x - mitte) <= 20 * s) silber++;
                        else hell++;
                    }
                    else if (c.R > 140 && c.G > 110 && c.B * 5 < c.G * 4 && c.G * 50 > c.R * 34) gold++;
                    else if (c.R > 90 && c.R * 10 > c.G * 13 && c.G > c.B)
                    {
                        if (Math.Abs(x - mitte) <= 11 * s) bronze++;
                        else hell++;
                    }
                }
            }
            double flaeche = s * s;
            if (hell > 30 * flaeche) continue;
            int stufe = gold >= 90 * flaeche && gold > silber ? 3 : silber >= 60 * flaeche ? 2 : bronze >= 15 * flaeche ? 1 : 0;
            int zahl = stufe switch { 3 => gold, 2 => silber, 1 => bronze, _ => 0 };
            if (stufe > 0 && zahl > beste.Zahl) beste = (stufe, zahl);
        }
        return beste.Stufe;
    }

    public static System.Drawing.Rectangle Textfeld(TafelLage l)
    {
        double s = l.Mass;
        return new((int)(l.X - 18 * s), (int)(l.Y - 290 * s), (int)(222 * s), (int)(174 * s));
    }

    public static IEnumerable<(System.Drawing.Rectangle Feld, bool Umgekehrt)> Namensfelder(TafelLage l)
    {
        double s = l.Mass;
        int links = (int)(l.X - 18 * s);
        foreach (bool umgekehrt in new[] { true, false })
            foreach (int y in new[] { 158, 134 })
                yield return (new(links, (int)(l.Y - (y + 23) * s), Math.Min((int)(240 * s), 1920 - links), (int)(46 * s)), umgekehrt);
    }

    public static void Kehre(Pixelbild bild)
    {
        var p = bild.Punkte;
        for (int i = 0; i < p.Length; i++)
        {
            byte v = (byte)(255 - Math.Max(p[i].R, Math.Max(p[i].G, p[i].B)));
            p[i] = new Farbpunkt(v, v, v, 255);
        }
    }

    public static IEnumerable<(double X, double Y, double Seite)> Itemfelder(TafelLage l)
    {
        double s = l.Mass;
        for (int i = 0; i < 3; i++) yield return (l.X + 72 * s * i + 1, l.Y + 19.5 * s, 62 * s);
    }

    public static string Form(string text) => string.Concat(text.ToLowerInvariant().Select(c => c switch { 'i' or '1' or '|' or '!' => 'l', '0' => 'o', '5' => 's', _ => c }).Where(char.IsLetter));

    public static string? Unit(IReadOnlyList<OcrStueck> texte, TafelLage l, IReadOnlyList<(string Key, string Name)> units, IReadOnlyDictionary<string, string>? traits = null)
    {
        double s = l.Mass;
        (string Name, double Wert)? beste = null;
        foreach (var t in texte)
        {
            if (t.Y < l.Y - 182 * s || t.Y > l.Y - 122 * s || t.Links > l.X + 90 * s) continue;
            var text = t.Text.TrimEnd(' ', '.', ',', '0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
            foreach (var (_, name) in units)
            {
                double w = Namensabgleich.Aehnlich(text, name);
                if (w < 1 && (Form(text) == Form(name) || Form(t.Text.Trim()) == Form(name))) w = 0.99;
                if (w >= Aehnlich && w > (beste?.Wert ?? 0)) beste = (name, w);
            }
        }
        if (beste is not { } b) return null;
        var keys = units.Where(u => u.Name == b.Name).Select(u => u.Key).Distinct().ToList();
        if (keys.Count == 1) return keys[0];
        var oben = Namensabgleich.Kurz(string.Concat(texte.Where(t => t.Y < l.Y - 182 * s).Select(t => t.Text)));
        var passend = keys.Where(k => traits?.GetValueOrDefault(k) is { } trait && oben.Contains(Namensabgleich.Kurz(trait))).ToList();
        return passend.Count == 1 ? passend[0] : null;
    }
}
