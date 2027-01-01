namespace TFTPlaner;

public sealed record ZugFrage(VerlaufRat Rat, EngineLage Lage, Comp Comp, int CompIndex, int PhaseIndex, EigenerStand? Stand, IReadOnlyCollection<string> BrettSicher, ItemLage? Items, ItemRat? ItemRat, string? Hinweis = null, MitZug? Mit = null,
    IReadOnlySet<string>? Schutz = null, IReadOnlySet<string>? Gesperrt = null);

public sealed record Bauplan(string Item, IReadOnlyList<string> Teile, string Unit, double Wert, bool Vergeben);

public static class ZugPlaner
{
    public const double Tauschfaktor = 2.2, Fehlstellung = 2.5, Baureif = -.26, Senkungswert = .6, Senkungspflicht = 1.5, Fremditem = .7, Zinskarte = .4, Carryteil = 1 / 3.0, Tankteil = .2, Reserve = .25;
    public const int Umzuege = 3, Umstellungen = 2, Teilefuelle = 4, Notlage = 40, Spaetspiel = 5, BankVoll = 8, Notbauteile = 3, Paarluecke = 2, Zinsdeckel = 50, Drittsternlos = 4, Rollchance = 10;
    private const double WKosten = .5, WZweiStern = 2.28, WKostenZweiStern = -.88, WZiel = .46, WEnde = .95, WCarry = .34, WTraits = 1.23, WTiefe = .89, WTank = .68, WSchaden = 1.13;

    private enum Abgabe { Nie, Notfalls, Immer }

    private sealed record Kandidat(string Unit, int Sterne, int? Bank, bool Shop);

    private sealed class Tisch(ZugFrage q, DataStore store)
    {
        public readonly ZugFrage Q = q;
        public readonly DataStore Store = store;
        public readonly HashSet<string> Ziel = q.Comp.ZielBoard(Feldzahl(q), q.PhaseIndex).Select(u => u.Bild).ToHashSet();
        public readonly HashSet<string> Ende = q.Comp.Board.Select(u => u.Bild).ToHashSet();
        public readonly bool Gargoyle = q.Stand?.Brett.Any(f => f.Row >= 0 && Stellung.TraegtGargoyle(f.Items)) == true;
        public readonly string? Carry = q.Comp.Items.FirstOrDefault()?.Unit.Bild;

        public int Kosten(string b) => Store.Strategie.Units.GetValueOrDefault(b)?.Kosten ?? 0;
        public string Rolle(string b) => BrettPlaner.Rolle(b, Store);
        public bool Vorn(string b) => Rolle(b) == "tank" || Rolle(b).StartsWith("nah", StringComparison.Ordinal);
        public bool Echt(string b) => Kosten(b) > 0 && Store.Traits.Units.ContainsKey(b);
        public UnitInfo Info(string b) => Store.UnitOderStart(b) ?? new UnitInfo(b, b, 1);

        public double Staerke(string b, int sterne) => Gewicht(Kosten(b)) * (sterne switch { 3 => 3.2, 2 => 1.8, _ => 1 });

        public double Wert(IReadOnlyDictionary<string, int> brett)
        {
            double p = 0;
            foreach (var (b, s) in brett)
            {
                double k = Gewicht(Kosten(b));
                p += k * WKosten + (s >= 2 ? WZweiStern + k * WKostenZweiStern : 0) + (Ziel.Contains(b) ? WZiel : 0) + (Ende.Contains(b) ? WEnde : 0) + (b == Carry ? WCarry : 0);
                if (s >= 3) p += k;
            }
            foreach (var (t, n) in Store.Traits.Zaehle(brett.Keys))
                if (Store.Traits.Schwellen.TryGetValue(t, out int ab) && ab > 1 && n >= ab) p += WTraits + (n - ab) * WTiefe;
            double tank = brett.Keys.Sum(b => Rolle(b) == "tank" ? 1 : Vorn(b) ? .5 : 0), schaden = brett.Keys.Count(b => Rolle(b) != "tank");
            double soll = brett.Count <= 3 ? 1 : brett.Count <= 6 ? 2 : 3;
            return p - Math.Max(0, soll - tank) * WTank - Math.Max(0, 2 - schaden) * WSchaden;
        }
    }

    private static double Gewicht(int kosten) => kosten switch { <= 1 => 1, 2 => 1.5, 3 => 2.1, 4 => 3.2, _ => 4 };

    private static int Feldzahl(ZugFrage q) => q.Rat.Zug is "LEVEL" or "LEVEL_ROLLEN" ? Math.Max(q.Lage.Level, q.Rat.Ziellevel) : q.Lage.Level;

