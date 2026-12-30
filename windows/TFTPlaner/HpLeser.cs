using System.Text.RegularExpressions;

namespace TFTPlaner;

public static class HpLeser
{
    public static readonly NormRect Feld = new(0.885, 0.14, 0.115, 0.62);

    private static readonly Regex Zahl = new(@"^[^0-9%/,.]?(?<![Oo])([0-9]{1,3})(?![Oo])[^0-9%/,.]?$", RegexOptions.Compiled);

    public static NormRect Ausschnitt(double width, double height) => Feld.Within(SpielFeld.Inhalt(width, height));

    public static int? Lies(IEnumerable<HudZeile> zeilen)
    {
        var eigene = new List<int>();
        foreach (var z in zeilen)
        {
            if (!z.NurPosition || z.X is not double mitteX || z.Y is not double mitteY) continue;
            if (Zahl.Match(z.Text.Trim()) is not { Success: true } m) continue;
            int wert = int.Parse(m.Groups[1].Value);
            if (wert > 100) continue;
            double x = (Feld.X + mitteX * Feld.W) * 1000, y = (Feld.Y + mitteY * Feld.H) * 1000;
            double reihe = (y - 184) / 75.6, naechste = Math.Round(reihe);
            if (naechste is < 0 or > 7 || Math.Abs(reihe - naechste) > 0.16) continue;
            if (x is >= 930 and <= 946) eigene.Add(wert);
        }
        return eigene.Count == 1 ? eigene[0] : null;
    }
}

public sealed class HpGedaechtnis
{
    private int? _letzte;
    private int _mal;

    public int? Stand { get; private set; }

    public int? Merke(int? gelesen)
    {
        if (gelesen is not int hp) return Stand;
        bool gekappt = Stand is int voll && voll >= 10 && voll != hp && voll.ToString().StartsWith(hp.ToString(), StringComparison.Ordinal);
        bool nah = !gekappt && hp > 0 && (Stand is not int alt || hp >= alt - 45 && hp <= alt + 2);
        _mal = hp == _letzte ? _mal + 1 : 1;
        if (nah || _mal >= (gekappt ? 4 : 2)) Stand = hp;
        _letzte = hp;
        return Stand;
    }
}

public sealed class HpTakt
{
    private DateTime _ab = DateTime.MinValue;

    public void NeueRunde(DateTime jetzt) => _ab = jetzt.AddSeconds(1);

    public bool Faellig(DateTime jetzt)
    {
        if (jetzt < _ab) return false;
        _ab = jetzt.AddSeconds(8);
        return true;
    }
}
