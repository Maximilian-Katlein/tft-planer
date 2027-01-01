using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record AugmentInfo(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("stufe")] int Stufe,
    [property: JsonPropertyName("rang")] Dictionary<string, string> Rang,
    [property: JsonPropertyName("art")] string Art,
    [property: JsonPropertyName("richtung")] string? Richtung,
    [property: JsonPropertyName("meiden")] string? Meiden,
    [property: JsonPropertyName("comps")] List<string> Comps,
    [property: JsonPropertyName("braucht")] ZweiText? Braucht,
    [property: JsonPropertyName("schlecht")] bool Schlecht,
    [property: JsonPropertyName("text")] ZweiText Text)
{
    public string? RangFuer(Runde? r) => r is not null && Rang.TryGetValue(r.Text, out var s) ? s : Rang.GetValueOrDefault("All");
}

public sealed record ZweiText([property: JsonPropertyName("de")] string De, [property: JsonPropertyName("en")] string En)
{
    public string Fuer(AppLanguage lang) => lang == AppLanguage.En ? En : De;
}

public sealed record Eroeffnung(
    [property: JsonPropertyName("units")] List<string> Units,
    [property: JsonPropertyName("halter")] Dictionary<string, List<string>> Halter,
    [property: JsonPropertyName("comps")] List<string> Comps,
    [property: JsonPropertyName("stufe")] string Stufe);

public sealed record CompKurz(
    [property: JsonPropertyName("titel")] string Titel,
    [property: JsonPropertyName("stufe")] string Stufe,
    [property: JsonPropertyName("stil")] string Stil,
    [property: JsonPropertyName("board")] List<string> Board);

public sealed record UnitKurz([property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("kosten")] int Kosten);

public sealed record StrategieBasis(
    [property: JsonPropertyName("patch")] string Patch,
    [property: JsonPropertyName("augments")] List<AugmentInfo> Augments,
    [property: JsonPropertyName("openers")] List<Eroeffnung> Openers,
    [property: JsonPropertyName("comps")] Dictionary<string, CompKurz> Comps,
    [property: JsonPropertyName("items")] Dictionary<string, List<string>> Items,
    [property: JsonPropertyName("units")] Dictionary<string, UnitKurz> Units)
{
    public static readonly StrategieBasis Leer = new("", [], [], [], [], []);

    public static StrategieBasis Load(string ordner)
    {
        try { return JsonSerializer.Deserialize<StrategieBasis>(File.ReadAllText(Path.Combine(ordner, "strategie.json"))) is { Augments: not null, Openers: not null, Comps: not null, Items: not null, Units: not null } b ? b : Leer; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return Leer; }
    }

    public string Stil(Comp c) => c.Quelle is { } q && Comps.TryGetValue(q, out var k) ? k.Stil
        : c.Stil.Contains("Reroll", StringComparison.OrdinalIgnoreCase) ? "reroll" : c.Stil.Contains('9') ? "fast9" : "fast8";

    public static string StilName(string stil) => stil switch { "reroll" => "Reroll", "fast9" => "Fast 9", _ => "Fast 8" };
}

public sealed record AugmentKarte(AugmentInfo Info, double X);

public readonly record struct Wort(string Text, double X, double Y, double Breite, double Hoehe);

public static class AugmentLeser
{
    public const double Links = 0.1, Oben = 0.18, Breite = 0.8, Hoehe = 0.56;
    private static readonly Regex Endung = new(@"\s+([iIl1|!]{1,3})$", RegexOptions.Compiled);

    public static bool IstRunde(Runde? r) => r?.Text is "2-1" or "3-2" or "4-2";

    public static (string Stamm, int Zahl) Teile(string text)
    {
        var t = text.Trim();
        int zahl = 0;
        if (Endung.Match(t) is { Success: true } m)
        {
            zahl = m.Groups[1].Length;
            t = t[..m.Index];
        }
        return (string.Concat(TextUtil.Normalize(t.Replace("+", " plus ")).Where(char.IsLetterOrDigit)), zahl == 1 ? 0 : zahl);
    }