    private static int Freie(ZugFrage q, int figuren) => Feldzahl(q) - q.Lage.Level + ((q.Stand is { } s && s.Runde == q.Lage.Runde ? s.Frei : null) switch
    {
        false => 0,
        true => Math.Max(1, q.Lage.Level - figuren),
        _ => q.Lage.Level - figuren
    });

    private static int Kopien(int sterne) => sterne switch { 3 => 9, 2 => 3, _ => 1 };

    public static Zugplan Baue(ZugFrage q, DataStore store)
    {
        var t = new Tisch(q, store);
        var brett = Brett(q, t);
        var bank = (q.Stand?.Bank ?? []).Where(b => b.Unit is { } u && t.Echt(u)).ToList();
        var kaeufe = Kaeufe(q, t, brett, bank);
        var (stellen, bleibt) = Stelle(q, t, brett, bank, kaeufe);
        while (Lueckenkauf(q, t, brett, kaeufe, stellen, bleibt) is { } dazu)
        {
            kaeufe.Add(dazu);
            (stellen, bleibt) = Stelle(q, t, brett, bank, kaeufe);
        }
        kaeufe = kaeufe.Select(k => k with { AufsFeld = bleibt.Contains(k.Unit.Bild) }).ToList();
        int gold = q.Lage.Gold - q.Rat.Noch - 4 * q.Rat.Teil - kaeufe.Sum(k => k.Unit.Kosten * k.Plaetze.Count);
        var verkaeufe = Verkaeufe(q, t, brett, bank, stellen, kaeufe, gold);
        int danach = Math.Max(0, gold) + verkaeufe.Sum(v => v.Gold);
        var ansage = Gold(q, t, Math.Max(0, gold), danach);
        stellen = Ordne(q, t, brett, bank, stellen);
        var bau = Bau(q, t, brett, stellen);
        return new Zugplan(q.Lage.Runde, kaeufe, stellen, verkaeufe, bau, ansage, Weg(q.Comp, q.CompIndex, q.PhaseIndex, Besitz(brett, bank, q.Stand is null ? q.Lage.Stueck : null), q.Rat.Offen, ansage), q.Hinweis, null, verkaeufe.Count > 0 ? danach : null, bau is null ? Halten(q, t, brett) : null, q.Mit is { } mit && (mit.Wartet || bau is null || (bau.Item.Bild, bau.Traeger.Bild) == (mit.Item, mit.Unit)) ? mit.Naechste : null);
    }

    public static IReadOnlyList<ZugStellen> Zielfelder(IReadOnlyList<HexPlatz> plaetze) =>
        plaetze.Select(h => new ZugStellen(new UnitInfo(h.Name + ((h.Sterne ?? 2) >= 3 ? " 3★" : "") + (h.Warnung == true ? " !" : ""), h.Bild, h.Kosten), h.Row, h.Col, null, false, null)).ToList();

    public static Zugplan Zielbild(IReadOnlyList<ZugStellen> felder, IReadOnlyList<Verkauf> verkauf) =>
        new(new Runde(2, 1), [], felder, verkauf.Select(v => new ZugVerkauf(new UnitInfo(v.Unit, "", 0), v.Platz)).ToList(), null, new ZugGold(GoldArt.Sparen, 0),
            new GoldenerWeg(0, "", null, [], 0, 0, false), Warten: new ZugWarten("", ""));

    public static Zugplan Warte(Comp comp, int compIndex, int phaseIndex, Runde runde, EigenerStand? stand, bool offen, bool vorschau, ZugWarten warten, string? hinweis)
    {
        var ansage = new ZugGold(comp.Phasen.Count == 0 ? GoldArt.Sparen : Art(comp.Phasen[Math.Clamp(phaseIndex, 0, comp.Phasen.Count - 1)].Aktion), 0);
        var stellen = vorschau ? comp.CurrentLayout(phaseIndex).Select(h => new ZugStellen(new UnitInfo(h.Name, h.Bild, h.Kosten), h.Row, h.Col, null, false, null)).ToList() : [];
        return new Zugplan(runde, [], stellen, [], null, ansage, Weg(comp, compIndex, phaseIndex, Besitz(stand?.Brett ?? [], stand?.Bank ?? [], null), offen, ansage), hinweis, warten);
    }

    private static Dictionary<string, int> Besitz(IEnumerable<LeserFigur> brett, IEnumerable<BankFigur> bank, IReadOnlyDictionary<string, int>? stueck)
    {
        var da = new Dictionary<string, int>();
        foreach (var (u, s) in brett.Select(f => (f.Unit, f.Sterne)).Concat(bank.Select(b => (b.Unit, b.Sterne))))
            if (u is not null) da[u] = Math.Max(da.GetValueOrDefault(u), s);
        foreach (var (u, n) in stueck ?? new Dictionary<string, int>()) if (n > 0) da.TryAdd(u, BrettPlaner.Sterne(n));
        return da;
    }

