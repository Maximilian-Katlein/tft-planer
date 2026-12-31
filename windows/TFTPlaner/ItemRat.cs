namespace TFTPlaner;

public sealed record Traeger(string? Unit, bool Sicher, IReadOnlyList<string> Items, int Unbekannt, double X, double Y, int? Bankplatz = null);

public sealed record ItemLage(IReadOnlyList<Traeger> Traeger, IReadOnlyList<string> Lager)
{
    public static readonly ItemLage Leer = new([], []);

    public string Schluessel => string.Join("|", Traeger.Select(t => $"{t.Unit}:{t.Sicher}:{string.Join("+", t.Items)}:{t.Unbekannt}:{t.X}:{t.Y}:{t.Bankplatz}")) + "#" + string.Join("+", Lager);
}

public enum ItemZustand { Da, Anderswo, Anlegen, Bauen, Fehlt, Ersetzt }

public sealed record ItemStatus(ItemZustand Zustand, IReadOnlyList<string>? Teile = null, string? Unit = null)
{
    public bool Erledigt => Zustand is ItemZustand.Da or ItemZustand.Anderswo;
    public bool Jetzt => Zustand is ItemZustand.Anlegen or ItemZustand.Bauen;
}

public sealed record ItemSchritt(UnitInfo Unit, ItemInfo Item, ItemStatus Status);

public sealed record WerkzeugTipp(string Bild, string Text);

public sealed record ItemRat(IReadOnlyList<Kit> Kits, ItemStatus[][] Status, IReadOnlyList<ItemSchritt> Schritte, ItemSchritt? Naechstes)
{
    public bool Fertig => Status.All(k => k.All(s => s.Erledigt || s.Zustand == ItemZustand.Ersetzt));

    public ItemStatus[]? Fuer(Kit kit)
    {
        for (int i = 0; i < Kits.Count; i++)
            if (Kits[i].Unit.Bild == kit.Unit.Bild && Kits[i].Items.Select(x => x.Bild).SequenceEqual(kit.Items.Select(x => x.Bild))) return Status[i];
        return null;
    }
}

public static class Antiheal
{
    public static readonly IReadOnlySet<string> Items = new HashSet<string> { "da_redbuff", "da_morellonomicon", "da_sunfirecape" };

    public static bool Ist(string bild, ItemBuch buch) => Items.Contains(buch.ZaehltAls(bild));

    public static (string Item, string? Unit)? Traeger(ItemLage lage, Comp comp, ItemBuch buch) => ImTeam(lage, comp, buch, Items);

    public static (string Item, string? Unit)? ImTeam(ItemLage lage, Comp comp, ItemBuch buch, IEnumerable<string> gesucht)
    {
        var ziel = comp.Board.Concat(comp.Items.Select(k => k.Unit)).Select(u => u.Bild).ToHashSet();
        foreach (var t in lage.Traeger.Where(t => t.Bankplatz is null && (t.Unit is null || ziel.Contains(t.Unit))))
            if (t.Items.FirstOrDefault(i => gesucht.Contains(buch.ZaehltAls(i))) is { } item) return (buch.ZaehltAls(item), t.Unit);
        return null;
    }

    public static bool Da(ItemLage lage, Comp comp, ItemBuch buch) => Traeger(lage, comp, buch) is not null || lage.Lager.Any(i => Ist(i, buch));
}

public static class Senkung
{
    public static readonly string[] Ruestung = ["da_lastwhisper", "da_evenshroud"], Magie = ["da_voidstaff", "da_ionicspark"];
    private static readonly string[] Ad = ["da_infinityedge", "da_deathblade", "da_edgeofnight", "da_giantslayer", "da_krakensfury", "da_bloodthirster"];
    private static readonly string[] Ap = ["da_jeweledgauntlet", "da_rabadonsdeathcap", "da_nashorstooth", "da_archangelsstaff"];

    public static List<string> Passend(Comp comp)
    {
        var items = comp.Items.SelectMany(k => k.Items).Select(i => i.Bild).ToHashSet();
        List<string> geplant = [.. items.Overlaps(Ruestung) ? Ruestung : [], .. items.Overlaps(Magie) ? Magie : []];
        if (geplant.Count > 0) return geplant;
        List<string> schaden = [.. items.Overlaps(Ad) ? Ruestung : [], .. items.Overlaps(Ap) ? Magie : []];
        return schaden.Count > 0 ? schaden : [.. Ruestung, .. Magie];
    }

