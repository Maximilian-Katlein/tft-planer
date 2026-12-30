namespace TFTPlaner;

public sealed record TraitStand(string Name, bool Aktiv, int? Zahl);

public sealed record TraitLesung(IReadOnlyList<TraitStand> Traits, bool Mehr, bool Vollstaendig);

public sealed record BrettLoesung(IReadOnlyList<string> Units, double Anteil, int Loesungen, IReadOnlyDictionary<string, double> Je, bool Ganz, double Punkte, string? Emblem = null);

public static class BrettLoeser
{
    private const int Schritte = 60000, Hoechstens = 4000, MitEmblem = 800;

    public static Dictionary<string, int> Embleme(IEnumerable<IEnumerable<string>> brett, IReadOnlyDictionary<string, string> tabelle)
    {
        var n = new Dictionary<string, int>();
        foreach (var item in brett.SelectMany(i => i))
            if (tabelle.TryGetValue(item, out var t)) n[t] = n.GetValueOrDefault(t) + 1;
        return n;
    }

    public static List<TraitStand> Ohne(IReadOnlyDictionary<string, int>? embleme, IEnumerable<TraitStand> traits)
    {
        var aus = new List<TraitStand>();
        foreach (var t in traits)
        {
            if (embleme is null || !embleme.TryGetValue(t.Name, out int n) || t.Zahl is not int z || z <= 0) aus.Add(t);
            else if (z > n) aus.Add(t with { Zahl = z - n });
        }
        return aus;
    }

    public static BrettLoesung? Loese(IEnumerable<TraitStand> traits, int level, bool mehr, IReadOnlyDictionary<string, double> vor, TraitBuch buch, IReadOnlyDictionary<string, int> kosten, int? figuren = null)
    {
        var bekannt = traits.Where(t => buch.BrettSchwellen.ContainsKey(t.Name)).OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
        if (bekannt.Count == 0 || level <= 0) return null;
        if (Suche(bekannt, level, mehr, vor, buch, kosten, figuren, Hoechstens) is { } genau) return genau;
        BrettLoesung? beste = null;
        for (int i = 0; i < bekannt.Count; i++)
        {
            if (bekannt[i].Zahl is not int z || z < 2 || buch.Eindeutig.ContainsKey(bekannt[i].Name) || buch.Sterne.Contains(bekannt[i].Name)) continue;
            var weniger = bekannt.ToList();
            weniger[i] = bekannt[i] with { Zahl = z - 1 };
            if (Suche(weniger, level, mehr, vor, buch, kosten, figuren, MitEmblem) is { } l && l.Punkte > (beste?.Punkte ?? double.NegativeInfinity) + 1e-9)
                beste = l with { Emblem = bekannt[i].Name };
        }
        return beste;
    }

    private static BrettLoesung? Suche(List<TraitStand> traits, int level, bool mehr, IReadOnlyDictionary<string, double> vor, TraitBuch buch, IReadOnlyDictionary<string, int> kosten, int? figuren, int grenze)
    {
        var namen = buch.BrettSchwellen.Keys.Order(StringComparer.Ordinal).ToList();
        var nr = namen.Select((n, i) => (n, i)).ToDictionary(p => p.n, p => p.i);
        var unten = new int[namen.Count];
        var oben = Enumerable.Repeat(1, namen.Count).ToArray();
        var sichtbar = new bool[namen.Count];
        foreach (var t in traits)
        {
            int i = nr[t.Name], min = buch.BrettSchwellen[t.Name];
            sichtbar[i] = true;
            unten[i] = t.Zahl is int zahl ? buch.Sterne.Contains(t.Name) ? (zahl + 2) / 3 : zahl : 1;
            oben[i] = t.Zahl ?? (t.Aktiv ? min + 3 : min + 1);
        }
        int limit = level < 7 ? 2 + level / 2 : level < 8 ? 5 : 9;
        var units = new List<string>();
        var eigene = new List<int[]>();
        foreach (var u in buch.BrettUnits.Keys.Order(StringComparer.Ordinal))
        {
            var t = buch.BrettUnits[u];
            if (!kosten.TryGetValue(u, out int preis) || t.Count == 0 || preis > limit && !vor.ContainsKey(u) && !(preis > 5 && level >= 8) || buch.FreiAb.GetValueOrDefault(u) > level) continue;
            var ids = t.Where(nr.ContainsKey).Select(x => nr[x]).ToArray();
            if (!mehr && !ids.All(i => sichtbar[i])) continue;
            units.Add(u);
            eigene.Add(ids);
        }
        var wert = units.Select(u => vor.TryGetValue(u, out double v) ? v : -1.2 - 0.25 * Math.Max(0, kosten[u] - level / 2.0)).ToArray();
        var jeTrait = namen.Select(_ => new List<int>()).ToArray();
        for (int u = 0; u < eigene.Count; u++)
            foreach (int i in eigene[u]) jeTrait[i].Add(u);
        var offen = traits.Select(t => nr[t.Name]).Distinct().OrderBy(i => jeTrait[i].Count).ToArray();

        var stand = new int[namen.Count];
        var drin = new bool[units.Count];
        var gesperrt = new bool[units.Count];
        var wahl = new List<int>();
        var funde = new List<int[]>();
        int gezaehlt = 0;
        bool ganz = true;

        bool Passt(int u)
        {
            foreach (int x in eigene[u])
                if (stand[x] + 1 > oben[x]) return false;
            return true;
        }
        void Geh(int i)
        {
            if (++gezaehlt > Schritte || funde.Count >= grenze)
            {
                ganz = false;
                return;
            }
            while (i < offen.Length && stand[offen[i]] >= unten[offen[i]]) i++;
            if (i == offen.Length)
            {
                var fund = wahl.ToArray();
                Array.Sort(fund);
                funde.Add(fund);
                return;
            }
            if (wahl.Count >= level + 1) return;
            var hier = new List<int>();
            foreach (int u in jeTrait[offen[i]])
            {
                if (drin[u] || gesperrt[u]) continue;
                if (Passt(u))
                {
                    foreach (int x in eigene[u]) stand[x]++;
                    drin[u] = true;
                    wahl.Add(u);
                    Geh(i);
                    wahl.RemoveAt(wahl.Count - 1);
                    drin[u] = false;
                    foreach (int x in eigene[u]) stand[x]--;
                }
                gesperrt[u] = true;
                hier.Add(u);
            }
            foreach (int u in hier) gesperrt[u] = false;
        }
        Geh(0);
        if (funde.Count == 0) return null;

        int? soll = figuren is > 0 ? figuren : null;
        double strafe = soll is null ? 0.7 : 1.1;
        int ziel = soll ?? level;
        var punkte = funde.Select(s =>
        {
            double p = 0;
            foreach (int u in s) p += wert[u];
            return p - strafe * Math.Abs(s.Length - ziel);
        }).ToArray();
        int beste = 0;
        for (int i = 1; i < funde.Count; i++)
            if (punkte[i] > punkte[beste] + 1e-9 || Math.Abs(punkte[i] - punkte[beste]) <= 1e-9 && funde[i].AsSpan().SequenceCompareTo(funde[beste]) < 0) beste = i;
        double summe = 0;
        var je = new double[units.Count];
        for (int i = 0; i < funde.Count; i++)
        {
            double g = Math.Exp(punkte[i] - punkte[beste]);
            summe += g;
            foreach (int u in funde[i]) je[u] += g;
        }
        var anteile = new Dictionary<string, double>();
        for (int u = 0; u < units.Count; u++)
            if (je[u] > 0) anteile[units[u]] = Math.Min(1, je[u] / summe);
        return new BrettLoesung(funde[beste].Select(u => units[u]).ToList(), 1 / summe, funde.Count, anteile, ganz, punkte[beste]);
    }
}

