namespace TFTPlaner;

public sealed record BrettUnit(string Bild, int Sterne);

public sealed record FigurenStand(IReadOnlyList<int> Sterne, Runde Runde);

public enum BrettUrteil { Schwach, Ok, Stark }

public sealed record BrettZahl(int Units, int Upgrades, int UpgradesSoll, int ItemsSoll, int? Items, int Serie);

public sealed record Ersatz(UnitInfo Fuer, IReadOnlyList<UnitInfo> Units, IReadOnlyList<string> Items);

public sealed record BrettLage(IReadOnlyCollection<string> Besitz, IReadOnlyCollection<string> Shop)
{
    public BrettUrteil? Urteil { get; init; }
    public BrettZahl? Zahl { get; init; }
    public bool Uebergang { get; init; }
    public IReadOnlyList<UnitInfo> Fehlt { get; init; } = [];
    public IReadOnlyList<BrettUnit> Jetzt { get; init; } = [];
    public IReadOnlyList<Ersatz> Ersatz { get; init; } = [];

    public List<UnitInfo> Kaeufe => Uebergang ? Ersatz.SelectMany(e => e.Units).Where(u => Shop.Contains(u.Bild)).DistinctBy(u => u.Bild).ToList() : [];
    public HashSet<string> Erlaubt => Uebergang ? [.. Ersatz.SelectMany(e => e.Units).Select(u => u.Bild), .. Jetzt.Select(b => b.Bild)] : [];
    public HashSet<string> Schutz => [.. Erlaubt.Where(Besitz.Contains)];

    public UnitInfo? Statt(string bild) => Ersatz.FirstOrDefault(e => e.Units.Any(u => u.Bild == bild))?.Fuer;
    public bool ZeigtBoard(bool offen) => !offen && Jetzt.Count >= 3 && (Uebergang || Urteil == BrettUrteil.Schwach);
}

public sealed record BrettFrage(Comp Comp, int PhaseIndex, Runde Runde, int Level, int? Gold, IReadOnlyDictionary<string, int> Bestand, IReadOnlyList<int> Figuren,
    IReadOnlyList<string> Shop, IReadOnlyCollection<string> Gesehen, ItemLage? Items, Serie? Serie)
{
    public string Schluessel => string.Join("#", Comp.Name, PhaseIndex, Runde.Text, Level, Gold, string.Join(",", Bestand.OrderBy(b => b.Key, StringComparer.Ordinal).Select(b => $"{b.Key}{b.Value}")),
        string.Join(",", Figuren), string.Join(",", Shop), string.Join(",", Gesehen.Order(StringComparer.Ordinal)), Items?.Schluessel, Serie?.Wert);
}

public static class BrettPlaner
{
    private static readonly object Sperre = new();
    private static (string Frage, Comp Comp, BrettLage Lage)? _merker;

    public static string Rolle(string bild, DataStore store) => store.Traits.Rollen.GetValueOrDefault(bild) ?? "";
    private static bool Nah(string bild, DataStore store) => Rolle(bild, store).StartsWith("nah", StringComparison.Ordinal);
    public static int Sterne(int kopien) => kopien >= 9 ? 3 : kopien >= 3 ? 2 : 1;
    private static double Gewicht(int kosten) => kosten switch { 1 => 1, 2 => 1.5, 3 => 2.1, 4 => 3.2, _ => 4 };

    public static IReadOnlyList<int> Frisch(FigurenStand? f, Runde runde) =>
        f is not null && f.Runde.CompareTo(runde) <= 0 && f.Runde.Stage * 7 + f.Runde.Round + 2 >= runde.Stage * 7 + runde.Round ? f.Sterne : [];

    public static Dictionary<string, int> Bestand(ItemLage? items, IReadOnlyDictionary<string, int> kopien, IReadOnlyList<string>? brett = null)
    {
        var aus = new Dictionary<string, int>(kopien);
        foreach (var t in items?.Traeger ?? [])
            if (t is { Sicher: true, Unit: { } u }) aus.TryAdd(u, 1);
        foreach (var u in brett ?? []) aus.TryAdd(u, 1);
        return aus;
    }

