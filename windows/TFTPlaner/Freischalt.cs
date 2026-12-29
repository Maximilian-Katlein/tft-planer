using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record Freischaltung(
    [property: JsonPropertyName("unit")] string Unit,
    [property: JsonPropertyName("level")] int Level,
    [property: JsonPropertyName("art")] string Art,
    [property: JsonPropertyName("ziel")] int Ziel,
    [property: JsonPropertyName("units")] List<string> Units,
    [property: JsonPropertyName("de")] string De,
    [property: JsonPropertyName("en")] string En,
    [property: JsonPropertyName("bis")] string? Bis = null)
{
    public string Text(AppLanguage lang) => Lang.T(De, En, lang);
}

public sealed record FreischaltTipp(UnitInfo Unit, Freischaltung Regel, IReadOnlyList<UnitInfo> Helfer, IReadOnlyCollection<string> Da, TraitPlan? Traits = null)
{
    public string Text(AppLanguage lang, DataStore store)
    {
        if (Traits is not { } t) return Regel.Text(lang);
        var raus = string.Join(", ", (t.Weg?.Raus ?? []).Select(store.UnitName));
        return Regel.Text(lang) + (raus.Length == 0 ? "" : Lang.T($". Nur für diesen Kampf raus: {raus}", $". Bench for that fight only: {raus}", lang))
            + Lang.T(". Mit Emblem reicht oft eine Unit.", ". With an emblem, one unit is often enough.", lang);
    }

    public string Zeile(DataStore store)
    {
        if (Traits is not { } t) return "";
        string Namen(IEnumerable<string> units) => string.Join(", ", units.Select(store.UnitName));
        var z = $" Gezählt werden nur Traits, die mehrere Champions haben. Das Endboard ohne {Unit.Name} hat {t.Aktiv.Count} davon aktiv: {string.Join(", ", t.Aktiv)}.";
        if (t.Fast.Count > 0) z += $" Eine Unit fehlt zu: {string.Join("; ", t.Fast.Select(l => $"{l.Trait} ({Namen(l.Units)})"))}.";
        if (t.Weg is { } w) z += $" Weg ohne Emblem für genau einen Kampf auf Level {Regel.Level}: {Namen(w.Rein)} rein{(w.Raus.Count == 0 ? "" : $", {Namen(w.Raus)} raus")}.";
        return z + " Zähle zuerst die aktiven Traits links im Bild: Ein Emblem bringt oft einen davon. Fehlt nur noch einer, nimm die billigste Unit, die ihn aktiv macht, nicht die stärkere.";
    }
}

public static class Freischalt
{
    private sealed record Datei([property: JsonPropertyName("patch")] string Patch, [property: JsonPropertyName("units")] List<Freischaltung> Units);

    public static (string Patch, IReadOnlyDictionary<string, Freischaltung> Regeln) Lade(string ordner)
    {
        try
        {
            return JsonSerializer.Deserialize<Datei>(File.ReadAllText(Path.Combine(ordner, "freischalt.json"))) is { Patch: { } patch, Units: { } units }
                ? (patch, units.DistinctBy(u => u.Unit).ToDictionary(u => u.Unit)) : ("", new Dictionary<string, Freischaltung>());
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return ("", new Dictionary<string, Freischaltung>()); }
    }

    public static List<FreischaltTipp> Offen(Comp comp, int phaseIndex, int? level, Runde? runde, IReadOnlyCollection<string> da, IReadOnlyCollection<string> gekauft, DataStore store)
    {
        var regeln = store.Freischaltungen(store.Plan.Patch);
        if (comp.Phasen.Count == 0 || regeln.Count == 0) return [];
        int jetzt = Math.Clamp(phaseIndex, 0, comp.Phasen.Count - 1);
        var aus = new List<FreischaltTipp>();
        var gesehen = new HashSet<string>();
        for (int i = jetzt; i < Math.Min(jetzt + 3, comp.Phasen.Count); i++)
            foreach (var u in comp.Phasen[i].Board)
            {
                if (!regeln.TryGetValue(u.Bild, out var r) || da.Contains(u.Bild) || gekauft.Contains(u.Bild) || !gesehen.Add(u.Bild)) continue;
                bool traits = r.Art == "traits";
                if (traits && (level ?? 0) < r.Level - 1) continue;
                if (!traits && r.Units.Count == 0 && i > jetzt && r.Bis is null) continue;
                if (runde is not null && Runde.Parse(r.Bis) is { } bis && runde.CompareTo(bis) > 0) continue;
                if (r.Level > 0 && (level ?? 0) < r.Level - 1 && !(runde is not null && runde.CompareTo(new Runde(3, 5)) >= 0)) continue;
                if (traits)
                {
                    var plan = store.Traits.Plan(comp, u.Bild, r.Ziel, r.Level, regeln.Keys.ToHashSet(), gekauft, store);
                    aus.Add(new FreischaltTipp(u, r, (plan.Weg?.Rein ?? []).Select(store.UnitOderStart).OfType<UnitInfo>().ToList(), gekauft, plan));
                }
                else aus.Add(new FreischaltTipp(u, r, Helfer(r, comp, jetzt, gekauft, store), gekauft));
            }
        return aus;
    }

