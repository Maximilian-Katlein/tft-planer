using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record BrettGewicht(
    [property: JsonPropertyName("lobby")] double Lobby,
    [property: JsonPropertyName("anzahl")] double Anzahl,
    [property: JsonPropertyName("sterne")] double Sterne);

public sealed record PrognoseDatei(
    [property: JsonPropertyName("gewichte")] double[][] Gewichte,
    [property: JsonPropertyName("schaden")] double[][] Schaden,
    [property: JsonPropertyName("frisch")] double[] Frisch,
    [property: JsonPropertyName("brett")] BrettGewicht Brett,
    [property: JsonPropertyName("ziffern")] double[][] Ziffern);

public sealed record PrognoseSimulation(IReadOnlyList<double[]> Plaetze, double[] Sieg, double[] Niederlage, double[] Tod);

public static class PrognoseRunden
{
    public static int? Index(Runde r) =>
        r.Stage == 1 ? r.Round is >= 1 and <= 4 ? r.Round - 1 : null
        : r.Stage is >= 2 and <= 9 && r.Round is >= 1 and <= 7 ? 4 + (r.Stage - 2) * 7 + r.Round - 1 : null;

    public static Runde Von(int index) => index < 4 ? new Runde(1, index + 1) : new Runde(2 + (index - 4) / 7, (index - 4) % 7 + 1);

    public static bool Kampf(int index) => StellungRegeln.Kampfrunde(Von(index));
}

public sealed class PrognoseModell
{
    public const int Spieler = 8, Werte = 12, Laeufe = 20000;
    public const double Unten = .03, Oben = .97;

    private static readonly double[] Halbwert = [.5, .75, .92], Grundschaden = [0, 0, 5, 10, 11.5, 14, 16, 17, 18];
    private static readonly int[] Kampfnummern = [1, 2, 3, 5, 6];

    private readonly double[][] _gewichte;
    private readonly double[][] _schaden;
    private readonly double[] _frisch;

    public BrettGewicht Brett { get; }
    public ZahlenLeser Zahlen { get; }

    private PrognoseModell(PrognoseDatei d)
    {
        (_gewichte, _schaden, _frisch, Brett) = (d.Gewichte, d.Schaden, d.Frisch, d.Brett);
        Zahlen = new ZahlenLeser(d.Ziffern);
    }

