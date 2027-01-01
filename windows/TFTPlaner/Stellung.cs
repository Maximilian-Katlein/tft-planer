using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public enum GegnerPhase { Unklar, Planung, PlanungEnde, Kampf }

public readonly record struct BildPunkt(int X, int Y);

public readonly record struct GegnerBlick(GegnerPhase Phase, int RoteBalken, bool ImSpiel = true, bool Start = false)
{
    private readonly IReadOnlyList<BildPunkt>? _rote;
    public IReadOnlyList<BildPunkt> Rote { get => _rote ?? []; init => _rote = value; }

    public bool Equals(GegnerBlick b) => (Phase, RoteBalken, ImSpiel, Start) == (b.Phase, b.RoteBalken, b.ImSpiel, b.Start) && Rote.SequenceEqual(b.Rote);
    public override int GetHashCode() => HashCode.Combine(Phase, RoteBalken, ImSpiel, Start, Rote.Count);
}

public sealed record LeserFigur(string? Unit, int Sterne, IReadOnlyList<string> Items, int Row, int Col, double Sicher, IReadOnlyList<UnitWert>? Moeglich = null);

public readonly record struct UnitWert(string Unit, double Wert);

public sealed record ListenZeile(string Name, int? Hp, bool Marke, bool Eigen, int? Level = null, bool? Sieg = null);

public sealed record GegnerBild(GegnerPhase Phase, IReadOnlyList<LeserFigur> Eigene, IReadOnlyList<LeserFigur> Gegner, IReadOnlyList<ListenZeile> Liste, string? Gegnername = null, int? GegnerLevel = null, bool Startbild = true)
{
    public IReadOnlyList<BankFigur> Bank { get; init; } = [];
    public bool Ruhig { get; init; } = true;
    public bool? Frei { get; init; }
}

public interface IGegnerLeser
{
    GegnerBlick Blick(Pixelbild bild, NormRect inhalt);
    GegnerBild? Lies(Pixelbild bild, NormRect inhalt, bool eigene, bool gegner);
    string? Name(Pixelbild bild, NormRect inhalt, IReadOnlyList<ListenZeile> liste);
    IReadOnlyList<ListenZeile>? Liste(Pixelbild bild, NormRect inhalt) => null;
    TafelFigur? Tafel(Pixelbild bild, NormRect inhalt) => null;
}

public sealed record StellungUnit(
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("sterne")] int Sterne,
    [property: JsonPropertyName("items")] IReadOnlyList<string> Items,
    [property: JsonPropertyName("row")] int Row,
    [property: JsonPropertyName("col")] int Col,
    [property: JsonPropertyName("fest")] bool Fest = false);

public sealed record StellungIch(
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("hp")] int Hp,
    [property: JsonPropertyName("gold")] int Gold,
    [property: JsonPropertyName("augments")] IReadOnlyList<string> Augments,
    [property: JsonPropertyName("units")] IReadOnlyList<StellungUnit> Units);

public sealed record StellungGegner(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("gewicht")] double Gewicht,
    [property: JsonPropertyName("alter")] int Alter,
    [property: JsonPropertyName("bekannt")] bool Bekannt,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("units")] IReadOnlyList<StellungUnit> Units);

public sealed record StellungAnfrage(
    [property: JsonPropertyName("nr")] int Nr,
    [property: JsonPropertyName("stage")] int Stage,
    [property: JsonPropertyName("round")] int Round,
    [property: JsonPropertyName("budgetMs")] int BudgetMs,
    [property: JsonPropertyName("samen")] int Samen,
    [property: JsonPropertyName("maxZuege")] int MaxZuege,
    [property: JsonPropertyName("ich")] StellungIch Ich,
    [property: JsonPropertyName("gegner")] IReadOnlyList<StellungGegner> Gegner)
{
    public string Json() => JsonSerializer.Serialize(this);
}

public sealed record StellungQuote(
    [property: JsonPropertyName("quote")] double Quote,
    [property: JsonPropertyName("n")] int N,
    [property: JsonPropertyName("je")] Dictionary<string, double>? Je = null);

public sealed record StellungZug(
    [property: JsonPropertyName("unit")] int Unit,
    [property: JsonPropertyName("von")] int[]? Von,
    [property: JsonPropertyName("nach")] int[]? Nach,
    [property: JsonPropertyName("tausch")] int? Tausch = null);

