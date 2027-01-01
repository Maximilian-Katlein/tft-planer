namespace TFTPlaner;

public sealed record KaderWissen(IReadOnlyDictionary<string, int> Kopien, IReadOnlySet<string> Gesehen, IReadOnlyDictionary<string, double> Brett, bool BrettGanz, Func<string, int> Kosten, int? Level)
{
    public static readonly KaderWissen Leer = new(new Dictionary<string, int>(), new HashSet<string>(), new Dictionary<string, double>(), false, _ => 0, null);
}

public sealed class Kader
{
    public const double Gewiss = 1;
    private const double Boden = .005, Scharf = .8, Genug = .6, GenugGelesen = .25, GleicherOrt = 2, Grenze = -2.6, Gekauft = 1.5, AufBrett = 1.2, NichtAufBrett = -.8, Unmoeglich = -2.5, Ungesehen = -.5, KaumAufBrett = .05, Klar = .8, Fremdling = .1, Wechsel = 3;
    private const int Blicke = 8, VerdecktMax = 5, FremdNoetig = 5, FehltLesungen = 12, FehltRunden = 3, Sternblicke = 5, GenugShops = 12, GenugGesehen = 3;

    private readonly record struct Ort(int Row, int Col, int Bank);

    private sealed class Blick(Runde runde, Ort ort)
    {
        public readonly Runde Runde = runde;
        public readonly Ort Ort = ort;
        public readonly Dictionary<string, double> Summe = [];
        public int Zahl;
    }

    private sealed class Spur
    {
        public Ort Ort;
        public IReadOnlyList<string> Items = [];
        public readonly List<Blick> Blicke = [];
        public readonly List<int> Sterne = [];
        public string? Gesagt;
        public int Fehlt, Ohne, Gesehen;
        public Runde? OhneBei;
        public int Stufe => Sterne.Where(s => s > 0).GroupBy(s => s).OrderByDescending(g => g.Count()).ThenByDescending(g => Sterne.LastIndexOf(g.Key)).Select(g => g.Key).FirstOrDefault();
    }

    private sealed record Figur(Ort Ort, string? Unit, int Sterne, IReadOnlyList<string> Items, double Sicher, IReadOnlyList<UnitWert> Moeglich);

    private readonly List<Spur> _spuren = [];
    private int _fremd;

    public void Vergiss()
    {
        _spuren.Clear();
        _fremd = 0;
    }

    private static List<Figur> Figuren(GegnerBild b) => b.Eigene.Select(f => new Figur(new Ort(f.Row, f.Col, 0), f.Unit, f.Sterne, f.Items, f.Sicher, Kandidaten(f.Unit, f.Sicher, f.Moeglich)))
        .Concat(b.Bank.Select(f => new Figur(new Ort(-1, -1, f.Platz), f.Unit, f.Sterne, f.Items, f.Sicher, Kandidaten(f.Unit, f.Sicher, f.Moeglich)))).ToList();

    private static IReadOnlyList<UnitWert> Kandidaten(string? unit, double sicher, IReadOnlyList<UnitWert>? moeglich) =>
        moeglich is { Count: > 0 } ? moeglich : unit is null ? [] : [new UnitWert(unit, sicher)];

    private static double Vorwissen(string unit, bool brett, KaderWissen w)
    {
        double v = 0;
        if (w.Kopien.GetValueOrDefault(unit) > 0) v += Gekauft;
        else
        {
            if (w.Level is int level && Engine.Chance(level, w.Kosten(unit)) == 0) v += Unmoeglich;
            else if (w.Gesehen.Count >= GenugShops && !w.Gesehen.Contains(unit)) v += Ungesehen;
        }
        if (brett && w.Brett.Count > 0) v += w.Brett.GetValueOrDefault(unit) is var p && p >= .5 ? AufBrett : w.BrettGanz && p < .02 ? NichtAufBrett : 0;
        return v;
    }