    private static List<LeserFigur> Brett(ZugFrage q, Tisch t)
    {
        if (q.Stand is { Brett.Count: > 0 } s) return s.Brett.Where(f => f.Unit is not { } u || t.Echt(u)).ToList();
        return q.BrettSicher.Where(t.Echt).Select(u => new LeserFigur(u, BrettPlaner.Sterne(q.Lage.Stueck?.GetValueOrDefault(u) ?? 1), [], -1, -1, 1)).ToList();
    }

    private static List<ZugKauf> Kaeufe(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett, IReadOnlyList<BankFigur> bank)
    {
        int Da(string b) => brett.Where(f => f.Unit == b).Sum(f => Kopien(f.Sterne)) + bank.Where(f => f.Unit == b).Sum(f => Kopien(f.Sterne)) is > 0 and var n
            ? n : q.Stand is null ? q.Lage.Stueck?.GetValueOrDefault(b) ?? 0 : 0;
        int rest = q.Lage.Gold - q.Rat.Noch - 4 * q.Rat.Teil;
        bool Leistbar(VerlaufKarte k)
        {
            int kosten = t.Kosten(k.Unit);
            if (kosten > rest || q.Rat.Zug == "SPAREN" && k.Wert < Zinskarte && rest - kosten < Zinsdeckel && rest / 10 > (rest - kosten) / 10) return false;
            rest -= kosten;
            return true;
        }
        return q.Rat.Karten.Where(k => !k.Spaeter && t.Echt(k.Unit)).OrderByDescending(k => k.Wert).Where(Leistbar).ToList().GroupBy(k => k.Unit)
            .Select(g => (Unit: g.Key, Plaetze: g.Select(k => k.Platz).Order().ToList(), Da: Da(g.Key)))
            .Where(k => k.Da < 9)
            .Select(k => new ZugKauf(t.Info(k.Unit), k.Plaetze, BrettPlaner.Sterne(k.Da + k.Plaetze.Count), false)).ToList();
    }

    private static ZugKauf? Lueckenkauf(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett, IReadOnlyList<ZugKauf> kaeufe, IReadOnlyList<ZugStellen> stellen, IReadOnlySet<string> feld)
    {
        if (brett.Count == 0 || q.Stand is null || stellen.Count(s => s.Statt is null) >= Freie(q, brett.Count)) return null;
        int rest = q.Lage.Gold - q.Rat.Noch - 4 * q.Rat.Teil - kaeufe.Sum(k => k.Unit.Kosten * k.Plaetze.Count);
        var sterne = brett.Where(f => f.Unit is not null).GroupBy(f => f.Unit!).ToDictionary(g => g.Key, g => g.Max(f => f.Sterne));
        foreach (var u in feld) sterne.TryAdd(u, 1);
        return q.Lage.Shop.Select((unit, platz) => (Unit: unit, Platz: platz))
            .Where(s => s.Unit is { } u && t.Echt(u) && t.Kosten(u) <= rest && !sterne.ContainsKey(u) && kaeufe.All(k => k.Unit.Bild != u))
            .OrderByDescending(s => t.Wert(new Dictionary<string, int>(sterne) { [s.Unit!] = 1 })).ThenBy(s => s.Platz)
            .Select(s => new ZugKauf(t.Info(s.Unit!), [s.Platz], 1, true)).FirstOrDefault();
    }

