using System.Globalization;
using System.IO;
using System.Text.Json;

namespace TFTPlaner;

public sealed record EngineLage(int Level, int? Xp, int Gold, int Hp, int? Serie, IReadOnlyDictionary<string, double> Brett, IReadOnlyDictionary<string, int> Traits,
    IReadOnlyDictionary<string, int> Kopien, IReadOnlyDictionary<string, int> Gesehen, IReadOnlyList<string> Komponenten, IReadOnlyList<string> Fertig, int? Figuren,
    Runde Runde, IReadOnlyList<string?> Shop, IReadOnlyDictionary<string, int>? Stueck = null);

public sealed record EngineMarker(string Id, double Staerke, string Richtung, IReadOnlyDictionary<string, object> Werte);

public sealed record EngineAnteil(string Comp, double Wert);

public sealed record EngineKarte(int Platz, string Unit, double Wert, bool Spaeter, string Grund);

public sealed record EngineZiel(string Unit, int Habe, int Will);

public sealed record EngineFaelle(int N, int Xp, int Roll, int Sparen);

public sealed record EngineUrteil(string Zug, double Xp, double Level, int Teil, double Roll, string Plan, bool Wechsel, IReadOnlyList<EngineAnteil> Kompass, int Boden, int Xpgold,
    double? Treffer, double? TrefferNachLevel, EngineZiel Ziel, IReadOnlyList<EngineKarte> Karten, EngineFaelle Faelle, IReadOnlyList<EngineMarker> Marker);

public sealed class Engine
{
    private sealed record Unit(string Name, int Kosten);

    private sealed class Comp
    {
        public required string Name { get; init; }
        public required string Titel { get; init; }
        public required string Haupt { get; init; }
        public required string Stufe { get; init; }
        public required string Stil { get; init; }
        public required List<string> Board { get; init; }
        public required List<(string Unit, double Gewicht)> Gewichte { get; init; }
        public required HashSet<string> Menge { get; init; }
        public required double Summe { get; init; }
        public required List<(string Trait, int Zahl)> Traits { get; init; }
    }

    private sealed record Knoten(int Merkmal, double Wert, int Links, int Rechts);

    private sealed record Wald(double Basis, Knoten[][] Baeume);

    private sealed record Zeile(int Level, int[] Hp, int[] Gold);

    private readonly Dictionary<string, Unit> _units = [];
    private readonly Dictionary<string, Comp> _comps = [];
    private readonly List<Comp> _folge = [];
    private readonly Dictionary<string, int> _schwellen = [];
    private readonly Dictionary<string, List<string>> _von = [];
    private readonly Dictionary<string, List<string>> _bis = [];
    private readonly Dictionary<string, List<string>> _aus = [];
    private readonly Dictionary<string, int> _frei = [];
    private readonly Dictionary<string, double> _beliebt = [];
    private readonly Dictionary<string, int> _anzahl = [];
    private readonly Wald _level, _xp, _roll, _kauf, _kompassBaum;
    private readonly double[] _gewichte, _schaerfe;
    private readonly Dictionary<string, Zeile> _tabelle = [];
    private readonly List<int[]> _faelle = [];
    private readonly Dictionary<string, int> _goldziel = [];
    private readonly double _wechsel, _rollschwelle, _levelschwelle;
    private readonly Dictionary<string, int[]> _fahrplan = [];
    private readonly Dictionary<int, int> _langsamroll;

    private static readonly Dictionary<int, double> Kostenwert = new() { [1] = 1.0, [2] = 1.3, [3] = 1.8, [4] = 2.2, [5] = 2.2, [7] = 2.2 };
    public static readonly int[] XpBedarf = [0, 0, 2, 6, 10, 20, 36, 60, 68, 68];
    private static readonly Dictionary<string, double> Stufen = new() { ["S"] = 2.0, ["A"] = 1.5, ["B"] = 1.0, ["C"] = 0.5, ["X"] = 0.0 };
    private static readonly Dictionary<string, double> Stilzahl = new() { ["reroll"] = 0.0, ["fast8"] = 1.0, ["fast9"] = 2.0 };
    private static readonly int[][] Chancen =
        [[], [], [100, 0, 0, 0, 0], [75, 25, 0, 0, 0], [55, 30, 15, 0, 0], [45, 33, 20, 2, 0], [30, 40, 25, 5, 0], [16, 30, 43, 10, 1], [15, 20, 32, 30, 3], [10, 17, 25, 33, 15], [5, 10, 20, 40, 25]];
    private static readonly int[] Vorrat = [0, 30, 25, 18, 10, 9];

    private static double Summe(IEnumerable<double> werte)
    {
        double s = 0, rest = 0;
        foreach (var x in werte)
        {
            double t = s + x;
            rest += Math.Abs(s) >= Math.Abs(x) ? s - t + x : x - t + s;
            s = t;
        }
        return s + rest;
    }