    private static Dictionary<string, double> Urteil(Spur s, KaderWissen w, IReadOnlySet<string>? ohne = null)
    {
        if (s.Gesagt is { } gesagt && ohne?.Contains(gesagt) != true) return new() { [gesagt] = Gewiss };
        var units = s.Blicke.SelectMany(b => b.Summe.Keys).Distinct().Where(u => ohne?.Contains(u) != true).Order(StringComparer.Ordinal).ToList();
        if (units.Count == 0) return [];
        var punkte = units.Select(u => s.Blicke.Sum(b => Scharf * Math.Min(1, .6 + .1 * b.Zahl) * Math.Log(b.Summe.GetValueOrDefault(u) / b.Zahl + Boden)) + Vorwissen(u, s.Ort.Bank == 0, w)).ToList();
        double hoch = punkte.Max(), rest = s.Blicke.Sum(b => Scharf * Math.Min(1, .6 + .1 * b.Zahl) * Math.Log(Boden * 2));
        double summe = punkte.Sum(p => Math.Exp(p - hoch)) + Math.Exp(rest - hoch);
        return units.Zip(punkte).ToDictionary(p => p.First, p => Math.Exp(p.Second - hoch) / summe);
    }

    private static double Passung(Spur s, Dictionary<string, double> urteil, Figur f)
    {
        double gleich = f.Moeglich.Count == 0 ? .3 : f.Moeglich.Sum(m => m.Wert * urteil.GetValueOrDefault(m.Unit));
        double p = Math.Log(gleich + Boden);
        if (f.Moeglich.MaxBy(m => m.Wert) is { } klar && klar.Wert >= Klar && gleich < Fremdling && urteil.GetValueOrDefault(klar.Unit) < Fremdling) p -= Wechsel;
        if (s.Ort == f.Ort) p += s.Fehlt > 3 ? GleicherOrt / 2 : GleicherOrt;
        if (f.Sterne > 0 && s.Stufe > 0 && f.Sterne != s.Stufe) p -= f.Sterne < s.Stufe ? 1.2 : .4;
        var rest = f.Items.ToList();
        int fehlen = s.Items.Count(i => !rest.Remove(i));
        if (fehlen > 0) p -= Math.Min(1.5, .6 * fehlen);
        else if (s.Items.Count > 0) p += .3 * s.Items.Count;
        return p;
    }

    public GegnerBild Lies(GegnerBild bild, Runde runde, KaderWissen wissen)
    {
        if (!bild.Ruhig || bild.Phase is not (GegnerPhase.Planung or GegnerPhase.PlanungEnde)) return bild;
        var figuren = Figuren(bild);
        if (figuren.Count == 0) return bild;
        var urteile = _spuren.Select(s => Urteil(s, wissen)).ToList();
        var paare = _spuren.SelectMany((s, i) => figuren.Select((f, j) => (I: i, J: j, P: Passung(s, urteile[i], f)))).Where(p => p.P > Grenze)
            .OrderByDescending(p => p.P).ThenBy(p => p.I).ThenBy(p => p.J).ToList();
        var zu = new Dictionary<int, int>();
        var frei = Enumerable.Range(0, _spuren.Count).ToHashSet();
        foreach (var (i, j, _) in paare)
            if (frei.Contains(i) && !zu.ContainsKey(j))
            {
                zu[j] = i;
                frei.Remove(i);
            }
        if (_spuren.Count >= 3 && figuren.Count >= 3 && zu.Count * 2 < figuren.Count)
        {
            if (++_fremd < FremdNoetig) return bild;
            _spuren.Clear();
            (zu, frei) = ([], []);
        }
        _fremd = 0;
        var meine = new Spur[figuren.Count];
        for (int j = 0; j < figuren.Count; j++)
        {
            meine[j] = zu.TryGetValue(j, out int i) ? _spuren[i] : new Spur();
            Ergaenze(meine[j], figuren[j], runde);
        }
        foreach (int i in frei)
        {
            var s = _spuren[i];
            s.Fehlt++;
            if (s.OhneBei != runde) (s.Ohne, s.OhneBei) = (s.Ohne + 1, runde);
        }
        _spuren.RemoveAll(s => s.Fehlt >= FehltLesungen || s.Ohne >= FehltRunden);
        _spuren.AddRange(meine.Where(s => !_spuren.Contains(s)));
        var verdeckt = Verdeckte(bild, meine, wissen.Level);
        var namen = Benenne([.. meine, .. verdeckt], figuren, wissen);
        int n = bild.Eigene.Count;
        for (int v = verdeckt.Count - 1; v >= 0; v--)
            if (namen[meine.Length + v] is var (unit, _) && (unit is null || wissen.BrettGanz && wissen.Brett.GetValueOrDefault(unit) < KaumAufBrett || Enumerable.Range(0, meine.Length).Any(j => namen[j].Unit == unit && meine[j].Stufe > verdeckt[v].Stufe)))
            {
                _spuren.Remove(verdeckt[v]);
                verdeckt.RemoveAt(v);
                namen = [.. namen[..(meine.Length + v)], .. namen[(meine.Length + v + 1)..]];
            }
        return bild with
        {
            Eigene = bild.Eigene.Select((f, j) => f with { Unit = namen[j].Unit, Sicher = namen[j].Wert, Sterne = meine[j].Stufe })
                .Concat(verdeckt.Select((s, v) => new LeserFigur(namen[meine.Length + v].Unit, s.Stufe, s.Items, s.Ort.Row, s.Ort.Col, namen[meine.Length + v].Wert))).ToList(),
            Bank = bild.Bank.Select((f, j) => f with { Unit = namen[n + j].Unit, Sicher = namen[n + j].Wert, Sterne = meine[n + j].Stufe }).ToList()
        };
    }

