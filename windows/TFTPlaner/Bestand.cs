namespace TFTPlaner;

public sealed class Bestand
{
    public const int Alter = 1, FremdNoetig = 5, FertigNoetig = 2, FehltRunden = 2, WenigerRunden = 4;
    private const double MindestAnteil = .8;

    private int _fremd;
    private string? _wartet;
    private EigenerStand? _vorher;
    private readonly Dictionary<string, Merk> _merk = [];

    private sealed record Merk(int Zwei, Runde? ZweiBei, int Drei, Runde? DreiBei, IReadOnlyList<string> Items, int Fehlt, Runde? FehltBei)
    {
        public int Sterne => Drei >= FertigNoetig ? 3 : Zwei >= FertigNoetig ? 2 : 0;
    }

    public IReadOnlyDictionary<string, int> Fertig => _merk.Where(m => m.Value.Sterne >= 2).ToDictionary(m => m.Key, m => m.Value.Sterne >= 3 ? 9 : 3);

    public EigenerStand? Stand { get; private set; }
    public bool Unsicher => _fremd > 0 || _wartet is not null;

    public void Vergiss()
    {
        (Stand, _vorher, _fremd, _wartet) = (null, null, 0, null);
        _merk.Clear();
    }

    public bool Merke(GegnerBild bild, Runde runde, int? level, IReadOnlyCollection<string> gekauft)
    {
        if (!bild.Ruhig || bild.Phase is not (GegnerPhase.Planung or GegnerPhase.PlanungEnde)) return false;
        if (bild.Eigene.Count + bild.Bank.Count == 0 || level is int l && bild.Eigene.Count > l + 3) return false;
        var alt = Gueltig(runde);
        bool fremd = alt is not null && Fremd(bild, alt, gekauft);
        if (fremd && _vorher is { } vorher && Passt(vorher, runde) && !Fremd(bild, vorher, gekauft)) (alt, fremd, _vorher) = (vorher, false, null);
        if (fremd && ++_fremd < FremdNoetig) return false;
        if (fremd) _vorher = alt;
        bool fortsetzen = alt is not null && !fremd;
        _fremd = 0;
        var brett = fortsetzen ? StellungZuege.Ergaenzt(bild.Eigene, alt!.Brett) : bild.Eigene.ToList();
        var bank = bild.Bank.Select(b => b.Unit is null && fortsetzen && alt!.Bank.FirstOrDefault(x => x.Platz == b.Platz && x.Sterne == b.Sterne) is { Unit: not null } x
            ? b with { Unit = x.Unit, Sicher = x.Sicher } : b).ToList();
        bool eigen = !fremd && (_vorher is null || !Passt(_vorher, runde));
        if (eigen) (brett, bank) = Ausgebessert(brett, bank);
        var neu = new EigenerStand(runde, brett.OrderBy(f => f.Row).ThenBy(f => f.Col).ToList(), bank, bild.Frei ?? (fortsetzen && alt!.Runde == runde && alt.Brett.Count == brett.Count ? alt.Frei : null));
        var schluessel = Schluessel(neu);
        if (fortsetzen && neu.Brett.Count + neu.Bank.Count < alt!.Brett.Count + alt.Bank.Count && _wartet != schluessel)
        {
            _wartet = schluessel;
            return false;
        }
        _wartet = null;
        if (eigen) Erinnere(bild, neu, runde);
        bool anders = Stand is null || Schluessel(Stand) != schluessel;
        Stand = neu;
        return anders;
    }

    private (List<LeserFigur>, List<BankFigur>) Ausgebessert(List<LeserFigur> brett, List<BankFigur> bank)
    {
        var fertig = _merk.Where(m => m.Value.Sterne >= 2).OrderBy(m => m.Key, StringComparer.Ordinal).ToList();
        if (fertig.Count == 0) return (brett, bank);
        (brett, bank) = (brett.ToList(), bank.ToList());
        foreach (var (unit, m) in fertig)
        {
            if (brett.Any(f => f.Unit == unit && f.Sterne >= m.Sterne) || bank.Any(b => b.Unit == unit && b.Sterne >= m.Sterne)) continue;
            int i = brett.FindIndex(f => f.Unit == unit);
            if (i < 0 && m.Items.Count > 0) i = brett.FindIndex(f => f.Unit is null && (f.Sterne <= 0 || f.Sterne == m.Sterne) && Gleich(f.Items, m.Items));
            if (i >= 0) brett[i] = brett[i] with { Unit = unit, Sterne = m.Sterne };
            else if (bank.FindIndex(b => b.Unit == unit && b.Sterne <= 0) is >= 0 and var j) bank[j] = bank[j] with { Sterne = m.Sterne };
        }
        return (brett, bank);
    }