    public static string Zeile(ItemLage lage, Comp comp, DataStore store)
    {
        var p = Passend(comp);
        if (Antiheal.ImTeam(lage, comp, store.Items, p) is { } s)
            return $"Resistenz-Senkung ist im Team: {store.Items.Name(s.Item)}{(s.Unit is { } wer ? $" auf {store.UnitName(wer)}" : "")}.";
        if (lage.Lager.Select(store.Items.ZaehltAls).FirstOrDefault(p.Contains) is { } fertig)
            return $"Resistenz-Senkung liegt fertig auf der Item-Bank: {store.Items.Name(fertig)}. Jetzt anlegen.";
        var falsch = Ruestung.Concat(Magie).Except(p).Select(store.Items.Name).ToList();
        return $"Resistenz-Senkung fehlt noch. Zu dieser Comp passt: {string.Join(" oder ", p.Select(i => $"{store.Items.Name(i)} ({string.Join(" + ", (store.Items.Rezept(i) ?? []).Select(store.Items.Name))})"))}."
            + (falsch.Count == 0 ? "" : $" Falsche Schadensart, nicht dafür bauen: {string.Join(" und ", falsch)}.");
    }
}

public static class Stellung
{
    public const string Gargoyle = "da_gargoylestoneplate";

    public static bool TraegtGargoyle(IEnumerable<string> items) => items.Any(i => i.StartsWith(Gargoyle, StringComparison.Ordinal));

    public static bool StoertGargoyle(IReadOnlyList<StellungPfeil> pfeile, IReadOnlyList<LeserFigur> brett)
    {
        var vorn = brett.Where(f => f.Row == 0 && TraegtGargoyle(f.Items)).Select(f => (f.Row, f.Col)).ToHashSet();
        return vorn.Count > 0 && pfeile.Any(p => vorn.Contains((p.Row, p.Col)) ? p.ZielRow > 0 : p.Row > 0 && (p.ZielRow == 0 || p.Tausch && vorn.Contains((p.ZielRow, p.ZielCol))));
    }

    public static List<HexPlatz> Richte(List<HexPlatz> plaetze, ItemLage? lage, ItemBuch buch)
    {
        if (lage is null) return plaetze;
        var traeger = lage.Traeger.Where(t => t.Sicher && t.Bankplatz is null && t.Items.Any(i => buch.ZaehltAls(i) == Gargoyle)).Select(t => t.Unit).OfType<string>().ToHashSet();
        var p = plaetze.ToList();
        int[] mitte = [3, 2, 4];
        for (int i = 0; i < p.Count; i++)
        {
            if (!traeger.Contains(p[i].Bild) || p[i].Row == 0) continue;
            int frei = Array.FindIndex(mitte, c => !p.Exists(h => h.Row == 0 && h.Col == c));
            if (frei >= 0)
            {
                p[i] = p[i] with { Row = 0, Col = mitte[frei] };
                continue;
            }
            int j = mitte.Select(c => p.FindIndex(h => h.Row == 0 && h.Col == c && !traeger.Contains(h.Bild))).Where(x => x >= 0).DefaultIfEmpty(-1).First();
            if (j < 0) continue;
            var (alt, neu) = (p[i], p[j]);
            p[j] = neu with { Row = alt.Row, Col = alt.Col };
            p[i] = alt with { Row = 0, Col = neu.Col };
        }
        return p;
    }
}

public static class ItemPlaner
{
    private sealed record Ziel(int Kit, int Platz, ItemInfo Item);

    private static bool Enthaelt(IEnumerable<string> ganz, IEnumerable<string> teil)
    {
        var rest = ganz.ToList();
        return teil.All(rest.Remove);
    }

    private static List<Ziel> Ziele(IReadOnlyList<Kit> kits, IEnumerable<ItemInfo> reihenfolge)
    {
        var offen = reihenfolge.Select(i => i.Bild).ToList();
        var mitRang = new List<(int Rang, Ziel Ziel)>();
        for (int k = 0; k < kits.Count; k++)
            for (int p = 0; p < kits[k].Items.Count; p++)
            {
                int stelle = offen.IndexOf(kits[k].Items[p].Bild);
                if (stelle >= 0) offen[stelle] = "";
                mitRang.Add((stelle >= 0 ? stelle : 100 + mitRang.Count, new Ziel(k, p, kits[k].Items[p])));
            }
        return mitRang.OrderBy(m => m.Rang).Select(m => m.Ziel).ToList();
    }