    public static Engine? Lade(string ordner)
    {
        try { return new Engine(ordner); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    private Engine(string ordner)
    {
        JsonDocument Lies(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(ordner, name)));
        using var strategie = Lies("strategie.json");
        using var traits = Lies("traits.json");
        using var items = Lies("items.json");
        using var frei = Lies("freischalt.json");
        using var modell = Lies("engine.json");
        var s = strategie.RootElement;
        foreach (var u in s.GetProperty("units").EnumerateObject())
            _units[u.Name] = new Unit(u.Value.GetProperty("name").GetString()!, u.Value.GetProperty("kosten").GetInt32());
        var nach = new Dictionary<string, string>();
        foreach (var (key, u) in _units) nach[u.Name] = key;
        foreach (var t in traits.RootElement.GetProperty("traits").EnumerateObject()) _schwellen[t.Name] = t.Value.GetInt32();
        foreach (var u in traits.RootElement.GetProperty("units").EnumerateObject()) _von[u.Name] = Texte(u.Value);
        foreach (var u in s.GetProperty("items").EnumerateObject()) _bis[u.Name] = Texte(u.Value);
        foreach (var i in items.RootElement.EnumerateArray())
            _aus[i.GetProperty("bild").GetString()!] = i.TryGetProperty("aus", out var a) && a.ValueKind == JsonValueKind.Array ? Texte(a) : [];
        foreach (var u in frei.RootElement.GetProperty("units").EnumerateArray()) _frei[u.GetProperty("unit").GetString()!] = u.GetProperty("level").GetInt32();

        foreach (var c in s.GetProperty("comps").EnumerateObject())
        {
            var x = c.Value;
            string haupt = x.GetProperty("haupt").GetString() ?? "";
            var board = Texte(x.GetProperty("board")).Where(n => nach.ContainsKey(n) && _units[nach[n]].Kosten > 0).Select(n => nach[n]).ToList();
            var gewichte = board.Distinct().Select(b => (b, Kostenwert.GetValueOrDefault(_units[b].Kosten) * (b == haupt ? 1.8 : 1.0))).ToList();
            double summe = Summe(gewichte.Select(g => g.Item2));
            var zahl = new Dictionary<string, int>();
            foreach (var b in board)
                foreach (var t in _von.GetValueOrDefault(b) ?? [])
                    zahl[t] = zahl.GetValueOrDefault(t) + 1;
            _comps[c.Name] = new Comp
            {
                Name = c.Name, Titel = x.GetProperty("titel").GetString()!, Haupt = haupt, Stufe = x.GetProperty("stufe").GetString()!, Stil = x.GetProperty("stil").GetString()!,
                Board = board, Gewichte = gewichte, Menge = [.. board], Summe = summe,
                Traits = zahl.Where(t => t.Value >= _schwellen.GetValueOrDefault(t.Key, 99)).OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => (t.Key, t.Value)).ToList(),
            };
            _folge.Add(_comps[c.Name]);
        }
        for (int k = 1; k <= 5; k++) _anzahl[k.ToString(CultureInfo.InvariantCulture)] = _units.Values.Count(u => u.Kosten == k);
        foreach (var c in _folge)
            foreach (var b in c.Board) _beliebt[b] = _beliebt.GetValueOrDefault(b) + 1.0 / _folge.Count;

        var m = modell.RootElement;
        _level = LiesWald(m.GetProperty("level"));
        _xp = LiesWald(m.GetProperty("xp"));
        _roll = LiesWald(m.GetProperty("roll"));
        _kauf = LiesWald(m.GetProperty("kauf"));
        var k2 = m.GetProperty("kompass");
        _kompassBaum = LiesWald(k2.GetProperty("baum"));
        _gewichte = Zahlen(k2.GetProperty("w"));
        _schaerfe = Zahlen(k2.GetProperty("schaerfe"));
        foreach (var t in m.GetProperty("tabelle").EnumerateObject())
            _tabelle[t.Name] = new Zeile(t.Value.GetProperty("level").GetInt32(), Zahlen(t.Value.GetProperty("hp")).Select(v => (int)v).ToArray(), Zahlen(t.Value.GetProperty("gold")).Select(v => (int)v).ToArray());
        foreach (var f in m.GetProperty("faelle").EnumerateArray()) _faelle.Add(Zahlen(f).Select(v => (int)v).ToArray());
        foreach (var g in m.GetProperty("goldziel").EnumerateObject()) _goldziel[g.Name] = g.Value.GetInt32();
        _wechsel = m.GetProperty("wechsel").GetDouble();
        Rueckkehr = m.GetProperty("zurueck").GetDouble();
        OffeneSchwelle = m.GetProperty("offen").GetDouble();
        _rollschwelle = m.GetProperty("rollschwelle").GetDouble();
        _levelschwelle = m.GetProperty("levelschwelle").GetDouble();
        _langsamroll = m.GetProperty("langsamroll").EnumerateObject().ToDictionary(p => int.Parse(p.Name, CultureInfo.InvariantCulture), p => p.Value.GetInt32());
        foreach (var stil in m.GetProperty("fahrplan").EnumerateObject())
            foreach (var l in stil.Value.EnumerateObject()) _fahrplan[$"{stil.Name}/{l.Name}"] = Zahlen(l.Value).Select(v => (int)v).ToArray();
    }