    private static (List<ZugStellen> Stellen, HashSet<string> Feld) Stelle(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett, IReadOnlyList<BankFigur> bank, IReadOnlyList<ZugKauf> kaeufe)
    {
        var aus = new List<ZugStellen>();
        var feld = new Dictionary<string, int>();
        foreach (var f in brett) if (f.Unit is { } u) feld[u] = Math.Max(feld.GetValueOrDefault(u), f.Sterne);
        if (brett.Count == 0) return (aus, []);
        var orte = brett.Where(f => f.Row >= 0).Select(f => (f.Row, f.Col)).ToHashSet();
        var kandidaten = new Dictionary<string, Kandidat>();
        foreach (var b in bank.OrderByDescending(b => b.Sterne))
            if (!feld.ContainsKey(b.Unit!)) kandidaten.TryAdd(b.Unit!, new Kandidat(b.Unit!, b.Sterne, b.Platz, false));
        foreach (var k in kaeufe)
        {
            if (feld.ContainsKey(k.Unit.Bild)) feld[k.Unit.Bild] = Math.Max(feld[k.Unit.Bild], k.Sterne);
            else if (kandidaten.TryGetValue(k.Unit.Bild, out var alt)) kandidaten[k.Unit.Bild] = alt with { Sterne = Math.Max(alt.Sterne, k.Sterne) };
            else kandidaten[k.Unit.Bild] = new Kandidat(k.Unit.Bild, k.Sterne, null, true);
        }
        int frei = Freie(q, brett.Count);
        for (; frei > 0 && kandidaten.Count > 0; frei--)
        {
            var k = kandidaten.Values.OrderByDescending(k => t.Wert(new Dictionary<string, int>(feld) { [k.Unit] = k.Sterne })).ThenByDescending(k => t.Staerke(k.Unit, k.Sterne)).ThenBy(k => k.Unit, StringComparer.Ordinal).First();
            var (row, col) = Ort(q, t, k.Unit, Getragen(k.Bank), orte);
            aus.Add(new ZugStellen(t.Info(k.Unit), row, col, k.Bank, k.Shop, null));
            feld[k.Unit] = k.Sterne;
            orte.Add((row, col));
            kandidaten.Remove(k.Unit);
        }
        if (q.Stand?.Frei == true)
            foreach (var b in bank.Where(b => NichtVergeben(b)).OrderByDescending(b => t.Staerke(b.Unit!, b.Sterne)).ThenBy(b => b.Platz).Take(frei).ToList())
            {
                var (row, col) = Ort(q, t, b.Unit!, b.Items, orte);
                aus.Add(new ZugStellen(t.Info(b.Unit!), row, col, b.Platz, false, null));
                orte.Add((row, col));
            }
        IReadOnlyList<string> Getragen(int? platz) => platz is int p ? bank.First(b => b.Platz == p).Items : [];
        bool NichtVergeben(BankFigur b) => aus.All(s => s.VonBank != b.Platz) && kaeufe.All(k => k.Unit.Bild != b.Unit);
        var rein = kandidaten.Values.Where(k => t.Ziel.Contains(k.Unit)).OrderByDescending(k => t.Staerke(k.Unit, k.Sterne)).ThenBy(k => k.Unit, StringComparer.Ordinal).FirstOrDefault();
        var raus = brett.Where(f => f.Unit is { } u && !t.Ziel.Contains(u) && !t.Ende.Contains(u) && f.Items.Count == 0).OrderBy(f => t.Staerke(f.Unit!, feld[f.Unit!])).ThenBy(f => f.Unit, StringComparer.Ordinal).FirstOrDefault();
        if (rein is not null && raus is not null && t.Staerke(rein.Unit, rein.Sterne) >= Tauschfaktor * t.Staerke(raus.Unit!, feld[raus.Unit!]))
        {
            if (raus.Row >= 0) orte.Remove((raus.Row, raus.Col));
            var (row, col) = Ort(q, t, rein.Unit, Getragen(rein.Bank), orte);
            aus.Add(new ZugStellen(t.Info(rein.Unit), row, col, rein.Bank, rein.Shop, t.Info(raus.Unit!)));
            feld.Remove(raus.Unit!);
            feld[rein.Unit] = rein.Sterne;
        }
        return (aus, feld.Keys.ToHashSet());
    }

    private static (int Row, int Col) Ort(ZugFrage q, Tisch t, string unit, IReadOnlyList<string> items, IReadOnlySet<(int Row, int Col)> belegt)
    {
        bool vorn = Stellung.TraegtGargoyle(items), hinten = !vorn && t.Gargoyle;
        var alle = Enumerable.Range(0, 4).SelectMany(r => Enumerable.Range(0, 7).Select(c => (Row: r, Col: c))).Where(h => !belegt.Contains(h)).ToList();
        var passend = alle.Where(h => vorn ? h.Row == 0 : !hinten || h.Row > 0).ToList();
        var frei = passend.Count > 0 ? passend : alle;
        if (t.Store.Zuglehre.Feld(unit, Zuglehre.Klasse(items, t.Store.Items)) is { } feld) return frei.MaxBy(h => feld[h.Row * 7 + h.Col] + (hinten ? t.Store.Zuglehre.Dahinter(t.Rolle(unit), h.Row) : 0));
        var layouts = Enumerable.Range(q.PhaseIndex, Math.Max(1, q.Comp.Phasen.Count - q.PhaseIndex)).Select(q.Comp.CurrentLayout).Append(q.Comp.Aufstellung ?? []);
        var wunsch = layouts.Select(l => l.FirstOrDefault(h => h.Bild == unit)).OfType<HexPlatz>().Select(h => ((int Row, int Col)?)(h.Row, h.Col)).FirstOrDefault()
            ?? (t.Rolle(unit) == "tank" ? (0, 3) : t.Vorn(unit) ? (2, 1) : (3, Carryspalte(q)));
        double Weg((int Row, int Col) h)
        {
            double Mitte((int Row, int Col) p) => p.Col + (p.Row % 2 == 0 ? 0 : .5);
            return Math.Abs(h.Row - wunsch.Row) * 1.6 + Math.Abs(Mitte(h) - Mitte(wunsch));
        }
        return frei.MinBy(Weg);
    }