    public static PrognoseModell? Lade(string pfad)
    {
        try
        {
            var d = JsonSerializer.Deserialize<PrognoseDatei>(File.ReadAllText(pfad));
            return d is { Gewichte.Length: 5, Schaden.Length: 7, Frisch.Length: 5, Brett: not null, Ziffern.Length: 10 }
                && d.Gewichte.All(g => g is { Length: 8 }) && d.Schaden.All(s => s is { Length: 21 }) && d.Ziffern.All(z => z is { Length: ZahlenLeser.Punkte })
                ? new PrognoseModell(d) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    public static double?[] Reihe(IReadOnlyDictionary<int, int> hp, int n)
    {
        var h = new SortedDictionary<int, int>();
        foreach (var (j, v) in hp)
            if (j >= 0 && j <= n) h[j] = v;
        foreach (var j in h.Keys.ToList())
            if (h[j] == 10 && h.Where(p => p.Key >= j).Max(p => p.Value) > 10) h[j] = 100;
        for (int durchgang = 0; durchgang < 3; durchgang++)
        {
            var w = h.Keys.ToList();
            var weg = new List<int>();
            for (int i = 0; i + 2 < w.Count; i++)
            {
                int a = h[w[i]], b = h[w[i + 1]], c = h[w[i + 2]];
                if (b < c - 3 && a >= c - 3 || b > a + 3) weg.Add(w[i + 1]);
            }
            if (weg.Count == 0) break;
            foreach (var j in weg) h.Remove(j);
        }
        var aus = new double?[n + 1];
        foreach (var (j, v) in h) aus[j] = v;
        var k = h.Keys.ToList();
        for (int i = 0; i + 1 < k.Count; i++)
        {
            int a = k[i], b = k[i + 1];
            var kampf = Enumerable.Range(a, b - a).Where(PrognoseRunden.Kampf).ToList();
            if (h[a] == h[b])
                for (int j = a; j < b; j++) aus[j] = h[a];
            else if (kampf.Count == 1)
            {
                for (int j = a; j <= kampf[0]; j++) aus[j] = h[a];
                for (int j = kampf[0] + 1; j < b; j++) aus[j] = h[b];
            }
            else if (kampf.Count == 0)
                for (int j = a + 1; j < b; j++) aus[j] = h[a];
        }
        return aus;
    }

    public static double[] Zustand(IReadOnlyDictionary<int, int> hp, IReadOnlyDictionary<int, int> level, int n) => Zustand(hp, level, n, out _);

    public static double[] Zustand(IReadOnlyDictionary<int, int> hp, IReadOnlyDictionary<int, int> level, int n, out int kaempfe)
    {
        var o = Reihe(hp, n);
        var e = new double[3];
        var w = new double[3];
        double serie = 0, dm = 0, wd = 0, leben = 100;
        kaempfe = 0;
        for (int j = 0; j <= n; j++)
        {
            if (o[j] is double jetzt) leben = jetzt;
            if (j == n || !PrognoseRunden.Kampf(j) || o[j] is not double vor || o[j + 1] is not double nach || vor <= 0 || nach > vor) continue;
            kaempfe++;
            bool verloren = nach < vor;
            double s = verloren ? -1 : 1;
            for (int q = 0; q < 3; q++)
            {
                e[q] = e[q] * Halbwert[q] + s;
                w[q] = w[q] * Halbwert[q] + 1;
            }
            serie = verloren ? serie <= 0 ? serie - 1 : -1 : serie >= 0 ? serie + 1 : 1;
            dm *= .7;
            wd *= .7;
            if (verloren && vor >= 23 && nach > 0)
            {
                dm += (vor - nach - Grundschaden[Math.Min(PrognoseRunden.Von(j).Stage, 8)]) / 3;
                wd += 1;
            }
        }
        var l = level.Where(p => p.Key <= n).OrderBy(p => p.Key).Select(p => p.Value).ToList();
        double stufe = 3;
        if (l.Count > 0)
        {
            var letzte = l.TakeLast(3).Order().ToList();
            stufe = l.Count < 2 || l[^1] - l[^2] is >= 0 and <= 1 ? l[^1] : letzte[letzte.Count / 2];
        }
        return [leben > 0 ? 1 : 0, leben, e[0], e[1], e[2], w[0], w[1], w[2], serie, dm, wd, stufe];
    }

    private static int Gewichtsreihe(int stage) => Math.Clamp(stage, 2, 6) - 2;

    public double Staerke(IReadOnlyList<double> a, int stage)
    {
        var w = _gewichte[Gewichtsreihe(stage)];
        return a[2] / (a[5] + 1) * w[0] + a[3] / (a[6] + 1) * w[1] + a[4] / (a[7] + 1) * w[2] + Math.Clamp(a[8], -5, 5) / 5 * w[3]
            + a[9] / (a[10] + .5) * w[4] + a[1] / 100 * w[5] + Math.Log(Math.Max(a[1], 1) / 50) * w[6] + a[11] * w[7];
    }

    public static double Chance(double ich, double gegner) => Math.Clamp(1 / (1 + Math.Exp(gegner - ich)), Unten, Oben);

    public double Brettchance(double ich, double gegner, IReadOnlyList<LeserFigur> meine, IReadOnlyList<LeserFigur> seine)
    {
        if (meine.Count == 0 || seine.Count == 0) return Chance(ich, gegner);
        double logit = Brett.Lobby * (ich - gegner) + Brett.Anzahl * (meine.Count - seine.Count) + Brett.Sterne * (meine.Average(f => f.Sterne) - seine.Average(f => f.Sterne));
        return Math.Clamp(1 / (1 + Math.Exp(-logit)), Unten, Oben);
    }

    public int Verlust(int stage) => (int)Math.Round(_schaden[Math.Clamp(stage, 2, 8) - 2].Skip(1).Take(19).Average(), MidpointRounding.AwayFromZero);

    private struct Figur
    {
        public double Hp, E0, E1, E2, W0, W1, W2, Serie, Dm, Wd, Level;
        public bool Lebt;
    }

    private static ulong Zieh(ref ulong s)
    {
        unchecked
        {
            ulong z = s += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    private static double Anteil(ref ulong s) => (Zieh(ref s) >> 11) * (1.0 / 9007199254740992.0);

    private static double Wert(in Figur p, double[] w)
    {
        double hp = p.Hp > 1 ? p.Hp : 1, s = p.Serie > 5 ? 5 : p.Serie < -5 ? -5 : p.Serie;
        return w[0] * p.E0 / (p.W0 + 1) + w[1] * p.E1 / (p.W1 + 1) + w[2] * p.E2 / (p.W2 + 1) + w[3] * s / 5 + w[4] * p.Dm / (p.Wd + .5)
            + w[5] * p.Hp / 100 + w[6] * Math.Log(hp / 50) + w[7] * p.Level;
    }

    private static void Danach(ref Figur p, bool sieg, double d, int stage)
    {
        double s = sieg ? 1 : -1;
        p.E0 = p.E0 * Halbwert[0] + s;
        p.E1 = p.E1 * Halbwert[1] + s;
        p.E2 = p.E2 * Halbwert[2] + s;
        p.W0 = p.W0 * Halbwert[0] + 1;
        p.W1 = p.W1 * Halbwert[1] + 1;
        p.W2 = p.W2 * Halbwert[2] + 1;
        p.Serie = sieg ? p.Serie >= 0 ? p.Serie + 1 : 1 : p.Serie <= 0 ? p.Serie - 1 : -1;
        if (!sieg)
        {
            p.Dm = p.Dm * .7 + (d - Grundschaden[Math.Min(stage, 8)]) / 3;
            p.Wd = p.Wd * .7 + 1;
            p.Hp -= d;
        }
        else
        {
            p.Dm *= .7;
            p.Wd *= .7;
        }
    }

    public static (double? Sieg, double? Niederlage) Weiche(double top4, PrognoseSimulation ruhig, int mindest)
    {
        static double Logit(double v)
        {
            double p = Math.Clamp(v, .004, .996);
            return Math.Log(p / (1 - p));
        }
        if (Math.Min(ruhig.Sieg[Spieler], ruhig.Niederlage[Spieler]) < mindest) return (null, null);
        double d = Logit(top4) - Logit(ruhig.Plaetze[0].Take(4).Sum());
        double Angebunden(double[] zaehler) => 1 / (1 + Math.Exp(-(Logit(zaehler.Take(4).Sum() / zaehler[Spieler]) + d)));
        return (Angebunden(ruhig.Sieg), Angebunden(ruhig.Niederlage));
    }

    public PrognoseSimulation Spiele(IReadOnlyList<double[]> zustaende, int stage, int runde, ulong samen, int moeglich, int anzahl = Laeufe, int faeden = 1, CancellationToken ct = default, bool ohneTagesform = false)
    {
        var anfang = new Figur[Spieler];
        for (int i = 0; i < Spieler; i++)
        {
            var x = zustaende[i];
            anfang[i] = new Figur { Lebt = x[0] > 0, Hp = x[1], E0 = x[2], E1 = x[3], E2 = x[4], W0 = x[5], W1 = x[6], W2 = x[7], Serie = x[8], Dm = x[9], Wd = x[10], Level = x[11] };
        }
        var aus = new int[Spieler * Spieler];
        var auf = new int[2 * (Spieler + 1)];
        var tod = new int[Spieler];
        double frisch = ohneTagesform ? 0 : _frisch[Gewichtsreihe(stage)];
        int teile = Math.Max(1, faeden);
        if (teile == 1)
            Block(0, anzahl, anfang, stage, runde, samen, frisch, moeglich, aus, auf, tod, ct);
        else
        {
            var schloss = new object();
            Parallel.For(0, teile, new ParallelOptions { MaxDegreeOfParallelism = teile, CancellationToken = ct }, t =>
            {
                var a = new int[aus.Length];
                var b = new int[auf.Length];
                var c = new int[tod.Length];
                Block(anzahl * t / teile, anzahl * (t + 1) / teile, anfang, stage, runde, samen, frisch, moeglich, a, b, c, ct);
                lock (schloss)
                {
                    for (int i = 0; i < a.Length; i++) aus[i] += a[i];
                    for (int i = 0; i < b.Length; i++) auf[i] += b[i];
                    for (int i = 0; i < c.Length; i++) tod[i] += c[i];
                }
            });
        }
        var plaetze = Enumerable.Range(0, Spieler).Select(i => Enumerable.Range(0, Spieler).Select(p => aus[i * Spieler + p] / (double)anzahl).ToArray()).ToList();
        return new PrognoseSimulation(plaetze,
            auf.Skip(Spieler + 1).Select(z => (double)z).ToArray(),
            auf.Take(Spieler + 1).Select(z => (double)z).ToArray(),
            tod.Select(z => z / (double)anzahl).ToArray());
    }

    private void Block(int von, int bis, Figur[] anfang, int stage, int runde, ulong samen, double frisch, int moeglich, int[] aus, int[] auf, int[] tod, CancellationToken ct)
    {
        Span<Figur> b = stackalloc Figur[Spieler];
        Span<int> o = stackalloc int[Spieler];
        Span<int> wahl = stackalloc int[Spieler];
        Span<int> platz = stackalloc int[Spieler];
        Span<int> raus = stackalloc int[Spieler];
        Span<double> tagesform = stackalloc double[Spieler];
        Span<double> z = stackalloc double[Spieler];
        Span<double> schaden = stackalloc double[Spieler];
        Span<bool> gewinnt = stackalloc bool[Spieler];
        for (int it = von; it < bis; it++)
        {
            if ((it & 511) == 0) ct.ThrowIfCancellationRequested();
            ulong s = unchecked(samen + 0x1000003UL * (ulong)it);
            Zieh(ref s);
            anfang.CopyTo(b);
            int st = stage, r = 0;
            while (r < 5 && Kampfnummern[r] < runde) r++;
            if (r == 5)
            {
                st++;
                r = 0;
            }
            int lebende = 0;
            for (int i = 0; i < Spieler; i++)
                if (b[i].Lebt) lebende++;
            bool erst = true;
            int ersterSieg = 0;
            platz.Clear();
            for (int i = 0; i < Spieler; i++)
            {
                double g = 0;
                for (int k = 0; k < 12; k++) g += Anteil(ref s);
                tagesform[i] = (g - 6) * frisch;
            }
            for (int kk = 0; kk < 60 && lebende > 1; kk++)
            {
                int m = 0;
                for (int i = 0; i < Spieler; i++)
                    if (b[i].Lebt) o[m++] = i;
                for (int i = m - 1; i > 0; i--)
                {
                    int j = (int)(Anteil(ref s) * (i + 1));
                    (o[i], o[j]) = (o[j], o[i]);
                }
                if (erst && b[0].Lebt && moeglich != 0)
                {
                    int kn = 0;
                    for (int i = 1; i < Spieler; i++)
                        if (((moeglich >> i) & 1) != 0 && b[i].Lebt) wahl[kn++] = i;
                    if (kn > 0)
                    {
                        int gegner = wahl[(int)(Anteil(ref s) * kn)], ich = 0, seine = 0;
                        for (int i = 0; i < m; i++)
                            if (o[i] == 0) ich = i;
                        int neben = ich ^ 1;
                        if (neben >= m)
                        {
                            (o[0], o[ich]) = (o[ich], o[0]);
                            ich = 0;
                            neben = 1;
                        }
                        for (int i = 0; i < m; i++)
                            if (o[i] == gegner) seine = i;
                        (o[neben], o[seine]) = (o[seine], o[neben]);
                    }
                }
                int reihe = st < 2 ? 0 : st > 6 ? 4 : st - 2;
                var w = _gewichte[reihe];
                var dq = _schaden[Math.Clamp(st, 2, 8) - 2];
                for (int i = 0; i < m; i++) z[o[i]] = Wert(b[o[i]], w) + tagesform[o[i]];
                schaden.Clear();
                for (int i = 0; i < m; i += 2)
                {
                    int x = o[i], y;
                    bool geist = false;
                    if (i + 1 < m) y = o[i + 1];
                    else
                    {
                        y = o[(int)(Anteil(ref s) * (m - 1))];
                        geist = true;
                    }
                    bool xSieg = Anteil(ref s) < 1 / (1 + Math.Exp(z[y] - z[x]));
                    double f = Anteil(ref s) * 20;
                    int f0 = (int)f;
                    double dd = Math.Floor(dq[f0] + (dq[f0 + 1] - dq[f0]) * (f - f0) + .5);
                    gewinnt[x] = xSieg;
                    if (!xSieg) schaden[x] = dd;
                    if (!geist)
                    {
                        gewinnt[y] = !xSieg;
                        if (xSieg) schaden[y] = dd;
                    }
                }
                if (erst && b[0].Lebt) ersterSieg = gewinnt[0] ? 1 : 0;
                int t = 0;
                for (int i = 0; i < m; i++)
                {
                    int p = o[i];
                    Danach(ref b[p], gewinnt[p], schaden[p], st);
                    if (b[p].Hp <= 0)
                    {
                        raus[t++] = p;
                        if (erst) tod[p]++;
                    }
                }
                for (int i = 0; i < t; i++)
                    for (int j = i + 1; j < t; j++)
                        if (b[raus[j]].Hp < b[raus[i]].Hp) (raus[i], raus[j]) = (raus[j], raus[i]);
                for (int i = 0; i < t; i++)
                {
                    b[raus[i]].Lebt = false;
                    platz[raus[i]] = lebende--;
                }
                erst = false;
                if (++r == 5)
                {
                    r = 0;
                    st++;
                }
            }
            if (lebende > 0)
            {
                int rest = lebende;
                for (int q = 0; q < rest; q++)
                {
                    int beste = -1;
                    for (int i = 0; i < Spieler; i++)
                        if (b[i].Lebt && (beste < 0 || b[i].Hp > b[beste].Hp)) beste = i;
                    b[beste].Lebt = false;
                    platz[beste] = q + 1;
                }
            }
            for (int i = 0; i < Spieler; i++)
                if (platz[i] != 0) aus[i * Spieler + platz[i] - 1]++;
            if (platz[0] != 0)
            {
                auf[ersterSieg * (Spieler + 1) + platz[0] - 1]++;
                auf[ersterSieg * (Spieler + 1) + Spieler]++;
            }
        }
    }
}