    public static int Abstand(string a, string b, int max)
    {
        if (Math.Abs(a.Length - b.Length) > max) return max + 1;
        var vor = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 1; i <= a.Length; i++)
        {
            var neu = new int[b.Length + 1];
            neu[0] = i;
            for (int j = 1; j <= b.Length; j++)
                neu[j] = Math.Min(Math.Min(neu[j - 1], vor[j]) + 1, vor[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            vor = neu;
        }
        return vor[b.Length];
    }

    private static List<AugmentInfo> Finde(string text, IReadOnlyList<(string Stamm, int Zahl, AugmentInfo Info)> verzeichnis)
    {
        var (stamm, zahl) = Teile(text);
        if (stamm.Length < 3) return [];
        var passend = verzeichnis.Where(v => v.Zahl == zahl).ToList();
        var genau = passend.Where(v => v.Stamm == stamm).Select(v => v.Info).ToList();
        if (genau.Count > 0) return genau;
        int max = stamm.Length / 8;
        if (max == 0) return [];
        var nah = passend.Select(v => (v, d: Abstand(stamm, v.Stamm, max))).Where(x => x.d <= max).OrderBy(x => x.d).ToList();
        return nah.Count == 0 || nah.Any(x => x.d == nah[0].d && x.v.Stamm != nah[0].v.Stamm) ? [] : nah.Where(x => x.d == nah[0].d).Select(x => x.v.Info).ToList();
    }

    public static List<HudZeile> Bloecke(IReadOnlyList<Wort> worte, double breite, double hoehe)
    {
        var bloecke = new List<List<Wort>>();
        foreach (var w in worte.OrderBy(w => w.X))
        {
            if (bloecke.Count > 0 && bloecke[^1][^1] is var v && w.X - (v.X + v.Breite) < Math.Max(v.Hoehe, w.Hoehe) * 1.5) bloecke[^1].Add(w);
            else bloecke.Add([w]);
        }
        return bloecke.Select(b => new HudZeile(string.Join(" ", b.Select(w => w.Text)), (b[0].X + b[^1].X + b[^1].Breite) / 2 / breite, b.Average(w => w.Y + w.Hoehe / 2) / hoehe)).ToList();
    }

    public static List<AugmentKarte> Lies(IReadOnlyList<HudZeile> zeilen, StrategieBasis basis)
    {
        var verzeichnis = basis.Augments.Select(a => { var (s, z) = Teile(a.Name); return (s, z, a); }).ToList();
        var orte = zeilen.Where(z => z is { X: not null, Y: not null, NurPosition: false }).ToList();
        var funde = new List<(List<AugmentInfo> Infos, double X, int Laenge)>();
        foreach (var z in orte)
        {
            var darunter = orte.Where(u => u.Y > z.Y && u.Y - z.Y < 0.12 && Math.Abs(u.X!.Value - z.X!.Value) < 0.07).MinBy(u => u.Y);
            foreach (var text in darunter is null ? new[] { z.Text } : [z.Text + " " + darunter.Text, z.Text])
            {
                if (Finde(text, verzeichnis) is not { Count: > 0 } infos) continue;
                funde.Add((infos, Links + Breite * z.X!.Value, text.Length));
                break;
            }
        }
        var karten = new List<(List<AugmentInfo> Infos, double X)>();
        foreach (var f in funde.OrderByDescending(f => f.Laenge))
            if (karten.All(k => Math.Abs(k.X - f.X) > 0.12)) karten.Add((f.Infos, f.X));
        if (karten.Count is < 2 or > 4) return [];
        var stufen = karten.Where(k => k.Infos.Select(i => i.Stufe).Distinct().Count() == 1).Select(k => k.Infos[0].Stufe).ToList();
        int? stufe = stufen.Count > 0 ? stufen.GroupBy(s => s).MaxBy(g => g.Count())!.Key : null;
        return karten.OrderBy(k => k.X).Select(k => new AugmentKarte(k.Infos.FirstOrDefault(i => i.Stufe == stufe) ?? k.Infos[0], k.X)).ToList();
    }
}

public sealed record AugmentUrteil(AugmentKarte Karte, double Punkte, string? Rang, int? Comp, string? Ausserhalb)
{
    public string Grund(IReadOnlyList<Comp> comps, AppLanguage lang)
    {
        var a = Karte.Info;
        if (a.Schlecht) return a.Text.Fuer(lang);
        var ziel = Comp is int c ? "→ " + comps[c].For(lang).Name : Ausserhalb is { } t ? "→ " + t : a.Richtung is { } r ? "→ " + StrategieBasis.StilName(r) : null;
        return string.Join(". ", new[] { ziel, a.Braucht?.Fuer(lang) is { } b ? Lang.T("Nur mit: ", "Only with: ", lang) + b : a.Text.Fuer(lang).TrimEnd('.') }.Where(x => x is not null));
    }
}

public static class AugmentPlaner
{
    private static double Wert(string? rang) => rang switch { "S" => 4, "A" => 3, "B" => 2, "C" => 1, _ => 1.5 };