    private static List<UnitInfo> Helfer(Freischaltung r, Comp comp, int jetzt, IReadOnlyCollection<string> gekauft, DataStore store)
    {
        var plan = comp.Phasen.Take(jetzt + 2).SelectMany(p => p.Board).Select(u => u.Bild).ToHashSet();
        var sortiert = r.Units.Select(store.UnitOderStart).OfType<UnitInfo>().Where(u => u.Kosten < 5 || gekauft.Contains(u.Bild))
            .OrderBy(u => gekauft.Contains(u.Bild) ? 0 : 1).ThenBy(u => plan.Contains(u.Bild) ? 0 : 1).ThenBy(u => u.Kosten).ToList();
        if (r.Art == "anzahl") return sortiert.Take(r.Ziel).ToList();
        int summe = 0;
        var aus = new List<UnitInfo>();
        foreach (var u in sortiert)
        {
            if (summe >= r.Ziel + 2 || aus.Count >= 6) break;
            aus.Add(u);
            summe += u.Kosten <= 2 ? 2 : 1;
        }
        return aus;
    }

    public static HashSet<string> Schutz(IEnumerable<FreischaltTipp>? tipps) => (tipps ?? []).SelectMany(t => t.Helfer).Select(u => u.Bild).ToHashSet();

    public static IEnumerable<string> Zeilen(IEnumerable<FreischaltTipp>? tipps, DataStore store) => (tipps ?? []).Select(t =>
        $"GESPERRT: {t.Unit.Name} war noch nie im Shop und ist wahrscheinlich nicht freigeschaltet. Bedingung: {t.Regel.De}."
        + (t.Traits is not null ? t.Zeile(store) : t.Helfer.Count == 0 ? "" : $" Dafür behalten und zusammen aufstellen: {string.Join(", ", t.Helfer.Select(u => u.Name))}.")
        + $" Das hat Vorrang vor dem Rollen nach {t.Unit.Name}. Steht {t.Unit.Name} schon auf Board oder Bank, ist das erledigt.");

    public static string Block(IEnumerable<string> units, string patch, DataStore store)
    {
        var regeln = store.Freischaltungen(patch);
        var zeilen = units.Distinct().Where(regeln.ContainsKey).Select(u => (Name: store.UnitName(u), Regel: regeln[u]))
            .Select(x => $"- {x.Name}: {x.Regel.De}" + (x.Regel.Units.Count == 0 ? "" : $" ({string.Join(", ", x.Regel.Units.Select(store.UnitName))})")).ToList();
        return zeilen.Count == 0 ? "" : "\n\nFREISCHALTUNG (diese Units sind anfangs gesperrt und kommen erst nach der Bedingung in den Shop):\n" + string.Join("\n", zeilen);
    }

    public static string BlockFuer(string patch, DataStore store) => Block(store.Freischaltungen(patch).Keys.Order(StringComparer.Ordinal), patch, store);

    public static LiveRat Saeubere(LiveRat rat, IReadOnlyList<FreischaltTipp> tipps, DataStore store)
    {
        if (tipps.Count == 0) return rat;
        var zu = tipps.Select(t => t.Unit.Bild).ToHashSet();
        return rat with
        {
            Ablauf = rat.Ablauf.Where(t => AblaufSchritt.Parse(t, store) is not { Art: AblaufArt.Suchen, Unit: { } u } || !zu.Contains(u.Bild)).ToList(),
            Fehlt = rat.Fehlt.Where(n => store.FindUnit(n) is not { } u || !zu.Contains(u.Bild)).ToList()
        };
    }
}