public sealed record StellungAntwort(
    [property: JsonPropertyName("art")] string Art,
    [property: JsonPropertyName("nr")] int Nr,
    [property: JsonPropertyName("ms")] double Ms = 0,
    [property: JsonPropertyName("kaempfe")] double Kaempfe = 0,
    [property: JsonPropertyName("vorher")] StellungQuote? Vorher = null,
    [property: JsonPropertyName("nachher")] StellungQuote? Nachher = null,
    [property: JsonPropertyName("zuege")] IReadOnlyList<StellungZug>? Zuege = null,
    [property: JsonPropertyName("sicher")] bool Sicher = false,
    [property: JsonPropertyName("ohne")] IReadOnlyList<JsonElement>? Ohne = null)
{
    public const string Zwischen = "zwischen", Fertig = "fertig", Fehler = "fehler";

    public static StellungAntwort? Lies(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        try { return JsonSerializer.Deserialize<StellungAntwort>(text) is { Art: not null } a ? a : null; }
        catch (JsonException) { return null; }
    }
}

public sealed record GegnerBrett(string Name, IReadOnlyList<StellungUnit> Units, int Level, Runde Runde);

public static class StellungRegeln
{
    public const int Reihen = 4, Spalten = 7, BudgetMs = 1800, Samen = 1, MaxZuege = 3, BilderJeKampf = 3, MindestBalken = 3, FeldAlter = 3;

    public const string Unbekannt = "?";

    public static bool Kampfrunde(Runde r) => r.Stage >= 2 && r.Round is not (4 or 7);

    public static int Abstand(Runde von, Runde bis) => Math.Max(0, (bis.Stage - von.Stage) * 7 + bis.Round - von.Round);

    public static int Kerne(int prozessoren) => Math.Clamp(prozessoren - 2, 1, 4);

    public static bool AufDemBrett(int row, int col) => row is >= 0 and < Reihen && col is >= 0 and < Spalten;
}