    private static List<string> Texte(JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToList();
    private static double[] Zahlen(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();

    private static Wald LiesWald(JsonElement e) => new(e.GetProperty("basis").GetDouble(), e.GetProperty("baeume").EnumerateArray().Select(t => t.EnumerateArray().Select(k =>
        k[0].GetInt32() < 0 ? new Knoten(-1, k[1].GetDouble(), 0, 0) : new Knoten(k[0].GetInt32(), k[1].GetDouble(), k[2].GetInt32(), k[3].GetInt32())).ToArray()).ToArray());

    public string Anzeigename(string schluessel) =>
        _units.TryGetValue(schluessel, out var u) ? u.Name : _comps.TryGetValue(schluessel, out var c) ? c.Titel : schluessel;

    private static int Zeit(int stage, int round) => stage * 7 + round;
    internal static int Zeit(Runde r) => Zeit(r.Stage, r.Round);

    internal double Wechselschwelle => _wechsel;

    internal double Rueckkehr { get; }
    internal double OffeneSchwelle { get; }

    internal bool ImPlan(string comp, string unit) => _comps.TryGetValue(comp, out var c) && c.Menge.Contains(unit);

    internal int? MittlereHp(Runde r) => LageTabelle(r)?.Hp[1];

    internal int Kosten(string b) => _units.TryGetValue(b, out var u) ? u.Kosten : 0;

    internal static double Runden(double x, int stellen)
    {
        double halb = x * (1 << (stellen + 1));
        return halb == Math.Floor(halb) ? Math.Round(x, stellen, MidpointRounding.ToEven)
            : double.Parse(x.ToString("F" + stellen, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private static double Passung(IReadOnlyDictionary<string, double> q, Comp c)
    {
        return c.Summe == 0 ? 0.0 : Summe(c.Gewichte.Select(g => q.GetValueOrDefault(g.Unit) * g.Gewicht)) / c.Summe;
    }

    private static Dictionary<string, double> Besitz(EngineLage st)
    {
        var q = new Dictionary<string, double>(st.Brett);
        foreach (var (b, n) in st.Kopien)
            if (n > 0) q[b] = Math.Max(q.GetValueOrDefault(b), Math.Min(1.0, .5 + .25 * n));
        return q;
    }

    private static Dictionary<string, int> Zaehle(IEnumerable<string> a)
    {
        var n = new Dictionary<string, int>();
        foreach (var x in a) n[x] = n.GetValueOrDefault(x) + 1;
        return n;
    }

    private double Itemwert(IReadOnlyList<string> komponenten, IReadOnlyList<string> fertig, string haupt)
    {
        if (!_bis.TryGetValue(haupt, out var b) || b.Count == 0 || komponenten.Count == 0 && fertig.Count == 0) return 0.0;
        double s = 0;
        var k = Zaehle(komponenten);
        foreach (var x in fertig)
            if (b.IndexOf(x) is var i and >= 0) s += 1 - .12 * i;
        for (int i = 0; i < b.Count; i++)
        {
            if (!_aus.TryGetValue(b[i], out var a) || a.Count == 0) continue;
            var n = Zaehle(a);
            if (!n.All(p => k.GetValueOrDefault(p.Key) >= p.Value)) continue;
            foreach (var (y, z) in n) k[y] = k.GetValueOrDefault(y) - z;
            s += (1 - .12 * i) * .8;
        }
        foreach (var x in b.Take(4))
            foreach (var y in _aus.GetValueOrDefault(x) ?? [])
                if (k.GetValueOrDefault(y) > 0) s += .12;
        return Math.Min(s, 3.0) / 3;
    }

    private static IEnumerable<KeyValuePair<string, double>> Geordnet(IReadOnlyDictionary<string, double> d) => d.OrderBy(p => p.Key, StringComparer.Ordinal);

    public (double[][] Basis, double[][] Baum) KompassMerkmale(EngineLage st)
    {
        var p = st.Brett;
        var tr = st.Traits;
        var brett = Geordnet(p).ToList();
        double wert = 0;
        foreach (var (b, x) in brett) wert += Kostenwert.GetValueOrDefault(Kosten(b)) * x;
        var q = Besitz(st);
        int z = Zeit(st.Runde);
        var f = new double[_folge.Count][];
        for (int i = 0; i < _folge.Count; i++)
        {
            var c = _folge[i];
            string h = c.Haupt;
            int hk = Kosten(h) is var hh and > 0 ? hh : 3;
            string stil = c.Stil;
            int n = c.Gewichte.Count, soll = 0, ist = 0;
            foreach (var (t, v) in c.Traits)
            {
                soll += v;
                ist += Math.Min(v, tr.GetValueOrDefault(t));
            }
            double rein = wert != 0 ? Summe(brett.Where(x => c.Menge.Contains(x.Key)).Select(x => Kostenwert.GetValueOrDefault(Kosten(x.Key)) * x.Value)) / wert : 0;
            f[i] =
            [
                Passung(p, c), Passung(q, c), rein, p.GetValueOrDefault(h), Math.Min(st.Kopien.GetValueOrDefault(h), 3) / 3.0, Math.Min(st.Gesehen.GetValueOrDefault(h), 4) / 4.0,
                (double)c.Gewichte.Count(g => st.Kopien.GetValueOrDefault(g.Unit) > 0) / n, Stufen[c.Stufe], soll != 0 ? (double)ist / soll : 0.0, Itemwert(st.Komponenten, st.Fertig, h),
                stil == "reroll" && hk <= 2 ? 1 : 0, stil == "reroll" && hk <= 2 ? (z - 21) / 7.0 : 0.0, stil == "reroll" && hk >= 3 ? 1 : 0, stil == "fast9" ? 1 : 0,
                stil == "fast9" && st.Level >= 8 ? 1 : 0, stil == "reroll" ? (st.Serie ?? 0) / 5.0 : 0.0,
            ];
        }
        int[] spalten = [0, 1, 2, 8];
        var dritte = spalten.Select(j => f.Select(x => x[j]).OrderByDescending(v => v).ElementAt(2)).ToArray();
        double[] g5 = [z, st.Level, st.Hp, st.Serie ?? 0, p.Values.Count(x => x > .5)];
        var baum = new double[_folge.Count][];
        for (int i = 0; i < _folge.Count; i++)
        {
            var c = _folge[i];
            baum[i] =
            [
                .. f[i], f[i][0] - dritte[0], f[i][1] - dritte[1], f[i][2] - dritte[2], f[i][8] - dritte[3],
                Kosten(c.Haupt) is var k and > 0 ? k : 3, Stilzahl[c.Stil], .. g5,
            ];
        }
        return (f, baum);
    }

    private static double Baum(Wald m, double[] x)
    {
        double s = m.Basis;
        foreach (var t in m.Baeume)
        {
            var k = t[0];
            while (k.Merkmal >= 0) k = t[x[k.Merkmal] <= k.Wert + 1e-9 ? k.Links : k.Rechts];
            s += k.Wert;
        }
        return s;
    }

    private static double Sigma(double x) => x > -700 ? 1 / (1 + Math.Exp(-x)) : 0.0;

    private static double[] Norm(double[] v)
    {
        double m = Summe(v) / v.Length, q = Summe(v.Select(x => (x - m) * (x - m)));
        double s = Math.Sqrt(q / v.Length);
        return v.Select(x => s > 1e-9 ? (x - m) / s : 0.0).ToArray();
    }

    private static double[] Weich(double[] v, double t)
    {
        double m = v.Max();
        var e = v.Select(x => Math.Exp((x - m) * t)).ToArray();
        double s = Summe(e);
        return e.Select(x => x / s).ToArray();
    }

    public IReadOnlySet<string> Auswahl(params string?[] dazu)
    {
        var stark = _folge.Where(c => c.Stufe is "S" or "A").Select(c => c.Name).ToHashSet();
        stark.UnionWith(dazu.OfType<string>().Where(_comps.ContainsKey));
        return stark;
    }

    public List<EngineAnteil> Kompass(EngineLage st, IReadOnlyDictionary<string, double>? bonus = null, IReadOnlySet<string>? nur = null)
    {
        var (f, t) = KompassMerkmale(st);
        var a = Norm(f.Select(x => Summe(_gewichte.Select((w, i) => w * x[i]))).ToArray());
        var b = Norm(t.Select(x => Baum(_kompassBaum, x)).ToArray());
        var werte = _folge.Select((c, i) => a[i] + b[i] + (bonus?.GetValueOrDefault(c.Name) ?? 0.0)).ToArray();
        if (nur is not null)
            for (int i = 0; i < werte.Length; i++)
                if (!nur.Contains(_folge[i].Name)) werte[i] = double.NegativeInfinity;
        int beste = 0;
        for (int i = 1; i < werte.Length; i++)
            if (werte[i] > werte[beste] || werte[i] == werte[beste] && string.CompareOrdinal(_folge[i].Name, _folge[beste].Name) < 0) beste = i;
        var p = Weich(werte, _schaerfe[Schaerfestufe(st, _folge[beste])]);
        return _folge.Select((c, i) => new EngineAnteil(c.Name, p[i])).Where(x => nur?.Contains(x.Comp) ?? true).OrderByDescending(x => x.Wert).ThenBy(x => x.Comp, StringComparer.Ordinal).ToList();
    }

    private static int Schaerfestufe(EngineLage st, Comp c) => st.Runde.Stage >= 2
        ? (Math.Min(st.Runde.Stage, 4) - 2) * 2 + (st.Kopien.GetValueOrDefault(c.Haupt) > 0 || st.Brett.GetValueOrDefault(c.Haupt) >= .4 ? 1 : 0) : 0;

    internal static int XpRest(int lv, int xp) => lv is >= 2 and < 10 ? Math.Max(0, XpBedarf[lv] - xp) : 99;

    private static int XpGold(int rest) => (Math.Min(rest, 80) + 3) / 4 * 4;

    private List<(double Passung, Comp Comp)> Rangfolge(IReadOnlyDictionary<string, double> q) =>
        _folge.Select(c => (Passung: Passung(q, c), Comp: c)).OrderByDescending(x => x.Passung).ThenBy(x => x.Comp.Name, StringComparer.Ordinal).ToList();

    public double[] TempoMerkmale(EngineLage st)
    {
        int lv = st.Level, gold = st.Gold;
        int r = Math.Min(XpRest(lv, st.Xp ?? 0), 80), xg = XpGold(r);
        var w = Rangfolge(st.Brett).Take(3).ToList();
        var ko = st.Brett.Where(x => x.Value > .6).Select(x => Kosten(x.Key)).ToList();
        return
        [
            Zeit(st.Runde), st.Runde.Stage, st.Runde.Round, lv, r, xg, gold, gold - xg, st.Hp, st.Serie ?? 0, w[0].Passung, w[0].Passung - w[1].Passung,
            w.Count(x => x.Comp.Stil == "reroll") / 3.0, ko.Count(k => k == 1), ko.Count(k => k == 2), ko.Count(k => k == 3), ko.Count(k => k >= 4), ko.Count,
        ];
    }

    public List<double[]?> KaufMerkmale(EngineLage st)
    {
        var top = Rangfolge(Besitz(st)).Take(8).ToList();
        var e = Weich(top.Select(x => x.Passung).ToArray(), 8.0);
        var erste = top[0].Comp;
        var tr = st.Traits;
        int g = st.Gold;
        var aus = new List<double[]?>();
        foreach (var b in st.Shop)
        {
            if (string.IsNullOrEmpty(b))
            {
                aus.Add(null);
                continue;
            }
            int ko = Kosten(b);
            var ts = _von.GetValueOrDefault(b) ?? [];
            double inTop = Summe(e.Where((_, i) => top[i].Comp.Menge.Contains(b))), haupt = Summe(e.Where((_, i) => top[i].Comp.Haupt == b));
            aus.Add(
            [
                Zeit(st.Runde), st.Level, g, ko, Math.Min(st.Kopien.GetValueOrDefault(b), 4), st.Brett.GetValueOrDefault(b), st.Shop.Count(x => x == b), inTop, haupt,
                erste.Menge.Contains(b) ? 1 : 0, top[0].Passung, ts.Count(t => !st.Brett.ContainsKey(b) && tr.GetValueOrDefault(t) + 1 == _schwellen.GetValueOrDefault(t, 99)),
                ts.Count(t => tr.GetValueOrDefault(t) > 0), ts.Count, g - ko, erste.Stil == "reroll" && ko <= 3 ? 1 : 0, _beliebt.GetValueOrDefault(b),
                ts.Count(t => tr.GetValueOrDefault(t) >= _schwellen.GetValueOrDefault(t, 99)), Math.Min(st.Gesehen.GetValueOrDefault(b), 6),
                st.Level - st.Brett.Values.Count(x => x > .6), Math.Min(g, 50) / 10 - Math.Min(Math.Max(g - ko, 0), 50) / 10, g % 10,
            ]);
        }
        return aus;
    }

    public double BaumXp(double[] x) => Sigma(Baum(_xp, x));
    public double BaumLevel(double[] x) => Sigma(Baum(_level, x));
    public double BaumRoll(double[] x) => Sigma(Baum(_roll, x));
    public double BaumKauf(double[] x) => Sigma(Baum(_kauf, x));

    private double Slot(int level, int kosten, int weg, double andere)
    {
        int voll = Vorrat[kosten];
        double rest = Math.Max(0.0, voll - weg), ges = _anzahl[kosten.ToString(CultureInfo.InvariantCulture)] * voll * (1 - andere);
        return Chancen[level][kosten - 1] / 100.0 * Math.Min(1.0, rest / Math.Max(Math.Max(ges, rest), 1.0));
    }

    private static int Ueber(int n, int k)
    {
        int c = 1;
        for (int i = 1; i <= k; i++) c = c * (n - k + i) / i;
        return c;
    }

    public double Treffer(int level, int kosten, int habe, int will, int gold, int weg = 0, double andere = .25)
    {
        int n = will - habe;
        if (n <= 0) return 1.0;
        var zustand = new List<((int K, int G) S, double P)> { ((0, gold), 1.0) };
        double fertig = 0;
        var neu = new List<((int K, int G) S, double P)>();
        var stelle = new Dictionary<(int, int), int>();
        while (zustand.Count > 0)
        {
            neu.Clear();
            stelle.Clear();
            foreach (var ((k, g), p) in zustand)
            {
                if (g < 2) continue;
                double q = Slot(level, kosten, habe + weg + k, andere);
                int g2 = g - 2;
                for (int x = 0; x < 6; x++)
                {
                    double w = Ueber(5, x) * Math.Pow(q, x) * Math.Pow(1 - q, 5 - x);
                    if (w < 1e-9) continue;
                    int kx = Math.Min(Math.Min(x, n - k), g2 / kosten);
                    if (k + kx >= n)
                    {
                        fertig += p * w;
                        continue;
                    }
                    var s = (k + kx, g2 - kx * kosten);
                    if (stelle.TryGetValue(s, out int i)) neu[i] = (s, neu[i].P + p * w);
                    else
                    {
                        stelle[s] = neu.Count;
                        neu.Add((s, p * w));
                    }
                }
            }
            (zustand, neu) = (neu, zustand);
        }
        return fertig;
    }

    public static bool Notfall(int stage, int hp) => stage >= 4 && hp <= 20;

    public static int Untergrenze(int lv, int hp, int rest)
    {
        if (lv >= 9 || hp <= 20 || rest < 8) return 0;
        if (lv == 8 || hp <= 35 || rest < 45) return 5;
        return rest < 60 ? 20 : 30;
    }

    private Zeile? LageTabelle(Runde r)
    {
        if (_tabelle.TryGetValue($"{r.Stage}-{r.Round}", out var t)) return t;
        Zeile? beste = null;
        int bisher = int.MinValue;
        foreach (var (k, v) in _tabelle)
        {
            var teile = k.Split('-');
            int z = Zeit(int.Parse(teile[0], CultureInfo.InvariantCulture), int.Parse(teile[1], CultureInfo.InvariantCulture));
            if (z <= Zeit(r) && z > bisher) (beste, bisher) = (v, z);
        }
        return beste;
    }

    private EngineFaelle Aehnlich(EngineLage st)
    {
        int xg = XpGold(XpRest(st.Level, st.Xp ?? 0)), z = Zeit(st.Runde), n = 0, x = 0, r = 0, sp = 0;
        foreach (var f in _faelle)
            if (f[1] == st.Level && Math.Abs(f[0] - z) <= 2 && Math.Abs(f[2] - st.Gold) <= 12 && Math.Abs(f[3] - st.Hp) <= 22 && Math.Abs(f[4] - xg) <= 8)
            {
                n++;
                x += f[5];
                r += f[6];
                if (f[5] == 0 && f[6] == 0) sp++;
            }
        return new EngineFaelle(n, x, r, sp);
    }

    public static int Chance(int level, int kosten) => level is >= 2 and <= 10 && kosten is >= 1 and <= 5 ? Chancen[level][kosten - 1] : 0;

    internal static int Stueck(EngineLage st, string b) =>
        st.Stueck is { } s && s.TryGetValue(b, out int n) ? n : Math.Max(st.Kopien.GetValueOrDefault(b), st.Brett.GetValueOrDefault(b) > .6 ? 1 : 0);

    private int Ziel(Comp c, string b) => c.Stil == "reroll" && b == c.Haupt && Kosten(b) <= 3 ? 9 : 3;

    public (int Ueblich, int Spaetestens)? Fahrplan(string comp, int level) =>
        _comps.TryGetValue(comp, out var c) && _fahrplan.TryGetValue($"{c.Stil}{(c.Stil == "reroll" ? Kosten(c.Haupt).ToString(CultureInfo.InvariantCulture) : "")}/{level}", out var z) ? (z[0], z[1]) : null;

    public EngineUrteil Urteil(EngineLage st, string? comp = null, IReadOnlyDictionary<string, double>? bonus = null, bool fest = false, IReadOnlySet<string>? nur = null)
    {
        var ko = Kompass(st, bonus, nur);
        var p = ko.ToDictionary(x => x.Comp, x => x.Wert);
        string top = ko[0].Comp, aktuell = comp is not null && p.ContainsKey(comp) ? comp : top;
        bool halten = fest || aktuell == top || p[top] < p[aktuell] + _wechsel;
        string plan = halten ? aktuell : top;
        var x = _comps[plan];
        string h = x.Haupt;
        int hk = Kosten(h);
        var t = TempoMerkmale(st);
        int lv = st.Level, gold = st.Gold, hp = st.Hp, serie = st.Serie ?? 0;
        int r = XpRest(lv, st.Xp ?? 0), xg = XpGold(r), stage = st.Runde.Stage;
        double px = lv < 10 && gold >= 4 ? BaumXp(t) : 0.0, pl = lv < 10 && gold >= xg ? BaumLevel(t) : 0.0, pr = gold >= 2 ? BaumRoll(t) : 0.0;
        bool spaet = stage >= 5 && hp <= 20;
        int teil = lv < 10 ? Math.Min(Math.Max(0, (gold - 50) / 4), (r + 3) / 4) : 0;
        bool faellig = Fahrplan(plan, lv + 1) is { } f && Zeit(st.Runde) >= f.Spaetestens && gold - xg >= 20 && pl >= .2;
        bool leveln = lv < 10 && gold >= xg && (pl >= _levelschwelle || spaet || faellig), rollen = pr >= _rollschwelle;
        string zug = lv == 10 && stage >= 5 ? gold >= 2 ? "ROLLEN" : "SPAREN"
            : leveln && rollen && gold - xg >= 10 ? "LEVEL_ROLLEN"
            : rollen && !(leveln && pr < pl * .8) ? "ROLLEN" : leveln ? "LEVEL" : px >= .5 && teil >= 1 ? "XP_TEIL" : "SPAREN";
        bool notfall = Notfall(stage, hp);
        if (notfall && gold >= 2) zug = lv < 10 && gold - xg >= (leveln ? 2 : 10) ? "LEVEL_ROLLEN" : zug is "SPAREN" or "XP_TEIL" ? "ROLLEN" : zug;
        bool langsam = !notfall && zug is ("SPAREN" or "XP_TEIL") && x.Stil == "reroll" && _langsamroll.TryGetValue(hk, out int ab) && lv == hk + 4 && stage >= ab && stage <= 4 && gold >= 54 && Stueck(st, h) < 9 && p[plan] >= .25;
        if (langsam) zug = "ROLLEN";
        string? pyke = x.Gewichte.Select(g => g.Unit).FirstOrDefault(_goldziel.ContainsKey);
        int pz = pyke is null ? 0 : _goldziel[pyke];
        bool pyke85 = pyke is not null && lv == _frei.GetValueOrDefault(pyke) && stage >= 3 && hp > 20 && st.Kopien.GetValueOrDefault(pyke) + st.Gesehen.GetValueOrDefault(pyke) == 0
            && st.Brett.GetValueOrDefault(pyke) < .4 && gold <= pz + 7 && gold >= pz - 15;
        if (pyke85 && gold >= pz - 4) zug = "SPAREN";
        int hab = Stueck(st, h), will = Ziel(x, h);
        bool lr = zug == "LEVEL_ROLLEN";
        int boden = langsam ? 50 : Untergrenze(lr ? lv + 1 : lv, hp, lr ? gold - xg : gold);
        if (hab >= will) will = hk <= 3 ? 9 : hab;
        int stern = will == 9 ? 3 : 2;
        int aus = Math.Max(0, gold - boden);
        double? tf = lv is >= 2 and <= 10 && hk is >= 1 and <= 5 && will > hab ? Treffer(lv, hk, hab, will, aus) : null;
        double? tn = tf is not null && lv < 10 && xg <= gold ? Treffer(lv + 1, hk, hab, will, Math.Max(0, aus - xg)) : null;
        var tab = LageTabelle(st.Runde);
        var mk = new List<EngineMarker>();
        void M(string id, double s, string richtung, params (string, object)[] werte) =>
            mk.Add(new EngineMarker(id, Runden(s, 2), richtung, werte.ToDictionary(w => w.Item1, w => w.Item2)));

        if (gold < 50 && gold % 10 >= 7 && lv < 10) M("zins_nah", .5 + .1 * (gold % 10 - 7), "SPAREN", ("fehlt", 10 - gold % 10));
        if (gold >= 50 && lv < 10) M("zins_voll", .6, "AUSGEBEN", ("gold", gold));
        if (lv < 10 && r <= 4 && gold >= 4) M("level_nah", .8, "LEVEL", ("xp", r));
        if (lv < 10 && xg > gold) M("level_teuer", .7, "SPAREN", ("gold", xg));
        if (tab is not null)
        {
            if (lv < tab.Level) M("level_hinten", .55 + .2 * Math.Min(2, tab.Level - lv), "LEVEL", ("profi", tab.Level), ("level", lv));
            if (lv > tab.Level) M("level_vorn", .45, "SPAREN", ("profi", tab.Level), ("level", lv));
            if (hp <= tab.Hp[0]) M("hp_tief", hp <= 30 ? .85 : .65, "ROLLEN", ("hp", hp), ("profi", tab.Hp[1]));
            if (hp >= tab.Hp[2]) M("hp_hoch", .5, "SPAREN", ("hp", hp));
            if (gold <= tab.Gold[0] - 8) M("gold_hinten", .45, "SPAREN", ("gold", gold), ("profi", tab.Gold[1]));
            if (gold >= tab.Gold[2] + 10) M("gold_vorn", .55, "AUSGEBEN", ("gold", gold), ("profi", tab.Gold[1]));
        }
        if (serie >= 3) M("siegesserie", .5 + .05 * Math.Min(serie, 6), "LEVEL", ("zahl", serie));
        if (serie <= -3) M("niederlagenserie", .5 + .05 * Math.Min(-serie, 6), "SPAREN", ("zahl", -serie));
        if (spaet || notfall) M("letzte_chance", .9, zug == "LEVEL" ? "LEVEL" : "ROLLEN", ("hp", hp));
        int? fig = st.Figuren;
        double summe = Summe(Geordnet(st.Brett).Select(x => x.Value));
        bool sicher = st.Brett.Count > 0 && Math.Abs(summe - (fig is int ff && ff != 0 ? ff : lv)) <= 1.5;
        if (fig is int fz && fz != 0 && fz < lv) M("platz_frei", .75, "KAUFEN", ("frei", lv - fz));
        if (pyke85) M("gold_ziel", .9, "SPAREN", ("unit", pyke!), ("ziel", pz), ("fehlt", Math.Max(0, pz - gold)));
        if (zug == "XP_TEIL") M("xp_ueberschuss", .7, "LEVEL", ("zahl", teil), ("gold", gold - 4 * teil));
        if (st.Brett.GetValueOrDefault(h) > .6) M("carry_da", .6, "BLEIBEN", ("unit", h));
        else if (sicher && stage >= 4 && hk != 0)
            M("carry_fehlt", .7, hk is >= 1 and <= 5 && lv is >= 2 and <= 10 && Chancen[lv][hk - 1] >= 10 ? "ROLLEN" : "LEVEL", ("unit", h));
        if (tf is not null && Chancen[lv][hk - 1] == 0) M("odds_null", .8, "LEVEL", ("unit", h), ("level", lv));
        if (tf is double a && a >= .5 && aus >= 10) M("treffer_hoch", .5 + .4 * a, "ROLLEN", ("unit", h), ("chance", (int)Math.Round(a * 100)), ("gold", aus), ("stern", stern));
        if (tf is double b2 && b2 < .25 && aus >= 20) M("treffer_tief", .6, "SPAREN", ("unit", h), ("chance", (int)Math.Round(b2 * 100)), ("gold", aus), ("stern", stern));
        if (tn is double n2 && n2 > tf + .05) M("level_vor_roll", .7, "LEVEL", ("unit", h), ("jetzt", (int)Math.Round(tf!.Value * 100)), ("danach", (int)Math.Round(n2 * 100)), ("stern", stern));
        if (p[top] >= .45 && stage >= 3 && top == plan) M("richtung_klar", .5 + .4 * p[top], halten ? "BLEIBEN" : "WECHSELN", ("comp", top));
        if (p[top] < .2) M("richtung_offen", .6, "OFFEN", ("comp", ko.Take(3).Select(c => c.Comp).ToList()));
        if (!halten) M("richtung_dreht", .9, "WECHSELN", ("von", aktuell), ("nach", top));
        var iw = ko.Take(5).ToDictionary(c => c.Comp, c => Itemwert(st.Komponenten, st.Fertig, _comps[c.Comp].Haupt));
        if (iw.GetValueOrDefault(plan) >= .6) M("items_passen", .5 + .3 * iw[plan], "BLEIBEN", ("unit", h));
        if (st.Fertig.Count > 0 && iw.TryGetValue(plan, out double ip) && ip < .2 && iw.Values.Max() >= .55)
            M("items_falsch", .6, "WECHSELN", ("comp", iw.OrderByDescending(c => c.Value).ThenByDescending(c => c.Key, StringComparer.Ordinal).First().Key));
        var akt = st.Traits.Where(e => e.Value >= _schwellen.GetValueOrDefault(e.Key, 99) && x.Traits.Any(c => c.Trait == e.Key)).Select(e => e.Key).Order(StringComparer.Ordinal).ToList();
        if (akt.Count >= 2) M("traits_aktiv", .45 + .05 * akt.Count, "BLEIBEN", ("traits", akt.Take(3).ToList()));
        if (x.Stil == "reroll")
        {
            int rl = hk switch { 1 => 5, 2 => 6, 3 => 7, _ => 8 };
            if (lv == rl && stage is 3 or 4 && hab < 9) M("reroll_fenster", .75, "ROLLEN", ("unit", h), ("level", rl));
            if (lv < rl) M("reroll_level", .6, "LEVEL", ("level", rl));
        }

        var merkmale = KaufMerkmale(st);
        var karten = new List<EngineKarte>();
        for (int i = 0; i < merkmale.Count; i++)
        {
            if (merkmale[i] is not { } v) continue;
            string b = st.Shop[i]!;
            double s = BaumKauf(v);
            int n = Stueck(st, b);
            bool spaeter = Kosten(b) == gold + 1;
            if (Kosten(b) > gold + 1) s = 0.0;
            karten.Add(new EngineKarte(i, b, Runden(s, 3), spaeter, n % 3 == 2 ? "upgrade" : b == h ? "carry" : x.Menge.Contains(b) ? "plan" : v[11] > 0 ? "trait" : "stark"));
            if (n % 3 == 2 && n < 9 && x.Menge.Contains(b)) M("shop_upgrade", .8, "KAUFEN", ("unit", b));
        }

        return new EngineUrteil(zug, Runden(px, 3), Runden(pl, 3), zug == "XP_TEIL" ? teil : 0, Runden(pr, 3), plan, !halten,
            ko.Take(5).Select(c => new EngineAnteil(c.Comp, Runden(c.Wert, 3))).ToList(), boden, xg,
            tf is double u ? Runden(u, 3) : null, tn is double w2 ? Runden(w2, 3) : null, new EngineZiel(h, hab, will),
            karten.OrderByDescending(k => k.Wert).ThenBy(k => k.Platz).ToList(), Aehnlich(st),
            mk.OrderByDescending(m => m.Staerke).ThenBy(m => m.Id, StringComparer.Ordinal).ToList());
    }
}
