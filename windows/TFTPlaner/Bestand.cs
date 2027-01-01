namespace TFTPlaner;

public sealed class Bestand
{
    public const int Alter = 1, FremdNoetig = 5, FertigNoetig = 2, FehltRunden = 2, WenigerRunden = 4, ZusageLocker = 6, ZusageRunden = 3;
    private const double MindestAnteil = .8, UmzugSicher = .9;

    private int _fremd;
    private string? _wartet;
    private EigenerStand? _vorher;
    private readonly Dictionary<string, Merk> _merk = [];

    private List<Zusage> _zusagen = [];
    private HashSet<(Ort, string?)> _zuletzt = [];

    private readonly record struct Ort(int Row, int Col, int Bank);

    private sealed record Figur(Ort Ort, string? Unit, int Sterne, IReadOnlyList<string> Items, double Sicher);

    private sealed record Zusage(string Unit, int Sterne, IReadOnlyList<string> Items, int Unklar, Ort Ort, IReadOnlySet<string> Roh, Runde Runde, int Fehlt = 0, int Ohne = 0, Runde? OhneBei = null);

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
        (_zusagen, _zuletzt) = ([], []);
    }

    private static List<Figur> Figuren(GegnerBild b) => b.Eigene.Select(f => new Figur(new Ort(f.Row, f.Col, 0), f.Unit, f.Sterne, f.Items, f.Sicher))
        .Concat(b.Bank.Select(f => new Figur(new Ort(-1, -1, f.Platz), f.Unit, f.Sterne, f.Items, f.Sicher))).ToList();

    private static HashSet<string> Figuren(EigenerStand s) => s.Brett.Select(f => f.Unit).Concat(s.Bank.Select(b => b.Unit)).OfType<string>().ToHashSet();

    private static GegnerBild Mit(GegnerBild b, IReadOnlyDictionary<Ort, Figur> neu) => neu.Count == 0 ? b : b with
    {
        Eigene = b.Eigene.Select(f => neu.TryGetValue(new Ort(f.Row, f.Col, 0), out var n) ? f with { Unit = n.Unit, Sterne = n.Sterne, Items = n.Items, Sicher = Kader.Gewiss } : f).ToList(),
        Bank = b.Bank.Select(f => neu.TryGetValue(new Ort(-1, -1, f.Platz), out var n) ? f with { Unit = n.Unit, Sterne = n.Sterne, Items = n.Items, Sicher = Kader.Gewiss } : f).ToList()
    };

    private static bool Vertraegt(IReadOnlyList<string> gelesen, IReadOnlyList<string> gesagt, int unklar)
    {
        var rest = gesagt.ToList();
        return gelesen.Count(i => !rest.Remove(i)) <= unklar || rest.Count == 0;
    }

    private static Figur Erfuellt(Figur f, Zusage z, Runde runde) => f with
    {
        Unit = z.Unit, Sterne = Math.Max(f.Sterne, z.Sterne), Sicher = 1,
        Items = z.Runde == runde && z.Unklar == 0 && f.Items.Count <= z.Items.Count || z.Items.Count > f.Items.Count ? z.Items : f.Items
    };

    public GegnerBild Zugesagt(GegnerBild bild, Runde runde, IReadOnlyCollection<string> gekauft)
    {
        if (_zusagen.Count == 0 || !bild.Ruhig || bild.Phase is not (GegnerPhase.Planung or GegnerPhase.PlanungEnde)) return bild;
        if (Gueltig(runde) is { } alt && Fremd(bild, alt, gekauft)) return bild;
        var figuren = Figuren(bild);
        var frei = figuren.ToList();
        var neu = new Dictionary<Ort, Figur>();
        var treffer = new Dictionary<Zusage, Figur>();
        bool Fest(Zusage z) => z.Fehlt < ZusageLocker;
        bool Roh(Zusage z, Figur f) => f.Unit == z.Unit || Fest(z) && (f.Unit is null || z.Roh.Contains(f.Unit));
        bool Passt(Zusage z, Figur f) => (f.Sterne <= 0 || f.Sterne >= z.Sterne) && Vertraegt(f.Items, z.Items, z.Unklar);
        foreach (var regel in new Func<Zusage, Figur, bool>[]
        {
            (z, f) => f.Ort == z.Ort && Roh(z, f) && Vertraegt(f.Items, z.Items, z.Unklar),
            (z, f) => f.Ort != z.Ort && f.Unit == z.Unit && Passt(z, f),
            (z, f) => f.Ort != z.Ort && f.Unit is not null && Fest(z) && z.Roh.Contains(f.Unit) && Passt(z, f) && !_zuletzt.Contains((f.Ort, f.Unit)),
            (z, f) => f.Ort != z.Ort && f.Unit is null && z.Items.Count > 0 && f.Items.Count > 0 && Passt(z, f) && !_zuletzt.Contains((f.Ort, null)),
            (z, f) => f.Ort == z.Ort && Fest(z) && f.Sicher < UmzugSicher && Passt(z, f)
        })
            foreach (var z in _zusagen)
            {
                if (treffer.ContainsKey(z) || frei.FirstOrDefault(f => regel(z, f)) is not { } f) continue;
                frei.Remove(f);
                treffer[z] = f;
                neu[f.Ort] = Erfuellt(f, z, runde);
            }
        _zusagen = _zusagen.Select(z => treffer.TryGetValue(z, out var f)
            ? z with { Ort = f.Ort, Sterne = Math.Max(z.Sterne, f.Sterne), Fehlt = 0, Ohne = 0, OhneBei = null, Roh = f.Unit is { } r && r != z.Unit ? z.Roh.Append(r).ToHashSet() : z.Roh }
            : z with { Fehlt = z.Fehlt + 1, Ohne = z.OhneBei == runde ? z.Ohne : z.Ohne + 1, OhneBei = runde }).Where(z => z.Ohne < ZusageRunden).ToList();
        _zuletzt = figuren.Select(f => (f.Ort, f.Unit)).ToHashSet();
        return Mit(bild, neu);
    }

    public static GeleseneFigur? Getroffen(GegnerBild bild, IReadOnlyList<GegnerLeser.Platz> plaetze)
    {
        var figuren = Figuren(bild);
        return plaetze.Select(p => figuren.Find(f => f.Ort == new Ort(p.Row, p.Col, p.Bank ?? 0))).FirstOrDefault(f => f is not null) is { } f
            ? new GeleseneFigur("", 0, f.Ort.Row, f.Ort.Col, f.Ort.Bank == 0 ? null : f.Ort.Bank, Leseart.Laeuft) : null;
    }

    public static GegnerBild Ergaenzt(GegnerBild bild, TafelFigur t, IReadOnlyList<GegnerLeser.Platz> plaetze)
    {
        if (plaetze.Count == 0 || Getroffen(bild, plaetze) is not null) return bild;
        var p = plaetze[0];
        return p.Bank is int platz ? bild with { Bank = [.. bild.Bank, new BankFigur(t.Unit, t.Sterne, t.Items, platz, 1)] }
            : bild with { Eigene = [.. bild.Eigene, new LeserFigur(t.Unit, t.Sterne, t.Items, p.Row, p.Col, 1)] };
    }

    public (string Unit, int Sterne, int Row, int Col, int? Bank)? Bestaetige(GegnerBild bild, TafelFigur t, IReadOnlyList<GegnerLeser.Platz> plaetze, Runde runde, IReadOnlyCollection<string> gekauft)
    {
        if (bild.Phase is not (GegnerPhase.Planung or GegnerPhase.PlanungEnde)) return null;
        if (Gueltig(runde) is { } alt && Fremd(bild, alt, gekauft) && !gekauft.Contains(t.Unit) && !_zusagen.Any(z => z.Unit == t.Unit) && !Figuren(alt).Contains(t.Unit)) return null;
        double Wert(Figur f, double abstand) => abstand + (f.Sterne > 0 && f.Sterne != t.Sterne ? 0.5 : 0) + (Vertraegt(f.Items, t.Items, t.Unklar) ? 0 : 0.5) - (f.Unit == t.Unit ? 0.35 : 0);
        var beste = plaetze.Select(p => (Figur: Figuren(bild).FirstOrDefault(f => f.Ort == new Ort(p.Row, p.Col, p.Bank ?? 0)), p.Abstand)).Where(p => p.Figur is not null)
            .Select(p => (Figur: p.Figur!, Wert: Wert(p.Figur!, p.Abstand))).OrderBy(p => p.Wert).FirstOrDefault();
        if (beste.Figur is not { } figur || beste.Wert > 1.5) return null;
        var roh = figur.Unit is { } r && r != t.Unit ? new HashSet<string> { r } : [];
        bool woanders = _zusagen.Any(z => z.Ort != figur.Ort && z.Unit == figur.Unit);
        var zusage = new Zusage(t.Unit, t.Sterne, t.Items, t.Unklar, figur.Ort, roh, runde);
        _zusagen = _zusagen.Where(z => z.Ort != figur.Ort).Append(zusage).ToList();
        if (roh.FirstOrDefault() is { } falsch && !woanders && !Figuren(bild).Any(f => f.Unit == falsch && f.Ort != figur.Ort && f.Sterne >= 2)) _merk.Remove(falsch);
        if (t.Sterne >= 2)
            _merk[t.Unit] = new Merk(FertigNoetig, runde, t.Sterne >= 3 ? FertigNoetig : 0, t.Sterne >= 3 ? runde : null, t.Items.Count >= figur.Items.Count ? t.Items : figur.Items, 0, null);
        return (t.Unit, t.Sterne, figur.Ort.Row, figur.Ort.Col, figur.Ort.Bank == 0 ? null : figur.Ort.Bank);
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