    private static List<ZugStellen> Ordne(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett, IReadOnlyList<BankFigur> bank, List<ZugStellen> stellen)
    {
        if (q.Stand is null) return stellen;
        PlatzUnit Unit(string u, IReadOnlyList<string> items, (int Row, int Col)? von)
        {
            string klasse = Zuglehre.Klasse(items, t.Store.Items), rolle = t.Rolle(u);
            return new PlatzUnit(u, klasse == "tank" ? "tank" : rolle, klasse == "schaden", Stellung.TraegtGargoyle(items), t.Store.Zuglehre.Feld(u, klasse), von);
        }
        var bleibend = brett.Where(f => f.Unit is not null && f.Row >= 0 && stellen.All(s => s.Statt?.Bild != f.Unit)).OrderBy(f => f.Row).ThenBy(f => f.Col).ToList();
        var units = bleibend.Select(f => Unit(f.Unit!, f.Items, (f.Row, f.Col))).Concat(stellen.Select(s => Unit(s.Unit.Bild, s.VonBank is int p ? bank.FirstOrDefault(b => b.Platz == p)?.Items ?? [] : [], null))).ToList();
        var gesperrt = brett.Where(f => f.Unit is null && f.Row >= 0).Select(f => (f.Row, f.Col)).ToHashSet();
        var layout = new Dictionary<string, (int Row, int Col)>();
        foreach (var h in Enumerable.Range(q.PhaseIndex, Math.Max(1, q.Comp.Phasen.Count - q.PhaseIndex)).Select(q.Comp.CurrentLayout).Append(q.Comp.Aufstellung ?? []).FirstOrDefault(l => l.Count > 0) ?? []) layout.TryAdd(h.Bild, (h.Row, h.Col));
        int platz = Umzuege - stellen.Count(s => !s.AusShop);
        var orte = Platzierung.Ordne(units, gesperrt, layout, Math.Max(0, t.Gargoyle ? platz : q.Lage.Runde.Stage < 3 ? 0 : Math.Min(platz, Umstellungen)), t.Store.Zuglehre);
        return stellen.Select((s, i) => s with { Row = orte[bleibend.Count + i].Row, Col = orte[bleibend.Count + i].Col })
            .Concat(bleibend.Select((f, i) => (F: f, Ort: orte[i])).Where(x => x.Ort != (x.F.Row, x.F.Col)).OrderByDescending(x => Stellung.TraegtGargoyle(x.F.Items)).Select(x => new ZugStellen(t.Info(x.F.Unit!), x.Ort.Row, x.Ort.Col, null, false, null, (x.F.Row, x.F.Col)))).ToList();
    }

    private static int Carryspalte(ZugFrage q) =>
        q.Comp.CurrentLayout(q.PhaseIndex).Where(h => h.Row >= 2).Select(h => (int?)h.Col).FirstOrDefault() is int c ? c <= 3 ? c + 1 : c - 1 : 5;

    private static int Preis(int kosten, int sterne) => sterne <= 1 ? kosten : kosten * Kopien(sterne) - (kosten > 1 ? 1 : 0);