    public static double Zug(AugmentInfo a, Comp c, StrategieBasis basis)
    {
        var stil = basis.Stil(c);
        return (c.Quelle is { } q && a.Comps.Contains(q) ? 2.5 : 0) + (a.Richtung == stil ? 1.5 : 0) - (a.Meiden == stil ? 2.5 : 0)
            - (a.Richtung == "reroll" && stil != "reroll" ? 1.5 : 0);
    }

    private static List<int> Starke(List<int> wahl, IReadOnlyList<Comp> comps, StrategieBasis basis) =>
        wahl.Where(i => comps[i].Quelle is not { } q || !basis.Comps.TryGetValue(q, out var c) || c.Stufe is "S" or "A").ToList() is { Count: > 0 } stark ? stark : wahl;

    public static int? Ziel(AugmentInfo a, IReadOnlyList<Comp> comps, IReadOnlyList<StartPassung> passung, int aktuell, StrategieBasis basis)
    {
        double Passt(int i) => passung.FirstOrDefault(p => p.Comp == i)?.Punkte ?? 0;
        var genannt = Enumerable.Range(0, comps.Count).Where(i => comps[i].Quelle is { } q && a.Comps.Contains(q) && a.Meiden != basis.Stil(comps[i])).ToList();
        var stil = Enumerable.Range(0, comps.Count).Where(i => a.Richtung is { } r && basis.Stil(comps[i]) == r).ToList();
        var wahl = Starke(genannt.Count > 0 ? genannt : stil, comps, basis);
        return wahl.Count == 0 ? null : wahl.Contains(aktuell) && passung.Count == 0 ? aktuell
            : wahl.OrderByDescending(Passt).ThenByDescending(i => i == aktuell).ThenBy(i => i).First();
    }

    public static List<AugmentUrteil> Bewerte(IReadOnlyList<AugmentKarte> karten, Runde? runde, IReadOnlyList<Comp> comps, IReadOnlyList<StartPassung> passung, int aktuell, bool fest, StrategieBasis basis) =>
        karten.Select(k =>
        {
            var a = k.Info;
            var ziele = fest || passung.Count == 0 ? [aktuell] : passung.Take(2).Where(p => p.Zeichen > 0).Select(p => p.Comp).ToList();
            double zug = ziele.Count == 0 ? 0 : ziele.Max(i => Zug(a, comps[i], basis));
            var comp = Ziel(a, comps, passung, aktuell, basis);
            var fremd = a.Comps.FirstOrDefault(s => basis.Comps.ContainsKey(s) && comps.All(c => c.Quelle != s));
            return new AugmentUrteil(k, a.Schlecht ? -5 : Wert(a.RangFuer(runde)) + zug * 0.6, a.RangFuer(runde), comp, comp is null && fremd is not null ? basis.Comps[fremd].Titel : null);
        }).OrderByDescending(u => u.Punkte).ThenBy(u => u.Karte.X).ToList();