    public static ItemRat Rat(Comp comp, int phaseIndex, ItemLage lage, DataStore store)
    {
        var buch = store.Items;
        var phase = comp.Phasen[Math.Clamp(phaseIndex, 0, comp.Phasen.Count - 1)];
        var kits = phase.Halter ?? comp.Items;
        var status = kits.Select(k => k.Items.Select(_ => new ItemStatus(ItemZustand.Fehlt)).ToArray()).ToArray();
        var frei = Enumerable.Repeat(3, kits.Count).ToArray();
        var teile = kits.Select(_ => new List<string>()).ToArray();
        var uebrig = new List<(string Item, string? Unit)>();
        var vergeben = new HashSet<int>();
        var ziel = kits.Select(k => k.Unit).ToArray();
        var traeger = lage.Traeger;

        void Belege(int k, int t, ItemStatus treffer, string? name)
        {
            vergeben.Add(t);
            var fertige = traeger[t].Items.Where(i => !buch.IstKomponente(i)).Select(buch.ZaehltAls).ToList();
            teile[k] = traeger[t].Items.Where(buch.IstKomponente).ToList();
            frei[k] = Math.Max(0, 3 - fertige.Count - traeger[t].Unbekannt);
            for (int p = 0; p < kits[k].Items.Count; p++)
                if (fertige.Remove(kits[k].Items[p].Bild)) status[k][p] = treffer;
            uebrig.AddRange(fertige.Select(f => (f, name)));
        }

        for (int k = 0; k < kits.Count; k++)
        {
            var eigene = Enumerable.Range(0, traeger.Count).Where(i => !vergeben.Contains(i) && traeger[i].Unit == kits[k].Unit.Bild).ToList();
            if (eigene.Count > 0) Belege(k, eigene.MaxBy(i => traeger[i].Items.Count), new ItemStatus(ItemZustand.Da), kits[k].Unit.Name);
        }
        var geplant = kits.Select(k => k.Unit.Bild).ToHashSet();
        for (int k = 0; k < kits.Count; k++)
        {
            if (traeger.Any(t => t.Unit == kits[k].Unit.Bild)) continue;
            int Treffer(int i)
            {
                var plan = kits[k].Items.Select(x => x.Bild).ToList();
                return traeger[i].Items.Count(x => plan.Remove(buch.ZaehltAls(x)));
            }
            var vertreter = Enumerable.Range(0, traeger.Count).Where(i => !vergeben.Contains(i) && !(traeger[i].Unit is { } u && geplant.Contains(u)) && Treffer(i) > 0).ToList();
            if (vertreter.Count == 0) continue;
            int t = vertreter.MaxBy(Treffer);
            var unit = traeger[t].Unit is { } name ? store.FindUnit(name) : null;
            if (unit is not null) ziel[k] = unit;
            Belege(k, t, new ItemStatus(ItemZustand.Anderswo, Unit: unit?.Name), unit?.Name);
        }
        for (int i = 0; i < traeger.Count; i++)
            if (!vergeben.Contains(i))
                uebrig.AddRange(traeger[i].Items.Where(x => !buch.IstKomponente(x)).Select(x => (buch.ZaehltAls(x), traeger[i].Unit is { } u ? store.FindUnit(u)?.Name : null)));

        var alle = Ziele(kits, comp.ItemPlan?.Reihenfolge ?? []);
        var fertigImLager = lage.Lager.Where(i => !buch.IstKomponente(i)).Select(buch.ZaehltAls).ToList();
        var komponenten = lage.Lager.Where(buch.IstKomponente).ToList();
        ref ItemStatus St(Ziel z) => ref status[z.Kit][z.Platz];
        bool Offen(Ziel z) => status[z.Kit][z.Platz].Zustand == ItemZustand.Fehlt;

        foreach (var z in alle.Where(Offen))
        {
            int i = uebrig.FindIndex(u => u.Item == z.Item.Bild);
            if (i < 0) continue;
            St(z) = new ItemStatus(ItemZustand.Anderswo, Unit: uebrig[i].Unit);
            uebrig.RemoveAt(i);
        }
        foreach (var z in alle.Where(Offen))
        {
            if (frei[z.Kit] <= teile[z.Kit].Count || !fertigImLager.Remove(z.Item.Bild)) continue;
            St(z) = new ItemStatus(ItemZustand.Anlegen);
            frei[z.Kit]--;
        }
        bool quelle = Antiheal.Traeger(lage, comp, buch) is not null
            || alle.Exists(z => Antiheal.Ist(z.Item.Bild, buch) && (status[z.Kit][z.Platz].Erledigt || status[z.Kit][z.Platz].Zustand == ItemZustand.Anlegen));
        var gesperrt = new List<Ziel>();
        foreach (var z in alle.Where(Offen))
        {
            if (quelle && Antiheal.Ist(z.Item.Bild, buch))
            {
                St(z) = new ItemStatus(ItemZustand.Ersetzt);
                gesperrt.Add(z);
                continue;
            }
            if (frei[z.Kit] <= 0 || buch.Rezept(z.Item.Bild) is not { Count: 2 } r) continue;
            if (r.FirstOrDefault(teile[z.Kit].Contains) is { } dran)
            {
                var zweites = r[0] == dran ? r[1] : r[0];
                if (!komponenten.Remove(zweites)) continue;
                teile[z.Kit].Remove(dran);
                St(z) = new ItemStatus(ItemZustand.Bauen, [zweites, dran]);
            }
            else
            {
                if (frei[z.Kit] <= teile[z.Kit].Count || !Enthaelt(komponenten, r)) continue;
                foreach (var teil in r) komponenten.Remove(teil);
                St(z) = new ItemStatus(ItemZustand.Bauen, r);
            }
            frei[z.Kit]--;
            if (Antiheal.Ist(z.Item.Bild, buch)) quelle = true;
        }
        foreach (var z in alle.Where(z => Offen(z) && Antiheal.Ist(z.Item.Bild, buch)))
        {
            if (quelle)
            {
                St(z) = new ItemStatus(ItemZustand.Ersetzt);
                gesperrt.Add(z);
            }
            quelle = true;
        }
        var extra = new List<ItemSchritt>();
        foreach (var a in comp.ItemPlan?.Alternativen ?? [])
        {
            int k = kits.FindIndex(x => x.Unit.Bild == a.Unit.Bild);
            if (k < 0) continue;
            foreach (var item in a.Items)
            {
                if (frei[k] <= teile[k].Count || !fertigImLager.Remove(item.Bild)) continue;
                extra.Add(new ItemSchritt(ziel[k], item, new ItemStatus(ItemZustand.Anlegen)));
                frei[k]--;
            }
        }
        foreach (var z in alle.Where(Offen))
        {
            var fehlend = (buch.Rezept(z.Item.Bild) ?? []).ToList();
            var dran = fehlend.FirstOrDefault(teile[z.Kit].Contains);
            if (frei[z.Kit] <= 0 || (dran is null && frei[z.Kit] <= teile[z.Kit].Count))
            {
                St(z) = new ItemStatus(ItemZustand.Ersetzt);
                continue;
            }
            frei[z.Kit]--;
            if (dran is not null) { teile[z.Kit].Remove(dran); fehlend.Remove(dran); }
            St(z) = new ItemStatus(ItemZustand.Fehlt, fehlend.Where(f => !komponenten.Remove(f)).ToList());
        }
        foreach (var z in gesperrt.Where(z => frei[z.Kit] > teile[z.Kit].Count))
        {
            var kit = kits[z.Kit];
            var hat = kit.Items.Select(i => i.Bild).Concat(traeger.Where(t => t.Unit == kit.Unit.Bild).SelectMany(t => t.Items).Select(buch.ZaehltAls))
                .Concat(extra.Where(s => s.Unit.Bild == ziel[z.Kit].Bild).Select(s => s.Item.Bild)).ToHashSet();
            foreach (var item in (store.Strategie.Items.GetValueOrDefault(kit.Unit.Bild) ?? []).Where(i => !hat.Contains(i) && !Antiheal.Ist(i, buch)))
            {
                if (buch.Rezept(item) is not { Count: 2 } r || !Enthaelt(komponenten, r)) continue;
                foreach (var teil in r) komponenten.Remove(teil);
                extra.Add(new ItemSchritt(ziel[z.Kit], new ItemInfo(buch.Name(item), item), new ItemStatus(ItemZustand.Bauen, r)));
                frei[z.Kit]--;
                break;
            }
        }

        var senkung = Senkung.Passend(comp);
        if (!alle.Exists(z => senkung.Contains(z.Item.Bild)) && Antiheal.ImTeam(lage, comp, buch, senkung) is null && !lage.Lager.Any(i => senkung.Contains(buch.ZaehltAls(i))))
        {
            bool Platz(UnitInfo u)
            {
                int k = Array.FindIndex(ziel, x => x.Bild == u.Bild);
                return (k < 0 || frei[k] > teile[k].Count) && !(traeger.FirstOrDefault(t => t.Unit == u.Bild) is { } t && t.Items.Count + t.Unbekannt >= 3);
            }
            var neu = senkung.Where(i => buch.Rezept(i) is { Count: 2 } r && Enthaelt(komponenten, r))
                .SelectMany(i => phase.Board.Where(u => store.Strategie.Items.GetValueOrDefault(u.Bild)?.Contains(i) == true && Platz(u)).Select(u => (Item: i, Unit: u))).FirstOrDefault();
            if (neu.Item is not null) extra.Add(new ItemSchritt(neu.Unit, new ItemInfo(buch.Name(neu.Item), neu.Item), new ItemStatus(ItemZustand.Bauen, buch.Rezept(neu.Item))));
        }

        ItemSchritt Schritt(Ziel z) => new(ziel[z.Kit], z.Item, status[z.Kit][z.Platz]);
        return new ItemRat(kits, status, [.. alle.Where(z => status[z.Kit][z.Platz].Jetzt).Select(Schritt), .. extra], alle.Where(Offen).Select(Schritt).FirstOrDefault());
    }