public sealed record BrettKenntnis(IReadOnlyDictionary<string, double> Units, IReadOnlyList<string> Beste, double Anteil, IReadOnlyList<TraitStand> Traits, bool Mehr, bool Ganz, Runde Runde, bool Vorsicht = false)
{
    public IReadOnlyList<string> Sicher => Ganz ? Units.Where(u => u.Value >= (Vorsicht ? 0.95 : 0.85)).Select(u => u.Key).Order(StringComparer.Ordinal).ToList() : [];
}

public sealed record BrettWissen(IReadOnlyDictionary<string, int> Kopien, IReadOnlyCollection<string> Traeger, IReadOnlyCollection<string> Gesehen, IReadOnlyDictionary<string, int>? Embleme = null)
{
    public Dictionary<string, double> Vor(IReadOnlyList<string> zuletzt)
    {
        var v = new Dictionary<string, double>();
        foreach (var b in Gesehen) v[b] = -0.3;
        foreach (var (b, n) in Kopien)
            if (n > 0) v[b] = 1.5;
        foreach (var b in Traeger) v[b] = 1.5;
        foreach (var b in zuletzt) v[b] = v.TryGetValue(b, out double alt) ? Math.Max(alt, 1) : 1;
        return v;
    }
}

public sealed class BrettGedaechtnis
{
    private (IReadOnlyList<TraitStand> Traits, bool Mehr, HashSet<string> Units, double Zeit, Runde Runde)? _anwaerter;

    public BrettKenntnis? Kenntnis { get; private set; }

    public IReadOnlyList<string> Sicher(Runde runde) =>
        Kenntnis is { } k && k.Runde.CompareTo(runde) <= 0 && k.Runde.Stage * 7 + k.Runde.Round + 2 >= runde.Stage * 7 + runde.Round ? k.Sicher : [];

    private static int Abstand(HashSet<string> a, HashSet<string> b) => Math.Max(a.Except(b).Count(), b.Except(a).Count());

    public void Neu(TraitLesung l, int level, Runde runde, double zeit, bool eigen, BrettWissen wissen, TraitBuch buch, IReadOnlyDictionary<string, int> kosten, int? figuren = null)
    {
        if (!eigen || !l.Vollstaendig || l.Traits.Count == 0) return;
        if (BrettLoeser.Loese(BrettLoeser.Ohne(wissen.Embleme, l.Traits), level, l.Mehr, wissen.Vor(Kenntnis?.Sicher ?? []), buch, kosten, figuren) is not { } s) return;
        var neu = s.Units.ToHashSet();
        var alt = (Kenntnis?.Beste ?? []).ToHashSet();
        bool nah = Kenntnis is { } k && (k.Traits.SequenceEqual(l.Traits) && k.Mehr == l.Mehr || Abstand(neu, alt) <= 3);
        if (!nah)
        {
            if (_anwaerter is not { } a || (!a.Traits.SequenceEqual(l.Traits) || a.Mehr != l.Mehr) && Abstand(neu, a.Units) > 2)
            {
                _anwaerter = (l.Traits, l.Mehr, neu, zeit, runde);
                return;
            }
            var meine = wissen.Kopien.Where(c => c.Value > 0).Select(c => c.Key).Concat(wissen.Traeger).ToHashSet();
            if (zeit - a.Zeit < 3 || meine.Count >= 3 && neu.Count(meine.Contains) * 2 < neu.Count && a.Runde == runde) return;
        }
        _anwaerter = null;
        Kenntnis = new BrettKenntnis(s.Je, s.Units, s.Anteil, l.Traits, l.Mehr, s.Ganz, runde, s.Emblem is not null);
    }
}