    public static int? Folge(IReadOnlyList<GewaehltesAugment> genommen, IReadOnlyList<Comp> comps, IReadOnlyList<StartPassung> passung, int aktuell, StrategieBasis basis)
    {
        if (genommen.LastOrDefault() is not { Sicher: true } letztes) return null;
        var a = letztes.Info;
        var stil = basis.Stil(comps[aktuell]);
        bool stoert = a.Meiden == stil || a.Richtung == "reroll" && stil != "reroll";
        return stoert && Ziel(a, comps, passung, aktuell, basis) is int z && z != aktuell ? z : null;
    }

    public static List<int> Gesperrt(IReadOnlyList<GewaehltesAugment> genommen, IReadOnlyList<Comp> comps, int aktuell, StrategieBasis basis) =>
        Enumerable.Range(0, comps.Count).Where(i => i != aktuell && genommen.Any(g => g.Sicher && Zug(g.Info, comps[i], basis) < 0 && Zug(g.Info, comps[aktuell], basis) >= 0)).ToList();

    public static int Ausweg(IReadOnlyList<GewaehltesAugment> genommen, IReadOnlyList<Comp> comps, int aktuell, StrategieBasis basis, IReadOnlyList<int>? dazu = null)
    {
        int standard = Math.Min(comps[aktuell].PivotZu, comps.Count - 1);
        var zu = Gesperrt(genommen, comps, aktuell, basis).Union(dazu ?? []).ToList();
        if (!zu.Contains(standard)) return standard;
        var frei = Starke(Enumerable.Range(0, comps.Count).Where(i => i != aktuell && !zu.Contains(i)).ToList(), comps, basis);
        return frei.Count == 0 ? standard : frei.MaxBy(i => genommen.Sum(g => Zug(g.Info, comps[i], basis)));
    }

    public static LiveRat OhneWiderspruch(LiveRat rat, IReadOnlyList<GewaehltesAugment> genommen, IReadOnlyList<Comp> comps, int aktuell, Runde? runde, StrategieBasis basis, AppLanguage lang)
    {
        if (!rat.Pivot.Empfohlen || rat.PivotCompIndex is not int ziel || runde?.Stage >= 5 || !Gesperrt(genommen, comps, aktuell, basis).Contains(ziel)) return rat;
        var a = genommen.Last(g => g.Sicher && Zug(g.Info, comps[ziel], basis) < 0).Info;
        return rat with
        {
            Aktion = LiveAktion.Halten, Pivot = new PivotHinweis(false, null, ""), PivotCompIndex = null, Ablauf = [],
            Schritt = Lang.T("Bleib bei deiner Comp", "Stay on your comp", lang),
            Empfehlung = Lang.T($"{a.Name} passt nicht zu {comps[ziel].Name}. {a.Text.De}", $"{a.Name} does not fit {comps[ziel].For(AppLanguage.En).Name}. {a.Text.En}", lang)
        };
    }

    public static string? Schritt(IReadOnlyList<AugmentUrteil> angebot, AppLanguage lang) => angebot.Count == 0 ? null
        : angebot[0].Punkte >= 1.5 ? Lang.T("Nimm ", "Take ", lang) + angebot[0].Karte.Info.Name : Lang.T("Augments neu rollen", "Reroll the augments", lang);