    public static List<Traeger> Benenne(IReadOnlyList<ItemTraeger> neu, IReadOnlyList<Traeger> vorher, Comp comp, int phaseIndex, ItemBuch buch)
    {
        var aus = neu.Select(n => new Traeger(null, false, n.Items, n.Unbekannt, n.X, n.Y, n.Bankplatz)).ToList();
        var alt = vorher.Where(t => t.Sicher).OrderByDescending(t => t.Items.Count).ToList();
        foreach (int i in Enumerable.Range(0, aus.Count).OrderByDescending(i => aus[i].Items.Count).ToList())
        {
            var t = aus[i];
            bool Passt(Traeger a)
            {
                if (a.Items.Count == 0) return false;
                var fertige = a.Items.Where(x => !buch.IstKomponente(x)).ToList();
                return t.Items.SequenceEqual(a.Items) || (fertige.Count > 0 && Enthaelt(t.Items, fertige));
            }
            int j = alt.FindIndex(a => a.Items.SequenceEqual(t.Items) && Math.Sqrt(Math.Pow(a.X - t.X, 2) + Math.Pow(a.Y - t.Y, 2)) < 12);
            if (j < 0) j = alt.FindIndex(Passt);
            if (j < 0) continue;
            aus[i] = t with { Unit = alt[j].Unit, Sicher = true };
            alt.RemoveAt(j);
        }

        var phase = comp.Phasen[Math.Clamp(phaseIndex, 0, comp.Phasen.Count - 1)];
        var plan = (phase.Halter ?? []).Concat(comp.Items).Concat((comp.ItemPlan?.Alternativen ?? []).Select(a => new Kit(a.Unit, a.Items))).ToList();
        while (true)
        {
            var vergeben = aus.Select(t => t.Unit).ToHashSet();
            (int Punkte, int I, string Unit) bester = (0, -1, "");
            for (int i = 0; i < aus.Count; i++)
            {
                if (aus[i].Unit is not null) continue;
                foreach (var k in plan.Where(k => !vergeben.Contains(k.Unit.Bild)))
                {
                    var rest = k.Items.Select(x => x.Bild).ToList();
                    int n = aus[i].Items.Count(x => rest.Remove(buch.ZaehltAls(x)));
                    if (n > bester.Punkte) bester = (n, i, k.Unit.Bild);
                }
            }
            if (bester.I < 0) return aus;
            aus[bester.I] = aus[bester.I] with { Unit = bester.Unit };
        }
    }

