using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record AkademieUnit(string Key, int Sterne, List<string> Items, int? Platz)
{
    public int? Reihe => Platz / 7;
    public int? Spalte => Platz % 7;
}

public sealed record AkademieComp(string Slug, string Titel, string Stufe, int Platz, string Stil, string? Haupt,
    List<AkademieUnit> Final, List<AkademieUnit> Frueh, List<string> Karussell, List<string> Spaet, string Tipps)
{
    public IEnumerable<AkademieUnit> Traeger => Final.Where(u => u.Items.Count >= 2)
        .OrderByDescending(u => u.Key == Haupt).ThenByDescending(u => u.Items.Count).ThenByDescending(u => u.Reihe).Take(3);
}

public sealed record Champion(string Name, int Kosten, string Bildpfad);

public static class Akademie
{
    public const string Seite = "https://tftacademy.com/tierlist/comps";
    public static readonly string[] Standard = ["set-19-draven-kaisa", "set-19-ahri-yuumi"];

    public static string Schluessel(string api) => Regex.Replace(api.ToLowerInvariant(), @"^da_(19_)?|19(_indie)?$", "");

    public static (string Patch, List<AkademieComp> Comps) Lies(string html, IReadOnlySet<string> champions)
    {
        var skript = Regex.Match(html, @"<script type=""application/json""[^>]*data-url=""/api/tierlist/comps[^""]*""[^>]*>(.*?)</script>", RegexOptions.Singleline);
        var patch = Regex.Match(html, @"Patch (\d+\.\d+[a-z]?)").Groups[1].Value;
        if (!skript.Success) return (patch, []);
        try
        {
            using var huelle = JsonDocument.Parse(skript.Groups[1].Value);
            using var inhalt = JsonDocument.Parse(huelle.RootElement.GetProperty("body").GetString()!);
            var comps = Liste(inhalt.RootElement, "guides").Select(g => LiesComp(g, champions)).OfType<AkademieComp>()
                .OrderBy(c => "SAB".IndexOf(c.Stufe, StringComparison.Ordinal)).ThenBy(c => c.Platz).DistinctBy(c => c.Slug).ToList();
            return (patch, comps);
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentNullException) { return (patch, []); }
    }

    public static List<AkademieComp> Waehle(IReadOnlyList<AkademieComp> comps, IReadOnlyCollection<string> fest, int anzahl)
    {
        var pflicht = comps.Where(c => fest.Contains(c.Slug)).ToList();
        var rest = comps.Where(c => !fest.Contains(c.Slug)).Take(Math.Max(0, anzahl - pflicht.Count));
        var wahl = pflicht.Concat(rest).ToHashSet();
        return comps.Where(wahl.Contains).ToList();
    }

    private static AkademieComp? LiesComp(JsonElement g, IReadOnlySet<string> champions)
    {
        if (g.ValueKind != JsonValueKind.Object || Text(g, "compSlug") is not { Length: > 0 } slug || Text(g, "tier") is not ("S" or "A" or "B") || !g.TryGetProperty("isPublic", out var frei) || frei.ValueKind != JsonValueKind.True) return null;
        List<AkademieUnit> Units(string feld) => Liste(g, feld).Where(u => champions.Contains(Schluessel(Text(u, "apiName"))))
            .Select(u => new AkademieUnit(Schluessel(Text(u, "apiName")), Math.Clamp(Zahl(u, "stars") ?? 2, 1, 3),
                Liste(u, "items").Where(i => i.ValueKind == JsonValueKind.String).Select(i => i.GetString()!.ToLowerInvariant()).ToList(),
                Zahl(u, "boardIndex") is >= 0 and < 28 and var p ? p : null)).DistinctBy(u => u.Key).ToList();
        var final = Units("finalComp").Where(u => u.Platz is not null).ToList();
        if (final.Count < 6 || final.Count > 10 || !final.Any(u => u.Items.Count >= 2)) return null;
        var haupt = g.TryGetProperty("mainChampion", out var m) && m.ValueKind == JsonValueKind.Object ? Schluessel(Text(m, "apiName")) : null;
        var spaet = Units("levelUpUnits").Concat(Units("maxCap")).Select(u => u.Key).Distinct().ToList();
        var tipps = string.Join(" ", Liste(g, "tips").Select(t => $"{Text(t, "stage")}: {Text(t, "tip")}").Append(Text(g, "augmentsTip")));
        return new(slug, Text(g, "metaTitle") is { Length: > 0 } t ? t : Text(g, "title"), Text(g, "tier"), Zahl(g, "displayIndex") ?? 9999, Text(g, "style"), haupt,
            final, Units("earlyComp"), Liste(g, "carousel").Select(i => Text(i, "apiName").ToLowerInvariant()).ToList(), spaet, tipps.Length > 1500 ? tipps[..1500] : tipps);
    }