    public static BrettLage? Lage(BrettFrage q, DataStore store)
    {
        if (q.Runde.CompareTo(new Runde(2, 1)) < 0 || q.Bestand.Count == 0 && q.Figuren.Count == 0) return null;
        var schluessel = q.Schluessel;
        lock (Sperre)
        {
            if (_merker is { } m && m.Frage == schluessel && ReferenceEquals(m.Comp, q.Comp)) return m.Lage;
            var l = Rechne(q, store);
            _merker = (schluessel, q.Comp, l);
            return l;
        }
    }

    private static BrettLage Rechne(BrettFrage q, DataStore store)
    {
        var ziel = q.Comp.ZielBoard(q.Level, q.PhaseIndex);
        var fehlt = ziel.Where(u => !q.Bestand.ContainsKey(u.Bild)).ToList();
        var carry = q.Comp.Items.FirstOrDefault()?.Unit;
        bool carryFehlt = carry is not null && !q.Bestand.ContainsKey(carry.Bild);
        bool bekannt = q.Figuren.Count == 0 ? q.Bestand.Count > 0 : q.Bestand.Count + 2 >= q.Figuren.Count;
        bool uebergang = bekannt && (carryFehlt || fehlt.Count * 3 > ziel.Count);
        List<BrettUnit> jetzt = bekannt ? Staerkstes(q, ziel.Select(u => u.Bild).ToHashSet(), store) : [];
        var zahl = q.Runde.CompareTo(new Runde(2, 3)) >= 0 && q.Figuren.Count >= Math.Max(3, q.Level - 2) ? Zaehle(q, store) : null;
        return new BrettLage(q.Bestand.Keys.ToHashSet(), q.Shop.ToHashSet())
        {
            Uebergang = uebergang,
            Fehlt = [.. carryFehlt ? [carry!] : Array.Empty<UnitInfo>(), .. fehlt.Where(u => u.Bild != carry?.Bild)],
            Jetzt = jetzt,
            Zahl = zahl,
            Urteil = zahl is null ? null : Urteil(zahl),
            Ersatz = uebergang ? Ersatz(q, ziel, fehlt, store) : []
        };
    }

    public static BrettZahl Zaehle(BrettFrage q, DataStore store)
    {
        int stufe = Math.Clamp(q.Runde.Stage, 2, 5) - 2;
        int? items = q.Items?.Traeger.Where(t => t.Bankplatz is null).Sum(t => t.Unbekannt + t.Items.Count(i => !store.Items.IstKomponente(i)));
        return new BrettZahl(q.Figuren.Count, q.Figuren.Sum(s => s - 1), new[] { 2, 4, 6, 8 }[stufe],
            new[] { 1, 2, 4, 6 }[stufe], items, q.Serie is { Laeuft: true } s ? s.Wert : 0);
    }

    public static BrettUrteil Urteil(BrettZahl z)
    {
        int p = z.Upgrades * 4 >= z.UpgradesSoll * 5 ? 1 : z.Upgrades * 2 < z.UpgradesSoll ? -2 : z.Upgrades * 4 < z.UpgradesSoll * 3 ? -1 : 0;
        if (z.Items is int i) p += i > z.ItemsSoll ? 1 : i < z.ItemsSoll ? -1 : 0;
        p += z.Serie >= 5 ? 2 : z.Serie >= 3 ? 1 : z.Serie <= -4 ? -2 : z.Serie <= -2 ? -1 : 0;
        if (p <= -2) return z.Serie >= 3 ? BrettUrteil.Ok : BrettUrteil.Schwach;
        return p >= 2 && z.Serie > -2 ? BrettUrteil.Stark : BrettUrteil.Ok;
    }