    private static bool Gleich(IReadOnlyList<string> a, IReadOnlyList<string> b) => a.Count == b.Count && a.Order(StringComparer.Ordinal).SequenceEqual(b.Order(StringComparer.Ordinal));

    private void Erinnere(GegnerBild bild, EigenerStand neu, Runde runde)
    {
        var roh = bild.Eigene.Select(f => (f.Unit, f.Sterne, f.Items)).Concat(bild.Bank.Select(b => (b.Unit, b.Sterne, b.Items))).ToList();
        var verdeckt = neu.Brett.Where(f => f.Unit is null).Select(f => f.Sterne).Concat(neu.Bank.Where(b => b.Unit is null).Select(b => b.Sterne)).ToHashSet();
        foreach (var g in roh.Where(f => f.Unit is not null && f.Sterne >= 2).GroupBy(f => f.Unit!))
        {
            var beste = g.MaxBy(f => (f.Sterne, f.Items.Count));
            var m = _merk.GetValueOrDefault(g.Key) ?? new Merk(0, null, 0, null, [], 0, null);
            if (m.ZweiBei != runde) m = m with { Zwei = m.Zwei + 1, ZweiBei = runde };
            if (beste.Sterne >= 3 && m.DreiBei != runde) m = m with { Drei = m.Drei + 1, DreiBei = runde };
            _merk[g.Key] = beste.Items.Count > 0 ? m with { Items = beste.Items } : m;
        }
        foreach (var (unit, m) in _merk.ToList())
        {
            int sterne = Math.Max(2, m.Sterne);
            if (roh.Any(f => f.Unit == unit && f.Sterne >= sterne) || neu.Brett.Any(f => f.Unit == unit) && roh.All(f => f.Unit != unit)) _merk[unit] = m with { Fehlt = 0, FehltBei = null };
            else if (m.FehltBei != runde && !verdeckt.Contains(sterne) && !verdeckt.Contains(0))
            {
                if (m.Fehlt + 1 >= (roh.Any(f => f.Unit == unit) ? WenigerRunden : FehltRunden)) _merk.Remove(unit);
                else _merk[unit] = m with { Fehlt = m.Fehlt + 1, FehltBei = runde };
            }
        }
    }

    private static bool Fremd(GegnerBild bild, EigenerStand alt, IReadOnlyCollection<string> gekauft)
    {
        var kannte = alt.Brett.Select(f => f.Unit).Concat(alt.Bank.Select(b => b.Unit)).OfType<string>().Concat(gekauft).ToHashSet();
        var jetzt = bild.Eigene.Select(f => f.Unit).Concat(bild.Bank.Select(b => b.Unit)).OfType<string>().ToList();
        return kannte.Count >= 3 && jetzt.Count >= 3 && jetzt.Count(kannte.Contains) * 2 < jetzt.Count;
    }

    private static bool Passt(EigenerStand s, Runde? runde) => runde is not null && StellungRegeln.Abstand(s.Runde, runde) <= Alter && s.Runde.CompareTo(runde) <= 0;

    public EigenerStand? Gueltig(Runde? runde) => Stand is { } s && Passt(s, runde) ? s : null;

    public static bool Verlaesslich(EigenerStand s) =>
        s.Brett.Count + s.Bank.Count > 0 && s.Brett.Count(f => f.Unit is not null) + s.Bank.Count(b => b.Unit is not null) >= MindestAnteil * (s.Brett.Count + s.Bank.Count);

    public static Dictionary<string, int> Kopien(EigenerStand s) => s.Brett.Select(f => (f.Unit, f.Sterne)).Concat(s.Bank.Select(b => (b.Unit, b.Sterne)))
        .Where(f => f.Unit is not null).GroupBy(f => f.Unit!).ToDictionary(g => g.Key, g => g.Sum(f => f.Sterne switch { >= 3 => 9, 2 => 3, _ => 1 }));

    public static string Schluessel(EigenerStand s) => string.Join(";", s.Brett.Select(f => $"{f.Unit},{f.Sterne},{f.Row},{f.Col},{string.Join("+", f.Items)}"))
        + "|" + string.Join(";", s.Bank.Select(b => $"{b.Unit},{b.Sterne},{b.Platz}")) + $"|{s.Runde.Text}|{s.Frei}";
}