    private static List<ZugVerkauf> Verkaeufe(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett, IReadOnlyList<BankFigur> bank, IReadOnlyList<ZugStellen> stellen, IReadOnlyList<ZugKauf> kaeufe, int gold)
    {
        var plan = t.Ziel.Concat(t.Ende).Concat(q.Comp.Phasen.Skip(q.PhaseIndex).SelectMany(p => p.Board).Select(u => u.Bild)).ToHashSet();
        var kopien = bank.GroupBy(b => b.Unit!).ToDictionary(g => g.Key, g => g.Sum(b => Kopien(b.Sterne)) + brett.Where(f => f.Unit == g.Key).Sum(f => Kopien(f.Sterne)));
        var feld = brett.Where(f => f.Unit is not null).GroupBy(f => f.Unit!).ToDictionary(g => g.Key, g => g.Max(f => f.Sterne));
        var schwaechste = brett.Where(f => f.Unit is { } u && !plan.Contains(u)).Select(f => t.Staerke(f.Unit!, f.Sterne)).DefaultIfEmpty(double.PositiveInfinity).Min();
        var ersatz = bank.Where(b => !plan.Contains(b.Unit!) && !feld.ContainsKey(b.Unit!) && t.Staerke(b.Unit!, b.Sterne) > schwaechste).OrderByDescending(b => t.Staerke(b.Unit!, b.Sterne)).ThenBy(b => b.Platz).FirstOrDefault();
        bool Gebraucht(BankFigur b) => kaeufe.Any(k => k.Unit.Bild == b.Unit) || stellen.Any(s => s.Unit.Bild == b.Unit);
        bool Paar(BankFigur b) => kopien[b.Unit!] % 3 == 2 && kopien[b.Unit!] < 9;
        bool Geschuetzt(BankFigur b) => q.Schutz?.Contains(b.Unit!) == true;
        Abgabe Urteil(BankFigur b)
        {
            int da = feld.GetValueOrDefault(b.Unit!), sterne = Math.Max(1, b.Sterne);
            if (Gebraucht(b)) return Abgabe.Nie;
            if (da >= 3) return Abgabe.Immer;
            if (da >= 2 && sterne == 1) return !plan.Contains(b.Unit!) || t.Kosten(b.Unit!) >= Drittsternlos ? Abgabe.Immer : q.Rat.Ziel.Unit == b.Unit ? Abgabe.Nie : Abgabe.Notfalls;
            if (plan.Contains(b.Unit!) || da > 0 || b.Platz == ersatz?.Platz) return Abgabe.Nie;
            return Paar(b) || Geschuetzt(b) ? Abgabe.Notfalls : Abgabe.Immer;
        }
        ZugVerkauf Weg(BankFigur b) => new(t.Info(b.Unit!), b.Platz, Preis(t.Kosten(b.Unit!), b.Sterne));
        List<BankFigur> Sortiert(Abgabe a) => bank.Where(b => Urteil(b) == a).OrderBy(b => t.Staerke(b.Unit!, b.Sterne)).ThenBy(b => b.Platz).ToList();
        var aus = Sortiert(Abgabe.Immer).Select(Weg).ToList();
        var notfalls = Sortiert(Abgabe.Notfalls);
        int stand = gold + aus.Sum(v => v.Gold), fehlt = stand is >= 0 and < 50 ? 10 - stand % 10 : 0;
        if (fehlt is > 0 and <= Paarluecke && Bis(notfalls.Where(b => b.Sterne <= 1 && !Geschuetzt(b)).ToList(), fehlt) is { } mitPaar) return [.. aus, .. mitPaar];
        int besetzt = q.Stand is null ? 0 : q.Stand.Bank.Count - aus.Count - stellen.Count(s => s.VonBank is not null) + kaeufe.Count(k => k.Sterne == 1 && !k.AufsFeld);
        return [.. aus, .. notfalls.Take(Math.Max(0, besetzt - BankVoll + 1)).Select(Weg)];

        List<ZugVerkauf>? Bis(IReadOnlyList<BankFigur> wahl, int ziel)
        {
            var preise = wahl.Select(Weg).ToList();
            return Enumerable.Range(1, (1 << Math.Min(preise.Count, 9)) - 1).Select(m => preise.Where((_, i) => (m >> i & 1) == 1).ToList())
                .Where(l => l.Count <= 3 && l.Sum(v => v.Gold) >= ziel).OrderBy(l => l.Count).ThenBy(l => l.Sum(v => v.Gold)).FirstOrDefault();
        }
    }

    private static ZugBau? Bau(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett, IReadOnlyList<ZugStellen> stellen)
    {
        ZugBau Mit(ItemInfo item, IReadOnlyList<string> teile, UnitInfo unit)
        {
            var feld = brett.FirstOrDefault(f => f.Unit == unit.Bild && f.Row >= 0);
            var neu = stellen.FirstOrDefault(x => x.Unit.Bild == unit.Bild);
            return new ZugBau(item, teile, unit, neu?.Row ?? feld?.Row, neu?.Col ?? feld?.Col);
        }
        ZugBau? plan = q.ItemRat?.Schritte.FirstOrDefault() is { } s ? Mit(s.Item, s.Status.Teile ?? [], s.Unit) : null;
        if (q.Stand is null) return plan;
        if (plan is { Row: null }) plan = null;
        if (plan is { Teile.Count: 0 } && t.Store.Items.Rezept(t.Store.Items.ZaehltAls(plan.Item.Bild)) is not { Count: 2 }) return plan;
        if (Besterbau(q, t, brett) is not { } b) return null;
        if (q.Mit is { Wartet: true } mit && b.Teile.Count > 0 && mit.Lager.Order(StringComparer.Ordinal).SequenceEqual((q.Items?.Lager ?? []).Order(StringComparer.Ordinal))) return null;
        return Mit(new ItemInfo(t.Store.Items.Name(b.Item), b.Item), b.Teile, t.Info(b.Unit));
    }

    public static IReadOnlyList<Bauplan> Bauwahl(ZugFrage q, DataStore store)
    {
        var t = new Tisch(q, store);
        return Bauplaene(q, t, Brett(q, t));
    }

    private static Bauplan? Besterbau(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett)
    {
        var plaene = Bauplaene(q, t, brett);
        if (plaene.FirstOrDefault(p => p.Teile.Count == 0) is { } fertig) return fertig;
        int teile = (q.Items?.Lager ?? []).Count(t.Store.Items.IstKomponente);
        return plaene.FirstOrDefault(p => !p.Vergeben) is { } bau && (teile >= Notbauteile || q.Lage.Runde.Stage >= 4 || bau.Wert >= Baureif) ? bau : null;
    }