    public static IEnumerable<string> Zeilen(IReadOnlyList<GewaehltesAugment> genommen, IReadOnlyList<AugmentUrteil> angebot, Comp comp, IReadOnlyList<Comp> comps, StrategieBasis basis)
    {
        foreach (var g in genommen)
        {
            var a = g.Info;
            var teile = new List<string> { $"AUGMENT {g.Runde}{(g.Sicher ? "" : " (vermutet)")}: {a.Name}. {a.Text.De}" };
            if (a.Richtung is { } r) teile.Add($"Verlangt {StrategieBasis.StilName(r)}.");
            if (a.Meiden is { } m) teile.Add($"Schadet {StrategieBasis.StilName(m)}.");
            var ziele = a.Comps.Where(basis.Comps.ContainsKey).Take(3).Select(s => comps.FirstOrDefault(c => c.Quelle == s)?.Name ?? $"{basis.Comps[s].Titel} ({string.Join(", ", basis.Comps[s].Board.Take(8))})").ToList();
            if (ziele.Count > 0) teile.Add($"Führt zu: {string.Join("; ", ziele)}.");
            if (Zug(a, comp, basis) < 0) teile.Add($"Widerspruch zur gewählten Comp ({comp.Name}).");
            yield return string.Join(" ", teile);
        }
        int nr = comps.ToList().IndexOf(comp);
        if (nr >= 0 && Gesperrt(genommen, comps, nr, basis) is { Count: > 0 } zu)
            yield return $"Kein PIVOT zu {string.Join(", ", zu.Select(i => comps[i].Name))}: Das genommene Augment schadet dort.";
        if (angebot.Count > 0)
            yield return "AUGMENT-WAHL offen, Urteil der App, bestes zuerst: " + string.Join(" | ", angebot.Select(u => $"{u.Karte.Info.Name} ({u.Rang ?? "ohne Rang"}, {u.Grund(comps, AppLanguage.De)})")) + $". Der schritt ist \"{Schritt(angebot, AppLanguage.De)}\".";
    }
}

public sealed record GewaehltesAugment(string Runde, AugmentInfo Info, bool Sicher);

public sealed class AugmentGedaechtnis
{
    private readonly List<GewaehltesAugment> _genommen = [];
    private IReadOnlyList<AugmentKarte> _letzte = [];
    private string? _runde;
    private double? _klick;
    private int _leer;

    public IReadOnlyList<GewaehltesAugment> Genommen => _genommen;
    public IReadOnlyList<AugmentKarte> Angebot { get; private set; } = [];

    public void Klick(double x, double y)
    {
        if (Angebot.Count > 0 && y is > 0.15 and < 0.74 && Angebot.MinBy(k => Math.Abs(k.X - x)) is { } k && Math.Abs(k.X - x) < 0.12) _klick = x;
    }

    public bool Neu(Runde runde, IReadOnlyList<AugmentKarte> karten, Func<IReadOnlyList<AugmentKarte>, AugmentInfo?> beste)
    {
        if (karten.Count > 0)
        {
            _leer = 0;
            bool gleich = Angebot.Select(k => k.Info.Key).SequenceEqual(karten.Select(k => k.Info.Key));
            if (!gleich) _klick = null;
            _runde = runde.Text;
            _genommen.RemoveAll(g => g.Runde == _runde);
            Angebot = _letzte = karten;
            return !gleich;
        }
        if (Angebot.Count == 0 || ++_leer < 2) return false;
        var getroffen = _klick is double x ? Angebot.MinBy(k => Math.Abs(k.X - x))?.Info : null;
        if ((getroffen ?? beste(Angebot)) is { } info) _genommen.Add(new(_runde!, info, getroffen is not null));
        Angebot = [];
        _klick = null;
        _leer = 0;
        return true;
    }

    public bool Weiter()
    {
        int i = _genommen.FindIndex(g => g.Runde == _runde);
        if (i < 0 || _letzte.Count == 0) return false;
        int j = _letzte.ToList().FindIndex(k => k.Info.Key == _genommen[i].Info.Key);
        _genommen[i] = new(_runde!, _letzte[(j + 1) % _letzte.Count].Info, true);
        return true;
    }
}

public sealed record EroeffnungsRat(Eroeffnung Board, IReadOnlyList<string> Da, IReadOnlyList<string> Fehlt, IReadOnlyList<int> Comps);

public static class EroeffnungsPlaner
{
    public static EroeffnungsRat? Finde(StrategieBasis basis, IReadOnlyList<Comp> comps, IReadOnlyCollection<string> gekauft, IReadOnlyList<string> shop, IReadOnlyList<string> komponenten, ItemBuch buch)
    {
        double Punkte(Eroeffnung o)
        {
            var teile = o.Halter.Values.SelectMany(i => i).Count(i => buch.Rezept(i) is { Count: 2 } r && Enthalten(komponenten, r));
            return o.Units.Count(gekauft.Contains) * 2 + o.Units.Count(u => !gekauft.Contains(u) && shop.Contains(u)) * 0.8 + Math.Min(2, teile) * 0.7
                + (o.Stufe switch { "S" => 0.6, "A" => 0.4, "B" => 0.2, _ => 0 }) + (Ziele(o, comps).Count > 0 ? 0.5 : 0);
        }
        var beste = basis.Openers.Where(o => o.Units.Count(gekauft.Contains) >= 1 && o.Units.Count(u => gekauft.Contains(u) || shop.Contains(u)) >= 2).MaxBy(Punkte);
        return beste is null ? null : new(beste, beste.Units.Where(gekauft.Contains).ToList(), beste.Units.Where(u => !gekauft.Contains(u)).ToList(), Ziele(beste, comps));
    }