    private static IEnumerable<JsonElement> Liste(JsonElement e, string feld) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(feld, out var l) && l.ValueKind == JsonValueKind.Array ? l.EnumerateArray() : [];

    private static string Text(JsonElement e, string feld) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(feld, out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()!.Trim() : "";

    private static int? Zahl(JsonElement e, string feld) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(feld, out var z) && z.ValueKind == JsonValueKind.Number && z.TryGetInt32(out var n) ? n : null;

    public static Dictionary<string, Champion> LiesChampions(string html, string bildOrdner) =>
        Regex.Matches(html, @"/art/(da_[a-z0-9_]+?)-wide-popart\.webp.*?grade cost-(\d).*?<h3[^>]*>(.*?)</h3>", RegexOptions.Singleline)
            .DistinctBy(m => Schluessel(m.Groups[1].Value))
            .ToDictionary(m => Schluessel(m.Groups[1].Value), m => new Champion(
                Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(m.Groups[3].Value, "<[^>]+>", " ")), @"\s+", " ").Trim(),
                int.Parse(m.Groups[2].Value), $"{bildOrdner}/{m.Groups[1].Value}.webp"));

    public static List<Comp> MitFesten(List<Comp> neu, IReadOnlyCollection<string> fest, params Plan[] quellen)
    {
        var fehlend = fest.Where(f => neu.All(c => c.Quelle != f))
            .Select(f => quellen.Select(p => (Plan: p, Comp: p.Comps.FirstOrDefault(c => c.Quelle == f))).FirstOrDefault(x => x.Comp is not null)).Where(x => x.Comp is not null).ToList();
        var alle = neu.Concat(fehlend.Select(x => x.Comp!)).ToList();
        for (int i = 0; i < neu.Count && alle.Count > 1; i++)
            if (alle[i].PivotZu == i) alle[i] = alle[i] with { PivotZu = (i + 1) % alle.Count };
        for (int i = neu.Count; i < alle.Count; i++)
        {
            var (plan, comp) = fehlend[i - neu.Count];
            var ziel = plan.Comps.ElementAtOrDefault(comp!.PivotZu);
            int nr = ziel is null ? -1 : alle.FindIndex(c => c.Name == ziel.Name || c.Quelle is not null && c.Quelle == ziel.Quelle);
            if (nr >= 0 && nr != i) { alle[i] = comp with { PivotZu = nr }; continue; }
            nr = i == 0 ? alle.Count - 1 : 0;
            var (de, en) = (alle[nr].Name, alle[nr].For(AppLanguage.En).Name);
            alle[i] = comp with
            {
                PivotZu = nr, Pivot = $"Ist die Comp umkämpft, wechsle auf {de}.", PivotKurz = $"Umkämpft: {de}",
                En = (comp.En ?? new CompText()) with { Pivot = $"If the comp is contested, switch to {en}.", PivotKurz = $"Contested: {en}" }
            };
        }
        return alle;
    }
}