    private List<Spur> Verdeckte(GegnerBild bild, Spur[] meine, int? level)
    {
        var belegt = meine.Select(s => s.Ort).ToHashSet();
        int platz = bild.Frei == true ? 0 : (level ?? 0) - bild.Eigene.Count;
        return _spuren.Where(s => s.Fehlt > 0 && s.Ort.Bank == 0 && !belegt.Contains(s.Ort) && s.Gesehen >= GenugGesehen && s.Fehlt <= VerdecktMax && (s.Ohne <= 1 || bild.Frei == false))
            .OrderBy(s => s.Fehlt).ThenBy(s => s.Ort.Row).ThenBy(s => s.Ort.Col).Take(Math.Max(0, platz)).ToList();
    }

    private static void Ergaenze(Spur s, Figur f, Runde runde)
    {
        (s.Ort, s.Fehlt, s.Ohne, s.OhneBei) = (f.Ort, 0, 0, null);
        s.Gesehen++;
        s.Items = f.Items;
        s.Sterne.Add(f.Sterne);
        if (s.Sterne.Count > Sternblicke) s.Sterne.RemoveAt(0);
        if (f.Sicher >= Gewiss && f.Unit is not null)
        {
            s.Gesagt = f.Unit;
            s.Blicke.Clear();
            f = f with { Moeglich = [new UnitWert(f.Unit, Gewiss)] };
        }
        else s.Gesagt = null;
        if (f.Moeglich.Count == 0) return;
        var b = s.Blicke.FirstOrDefault(b => b.Runde == runde && b.Ort == f.Ort);
        if (b is null) s.Blicke.Add(b = new Blick(runde, f.Ort));
        if (s.Blicke.Count > Blicke) s.Blicke.RemoveAt(0);
        b.Zahl++;
        foreach (var m in f.Moeglich) b.Summe[m.Unit] = b.Summe.GetValueOrDefault(m.Unit) + m.Wert;
    }

    private static (string? Unit, double Wert)[] Benenne(Spur[] meine, List<Figur> figuren, KaderWissen wissen)
    {
        var verboten = meine.Select(_ => new HashSet<string>()).ToArray();
        (string? Unit, double Wert) Wahl(int j)
        {
            var u = Urteil(meine[j], wissen, verboten[j]);
            return u.Count == 0 ? (null, 0) : u.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Select(x => ((string?)x.Key, x.Value)).First();
        }
        var wahl = meine.Select((_, j) => Wahl(j)).ToArray();
        for (int runde = 0; runde < meine.Length; runde++)
        {
            var zuViel = Enumerable.Range(0, meine.Length).Where(j => wahl[j].Unit is not null && meine[j].Stufe is 1 or 2).GroupBy(j => (wahl[j].Unit, meine[j].Stufe)).FirstOrDefault(g => g.Count() >= 3);
            if (zuViel is null) break;
            int schwach = zuViel.OrderBy(j => wahl[j].Wert).ThenBy(j => j).First();
            verboten[schwach].Add(wahl[schwach].Unit!);
            wahl[schwach] = Wahl(schwach);
        }
        return wahl.Select((w, j) => w.Wert >= (j < figuren.Count && figuren[j].Unit == w.Unit ? GenugGelesen : Genug) ? w : (null, w.Wert)).ToArray();
    }
}
