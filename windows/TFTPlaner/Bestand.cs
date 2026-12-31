namespace TFTPlaner;

public sealed class Bestand
{
    public const int Alter = 1, FremdNoetig = 3;
    private const double MindestAnteil = .8;

    private int _fremd;
    private string? _wartet;

    public EigenerStand? Stand { get; private set; }

    public void Vergiss() => (Stand, _fremd, _wartet) = (null, 0, null);

    public bool Merke(GegnerBild bild, Runde runde, int? level, IReadOnlyCollection<string> gekauft)
    {
        if (!bild.Ruhig || bild.Phase is not (GegnerPhase.Planung or GegnerPhase.PlanungEnde)) return false;
        if (bild.Eigene.Count + bild.Bank.Count == 0 || level is int l && bild.Eigene.Count > l + 3) return false;
        var alt = Stand;
        if (alt is not null && Fremd(bild, alt, gekauft) && ++_fremd < FremdNoetig) return false;
        bool fortsetzen = alt is not null && _fremd == 0;
        _fremd = 0;
        var brett = fortsetzen ? StellungZuege.Ergaenzt(bild.Eigene, alt!.Brett) : bild.Eigene.ToList();
        var bank = bild.Bank.Select(b => b.Unit is null && fortsetzen && alt!.Bank.FirstOrDefault(x => x.Platz == b.Platz && x.Sterne == b.Sterne) is { Unit: not null } x
            ? b with { Unit = x.Unit, Sicher = x.Sicher } : b).ToList();
        var neu = new EigenerStand(runde, brett.OrderBy(f => f.Row).ThenBy(f => f.Col).ToList(), bank);
        var schluessel = Schluessel(neu);
        if (fortsetzen && neu.Brett.Count + neu.Bank.Count < alt!.Brett.Count + alt.Bank.Count && _wartet != schluessel)
        {
            _wartet = schluessel;
            return false;
        }
        _wartet = null;
        bool anders = alt is null || Schluessel(alt) != schluessel;
        Stand = neu;
        return anders;
    }

    private static bool Fremd(GegnerBild bild, EigenerStand alt, IReadOnlyCollection<string> gekauft)
    {
        var kannte = alt.Brett.Select(f => f.Unit).Concat(alt.Bank.Select(b => b.Unit)).OfType<string>().Concat(gekauft).ToHashSet();
        var jetzt = bild.Eigene.Select(f => f.Unit).Concat(bild.Bank.Select(b => b.Unit)).OfType<string>().ToList();
        return kannte.Count >= 3 && jetzt.Count >= 3 && jetzt.Count(kannte.Contains) * 2 < jetzt.Count;
    }

    public EigenerStand? Gueltig(Runde? runde) =>
        Stand is { } s && runde is not null && StellungRegeln.Abstand(s.Runde, runde) <= Alter && s.Runde.CompareTo(runde) <= 0 ? s : null;

    public static bool Verlaesslich(EigenerStand s) =>
        s.Brett.Count + s.Bank.Count > 0 && s.Brett.Count(f => f.Unit is not null) + s.Bank.Count(b => b.Unit is not null) >= MindestAnteil * (s.Brett.Count + s.Bank.Count);

    public static Dictionary<string, int> Kopien(EigenerStand s) => s.Brett.Select(f => (f.Unit, f.Sterne)).Concat(s.Bank.Select(b => (b.Unit, b.Sterne)))
        .Where(f => f.Unit is not null).GroupBy(f => f.Unit!).ToDictionary(g => g.Key, g => g.Sum(f => f.Sterne switch { >= 3 => 9, 2 => 3, _ => 1 }));

    public static string Schluessel(EigenerStand s) => string.Join(";", s.Brett.Select(f => $"{f.Unit},{f.Sterne},{f.Row},{f.Col},{string.Join("+", f.Items)}"))
        + "|" + string.Join(";", s.Bank.Select(b => $"{b.Unit},{b.Sterne},{b.Platz}")) + "|" + s.Runde.Text;
}