    private static List<BrettUnit> Staerkstes(BrettFrage q, IReadOnlySet<string> ziel, DataStore store)
    {
        var kopien = new Dictionary<string, int>(q.Bestand);
        foreach (var b in q.Shop)
            if ((store.UnitOderStart(b)?.Kosten ?? 9) <= (q.Gold ?? 9)) kopien[b] = kopien.GetValueOrDefault(b) + 1;
        double Wert(string b)
        {
            int s = Sterne(kopien[b]);
            double items = (q.Items?.Traeger ?? []).Where(t => t.Unit == b).Select(t => (double)(t.Items.Count + t.Unbekannt)).DefaultIfEmpty(0).Max();
            return Gewicht(store.UnitOderStart(b)?.Kosten ?? 1) * (s == 3 ? 3.2 : s == 2 ? 1.8 : 1) + (ziel.Contains(b) ? 0.3 : 0) + items * 0.8;
        }
        var werte = kopien.Keys.Where(store.Traits.Units.ContainsKey).ToDictionary(b => b, Wert);
        var wahl = werte.Keys.OrderByDescending(b => werte[b]).ThenBy(b => b, StringComparer.Ordinal).Take(12).ToList();
        int n = Math.Min(q.Level, wahl.Count);
        double tanksSoll = q.Level <= 3 ? 1 : q.Level <= 6 ? 2 : 3;
        var vorn = wahl.Select(b => Rolle(b, store) == "tank" ? 1 : Nah(b, store) ? 0.5 : 0).ToArray();
        var hinten = wahl.Select(b => Rolle(b, store) == "tank" ? 0.0 : 1).ToArray();
        double bester = double.NegativeInfinity;
        List<int> bestes = [], jetzt = [];
        void Suche(int ab, double summe)
        {
            if (jetzt.Count == n)
            {
                double p = summe + store.Traits.Aktiv(jetzt.Select(i => wahl[i])).Count * 0.7
                    - Math.Max(0, tanksSoll - jetzt.Sum(i => vorn[i])) * 1.2 - Math.Max(0, 2 - jetzt.Sum(i => hinten[i])) * 1.2;
                if (p > bester + 1e-9) (bester, bestes) = (p, [.. jetzt]);
                return;
            }
            if (ab >= wahl.Count || wahl.Count - ab < n - jetzt.Count) return;
            jetzt.Add(ab);
            Suche(ab + 1, summe + werte[wahl[ab]]);
            jetzt.RemoveAt(jetzt.Count - 1);
            Suche(ab + 1, summe);
        }
        Suche(0, 0);
        return bestes.Select(i => new BrettUnit(wahl[i], Sterne(kopien[wahl[i]]))).ToList();
    }