    private static bool Enthalten(IEnumerable<string> ganz, IEnumerable<string> teil)
    {
        var rest = ganz.ToList();
        return teil.All(rest.Remove);
    }

    private static List<int> Ziele(Eroeffnung o, IReadOnlyList<Comp> comps) =>
        Enumerable.Range(0, comps.Count).Where(i => comps[i].Quelle is { } q && o.Comps.Contains(q)).ToList();

    public static string Zeile(EroeffnungsRat r, IReadOnlyList<Comp> comps, DataStore store)
    {
        string Name(string b) => store.UnitName(b);
        var halter = r.Board.Halter.Select(h => $"{Name(h.Key)} trägt {store.Items.Namen(h.Value)}").ToList();
        return $"ERÖFFNUNG, die am besten passt: {string.Join(", ", r.Board.Units.Select(Name))}. Vorhanden: {(r.Da.Count == 0 ? "nichts" : string.Join(", ", r.Da.Select(Name)))}. Es fehlt: {(r.Fehlt.Count == 0 ? "nichts" : string.Join(", ", r.Fehlt.Select(Name)))}."
            + (halter.Count > 0 ? $" {string.Join("; ", halter)}." : "")
            + (r.Comps.Count > 0 ? $" Führt zu {string.Join(", ", r.Comps.Select(c => comps[c].Name))}." : "");
    }
}

public static class ItemSperre
{
    public static bool Erlaubt(string unit, string item, Comp comp, StrategieBasis basis) =>
        !basis.Items.TryGetValue(unit, out var liste) || liste.Contains(item)
        || comp.Items.Concat(comp.Phasen.SelectMany(p => p.Halter ?? [])).Any(k => k.Unit.Bild.Equals(unit, StringComparison.OrdinalIgnoreCase) && k.Items.Any(i => i.Bild == item))
        || (comp.ItemPlan?.Alternativen ?? []).Any(a => a.Unit.Bild.Equals(unit, StringComparison.OrdinalIgnoreCase) && a.Items.Any(i => i.Bild == item))
        || basis.Openers.Any(o => o.Halter.TryGetValue(unit, out var h) && h.Contains(item));

    public static IEnumerable<(string Was, int Ort, int Ende)> Orte(string text, IEnumerable<(string Name, string Was)> namen) =>
        namen.OrderByDescending(n => n.Name.Length).SelectMany(n => Regex.Matches(text, $@"(?<!\w){Regex.Escape(n.Name)}(?!\w)", RegexOptions.IgnoreCase).Select(m => (n.Was, m.Index, m.Index + m.Length)));

