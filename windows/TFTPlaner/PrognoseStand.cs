using System.Globalization;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record PrognosePunkt(
    [property: JsonPropertyName("runde")] string Runde,
    [property: JsonPropertyName("top4"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Top4 = null,
    [property: JsonPropertyName("sieg"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Sieg = null,
    [property: JsonPropertyName("platz"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Platz = null,
    [property: JsonPropertyName("chance"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Chance = null,
    [property: JsonPropertyName("gewonnen"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Gewonnen = null)
{
    public PrognosePunkt Mit(PrognosePunkt neu) => this with
    {
        Top4 = neu.Top4 ?? Top4, Sieg = neu.Sieg ?? Sieg, Platz = neu.Platz ?? Platz, Chance = neu.Chance ?? Chance, Gewonnen = neu.Gewonnen ?? Gewonnen
    };
}

public sealed record PrognoseGegner(int Spieler, string Name, double Chance);

public sealed record PrognoseZeile(int Spieler, string Name, int? Hp, int? Level, double Staerke, double? Top4, double? Sieg, double? Tod, bool Lebt);

public sealed record Prognose(
    Runde Runde,
    bool Kampfrunde,
    bool Markiert,
    IReadOnlyList<PrognoseGegner> Gegner,
    double? Gesamt,
    int? HpVerlust,
    double? Top4,
    double? Sieg,
    double? Platz,
    double? Top4BeiSieg,
    double? Top4BeiNiederlage,
    double? Tod,
    IReadOnlyList<PrognoseZeile> Lobby,
    IReadOnlyList<PrognosePunkt> Verlauf)
{
    public Prognose OhneKampf(Runde runde) => this with
    {
        Runde = runde, Kampfrunde = false, Gegner = [], Gesamt = null, HpVerlust = null, Top4BeiSieg = null, Top4BeiNiederlage = null, Tod = null
    };
}

public sealed record PrognoseKampf(Runde Runde, int Spieler, string Name, double Chance, bool Brett);

public sealed record PrognoseSpielerstand(string Name, IReadOnlyDictionary<int, int> Hp, IReadOnlyDictionary<int, int> Level);

public sealed record PrognoseLage(Runde Runde, IReadOnlyList<PrognoseSpielerstand> Spieler, IReadOnlyList<int> Marken)
{
    [JsonIgnore]
    public string Schluessel => Runde.Text + "|" + string.Join(",", Marken) + "|" + string.Join(";", Spieler.Select(s =>
        s.Name + ":" + string.Join(",", s.Hp.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")) + ":" + string.Join(",", s.Level.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))));
}

public static class PrognoseRegeln
{
    public const int Lesungen = 3, Namensversuche = 3, MindestKaempfe = 2, MindestZaehler = 300, Gegnerzeilen = 3, Wende = 8, Trefferkaempfe = 10;
    public static readonly Runde PartieAb = new(3, 1);
    public static readonly TimeSpan Listenpause = TimeSpan.FromSeconds(4);

    public static bool ListeFaellig(bool an, bool listeKommtSchon, GegnerPhase phase, int gelesen) =>
        an && !listeKommtSchon && phase is GegnerPhase.Planung or GegnerPhase.PlanungEnde && gelesen < Lesungen;
}

public sealed class PrognoseStand
{
    public const int Spieler = PrognoseModell.Spieler;
    private const double Namensschwelle = .7, Fremdschwelle = .5;

    private sealed class Eintrag
    {
        public readonly Dictionary<string, (string Text, int Mal)> Namen = [];
        public readonly SortedDictionary<int, Dictionary<int, int>> Hp = [], Level = [];
    }

    private Eintrag[] _spieler = Neu();
    private readonly SortedDictionary<int, bool> _zeichen = [];
    private List<int> _marken = [];
    private int _letzteRunde = -1;

    private static Eintrag[] Neu() => Enumerable.Range(0, Spieler).Select(_ => new Eintrag()).ToArray();

    public bool Leer => _letzteRunde < 0;
    public IReadOnlyList<int> Marken => _marken;

    public void Leeren()
    {
        _spieler = Neu();
        _zeichen.Clear();
        _marken = [];
        _letzteRunde = -1;
    }

    public bool NeueRunde(Runde runde)
    {
        if (PrognoseRunden.Index(runde) is not int i || i >= _letzteRunde) return false;
        Leeren();
        return true;
    }

    public IReadOnlyList<ListenZeile> Berichtigt(IReadOnlyList<ListenZeile> liste)
    {
        int ich = liste.Select((z, i) => (z, i)).Where(t => t.z.Eigen).Select(t => t.i).DefaultIfEmpty(-1).First();
        if (ich < 0 || liste[ich].Hp != 10) return liste;
        var andere = liste.Where(z => !z.Eigen && z.Hp is not null).Select(z => z.Hp!.Value).ToList();
        if (liste.Take(ich).Any(z => z.Hp < 100) || !andere.Any(h => h > 10) || Letzte(0) != 100 && andere.Any(h => h <= 0)) return liste;
        return liste.Select((z, i) => i == ich ? z with { Hp = 100 } : z).ToList();
    }

    public bool Lies(IReadOnlyList<ListenZeile> gelesen, Runde runde)
    {
        if (PrognoseRunden.Index(runde) is not int index || gelesen.Count != Spieler || gelesen.Count(z => z.Eigen) != 1 || gelesen.All(z => z.Hp is null)) return false;
        NeueRunde(runde);
        var liste = Berichtigt(gelesen);
        _letzteRunde = index;
        var wer = Zuordnen(liste);
        var marken = new List<int>();
        for (int k = 0; k < Spieler; k++)
        {
            if (wer[k] < 0) continue;
            var (z, p, e) = (liste[k], wer[k], _spieler[wer[k]]);
            if (p != 0 && Namensabgleich.Kurz(z.Name) is { Length: >= 2 } kurz && (e.Namen.Count == 0 || Aehnlichkeit(e, z.Name) >= Namensschwelle))
                e.Namen[kurz] = (z.Name, e.Namen.GetValueOrDefault(kurz).Mal + 1);
            if (z.Hp is int hp) Zaehle(e.Hp, index, Math.Max(0, hp));
            if (z.Level is int lv and >= 1 and <= 10) Zaehle(e.Level, index, lv);
            if (p != 0 && z.Marke) marken.Add(p);
            if (p == 0 && z.Sieg is bool sieg) _zeichen[index] = sieg;
        }
        _marken = marken.Order().ToList();
        return true;
    }

    private static void Zaehle(SortedDictionary<int, Dictionary<int, int>> wo, int runde, int wert)
    {
        if (!wo.TryGetValue(runde, out var zahlen)) wo[runde] = zahlen = [];
        zahlen[wert] = zahlen.GetValueOrDefault(wert) + 1;
    }

    private static int Haeufigste(Dictionary<int, int> zahlen) => zahlen.OrderByDescending(p => p.Value).ThenBy(p => p.Key).First().Key;

    private static double Aehnlichkeit(Eintrag e, string name) => e.Namen.Count == 0 ? 0 : e.Namen.Keys.Max(n => Namensabgleich.Aehnlich(name, n));

    private int Letzte(int p) => _spieler[p].Hp.Count > 0 ? Haeufigste(_spieler[p].Hp.Last().Value) : 100;

    private List<int> Kandidaten(IEnumerable<int> frei, int? hp)
    {
        if (hp is not int h) return [];
        var gleich = frei.Where(p => Letzte(p) == h).ToList();
        return gleich.Count > 0 ? gleich : frei.Where(p => Letzte(p) - h is >= 0 and <= 20).ToList();
    }

    private int[] Zuordnen(IReadOnlyList<ListenZeile> liste)
    {
        var wer = Enumerable.Repeat(-1, Spieler).ToArray();
        var frei = Enumerable.Range(1, Spieler - 1).ToList();
        int ich = Enumerable.Range(0, Spieler).First(k => liste[k].Eigen);
        wer[ich] = 0;
        var paare = (from k in Enumerable.Range(0, Spieler)
                     where k != ich && Namensabgleich.Kurz(liste[k].Name).Length >= 2
                     from p in frei
                     let wert = Aehnlichkeit(_spieler[p], liste[k].Name)
                     where wert >= Namensschwelle
                     orderby wert descending
                     select (k, p)).ToList();
        foreach (var (k, p) in paare)
            if (wer[k] < 0 && frei.Remove(p)) wer[k] = p;
        for (int k = 0; k < Spieler; k++)
        {
            if (wer[k] >= 0 || Namensabgleich.Kurz(liste[k].Name).Length < 2) continue;
            var neue = frei.Where(p => _spieler[p].Namen.Count == 0).ToList();
            if (neue.Count == 0 || frei.Any(p => Aehnlichkeit(_spieler[p], liste[k].Name) >= Fremdschwelle)) continue;
            var passt = Kandidaten(neue, liste[k].Hp);
            wer[k] = passt.Count > 0 ? passt[0] : neue[0];
            frei.Remove(wer[k]);
        }
        var offen = Enumerable.Range(0, Spieler).Where(k => wer[k] < 0).ToList();
        for (int durchgang = 0; durchgang < 2; durchgang++)
            foreach (var k in offen.ToList())
            {
                var kandidaten = offen.Count == 1 && frei.Count == 1 ? frei.ToList() : Kandidaten(frei, liste[k].Hp);
                if (kandidaten.Count != 1) continue;
                wer[k] = kandidaten[0];
                frei.Remove(wer[k]);
                offen.Remove(k);
            }
        return wer;
    }

    public string Name(int p) => _spieler[p].Namen.Count == 0 ? "" : _spieler[p].Namen.Values.MaxBy(v => v.Mal).Text;

    public int? Hp(int p) => _spieler[p].Hp.Count > 0 ? Letzte(p) : null;

    public IReadOnlyDictionary<int, int> HpVerlauf(int p) => _spieler[p].Hp.ToDictionary(e => e.Key, e => Haeufigste(e.Value));

    public IReadOnlyDictionary<int, int> LevelVerlauf(int p) => _spieler[p].Level.ToDictionary(e => e.Key, e => Haeufigste(e.Value));

    public PrognoseLage? Lage(Runde runde)
    {
        if (Leer || PrognoseRunden.Index(runde) is null) return null;
        return new PrognoseLage(runde, Enumerable.Range(0, Spieler).Select(p => new PrognoseSpielerstand(Name(p), HpVerlauf(p), LevelVerlauf(p))).ToList(), [.. _marken]);
    }

    public IReadOnlyList<ListenZeile> Namenliste => Enumerable.Range(1, Spieler - 1)
        .Where(p => Name(p).Length > 0 && Hp(p) is not 0)
        .Select(p => new ListenZeile(Name(p), Hp(p), _marken.Contains(p), false)).ToList();

    public int? Gegnerspieler(IReadOnlyList<string?> gelesen)
    {
        var lebend = _marken.Where(p => Hp(p) is not 0).ToList();
        if (Namensabgleich.Gegner(gelesen, Namenliste) is { } name && Enumerable.Range(1, Spieler - 1).FirstOrDefault(p => Name(p) == name) is > 0 and var i) return i;
        return lebend.Count == 1 ? lebend[0] : null;
    }

    public bool? Gewonnen(int index)
    {
        if (!PrognoseRunden.Kampf(index)) return null;
        var spaeter = _spieler[0].Hp.Keys.Concat(_zeichen.Keys).Where(k => k > index).Order().Cast<int?>().FirstOrDefault();
        if (spaeter is not int n || Enumerable.Range(index + 1, n - index - 1).Any(PrognoseRunden.Kampf)) return null;
        bool? zeichen = _zeichen.TryGetValue(n, out var z) ? z : null;
        if (!_spieler[0].Hp.TryGetValue(index, out var vor) || !_spieler[0].Hp.TryGetValue(n, out var nach)) return zeichen;
        return Haeufigste(nach) < Haeufigste(vor) ? false : zeichen ?? true;
    }

    public static GegnerBild? Startbrett(IEnumerable<GegnerBild> bilder) =>
        bilder.Where(b => b.Startbild && b.Gegner.Count >= StellungRegeln.MindestBalken && b.Eigene.Count > 0).MaxBy(b => b.Gegner.Count + b.Eigene.Count);

    public PrognoseKampf? Kampf(PrognoseModell modell, Runde runde, IReadOnlyList<string?> namen, GegnerBild? brett)
    {
        if (!StellungRegeln.Kampfrunde(runde) || PrognoseRunden.Index(runde) is not int n || Lage(runde) is not { } lage) return null;
        var ich = PrognoseModell.Zustand(lage.Spieler[0].Hp, lage.Spieler[0].Level, n, out var kaempfe);
        if (kaempfe < PrognoseRegeln.MindestKaempfe || ich[0] <= 0 || Gegnerspieler(namen) is not int g) return null;
        var er = PrognoseModell.Zustand(lage.Spieler[g].Hp, lage.Spieler[g].Level, n);
        if (er[0] <= 0) return null;
        double z0 = modell.Staerke(ich, runde.Stage), zj = modell.Staerke(er, runde.Stage);
        var meine = brett?.Eigene.Where(f => StellungRegeln.AufDemBrett(f.Row, f.Col)).ToList() ?? [];
        var seine = brett?.Gegner.Where(f => StellungRegeln.AufDemBrett(f.Row, f.Col)).ToList() ?? [];
        bool mitBrett = meine.Count > 0 && seine.Count > 0;
        return new PrognoseKampf(runde, g, lage.Spieler[g].Name, mitBrett ? modell.Brettchance(z0, zj, meine, seine) : PrognoseModell.Chance(z0, zj), mitBrett);
    }

    public static Prognose Rechne(PrognoseModell modell, PrognoseLage lage, IReadOnlyList<PrognosePunkt> verlauf, int faeden = 1, CancellationToken ct = default)
    {
        var r = lage.Runde;
        int n = PrognoseRunden.Index(r) ?? throw new ArgumentException(r.Text);
        var z = new double[Spieler][];
        var staerke = new double[Spieler];
        int meine = 0;
        for (int i = 0; i < Spieler; i++)
        {
            z[i] = PrognoseModell.Zustand(lage.Spieler[i].Hp, lage.Spieler[i].Level, n, out var k);
            if (i == 0) meine = k;
            staerke[i] = modell.Staerke(z[i], r.Stage);
        }
        var lebt = z.Select(x => x[0] > 0).ToArray();
        bool kampfrunde = StellungRegeln.Kampfrunde(r);
        var markiert = lage.Marken.Where(i => i > 0 && i < Spieler && lebt[i]).ToList();
        var moeglich = !kampfrunde ? [] : markiert.Count > 0 ? markiert : Enumerable.Range(1, Spieler - 1).Where(i => lebt[i]).ToList();
        var gegner = meine >= PrognoseRegeln.MindestKaempfe && lebt[0]
            ? moeglich.Select(i => new PrognoseGegner(i, lage.Spieler[i].Name, PrognoseModell.Chance(staerke[0], staerke[i]))).OrderBy(g => g.Chance).ToList()
            : [];
        bool partie = r.CompareTo(PrognoseRegeln.PartieAb) >= 0 && lebt[0] && lage.Spieler.All(s => s.Hp.Count > 0);
        int maske = moeglich.Aggregate(0, (m, i) => m | 1 << i);
        PrognoseSimulation Lauf(bool ohneTagesform) => modell.Spiele(z, r.Stage, r.Round, 1UL, maske, faeden: faeden, ct: ct, ohneTagesform: ohneTagesform);
        var sim = partie ? Lauf(false) : null;
        var (beiSieg, beiNiederlage) = sim is not null && kampfrunde
            ? PrognoseModell.Weiche(sim.Plaetze[0].Take(4).Sum(), Lauf(true), PrognoseRegeln.MindestZaehler)
            : (null, null);
        var lebende = Enumerable.Range(0, Spieler).Where(i => lebt[i]).ToList();
        double mittel = lebende.Count > 0 ? lebende.Average(i => staerke[i]) : 0;
        var zeilen = Enumerable.Range(0, Spieler).Select(i =>
        {
            var s = lage.Spieler[i];
            return new PrognoseZeile(i, s.Name,
                s.Hp.Count > 0 ? s.Hp.OrderBy(p => p.Key).Last().Value : null,
                s.Level.Count > 0 ? s.Level.OrderBy(p => p.Key).Last().Value : null,
                lebt[i] ? 1 / (1 + Math.Exp(mittel - staerke[i])) : 0,
                sim?.Plaetze[i].Take(4).Sum(),
                sim?.Plaetze[i][0],
                kampfrunde ? sim?.Tod[i] : null,
                lebt[i]);
        }).ToList();
        return new Prognose(r, kampfrunde, markiert.Count > 0, gegner,
            gegner.Count > 0 ? gegner.Average(g => g.Chance) : null,
            gegner.Count > 0 ? modell.Verlust(r.Stage) : null,
            zeilen[0].Top4,
            zeilen[0].Sieg,
            sim is null ? null : Enumerable.Range(0, Spieler).Sum(p => (p + 1) * sim.Plaetze[0][p]),
            beiSieg,
            beiNiederlage,
            kampfrunde ? sim?.Tod[0] : null,
            zeilen, verlauf);
    }
}

public sealed record Wendepunkt(Runde Runde, bool? Gewonnen, int Vorher, int Nachher);

public static class PrognoseAuswertung
{
    public static int Prozentzahl(double p) => (int)Math.Round(p * 100, MidpointRounding.AwayFromZero);

    public static IReadOnlyList<(Runde Runde, PrognosePunkt Punkt)> Geordnet(IEnumerable<PrognosePunkt?>? verlauf) =>
        (verlauf ?? []).Where(p => p?.Runde is not null).Select(p => (Runde: Runde.Parse(p!.Runde), Punkt: p!))
            .Where(t => t.Runde is not null).Select(t => (t.Runde!, t.Punkt)).OrderBy(t => t.Item1).ToList();

    public static IReadOnlyList<Wendepunkt> Wendepunkte(IEnumerable<PrognosePunkt?>? verlauf)
    {
        var mit = Geordnet(verlauf).Where(t => t.Punkt.Top4 is not null).ToList();
        return mit.Zip(mit.Skip(1), (a, b) => new Wendepunkt(a.Runde, a.Punkt.Gewonnen, Prozentzahl(a.Punkt.Top4!.Value), Prozentzahl(b.Punkt.Top4!.Value)))
            .Where(w => Math.Abs(w.Nachher - w.Vorher) >= PrognoseRegeln.Wende)
            .OrderByDescending(w => Math.Abs(w.Nachher - w.Vorher)).Take(3).OrderBy(w => w.Runde).ToList();
    }

    public static (int Richtig, int Gesamt) Trefferquote(IEnumerable<Partie> partien)
    {
        var alle = partien.SelectMany(p => p.Prognose ?? []).Where(p => p is { Chance: double c, Gewonnen: not null } && c != .5).ToList();
        return (alle.Count(p => p.Chance > .5 == p.Gewonnen), alle.Count);
    }

    public static int? Veraenderung(IEnumerable<PrognosePunkt?>? verlauf, Runde runde, double top4)
    {
        if (Geordnet(verlauf).LastOrDefault(t => t.Punkt.Top4 is not null && t.Runde.CompareTo(runde) < 0).Punkt is not { Top4: double vorher }) return null;
        int d = Prozentzahl(top4) - Prozentzahl(vorher);
        return Math.Abs(d) >= 3 ? d : null;
    }
}

public static class PrognoseTexte
{
    private static string T(string de, string en, AppLanguage lang) => Lang.T(de, en, lang);

    public static string Prozent(double p, AppLanguage lang, bool laufend = true)
    {
        int n = PrognoseAuswertung.Prozentzahl(p);
        var zeichen = lang == AppLanguage.De ? " %" : "%";
        if (laufend && n <= 0) return "<1" + zeichen;
        if (laufend && n >= 100) return ">99" + zeichen;
        return n.ToString(CultureInfo.InvariantCulture) + zeichen;
    }

    public static string Titel(AppLanguage lang) => T("Gewinnchance", "Win chance", lang);
    public static string Schalter(AppLanguage lang) => T("Gewinnchancen", "Win chances", lang);
    public static string Hinweis(AppLanguage lang) => T(
        "Gelernt aus 158 Partien sehr starker Spieler. In deiner Lobby kann es abweichen.",
        "Learned from 158 games of very strong players. Your lobby may differ.", lang);
    public static string Reiter(AppLanguage lang) => T("Chancen", "Odds", lang);
    public static string Spieler(int index, string name, AppLanguage lang) =>
        index == 0 ? T("Du", "You", lang) : name.Length > 0 ? name : T($"Spieler {index + 1}", $"Player {index + 1}", lang);
    public static string Zufaellig(AppLanguage lang) => T("Zufälliger Gegner", "Random opponent", lang);
    public static string Platz1(double p, AppLanguage lang) => T("Platz 1: ", "1st: ", lang) + Prozent(p, lang);
    public static string NachSieg(double top4, AppLanguage lang) =>
        T($"Nach Sieg: {Prozent(top4, lang)} Top 4", $"After a win: {Prozent(top4, lang)} top 4", lang);
    public static string NachNiederlage(double top4, int? hp, AppLanguage lang) =>
        T($"Nach Niederlage: {Prozent(top4, lang)} Top 4", $"After a loss: {Prozent(top4, lang)} top 4", lang)
        + (hp is int h ? T($", etwa {h} HP weniger", $", about {h} HP less", lang) : "");
    public static string Kostet(int hp, AppLanguage lang) => T($"Niederlage kostet etwa {hp} HP", $"A loss costs about {hp} HP", lang);
    public static IReadOnlyList<(bool Sieg, string Satz)> Ausgaenge(Prognose p, AppLanguage lang) =>
        Weichen(p) ? [(true, NachSieg(p.Top4BeiSieg!.Value, lang)), (false, NachNiederlage(p.Top4BeiNiederlage!.Value, p.HpVerlust, lang))]
        : p.HpVerlust is int hp ? [(false, Kostet(hp, lang))] : [];
    public static string Gefahr(double tod, AppLanguage lang) =>
        T($"{Prozent(tod, lang)} Gefahr, jetzt auszuscheiden", $"{Prozent(tod, lang)} risk of going out now", lang);
    public static string AbDreiEins(AppLanguage lang) => T("Partiechancen ab 3-1", "Match odds from 3-1", lang);
    public static string Kampf(string name, double chance, AppLanguage lang) =>
        T($"Kampf gegen {name}: {Prozent(chance, lang)}", $"Fight against {name}: {Prozent(chance, lang)}", lang);
    public static string Veraenderung(int punkte) => (punkte > 0 ? "▲ " : "▼ ") + Math.Abs(punkte).ToString(CultureInfo.InvariantCulture);

    public static bool Weichen(Prognose p) => p is { Top4BeiSieg: double s, Top4BeiNiederlage: double n }
        && Math.Abs(PrognoseAuswertung.Prozentzahl(s) - PrognoseAuswertung.Prozentzahl(n)) >= 4;

    public static bool Gefaehrlich(Prognose p) => p.Tod is >= .05;

    public static string Schmal(Prognose p, PrognoseKampf? kampf, AppLanguage lang)
    {
        var teile = new List<string>();
        if (p.Top4 is double top4) teile.Add($"Top 4 {Prozent(top4, lang)}");
        if (kampf is not null) teile.Add($"{Spieler(kampf.Spieler, kampf.Name, lang)} {Prozent(kampf.Chance, lang)}");
        else if (p.Markiert && p.Gegner.Count > 0) teile.Add($"{Spieler(p.Gegner[0].Spieler, p.Gegner[0].Name, lang)} {Prozent(p.Gegner[0].Chance, lang)}");
        else if (p.Gesamt is double g) teile.Add($"{Zufaellig(lang)} {Prozent(g, lang)}");
        return teile.Count > 0 ? string.Join(" · ", teile) : AbDreiEins(lang);
    }

    public static string Wende(Wendepunkt w, AppLanguage lang)
    {
        var ausgang = w.Gewonnen switch { true => T("Sieg, ", "win, ", lang), false => T("Niederlage, ", "loss, ", lang), _ => "" };
        return T($"{w.Runde.Text}: {ausgang}Top 4 von {Prozent(w.Vorher / 100.0, lang, false)} auf {Prozent(w.Nachher / 100.0, lang, false)}",
            $"{w.Runde.Text}: {ausgang}top 4 from {Prozent(w.Vorher / 100.0, lang, false)} to {Prozent(w.Nachher / 100.0, lang, false)}", lang);
    }

    public static string Treffer(int richtig, int gesamt, AppLanguage lang) =>
        T($"Trefferquote in deinen Partien: {richtig} von {gesamt} Kämpfen", $"Called right in your matches: {richtig} of {gesamt} fights", lang);

    public static string Leer(AppLanguage lang) => T(
        "Hier steht etwas, sobald deine Partie bei laufender Leiste 3-1 erreicht.",
        "This fills up once your match reaches 3-1 with the overlay running.", lang);
}
