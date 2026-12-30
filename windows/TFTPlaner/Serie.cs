namespace TFTPlaner;

public enum Flamme { Sieg, Niederlage, Keine }

public sealed record Serie(Flamme Flamme, int Zahl)
{
    public bool Laeuft => Flamme != Flamme.Keine && Zahl >= 2;
    public int Wert => Flamme == Flamme.Niederlage ? -Zahl : Zahl;

    public string Zeile => (Flamme, Zahl) switch
    {
        (Flamme.Keine, _) => "SERIE: keine (graue Flamme).",
        (Flamme.Sieg, 1) => "SERIE: noch keine, der letzte Kampf war ein Sieg (rote Flamme, 1).",
        (Flamme.Niederlage, 1) => "SERIE: noch keine, der letzte Kampf war eine Niederlage (blaue Flamme, 1).",
        (Flamme.Sieg, _) => $"SERIE: Siegesserie, {Zahl} Siege in Folge (rote Flamme).",
        _ => $"SERIE: Niederlagenserie, {Zahl} Niederlagen in Folge (blaue Flamme)."
    };

    public string Text(AppLanguage lang) => Flamme switch
    {
        Flamme.Keine => Lang.T("Keine Serie", "No streak", lang),
        Flamme.Sieg => Lang.T($"Siegesserie {Zahl}", $"Win streak {Zahl}", lang),
        _ => Lang.T($"Niederlagenserie {Zahl}", $"Loss streak {Zahl}", lang)
    };
}

public sealed class SerieGedaechtnis
{
    private (Serie Serie, int Zeit)? _letzte;
    private (Serie Serie, int Mal)? _anwaerter;

    public bool Gilt(Serie neu, Runde? runde)
    {
        if (runde is not { } r) return true;
        int jetzt = r.Stage < 2 ? r.Round : 4 + (r.Stage - 2) * 7 + r.Round;
        int grenze = _letzte is { } l ? (l.Serie.Flamme == neu.Flamme ? l.Serie.Zahl : 0) + Math.Max(0, jetzt - l.Zeit) + 1 : jetzt;
        if (neu.Flamme != Flamme.Keine && neu.Zahl > Math.Min(grenze, jetzt))
        {
            _anwaerter = (neu, _anwaerter is { } a && a.Serie == neu ? a.Mal + 1 : 1);
            if (neu.Zahl > jetzt || _anwaerter.Value.Mal < 4) return false;
        }
        _anwaerter = null;
        _letzte = (neu, jetzt);
        return true;
    }
}

public sealed record FlammenOrt(Flamme Flamme, NormRect Zahl);

public static class SerieLeser
{
    public static readonly NormRect Streifen = new(0.08, 0.74, 0.84, 0.26);
    private static readonly int[] Mitten = [1115, 1048];
    private const int MitteY = 891;

    private enum Farbe { Dunkel, Weiss, Rot, Blau, Andere }

    private static Farbe Art(int r, int g, int b)
    {
        int hoch = Math.Max(r, Math.Max(g, b)), d = hoch - Math.Min(r, Math.Min(g, b));
        if (hoch < 80) return Farbe.Dunkel;
        if (d * 100 < hoch * 22 && hoch >= 150) return Farbe.Weiss;
        if (d * 100 < hoch * 40) return Farbe.Andere;
        if (hoch == r && (g - b) * 100 < d * 78 && (b - g) * 100 < d * 25) return Farbe.Rot;
        if (hoch == b && r <= g) return Farbe.Blau;
        return hoch == g && (b - r) * 100 >= d * 85 ? Farbe.Blau : Farbe.Andere;
    }

    public static FlammenOrt? Finde(Pixelbild bild, NormRect? ausschnitt = null)
    {
        var teil = ausschnitt ?? NormRect.Full;
        double w = bild.Width / teil.W, h = bild.Height / teil.H, k = Math.Min(w / 1920, h / 1080);
        double links = (w - 1920 * k) / 2 - teil.X * w, unten = h - teil.Y * h;
        int[] Zaehle(int x0, int x1, int y0, int y1)
        {
            var n = new int[5];
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    int px = (int)(links + (x + 0.5) * k), py = (int)(unten - (1080 - y - 0.5) * k);
                    if (px < 0 || py < 0 || px >= bild.Width || py >= bild.Height) continue;
                    var p = bild[px, py];
                    n[(int)Art(p.R, p.G, p.B)]++;
                }
            return n;
        }
        foreach (int x in Mitten)
        {
            if (Zaehle(x + 22, x + 48, MitteY - 9, MitteY + 9)[(int)Farbe.Weiss] is < 12 or > 190) continue;
            var n = Zaehle(x - 8, x + 9, MitteY - 11, MitteY + 11);
            int rot = n[(int)Farbe.Rot], blau = n[(int)Farbe.Blau];
            Flamme? art = rot >= 45 && rot > 4 * blau ? Flamme.Sieg : blau >= 45 && blau > 4 * rot ? Flamme.Niederlage
                : n[(int)Farbe.Weiss] >= 35 && rot + blau < 12 ? Flamme.Keine : null;
            if (art is { } a)
                return new(a, new((links + (x + 20) * k) / bild.Width, (unten - (1080 - MitteY + 12) * k) / bild.Height, 27 * k / bild.Width, 24 * k / bild.Height));
        }
        return null;
    }

    public static Serie? Serie(Flamme flamme, int? zahl) =>
        zahl is int n && (flamme == Flamme.Keine) == (n == 0) ? new(flamme, n) : null;

    public static int? Zahl(string text)
    {
        var werte = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length <= 2)
            .Select(t => t == "()" ? "0" : string.Concat(t.Select(c => c switch { 'S' or 's' => '5', 'I' or 'l' or '|' or 'i' => '1', 'O' or 'o' => '0', _ => c })))
            .Where(t => t.All(char.IsAsciiDigit)).Select(int.Parse).Distinct().ToList();
        return werte is [<= 40 and var n] ? n : null;
    }
}