    private static List<Bauplan> Bauplaene(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett)
    {
        var buch = t.Store.Items;
        var lehre = t.Store.Zuglehre;
        var lager = q.Items?.Lager ?? [];
        var teile = lager.Where(buch.IstKomponente).ToList();
        var saetze = q.Comp.Items.ToLookup(k => k.Unit.Bild, k => k.Items.Select(i => i.Bild));
        var senkung = Senkung.Passend(q.Comp);
        bool heilstopp = brett.Any(f => f.Items.Any(i => Antiheal.Ist(i, buch))), senkt = q.Lage.Runde.Stage < 3 || brett.Any(f => f.Items.Any(i => senkung.Contains(buch.ZaehltAls(i))));
        var traeger = brett.Where(f => f.Unit is not null && f.Row >= 0 && f.Items.Count(i => !buch.IstKomponente(i)) < 3 && f.Items.All(i => !buch.IstKomponente(i))).ToList();
        var amTeam = brett.SelectMany(f => f.Items).Select(buch.ZaehltAls).ToHashSet();
        var offen = q.Comp.Items.Take(2).SelectMany((k, n) => k.Items.Select(i => (Item: i.Bild, Gewicht: n == 0 ? Carryteil : Tankteil))).Where(x => !amTeam.Contains(x.Item) && !lager.Contains(x.Item)).ToList();
        bool reserviert = teile.Count < Teilefuelle && q.Lage.Hp >= Notlage && q.Lage.Runde.Stage < Spaetspiel;
        bool Vergeben(string item, IReadOnlyList<string> rezept)
        {
            if (!reserviert || offen.Any(o => o.Item == item)) return false;
            var rest = teile.ToList();
            foreach (var teil in rezept) rest.Remove(teil);
            return offen.Where(o => buch.Rezept(o.Item) is { } plan && plan.Intersect(rezept).Any(a => rest.Count(x => x == a) < plan.Count(x => x == a))).Sum(o => o.Gewicht) >= Reserve;
        }
        double? Wert(LeserFigur f, string stamm, bool bauen)
        {
            if (f.Items.Any(i => buch.ZaehltAls(i) == stamm) || bauen && heilstopp && Antiheal.Ist(stamm, buch) || lehre.Item(f.Unit!, stamm) is not double w) return null;
            var g = lehre.Gewicht;
            var satz = saetze[f.Unit!].ToList();
            return w + (f.Items.Count switch { 0 => 0, 1 => g.Eins, _ => g.Zwei }) + g.Kosten * t.Kosten(f.Unit!) + g.Stern * (Math.Max(1, f.Sterne) - 1)
                + (satz.Any(l => l.Contains(stamm)) ? g.Satz : 0) + (satz.Count > 0 ? g.Satzunit : 0) + (t.Ende.Contains(f.Unit!) ? g.Ende : 0)
                + (!senkt && senkung.Contains(stamm) ? q.Lage.Runde.Stage >= 4 ? Senkungspflicht : Senkungswert : 0) - (ItemSperre.Erlaubt(f.Unit!, stamm, q.Comp, t.Store.Strategie) ? 0 : Fremditem);
        }
        var wahl = lager.Where(i => !buch.IstKomponente(i) && buch.Rezept(buch.ZaehltAls(i)) is { Count: 2 }).Distinct().Select(i => (Item: i, Teile: (IReadOnlyList<string>)[], Fest: false))
            .Concat(buch.Alle.Where(i => i.Aus is { Count: 2 } && teile.Count >= 2).Where(i => { var rest = teile.ToList(); return i.Aus!.All(rest.Remove); })
                .Select(i => (Item: i.Bild, Teile: (IReadOnlyList<string>)i.Aus!, Fest: Vergeben(i.Bild, i.Aus!))));
        return wahl.SelectMany(w => traeger.Select(f => (w, f, Wert: Wert(f, buch.ZaehltAls(w.Item), w.Teile.Count > 0)))).Where(x => x.Wert is not null)
            .Select(x => new Bauplan(x.w.Item, x.w.Teile, x.f.Unit!, x.Wert!.Value, x.w.Fest))
            .OrderByDescending(x => x.Wert).ThenBy(x => x.Item, StringComparer.Ordinal).ThenBy(x => x.Unit, StringComparer.Ordinal).ToList();
    }

