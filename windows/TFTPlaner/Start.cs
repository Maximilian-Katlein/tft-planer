using System.Globalization;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record Starter(
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("wert")] int Wert,
    [property: JsonPropertyName("quelle")] string Quelle);

public enum StartTempo { Stark, Sparen, Offen }

public static class StartTexte
{
    public static StartTempo? Parse(string? text) => text?.ToUpperInvariant() switch
    {
        "STARK" => StartTempo.Stark,
        "SPAREN" => StartTempo.Sparen,
        "OFFEN" => StartTempo.Offen,
        _ => null
    };

    public static string Titel(this StartTempo t, AppLanguage lang) => t switch
    {
        StartTempo.Stark => Lang.T("Starkes Board spielen", "Play your strongest board", lang),
        StartTempo.Sparen => Lang.T("Sparen und warten", "Save and wait", lang),
        _ => Lang.T("Noch offen bleiben", "Stay flexible", lang)
    };
}

public sealed record StartUrteil(StartTempo Tempo, int? Comp);

public sealed record StartPassung(int Comp, double Punkte, IReadOnlyList<string> Units, IReadOnlyList<string> Komponenten)
{
    public IReadOnlyList<string> Augments { get; init; } = [];
    public int Zeichen => Units.Count + Komponenten.Count + Augments.Count * 2;

    public string Kurz(AppLanguage lang) => string.Join(", ", new[]
    {
        Augments.Count == 0 ? null : string.Join(", ", Augments),
        Units.Count == 0 ? null : $"{Units.Count} {(Units.Count == 1 ? "Unit" : Lang.T("Units", "units", lang))}",
        Komponenten.Count == 0 ? null : Komponenten.Count == 1 ? Lang.T("1 Komponente", "1 component", lang) : Lang.T($"{Komponenten.Count} Komponenten", $"{Komponenten.Count} components", lang)
    }.Where(t => t is not null));
}

public sealed record StartOption(UnitInfo Unit, IReadOnlyList<int> Comps)
{
    public string Text(IReadOnlyList<Comp> alle, AppLanguage lang) =>
        Comps.Count == 0 ? Lang.T("Stark am Start", "Strong early", lang) : Comps.Count > 1 ? Lang.T("Passt zu beiden", "Fits both", lang) : alle[Comps[0]].For(lang).Name;
}

public sealed record StartLage(IReadOnlyList<StartPassung> Passung, IReadOnlyList<string> Starter, IReadOnlyList<UnitInfo> Kaeufe, IReadOnlyList<string> Komponenten, bool Festgelegt)
{
    public EroeffnungsRat? Eroeffnung { get; init; }

    public IEnumerable<StartPassung> Passt(int? gewaehlt = null) =>
        gewaehlt is int g ? Passung.Where(p => p.Comp == g) : Passung.Take(2).Where(p => p.Zeichen > 0);

    public string Schluessel => string.Join("|", Passung.Select(p => $"{p.Comp}:{p.Punkte}:{string.Join(",", p.Units)}:{string.Join(",", p.Komponenten)}:{string.Join(",", p.Augments)}"))
        + $"#{string.Join(",", Starter)}#{string.Join(",", Kaeufe.Select(u => u.Bild))}#{string.Join(",", Komponenten)}#{Festgelegt}#{(Eroeffnung is { } e ? string.Join(",", e.Board.Units) + ":" + string.Join(",", e.Da) : "")}";
}

public static class StartPlaner
{
    public static bool Frueh(Runde? r, bool festgelegt) => r is not null && r.CompareTo(new Runde(2, festgelegt ? 3 : 5)) <= 0;

    public static double Gewicht(string bild, Comp c)
    {
        bool Gleich(UnitInfo u) => u.Bild.Equals(bild, StringComparison.OrdinalIgnoreCase);
        if (c.Items.Count > 0 && Gleich(c.Items[0].Unit)) return 3;
        if (c.Phasen.Count > 0 && c.Phasen[0].Board.Any(Gleich) || c.Items.Any(k => Gleich(k.Unit))) return 2;
        if (c.Phasen.Count > 1 && c.Phasen[1].Board.Any(Gleich)) return 1.5;
        return c.Board.Any(Gleich) ? 1 : 0;
    }

    public static List<string> Komponenten(ItemLage? lage, ItemBuch buch) => lage is null ? []
        : lage.Lager.Concat(lage.Traeger.SelectMany(t => t.Items))
            .SelectMany(i => buch.IstKomponente(i) ? [i] : buch.Rezept(i) ?? []).ToList();