    private static List<Ersatz> Ersatz(BrettFrage q, IReadOnlyList<UnitInfo> ziel, IReadOnlyList<UnitInfo> fehlt, DataStore store)
    {
        var halter = q.PhaseIndex >= 0 && q.PhaseIndex < q.Comp.Phasen.Count ? q.Comp.Phasen[q.PhaseIndex].Halter ?? [] : [];
        int Rang(UnitInfo u) => halter.FindIndex(h => h.Unit.Bild == u.Bild) is >= 0 and var i ? i : Rolle(u.Bild, store) == "tank" ? 10 : 20;
        var zu = store.Freischaltungen(store.Plan.Patch);
        var zielIds = ziel.Select(u => u.Bild).ToHashSet();
        var starter = (store.Wissen.ForPlan(store.Plan.Patch).Starter ?? []).GroupBy(s => s.Unit).ToDictionary(g => g.Key, g => g.First().Wert);
        int hoch = Math.Clamp(q.Runde.Stage, 2, 4);
        var vergeben = new HashSet<string>();
        var aus = new List<Ersatz>();
        foreach (var u in fehlt.OrderBy(Rang))
        {
            if (aus.Count == 2) break;
            if (q.Shop.Contains(u.Bild) && (q.Gold ?? 99) >= u.Kosten) continue;
            var kit = halter.FirstOrDefault(h => h.Unit.Bild == u.Bild)?.Items.Select(i => i.Bild).ToList() ?? [];
            var vorlage = kit.Count == 0 ? store.Strategie.Items.GetValueOrDefault(u.Bild) ?? [] : kit;
            var traits = store.Traits.Zaehle(zielIds.Where(b => b != u.Bild));
            var liste = new List<(double Punkte, UnitInfo Unit, List<string> Items)>();
            foreach (var c in store.Traits.Units.Keys)
            {
                if (zielIds.Contains(c) || vergeben.Contains(c)) continue;
                if (Rolle(c, store) != Rolle(u.Bild, store) && !(Nah(c, store) && Nah(u.Bild, store))) continue;
                int da = q.Bestand.GetValueOrDefault(c);
                bool imShop = q.Shop.Contains(c);
                if (store.UnitOderStart(c) is not { } info || da == 0 && !imShop && (info.Kosten > hoch || zu.ContainsKey(c) && !q.Gesehen.Contains(c))) continue;
                var passt = vorlage.Distinct().Where(i => store.Strategie.Items.GetValueOrDefault(c)?.Contains(i) == true).ToList();
                if (kit.Count > 0 && passt.Count == 0) continue;
                double p = (da > 0 ? 3 : 0) + (da >= 3 ? 2 : da == 2 ? 1 : 0) + (imShop ? 1.5 : 0);
                p += vorlage.Count == 0 ? 0 : (double)passt.Count / vorlage.Distinct().Count() * (kit.Count == 0 ? 1 : 3);
                p += store.Traits.Units[c].Count(traits.ContainsKey) * 0.5;
                p += q.Runde.Stage <= 3 ? starter.GetValueOrDefault(c) * 0.25 : info.Kosten * 0.4;
                liste.Add((p, info, kit.Count == 0 ? [] : passt));
            }
            var beste = liste.OrderByDescending(l => l.Punkte).ThenBy(l => l.Unit.Bild, StringComparer.Ordinal).Take(3).ToList();
            if (beste.Count == 0) continue;
            vergeben.UnionWith(beste.Select(b => b.Unit.Bild));
            aus.Add(new Ersatz(u, beste.Select(b => b.Unit).ToList(), beste[0].Items));
        }
        return aus;
    }

    public static List<string> Zeilen(BrettLage l, Comp comp, int level, bool offen, DataStore store)
    {
        var z = new List<string>();
        if (l is { Urteil: { } u, Zahl: { } n })
            z.Add($"BRETT: {u.ToString().ToUpperInvariant()}. {n.Units} Units auf dem Board, Upgrades {n.Upgrades} (üblich {n.UpgradesSoll}){(n.Items is int i ? $", fertige Items auf dem Board {i} (üblich {n.ItemsSoll})" : "")}.");
        if (!offen && l.Uebergang) z.Add($"ÜBERGANG: {comp.Name} steht noch nicht, es fehlen {string.Join(", ", l.Fehlt.Take(4).Select(f => f.Name))}.");
        if (l.Jetzt.Count >= 3)
            z.Add($"STÄRKSTES BOARD jetzt aus Besitz und Shop für Level {level}: " + string.Join(", ", l.Jetzt.Select(b => $"{store.UnitName(b.Bild)} {new string('★', b.Sterne)}{(l.Besitz.Contains(b.Bild) ? "" : " (Shop)")}")));
        if (!offen && l.Ersatz.Count > 0)
            z.Add("ERSATZ: " + string.Join("; ", l.Ersatz.Select(e => $"statt {e.Fuer.Name}: "
                + string.Join(", ", e.Units.Select(x => x.Name + (l.Besitz.Contains(x.Bild) ? " (gekauft)" : l.Shop.Contains(x.Bild) ? " (im Shop)" : "")))
                + (e.Items.Count == 0 ? "" : $" ({e.Units[0].Name} trägt {store.Items.Namen(e.Items)})"))));
        return z;
    }
}