    private static readonly Regex Verneint = new(@"\b(kein\w*|nicht|statt\w*|reicht|no|not|don't|never|instead|skip|enough|without|ohne)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool ZuViel(string item, string satz, ItemLage? lage, Comp comp, ItemBuch buch) =>
        lage is not null && Antiheal.Ist(item, buch) && Antiheal.Da(lage, comp, buch)
        && !lage.Traeger.SelectMany(t => t.Items).Concat(lage.Lager).Any(i => buch.ZaehltAls(i) == item) && !Verneint.IsMatch(satz);

    public static (string Unit, string Item)? Verstoss(string? text, Comp comp, DataStore store, ItemLage? lage = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var units = Orte(text, store.Strategie.Items.Keys.Select(k => (store.UnitName(k), k))).ToList();
        foreach (var (item, ort, ende) in Orte(text, store.Items.Alle.Where(i => i.Art == "fertig").Select(i => (i.Name, i.Bild))))
        {
            var satz = text.IndexOfAny(['.', ';', '!'], ende) is var e && e < 0 ? text.Length : e;
            var traeger = units.Where(u => u.Ort >= ende && u.Ort < satz).OrderBy(u => u.Ort).Select(u => u.Was).FirstOrDefault()
                ?? units.Where(u => u.Ende <= ort && text.IndexOfAny(['.', ';', '!'], u.Ende, ort - u.Ende) < 0).OrderByDescending(u => u.Ort).Select(u => u.Was).FirstOrDefault();
            int anfang = ort == 0 ? 0 : text.LastIndexOfAny(['.', ';', '!'], ort - 1) + 1;
            if (ZuViel(item, text[anfang..satz], lage, comp, store.Items)) return (traeger ?? "", item);
            if (traeger is not null && !Erlaubt(traeger, store.Items.ZaehltAls(item), comp, store.Strategie)) return (traeger, item);
        }
        return null;
    }

    private static string? Ersatz(string unit, Comp comp, ItemLage? lage, DataStore store, AppLanguage lang)
    {
        if (lage is null) return null;
        var teile = lage.Lager.Where(store.Items.IstKomponente).ToList();
        foreach (var item in store.Strategie.Items.GetValueOrDefault(unit) ?? [])
        {
            if (Antiheal.Ist(item, store.Items) && Antiheal.Da(lage, comp, store.Items)) continue;
            if (lage.Traeger.Any(t => t.Unit == unit && (t.Items.Select(store.Items.ZaehltAls).Contains(item) || t.Items.Count + t.Unbekannt >= 3))) continue;
            var rest = teile.ToList();
            if (store.Items.Rezept(item) is { Count: 2 } r && r.All(rest.Remove))
                return Lang.T($"{store.Items.Name(item)} auf {store.UnitName(unit)}: {store.Items.Namen(r)}.", $"{store.Items.Name(item)} on {store.UnitName(unit)}: {store.Items.Namen(r)}.", lang);
        }
        return null;
    }

    public static LiveRat Saeubere(LiveRat rat, Comp comp, ItemLage? lage, DataStore store, AppLanguage lang)
    {
        string? tipp = rat.ItemsTipp;
        if (Verstoss(tipp, comp, store, lage) is { } v) tipp = Ersatz(v.Unit, comp, lage, store, lang);
        var empfehlung = rat.Empfehlung;
        if (Verstoss(empfehlung, comp, store, lage) is { } w)
        {
            empfehlung = string.Join(" ", Regex.Split(empfehlung, @"(?<=[.!;])\s+").Where(s => Verstoss(s, comp, store, lage) is null));
            if (empfehlung.Length == 0)
                empfehlung = Ersatz(w.Unit, comp, lage, store, lang) ?? Lang.T("Behalte die Komponenten für die Items aus dem Plan.", "Keep the components for the items in your plan.", lang);
        }
        return rat with { ItemsTipp = tipp, Empfehlung = empfehlung, Schritt = Verstoss(rat.Schritt, comp, store, lage) is null ? rat.Schritt : null, Aufstellung = Stellung.Richte(rat.Aufstellung, lage, store.Items) };
    }

    public static string Block(IReadOnlyList<Comp> comps, DataStore store)
    {
        var units = comps.SelectMany(c => c.Board.Concat(c.Phasen.SelectMany(p => p.Board))).Select(u => u.Bild)
            .Concat(store.Strategie.Openers.Where(o => o.Stufe is "S" or "A" or "B").SelectMany(o => o.Halter.Keys)).Distinct().Where(store.Strategie.Items.ContainsKey);
        return string.Join("\n", units.Select(u => $"- {store.UnitName(u)}: {store.Items.Namen(store.Strategie.Items[u].Take(7))}"))
            + Freischalt.Block(comps.SelectMany(c => c.Board.Concat(c.Phasen.SelectMany(p => p.Board))).Select(u => u.Bild), store.Plan.Patch, store);
    }
}