    public static List<StartPassung> Passung(IReadOnlyList<Comp> comps, IReadOnlyCollection<string> gekauft, IReadOnlyList<string> shop, IReadOnlyList<string> komponenten, IReadOnlyList<GewaehltesAugment>? augments = null, StrategieBasis? basis = null) =>
        comps.Select((c, i) =>
        {
            var rest = (c.ItemPlan?.Komponenten ?? []).Select(k => k.Bild).ToList();
            var treffer = komponenten.Where(rest.Remove).ToList();
            var da = gekauft.Where(b => Gewicht(b, c) > 0).OrderByDescending(b => Gewicht(b, c)).ThenBy(b => b, StringComparer.Ordinal).ToList();
            var imShop = shop.Distinct().Where(b => !gekauft.Contains(b)).Sum(b => Gewicht(b, c) * 0.4);
            var zug = basis is null ? [] : (augments ?? []).Select(a => (a.Info, Wert: AugmentPlaner.Zug(a.Info, c, basis))).ToList();
            return new StartPassung(i, da.Sum(b => Gewicht(b, c)) + imShop + treffer.Count * 0.8 + zug.Sum(z => z.Wert) * 1.5, da, treffer)
            {
                Augments = zug.Where(z => z.Wert > 0).Select(z => z.Info.Name).ToList()
            };
        }).OrderByDescending(p => p.Punkte).ThenBy(p => p.Comp).ToList();

    public static StartLage Lage(IReadOnlyList<Comp> comps, DataStore store, IReadOnlyList<Starter> starter, IReadOnlyCollection<string> gekauft, IReadOnlyList<string> shop, ItemLage? items, int? festgelegt, IReadOnlyList<GewaehltesAugment>? augments = null)
    {
        var teile = Komponenten(items, store.Items);
        var passung = Passung(comps, gekauft, shop, teile, augments, store.Strategie);
        var gute = starter.Where(s => shop.Contains(s.Unit)).OrderByDescending(s => s.Wert).ToList();
        var ziele = festgelegt is int f ? [f] : passung.Take(2).Where(p => p.Zeichen > 0).Select(p => p.Comp).ToList();
        var eroeffnung = EroeffnungsPlaner.Finde(store.Strategie, comps, gekauft, shop, teile, store.Items);
        var kaeufe = shop.Where(b => ziele.Any(z => Gewicht(b, comps[z]) >= 1.5) || gute.Any(s => s.Unit == b && s.Wert >= 3) || eroeffnung is { Da.Count: >= 2 } && eroeffnung.Fehlt.Contains(b))
            .Distinct().Select(store.UnitOderStart).OfType<UnitInfo>().ToList();
        return new StartLage(passung, gute.Select(s => s.Name).ToList(), kaeufe, teile, festgelegt is not null) { Eroeffnung = eroeffnung };
    }

    public static HashSet<string> Schutz(StartLage l, IReadOnlyList<Comp> comps) => l.Festgelegt
        ? new(StringComparer.OrdinalIgnoreCase)
        : l.Passt().SelectMany(p => comps[p.Comp].KeepFrom(0)).Concat(l.Eroeffnung?.Board.Units ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static List<StartOption> Optionen(StartLage? l, LiveRat? rat, IReadOnlyList<UnitInfo> ohne, IReadOnlyList<Comp> comps)
    {
        if (l is null or { Festgelegt: true } || rat?.Start is not { Comp: null } || rat.Kaufen.Count == 0) return [];
        var ziele = l.Passt().Select(p => p.Comp).ToList();
        return l.Kaeufe.Where(u => ohne.All(o => o.Bild != u.Bild)).Select(u => new StartOption(u, ziele.Where(z => Gewicht(u.Bild, comps[z]) >= 1.5).ToList())).Take(3).ToList();
    }

    public static bool Traegt(int ziel, StartLage l) => l.Passung.Take(2).Any(p => p.Comp == ziel && p.Zeichen >= 2);

    public static List<string> Zeilen(StartLage l, IReadOnlyList<Comp> comps, DataStore store)
    {
        var z = new List<string> { l.Festgelegt ? "FRÜHPHASE: Die Comp hat der Spieler festgelegt, start.comp ist null." : "FRÜHPHASE: Die gewählte Comp ist nur ein Platzhalter. Finde die passende." };
        var passend = l.Passung.Where(p => p.Punkte > 0).Take(3).ToList();
        if (passend.Count > 0)
            z.Add("Von der App gezählt (Käufe, Shop, Komponenten): " + string.Join(" | ", passend.Select(x =>
            {
                var teile = new[]
                {
                    x.Units.Count == 0 ? null : "gekauft " + string.Join(", ", x.Units.Select(b => store.FindUnit(b)?.Name ?? b)),
                    x.Augments.Count == 0 ? null : "Augment " + string.Join(", ", x.Augments),
                    x.Komponenten.Count == 0 ? null : "Komponenten " + store.Items.Namen(x.Komponenten)
                }.Where(t => t is not null).ToList();
                return $"{comps[x.Comp].Name} {x.Punkte.ToString("0.0", CultureInfo.InvariantCulture)}{(teile.Count == 0 ? "" : $" ({string.Join("; ", teile)})")}";
            })));
        if (l.Komponenten.Count > 0) z.Add($"Komponenten, die du hast (fertige Items zerlegt): {store.Items.Namen(l.Komponenten)}");
        if (l.Eroeffnung is { } e) z.Add(EroeffnungsPlaner.Zeile(e, comps, store));
        if (l.Starter.Count > 0) z.Add($"Starke frühe Units im Shop: {string.Join(", ", l.Starter)}");
        return z;
    }
}