    private static ZugHalten? Halten(ZugFrage q, Tisch t, IReadOnlyList<LeserFigur> brett)
    {
        if (q.Stand is null || q.ItemRat is null) return null;
        var buch = t.Store.Items;
        var lager = q.Items?.Lager ?? [];
        var da = brett.SelectMany(f => f.Items).Concat(lager).Select(buch.ZaehltAls).ToHashSet();
        return q.Comp.Items.Take(2).SelectMany(k => k.Items.Select(i => (Kit: k, Item: i, Rezept: buch.Rezept(i.Bild))))
            .Where(x => x.Rezept is { Count: 2 } && !da.Contains(x.Item.Bild))
            .Select(x => (x.Kit, x.Item, Habe: x.Rezept!.FirstOrDefault(lager.Contains), x.Rezept))
            .Where(x => x.Habe is not null)
            .Select(x => new ZugHalten(x.Item, x.Habe!, x.Rezept![0] == x.Habe ? x.Rezept[1] : x.Rezept[0], x.Kit.Unit)).FirstOrDefault();
    }

    private static ZugGold Gold(ZugFrage q, Tisch t, int gold, int danach)
    {
        var r = q.Rat;
        int feld = Feldzahl(q);
        bool Gesperrt(string b) => q.Gesperrt?.Contains(b) == true;
        bool Offen(string b) => t.Echt(b) && !Gesperrt(b) && (q.Lage.Stueck?.GetValueOrDefault(b) ?? 0) < 3;
        bool fehlt = r.Ziel.Unit.Length > 0 && r.Ziel.Habe < r.Ziel.Will && t.Echt(r.Ziel.Unit);
        var ziel = r.Ziel.Unit.Length == 0 ? null : fehlt && !Gesperrt(r.Ziel.Unit) ? r.Ziel.Unit
            : q.Comp.Items.Select(k => k.Unit.Bild).Concat(t.Ende.OrderByDescending(t.Kosten).ThenBy(b => b, StringComparer.Ordinal)).FirstOrDefault(b => Offen(b) && Engine.Chance(feld, t.Kosten(b)) >= Rollchance) ?? (fehlt ? r.Ziel.Unit : null);
        var bis = ziel is null ? null : t.Info(ziel);
        int sterne = bis is null ? 0 : ziel == r.Ziel.Unit ? BrettPlaner.Sterne(r.Ziel.Will) : 2;
        return (r.Zug == "ROLLEN" && ziel is null && r.Ziel.Unit.Length > 0 && !Engine.Notfall(q.Lage.Runde.Stage, q.Lage.Hp) ? "SPAREN" : r.Zug) switch
        {
            "LEVEL" => new ZugGold(GoldArt.Level, r.Noch, r.Ziellevel),
            "LEVEL_ROLLEN" => new ZugGold(GoldArt.LevelRollen, r.Boden, r.Ziellevel, bis, sterne),
            "ROLLEN" => new ZugGold(GoldArt.Rollen, r.Boden, null, bis, sterne),
            "XP_TEIL" when r.Teil > 0 => new ZugGold(GoldArt.Xp, r.Teil),
            _ => new ZugGold(GoldArt.Sparen, danach / 10 > gold / 10 && gold < 50 ? Math.Min(50, danach / 10 * 10) : EngineRat.Sparziel(r, danach), Dann: r.Fahrplan)
        };
    }

    private static GoldArt Art(string aktion) => aktion switch
    {
        "Rollen" => GoldArt.Rollen,
        "Leveln" => GoldArt.Level,
        _ => GoldArt.Sparen
    };

    private static GoldenerWeg Weg(Comp comp, int compIndex, int phaseIndex, IReadOnlyDictionary<string, int> da, bool offen, ZugGold ansage)
    {
        WegUnit Als(HexPlatz h) => new(new UnitInfo(h.Name, h.Bild, h.Kosten), h.Sterne ?? 1, da.ContainsKey(h.Bild));
        var schritte = new List<WegSchritt>();
        var vorher = new HashSet<string>();
        int jetzt = Math.Clamp(phaseIndex, 0, Math.Max(0, comp.Phasen.Count - 1));
        for (int i = 0; i < comp.Phasen.Count; i++)
        {
            var layout = comp.CurrentLayout(i);
            var neu = i == jetzt ? layout : layout.Where(h => !vorher.Contains(h.Bild)).ToList();
            schritte.Add(new WegSchritt(comp.Phasen[i].Ab, i == jetzt ? ansage.Level ?? layout.Count : layout.Count, i == jetzt ? ansage.Art : Art(comp.Phasen[i].Aktion), neu.Select(Als).ToList(), i < jetzt ? WegStand.Fertig : i == jetzt ? WegStand.Jetzt : WegStand.Kommt));
            vorher.UnionWith(layout.Select(h => h.Bild));
        }
        return new GoldenerWeg(compIndex, comp.Name, comp.Items.FirstOrDefault()?.Unit, schritte, comp.Board.Count(u => da.ContainsKey(u.Bild)), comp.Board.Count, offen);
    }
}