public static class Namensabgleich
{
    public static string Kurz(string? name) => new((name ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static double Aehnlich(string? a, string? b)
    {
        string x = Kurz(a), y = Kurz(b);
        if (x.Length == 0 || y.Length == 0) return 0;
        if (x == y) return 1;
        if (Math.Min(x.Length, y.Length) < 3) return 0;
        var zeile = Enumerable.Range(0, y.Length + 1).ToArray();
        for (int i = 1; i <= x.Length; i++)
        {
            int schraeg = zeile[0];
            zeile[0] = i;
            for (int j = 1; j <= y.Length; j++)
            {
                int oben = zeile[j];
                zeile[j] = Math.Min(Math.Min(zeile[j] + 1, zeile[j - 1] + 1), schraeg + (x[i - 1] == y[j - 1] ? 0 : 1));
                schraeg = oben;
            }
        }
        return 1 - zeile[y.Length] / (double)Math.Max(x.Length, y.Length);
    }

    public static string? Bester(string? gelesen, IEnumerable<string> namen, double mindest)
    {
        var rang = namen.Distinct().Select(n => (Name: n, Wert: Aehnlich(gelesen, n))).Where(t => t.Wert >= mindest).OrderByDescending(t => t.Wert).Take(2).ToList();
        return rang.Count == 1 || rang.Count == 2 && rang[0].Wert > rang[1].Wert ? rang[0].Name : null;
    }

    public static string? Gegner(IReadOnlyList<string?> gelesen, IReadOnlyList<ListenZeile> zeilen)
    {
        var fremde = zeilen.Where(z => !z.Eigen && z.Hp is not 0 && Kurz(z.Name).Length > 0).ToList();
        var markiert = fremde.Where(z => z.Marke).Select(z => z.Name).ToList();
        var lesbar = gelesen.Where(n => Kurz(n).Length >= 2).ToList();
        foreach (var (namen, mindest) in new[] { (markiert, 0.6), (fremde.Select(z => z.Name).ToList(), markiert.Count > 0 ? 0.8 : 0.7) })
            if (lesbar.Select(n => Bester(n, namen, mindest)).OfType<string>().GroupBy(n => n).OrderByDescending(g => g.Count()).FirstOrDefault() is { } treffer) return treffer.Key;
        return markiert.Count == 1 ? markiert[0] : null;
    }
}

public sealed class Gegnergedaechtnis
{
    private readonly Dictionary<string, GegnerBrett> _bretter = [];

    public int Stand { get; private set; }
    public IReadOnlyCollection<GegnerBrett> Bretter => _bretter.Values;

    public static IReadOnlyList<StellungUnit> Mische(IReadOnlyList<IReadOnlyList<LeserFigur>> bilder)
    {
        var gueltig = bilder.Select(b => b.Where(f => f.Unit is not null && StellungRegeln.AufDemBrett(f.Row, f.Col)).ToList()).ToList();
        var hoechstens = gueltig.SelectMany(b => b.GroupBy(f => f.Unit!).Select(g => (g.Key, Zahl: g.Count())))
            .GroupBy(t => t.Key).ToDictionary(g => g.Key, g => g.Max(t => t.Zahl));
        var felder = gueltig.SelectMany((b, i) => b.Select(f => (Figur: f, Bild: i)))
            .GroupBy(t => (t.Figur.Row, t.Figur.Col))
            .Select(g =>
            {
                var beste = g.OrderByDescending(t => t.Figur.Sicher).ThenBy(t => t.Bild).First().Figur;
                var gleiche = g.Where(t => t.Figur.Unit == beste.Unit).ToList();
                var items = gleiche.Select(t => t.Figur.Items).OrderByDescending(x => x.Count).First();
                var sterne = beste.Sterne > 0 ? beste.Sterne : gleiche.Max(t => t.Figur.Sterne);
                return (Unit: new StellungUnit(beste.Unit!, Math.Clamp(sterne, 1, 3), items.Take(3).ToList(), beste.Row, beste.Col), Zuerst: gleiche.Min(t => t.Bild), beste.Sicher);
            });
        var erkannt = felder.GroupBy(f => f.Unit.Unit)
            .SelectMany(g => g.OrderBy(f => f.Zuerst).ThenByDescending(f => f.Sicher).Take(hoechstens[g.Key]))
            .Select(f => f.Unit).ToList();
        var offen = (bilder.Count > 0 ? bilder[0] : [])
            .Where(f => f.Unit is null && StellungRegeln.AufDemBrett(f.Row, f.Col) && !erkannt.Any(u => u.Row == f.Row && u.Col == f.Col))
            .Select(f => new StellungUnit(StellungRegeln.Unbekannt, Math.Clamp(f.Sterne, 1, 3), f.Items.Take(3).ToList(), f.Row, f.Col));
        return erkannt.Concat(offen).OrderBy(u => u.Row).ThenBy(u => u.Col).ToList();
    }

    public GegnerBrett? Merke(IReadOnlyList<GegnerBild> bilder, IReadOnlyList<ListenZeile> marken, Runde runde)
    {
        if (bilder.Count == 0) return null;
        var zeilen = marken.Count > 0 ? marken : bilder.Select(b => b.Liste).FirstOrDefault(l => l.Count > 0) ?? [];
        if (Namensabgleich.Gegner(bilder.Select(b => b.Gegnername).ToList(), zeilen) is not { } name) return null;
        var units = Mische(bilder.Select(b => b.Gegner).ToList());
        if (units.All(u => u.Unit == StellungRegeln.Unbekannt)) return null;
        var level = bilder.Select(b => b.GegnerLevel).FirstOrDefault(l => l is > 0) ?? units.Count;
        var brett = new GegnerBrett(name, units, Math.Clamp(Math.Max(level, units.Count), 1, 10), runde);
        if (Schluessel(name) is { } alt) _bretter.Remove(alt);
        _bretter[Namensabgleich.Kurz(name)] = brett;
        Stand++;
        return brett;
    }

    private string? Schluessel(string name)
    {
        var kurz = Namensabgleich.Kurz(name);
        return _bretter.ContainsKey(kurz) ? kurz : Namensabgleich.Bester(kurz, _bretter.Keys, 0.8);
    }

    public GegnerBrett? Finde(string name) => Schluessel(name) is { } k ? _bretter[k] : null;

    public void Leere()
    {
        if (_bretter.Count == 0) return;
        _bretter.Clear();
        Stand++;
    }

    public static IReadOnlyList<ListenZeile> Moegliche(IReadOnlyList<ListenZeile> liste)
    {
        var lebend = liste.Where(z => !z.Eigen && z.Hp is not 0 && Namensabgleich.Kurz(z.Name).Length > 0).ToList();
        var markiert = lebend.Where(z => z.Marke).ToList();
        return markiert.Count > 0 ? markiert : lebend;
    }
}

public static class StellungFeld
{
    public const int Anzahl = 4;

    private static int Deckel(Runde r, int kosten) => r.Stage <= 2 ? (kosten <= 2 ? 2 : 1) : r.Stage == 3 || r.Stage == 4 && kosten >= 4 ? 2 : 3;

    public static IReadOnlyList<StellungGegner> Aus(Plan? alle, Runde runde, Rang rang, int anzahl = Anzahl)
    {
        if (alle is null) return [];
        double Schnitt(Comp c) => double.TryParse(c.AverageFor(rang), NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 0;
        return alle.Comps.Select(c => (Comp: c, Wert: Schnitt(c))).Where(t => t.Wert > 0).OrderBy(t => t.Wert).Take(anzahl)
            .Select((t, i) =>
            {
                var phase = t.Comp.IndexForRound(runde);
                var halter = (phase < t.Comp.Phasen.Count ? t.Comp.Phasen[phase].Halter : null) ?? t.Comp.Items;
                var units = t.Comp.CurrentLayout(phase).Select(h => new StellungUnit(h.Bild, Math.Clamp(h.Sterne ?? 2, 1, Deckel(runde, h.Kosten)),
                    halter.FirstOrDefault(k => k.Unit.Bild == h.Bild)?.Items.Take(3).Select(x => x.Bild).ToList() ?? [], h.Row, h.Col)).ToList();
                return new StellungGegner($"f{i + 1}", 1, StellungRegeln.FeldAlter, true, Math.Clamp(units.Count, 1, 10), units);
            }).Where(g => g.Units.Count > 0).ToList();
    }
}

public sealed record StellungUmfeld(Runde Runde, int? Level, int? Hp, int? Gold, IReadOnlyList<string> Augments, bool Merken, IReadOnlyList<StellungGegner> Feld, bool Rechnen = true);

public sealed record StellungPfeil(int Nr, string Unit, int Row, int Col, int ZielRow, int ZielCol, bool Tausch);

public sealed record StellungRivale(string Name, IReadOnlyList<StellungUnit> Units, IReadOnlyList<StellungUnit> Staerkste, StellungUnit? Traeger, Runde? Aus)
{
    public bool Bekannt => Units.Count > 0;

    public static (double X, int Y) Platz(StellungUnit u) => (6 - u.Col + (u.Row % 2 == 0 ? 0.5 : 0), 3 - u.Row);
}

public sealed record StellungKarte(IReadOnlyList<StellungRivale> Rivalen)
{
    [JsonIgnore]
    public string Schluessel => JsonSerializer.Serialize(this);
}

public sealed record StellungRat(IReadOnlyList<StellungPfeil> Pfeile, bool GegenFeld)
{
    public bool Passt => Pfeile.Count == 0;

    [JsonIgnore]
    public string Schluessel => JsonSerializer.Serialize(this);
}

public static class StellungZuege
{
    public static List<LeserFigur> Ergaenzt(IEnumerable<LeserFigur> jetzt, IReadOnlyList<LeserFigur> vorher) => jetzt.Select(f =>
        f.Unit is null && vorher.FirstOrDefault(v => v.Row == f.Row && v.Col == f.Col && v.Unit is not null) is { } v && (f.Sterne <= 0 || v.Sterne <= 0 || f.Sterne == v.Sterne)
            ? f with { Unit = v.Unit, Sterne = f.Sterne > 0 ? f.Sterne : v.Sterne, Items = f.Items.Count < v.Items.Count ? v.Items : f.Items }
            : f).ToList();

    private static bool Gleich(LeserFigur f, StellungUnit u) => f.Unit == u.Unit && (f.Sterne <= 0 || Math.Clamp(f.Sterne, 1, 3) == u.Sterne);

    public static bool Gueltig(StellungZug z, int units) =>
        z.Unit >= 0 && z.Unit < units && z.Nach is { Length: 2 } n && StellungRegeln.AufDemBrett(n[0], n[1]) && z.Von is { Length: 2 };

    public static IReadOnlyList<StellungPfeil> Offen(IReadOnlyList<StellungZug> zuege, IReadOnlyList<StellungUnit> gefragt, IReadOnlyList<LeserFigur> jetzt)
    {
        var pfeile = new List<StellungPfeil>();
        var gueltig = zuege.Where(z => Gueltig(z, gefragt.Count)).Take(StellungRegeln.MaxZuege).ToList();
        var ziele = gueltig.Select(z => (z.Nach![0], z.Nach[1])).ToHashSet();
        var vergeben = new HashSet<(int, int)>();
        for (int i = 0; i < gueltig.Count; i++)
        {
            var z = gueltig[i];
            if (gueltig.Take(i).Any(v => v.Tausch == z.Unit && v.Von![0] == z.Nach![0] && v.Von[1] == z.Nach[1])) continue;
            var u = gefragt[z.Unit];
            var (zr, zc) = (z.Nach![0], z.Nach[1]);
            var dort = jetzt.FirstOrDefault(f => f.Row == zr && f.Col == zc);
            if (dort is not null && (dort.Unit is null || Gleich(dort, u))) continue;
            var hier = jetzt.FirstOrDefault(f => Gleich(f, u) && f.Row == z.Von![0] && f.Col == z.Von[1] && !vergeben.Contains((f.Row, f.Col)))
                ?? jetzt.FirstOrDefault(f => Gleich(f, u) && !ziele.Contains((f.Row, f.Col)) && !vergeben.Contains((f.Row, f.Col)));
            if (hier is null) continue;
            vergeben.Add((hier.Row, hier.Col));
            pfeile.Add(new StellungPfeil(i + 1, u.Unit, hier.Row, hier.Col, zr, zc, dort is not null));
        }
        return pfeile;
    }

    public static bool Getan(IReadOnlyList<StellungZug> zuege, IReadOnlyList<StellungUnit> gefragt, IReadOnlyList<LeserFigur> jetzt) =>
        zuege.Where(z => Gueltig(z, gefragt.Count)).Take(StellungRegeln.MaxZuege).ToList() is { Count: > 0 } gueltig
        && gueltig.All(z => jetzt.Any(f => f.Row == z.Nach![0] && f.Col == z.Nach[1] && Gleich(f, gefragt[z.Unit])));

    public static IReadOnlyList<LeserFigur> Ziel(IReadOnlyList<LeserFigur> jetzt, IReadOnlyList<StellungPfeil> pfeile)
    {
        var felder = jetzt.GroupBy(f => (f.Row, f.Col)).ToDictionary(g => g.Key, g => g.First());
        foreach (var p in pfeile)
        {
            if (!felder.Remove((p.Row, p.Col), out var hier)) continue;
            if (felder.Remove((p.ZielRow, p.ZielCol), out var dort)) felder[(p.Row, p.Col)] = dort with { Row = p.Row, Col = p.Col };
            felder[(p.ZielRow, p.ZielCol)] = hier with { Row = p.ZielRow, Col = p.ZielCol };
        }
        return felder.Values.OrderBy(f => f.Row).ThenBy(f => f.Col).ToList();
    }
}

public sealed class StellungStand(Func<string, int> kosten)
{
    private readonly List<GegnerBild> _kampf = [];
    private IReadOnlyList<ListenZeile> _liste = [];
    private IReadOnlyList<LeserFigur> _eigene = [];
    private Runde? _runde;
    private string? _gelesen;
    private string? _gerechnet;
    private int _nr;
    private StellungAnfrage? _anfrage;
    private StellungAnfrage? _beantwortet;
    private StellungAntwort? _antwort;
    private bool _gegenFeld;
    private bool _inPlanung;
    private bool _offenGegenFeld;
    private bool _geraten;
    private bool _gemerkt;
    private IReadOnlyList<GegnerBild> _namenlos = [];

    public bool NameFehlt => _namenlos.Count > 0;

    public IReadOnlyList<ListenZeile> Namenliste =>
        Gegnergedaechtnis.Moegliche(_liste.Count > 0 ? _liste : _namenlos.Select(b => b.Liste).FirstOrDefault(l => l.Count > 0) ?? []).ToList();

    public Gegnergedaechtnis Gedaechtnis { get; } = new();
    public bool KampfGelesen => _gemerkt;

    public StellungRat? Rat
    {
        get
        {
            if (_antwort is null || _beantwortet is null) return null;
            if (_antwort is not { Sicher: true, Zuege: { Count: > 0 } zuege }) return new StellungRat([], _gegenFeld);
            var pfeile = Pfeile();
            if (TFTPlaner.Stellung.StoertGargoyle(pfeile, _eigene)) return new StellungRat([], _gegenFeld);
            return pfeile.Count > 0 || StellungZuege.Getan(zuege, _beantwortet.Ich.Units, _eigene) ? new StellungRat(pfeile, _gegenFeld) : null;
        }
    }

    public StellungKarte? Karte
    {
        get
        {
            if (!_inPlanung) return null;
            var naechste = Gegnergedaechtnis.Moegliche(_liste).Where(z => z.Marke).Select(z => Rivale(z.Name, Gedaechtnis.Finde(z.Name))).ToList();
            return naechste.Any(r => r.Bekannt) ? new StellungKarte(naechste) : null;
        }
    }

    private IReadOnlyList<StellungPfeil> Pfeile() =>
        _antwort is { Sicher: true, Zuege: { Count: > 0 } z } && _beantwortet is not null ? StellungZuege.Offen(z, _beantwortet.Ich.Units, _eigene) : [];

    public IReadOnlyList<LeserFigur>? Vorrang => _geraten && _antwort is not null ? StellungZuege.Ziel(_eigene, Pfeile()) : null;

    public void NeueRunde(Runde runde)
    {
        if (runde == _runde) return;
        Abschliessen();
        _runde = runde;
        _gemerkt = false;
        _kampf.Clear();
        _namenlos = [];
        _liste = [];
        _gelesen = null;
        _gerechnet = null;
        Verwerfe();
    }

    public void Verwerfe()
    {
        _anfrage = null;
        _beantwortet = null;
        _antwort = null;
        _geraten = false;
        _inPlanung = false;
    }

    public void NeuRechnen()
    {
        _gerechnet = null;
        _anfrage = null;
    }

    public void Vergiss()
    {
        _runde = null;
        _gemerkt = false;
        _kampf.Clear();
        _namenlos = [];
        _liste = [];
        _eigene = [];
        _gelesen = null;
        _gerechnet = null;
        Gedaechtnis.Leere();
        Verwerfe();
    }

    public StellungAnfrage? Planung(GegnerBild bild, StellungUmfeld umfeld)
    {
        NeueRunde(umfeld.Runde);
        Abschliessen();
        _inPlanung = true;
        if (umfeld.Merken && bild.Liste.Count > 0) _liste = bild.Liste;
        if (!umfeld.Merken) _liste = [];
        if (!umfeld.Rechnen) return null;
        _eigene = StellungZuege.Ergaenzt(bild.Eigene.Where(f => StellungRegeln.AufDemBrett(f.Row, f.Col)), _eigene);
        var units = _eigene.OrderBy(f => f.Row).ThenBy(f => f.Col)
            .Select(f => new StellungUnit(f.Unit ?? StellungRegeln.Unbekannt, Math.Clamp(f.Sterne, 1, 3), f.Items.Take(3).ToList(), f.Row, f.Col)).ToList();
        if (_eigene.All(f => f.Unit is null) || !StellungRegeln.Kampfrunde(umfeld.Runde)) return null;
        var signatur = Signatur(units, umfeld);
        bool gleich = signatur == _gelesen;
        _gelesen = signatur;
        if (!gleich || signatur == _gerechnet) return null;
        var (gegner, gegenFeld) = Gegner(umfeld);
        if (gegner.All(g => g.Units.Count == 0)) return null;
        _gerechnet = signatur;
        _offenGegenFeld = gegenFeld;
        var ich = new StellungIch(Math.Clamp(umfeld.Level ?? units.Count, 1, 10), umfeld.Hp ?? 100, umfeld.Gold ?? 0, umfeld.Augments, units);
        return _anfrage = new StellungAnfrage(++_nr, umfeld.Runde.Stage, umfeld.Runde.Round, StellungRegeln.BudgetMs, StellungRegeln.Samen, StellungRegeln.MaxZuege, ich, gegner);
    }

    private string Signatur(IReadOnlyList<StellungUnit> units, StellungUmfeld umfeld) => string.Join("|",
        umfeld.Runde.Text, umfeld.Level?.ToString() ?? "", umfeld.Merken, Gedaechtnis.Stand,
        string.Join(";", units.Select(u => $"{u.Unit},{u.Sterne},{u.Row},{u.Col},{string.Join("+", u.Items.Order(StringComparer.Ordinal))}")),
        string.Join(";", Gegnergedaechtnis.Moegliche(_liste).Where(z => z.Marke).Select(z => Namensabgleich.Kurz(z.Name)).Order(StringComparer.Ordinal)),
        string.Join(";", umfeld.Augments));

    private (IReadOnlyList<StellungGegner>, bool) Gegner(StellungUmfeld umfeld)
    {
        if (!umfeld.Merken) return (umfeld.Feld, true);
        var moeglich = Gegnergedaechtnis.Moegliche(_liste).Select(z => (z.Name, Brett: Gedaechtnis.Finde(z.Name))).ToList();
        if (_liste.Count == 0) moeglich = Gedaechtnis.Bretter.Select(b => (b.Name, Brett: (GegnerBrett?)b)).ToList();
        if (moeglich.All(m => m.Brett is null)) return (umfeld.Feld, true);
        int geschaetzt = moeglich.Max(m => m.Brett?.Level ?? 0);
        var gegner = moeglich.Select((m, i) => m.Brett is { } b
            ? new StellungGegner($"g{i + 1}", 1, StellungRegeln.Abstand(b.Runde, umfeld.Runde), true, b.Level, b.Units)
            : new StellungGegner($"g{i + 1}", 1, 0, false, geschaetzt, [])).ToList();
        return (gegner, false);
    }

    private StellungRivale Rivale(string name, GegnerBrett? brett)
    {
        if (brett is null) return new StellungRivale(name, [], [], null, null);
        var reihe = brett.Units.Where(u => u.Unit != StellungRegeln.Unbekannt)
            .OrderByDescending(u => Math.Max(1, kosten(u.Unit)) * (u.Sterne >= 3 ? 9 : u.Sterne == 2 ? 3 : 1) * (1 + u.Items.Count)).ToList();
        return new StellungRivale(name, brett.Units, reihe.Take(3).ToList(), reihe.FirstOrDefault(u => u.Row >= 2 && u.Items.Count > 0), brett.Runde);
    }

    public void Kampf(GegnerBild bild, Runde runde, bool merken)
    {
        NeueRunde(runde);
        if (!merken || _gemerkt || !StellungRegeln.Kampfrunde(runde) || !bild.Startbild || bild.Gegner.Count < StellungRegeln.MindestBalken) return;
        _kampf.Add(bild);
        if (_kampf.Count >= StellungRegeln.BilderJeKampf) Abschliessen();
    }

    public void Abschliessen()
    {
        if (_gemerkt || _kampf.Count == 0 || _runde is null) return;
        _namenlos = Gedaechtnis.Merke(_kampf, _liste, _runde) is null ? _kampf.ToList() : [];
        _gemerkt = true;
        _kampf.Clear();
    }

    public void Benenne(string gelesen)
    {
        if (_namenlos.Count == 0 || _runde is null) return;
        if (Gedaechtnis.Merke(_namenlos.Select(b => b with { Gegnername = gelesen }).ToList(), Namenliste, _runde) is not null) _namenlos = [];
    }

    public bool Antwort(StellungAntwort antwort)
    {
        if (_anfrage is null || antwort.Nr != _anfrage.Nr) return false;
        if (antwort.Art == StellungAntwort.Fehler)
        {
            _antwort = null;
            _beantwortet = null;
            return true;
        }
        if (antwort.Art == StellungAntwort.Zwischen && !(antwort.Sicher && antwort.Zuege is { Count: > 0 })) return false;
        if (antwort.Vorher is null) return false;
        _antwort = antwort;
        _beantwortet = _anfrage;
        _gegenFeld = _offenGegenFeld;
        _geraten |= Pfeile().Count > 0;
        return true;
    }
}

public enum TaktSchritt { Nichts, Planung, Halten, Auswerten }

public sealed class StellungTakt
{
    public static readonly TimeSpan Schnell = TimeSpan.FromMilliseconds(700), Planung = TimeSpan.FromMilliseconds(1000), Ruhe = TimeSpan.FromMilliseconds(1500);
    public static readonly TimeSpan Halten = TimeSpan.FromMilliseconds(60), Mindestens = TimeSpan.FromMilliseconds(200), Wachsam = TimeSpan.FromMilliseconds(200);
    public static readonly TimeSpan Geduld = TimeSpan.FromSeconds(20), Laengstens = TimeSpan.FromSeconds(5), Anlauf = TimeSpan.FromSeconds(4);

    private Runde? _runde;
    private IReadOnlyList<BildPunkt>? _gehalten;
    private DateTime? _kampfSeit;
    private DateTime _haltSeit, _haltBis;
    private bool _verpasst;
    private bool _fertig;

    public bool Fertig => _fertig;
    public bool Frisch { get; private set; }

    public void Abschluss() => _fertig = true;

    public static bool Bewegt(IReadOnlyList<BildPunkt> vorher, IReadOnlyList<BildPunkt> jetzt) =>
        vorher.Count(v => !jetzt.Any(j => Math.Abs(j.X - v.X) <= 8 && Math.Abs(j.Y - v.Y) <= 8)) >= 2;

    public (TaktSchritt Schritt, TimeSpan Pause) Weiter(Runde runde, GegnerBlick blick, bool merken, DateTime jetzt)
    {
        if (runde != _runde)
        {
            _runde = runde;
            _gehalten = null;
            _fertig = false;
            _kampfSeit = null;
        }
        if (!blick.ImSpiel) return (TaktSchritt.Nichts, Ruhe);
        bool sammelbar = merken && !_fertig && StellungRegeln.Kampfrunde(runde);
        bool balken = blick.RoteBalken >= StellungRegeln.MindestBalken || _gehalten is not null;
        switch (blick.Phase)
        {
            case GegnerPhase.Planung:
                _kampfSeit = null;
                return (TaktSchritt.Planung, Planung);
            case GegnerPhase.PlanungEnde:
                return sammelbar && balken ? Sammle(blick, jetzt) : (TaktSchritt.Planung, Schnell);
            case GegnerPhase.Kampf:
                if (!sammelbar) return (TaktSchritt.Nichts, Ruhe);
                _kampfSeit ??= jetzt;
                return balken ? Sammle(blick, jetzt) : Warte(jetzt);
            default:
                return (TaktSchritt.Nichts, Planung);
        }
    }

    private (TaktSchritt, TimeSpan) Sammle(GegnerBlick blick, DateTime jetzt)
    {
        Frisch = false;
        if (_gehalten is { } vorher)
        {
            bool ruhig = blick.Start && !Bewegt(vorher, blick.Rote);
            if (!ruhig && !_verpasst)
            {
                _verpasst = true;
                return (TaktSchritt.Nichts, Halten);
            }
            if (!ruhig || jetzt - _haltSeit > Laengstens)
            {
                _gehalten = null;
                if (_haltBis - _haltSeit >= Mindestens)
                {
                    _fertig = true;
                    return (TaktSchritt.Auswerten, Schnell);
                }
            }
        }
        if (!blick.Start) return Warte(jetzt);
        Frisch = _gehalten is null;
        if (Frisch) _haltSeit = jetzt;
        _gehalten = blick.Rote;
        _haltBis = jetzt;
        _verpasst = false;
        return (TaktSchritt.Halten, Halten);
    }

    private (TaktSchritt, TimeSpan) Warte(DateTime jetzt)
    {
        var seit = jetzt - (_kampfSeit ?? jetzt);
        if (seit > Geduld) _fertig = true;
        return (TaktSchritt.Nichts, seit < Anlauf ? Wachsam : Schnell);
    }
}

public static class StellungTexte
{
    public static string Titel(StellungKarte karte, AppLanguage lang) => karte.Rivalen.Count == 1
        ? Lang.T("Nächster Gegner", "Next opponent", lang)
        : Lang.T("Mögliche nächste Gegner", "Possible next opponents", lang);

    public static string Alter(StellungRivale r, AppLanguage lang) => r.Aus is { } runde
        ? Lang.T($"gesehen in {runde.Text}", $"seen in {runde.Text}", lang)
        : Lang.T("noch nicht gesehen", "not seen yet", lang);

    public static string Zuege(AppLanguage lang) => Lang.T("Simulierte Züge, Experiment", "Simulated moves, experiment", lang);

    public static string Feld(AppLanguage lang) => Lang.T("Gegen starke Comps", "Against strong comps", lang);

    public static string Merken(AppLanguage lang) => Lang.T("Gegnerbretter merken", "Remember opponent boards", lang);

    public static string MerkenHinweis(AppLanguage lang) => Lang.T(
        "Riot erlaubt Apps laut Entwicklerseite nicht, gegnerische Champions zu verfolgen.",
        "According to Riot's developer site, apps may not track opponents' champions.", lang);

    public static string Tafel(AppLanguage lang) => Lang.T("Rechtsklick liest den Champion", "Right-click reads the champion", lang);

    public static string TafelHinweis(AppLanguage lang) => Lang.T(
        "Nur mit dem Coach Engine: Rechtsklick auf einen eigenen Champion, die App liest Name, Sterne und Items aus dem Infofenster rechts und merkt sie sich.",
        "Engine coach only: right-click one of your champions, the app reads name, stars and items from the info window on the right and remembers them.", lang);

    public static string Schalter(AppLanguage lang) => Lang.T("Simulierte Züge (Experiment)", "Simulated moves (experiment)", lang);

    public static string SchalterHinweis(AppLanguage lang) => Lang.T(
        "In 396 echten Kämpfen war kein Vorteil nachweisbar.",
        "In 396 real fights no advantage could be shown.", lang);

    public static string Aus(RechnerAus grund, AppLanguage lang) => grund switch
    {
        RechnerAus.Laufzeit => Lang.T("Simulierte Züge sind aus: Die WebView2-Laufzeit fehlt.", "Simulated moves are off: the WebView2 runtime is missing.", lang),
        RechnerAus.Daten => Lang.T("Simulierte Züge sind aus: Die Rechnerdaten fehlen. Bitte die App neu installieren.", "Simulated moves are off: the calculator data is missing. Please reinstall the app.", lang),
        _ => Lang.T("Simulierte Züge sind aus: Der Rechner ist abgestürzt. Nach einem Neustart der App läuft er wieder.", "Simulated moves are off: the calculator crashed. It works again after restarting the app.", lang)
    };
}