    public static ItemLage Bestaetige(ItemLage lage, IReadOnlyList<Traeger> gefragt, IReadOnlyList<BankPlatz?> namen, Func<string, string?> bekannt)
    {
        var l = lage.Traeger.ToList();
        foreach (var (g, n) in gefragt.Zip(namen))
        {
            if (n is null || n.Sicher < 60 || bekannt(n.Unit) is not { } k) continue;
            int i = l.FindIndex(t => !t.Sicher && t.Items.SequenceEqual(g.Items) && t.X == g.X && t.Y == g.Y);
            if (i < 0) i = l.FindIndex(t => !t.Sicher && t.Items.SequenceEqual(g.Items));
            if (i < 0) continue;
            for (int j = 0; j < l.Count; j++)
                if (j != i && !l[j].Sicher && l[j].Unit == k) l[j] = l[j] with { Unit = null };
            l[i] = l[i] with { Unit = k, Sicher = true };
        }
        return lage with { Traeger = l };
    }

    public static List<WerkzeugTipp> Werkzeuge(ItemLage lage, ItemRat rat, Comp comp, IReadOnlySet<string> gekauft, DataStore store, AppLanguage lang)
    {
        var buch = store.Items;
        var tipps = new List<WerkzeugTipp>();
        var carries = comp.Items.Select(k => k.Unit.Bild).ToHashSet();
        if (new[] { "da_consumable_goldenitemremover", "da_consumable_itemremover" }.FirstOrDefault(lage.Lager.Contains) is { } remover)
            for (int k = 0; k < rat.Kits.Count; k++)
            {
                var kit = rat.Kits[k];
                if (!carries.Contains(kit.Unit.Bild) || !gekauft.Contains(kit.Unit.Bild) && lage.Traeger.All(t => t.Unit != kit.Unit.Bild)) continue;
                var je = rat.Status[k].Select((s, p) => (s, p)).Where(x => x.s is { Zustand: ItemZustand.Anderswo, Unit: { } wer } && wer != kit.Unit.Name)
                    .GroupBy(x => x.s.Unit!, x => kit.Items[x.p].Name).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).FirstOrDefault();
                if (je is null) continue;
                var was = string.Join(", ", je);
                tipps.Add(new(remover, Lang.T($"Auf {je.Key}, dann {was} auf {kit.Unit.Name}. Brauchst du {je.Key} nicht mehr, verkaufe die Unit.",
                    $"Use it on {je.Key}, then put {was} on {kit.Unit.Name}. If you no longer need {je.Key}, sell the unit instead.", lang)));
                break;
            }
        if (lage.Lager.Contains("da_reforger"))
        {
            var plan = comp.Items.Concat(comp.Phasen.SelectMany(p => p.Halter ?? [])).SelectMany(k => k.Items)
                .Concat((comp.ItemPlan?.Alternativen ?? []).SelectMany(a => a.Items)).Select(i => i.Bild).ToHashSet();
            foreach (var t in lage.Traeger.Where(t => t.Sicher && t.Unbekannt == 0))
            {
                var fertige = t.Items.Where(i => !buch.IstKomponente(i)).Select(buch.ZaehltAls).ToList();
                if (t.Unit is not { } unit || fertige.Count == 0 || fertige.Any(i => plan.Contains(i) || ItemSperre.Erlaubt(unit, i, comp, store.Strategie))) continue;
                tipps.Add(new("da_reforger", Lang.T($"Auf {store.UnitName(unit)}: {buch.Namen(t.Items)} hilft deinem Plan nicht. Du bekommst dafür zufällig andere Items gleicher Art.",
                    $"Use it on {store.UnitName(unit)}: {buch.Namen(t.Items)} does not help your plan. You get random other items of the same kind.", lang)));
                break;
            }
        }
        return tipps;
    }

    public static IEnumerable<string> Zeilen(ItemLage lage, ItemRat rat, DataStore store, Comp comp)
    {
        var buch = store.Items;
        var teile = lage.Lager.Where(i => !buch.IstWerkzeug(i)).ToList();
        var geraete = lage.Lager.Where(buch.IstWerkzeug).ToList();
        string Einer(Traeger t) =>
            (t.Unit is { } u ? store.FindUnit(u)?.Name ?? u : "andere Unit") + (t.Sicher || t.Unit is null ? "" : " (vermutet)")
            + (t.Bankplatz is int b ? $" auf Bankplatz {b}" : "") + $" = {buch.Namen(t.Items)}" + (t.Unbekannt > 0 ? $" und {t.Unbekannt} weiteres" : "");
        if (lage.Traeger.Count > 0)
            yield return $"Von der App gelesen, schon getragen: {string.Join("; ", lage.Traeger.Select(Einer))}. Diese Items sind fertig, fordere sie nicht noch einmal.";
        yield return $"Von der App gelesen, Item-Bank: {(teile.Count == 0 ? "leer" : buch.Namen(teile))}.";
        yield return Senkung.Zeile(lage, comp, store);
        if (Antiheal.Traeger(lage, comp, buch) is { } a)
            yield return $"Antiheal ist im Team: {buch.Name(a.Item)}{(a.Unit is { } wer ? $" auf {store.UnitName(wer)}" : "")}. Kein zweites Red Buff, Morellonomicon oder Sunfire Cape bauen.";
        var vorne = lage.Traeger.Where(t => t.Bankplatz is null && t.Items.Any(i => buch.ZaehltAls(i) == Stellung.Gargoyle)).Select(t => t.Unit).OfType<string>().Select(store.UnitName).ToList();
        if (vorne.Count > 0) yield return $"Gargoyle Stoneplate trägt: {string.Join(", ", vorne)}. Positionierungsregel 8 beachten.";
        if (geraete.Count > 0) yield return $"Werkzeuge auf der Item-Bank: {buch.Namen(geraete)}.";
        if (rat.Schritte.Count > 0)
            yield return $"Die App zeigt schon als nächste Bauschritte: {string.Join("; ", rat.Schritte.Take(3).Select(s => $"{s.Item.Name} auf {s.Unit.Name}"))}.";
        else if (rat.Naechstes is { } n)
            yield return $"Laut Plan ist jetzt nichts baubar. Nächstes Item: {n.Item.Name} auf {n.Unit.Name}, es fehlt {buch.Namen(n.Status.Teile ?? [])}.";
    }

    public static bool Ueberholt(string tipp, ItemRat rat, ItemLage lage, ItemBuch buch)
    {
        var genannt = buch.Alle.Where(e => e.Art == "fertig" && tipp.Contains(e.Name, StringComparison.OrdinalIgnoreCase)).Select(e => e.Bild).ToList();
        if (genannt.Count == 0) return false;
        var getragen = lage.Traeger.SelectMany(t => t.Items).Select(buch.ZaehltAls).ToHashSet();
        var offen = rat.Kits.SelectMany((k, i) => k.Items.Where((_, p) => !rat.Status[i][p].Erledigt && rat.Status[i][p].Zustand != ItemZustand.Ersetzt)).Select(i => i.Bild).ToHashSet();
        return genannt.All(g => getragen.Contains(g) && !offen.Contains(g));
    }
}

public sealed class ItemGedaechtnis(ItemBuch buch)
{
    private IReadOnlyList<ItemTraeger>? _wartend;
    private bool _gelesen;

    public ItemLage Lage { get; private set; } = ItemLage.Leer;
    public ItemLage? Bekannt => _gelesen ? Lage : null;

    public List<Traeger> Fraglich => Lage.Traeger
        .Where(t => !t.Sicher && t.Bankplatz is null && _wartend?.Any(w => w.Items.SequenceEqual(t.Items) && Math.Abs(w.X - t.X) < 4 && Math.Abs(w.Y - t.Y) < 4) == true)
        .Take(8).ToList();

    private static bool Ruht(IReadOnlyList<ItemTraeger> a, IReadOnlyList<ItemTraeger> b) =>
        a.Count == b.Count && a.Zip(b).All(p => p.First.Items.SequenceEqual(p.Second.Items) && Math.Abs(p.First.X - p.Second.X) < 4 && Math.Abs(p.First.Y - p.Second.Y) < 4);

    public void Neu(ItemStand s, Comp comp, int phaseIndex)
    {
        if (!s.ImSpiel) { _wartend = null; return; }
        _gelesen = true;
        Lage = Lage with { Lager = s.Lager };
        if (s.Kampf) { _wartend = null; return; }
        bool mehr = s.Traeger.Sum(t => t.Anzahl) >= Lage.Traeger.Sum(t => t.Items.Count + t.Unbekannt);
        bool bestaetigt = s.Balken >= 3 && _wartend is { } w && Ruht(w, s.Traeger);
        _wartend = s.Traeger;
        if (mehr || bestaetigt) Lage = Lage with { Traeger = ItemPlaner.Benenne(s.Traeger, Lage.Traeger, comp, phaseIndex, buch) };
    }

    public void Benannt(IReadOnlyList<Traeger> gefragt, IReadOnlyList<BankPlatz?> namen, Func<string, string?> bekannt) =>
        Lage = ItemPlaner.Bestaetige(Lage, gefragt, namen, bekannt);
}
