using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record Bereich(
    [property: JsonPropertyName("von")] int? Von = null,
    [property: JsonPropertyName("bis")] int? Bis = null)
{
    public bool Contains(int wert) => wert >= (Von ?? int.MinValue) && wert <= (Bis ?? int.MaxValue);
}

public sealed record Regel(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("thema")] string Thema,
    [property: JsonPropertyName("prio")] int Prio,
    [property: JsonPropertyName("de")] string De,
    [property: JsonPropertyName("en")] string En,
    [property: JsonPropertyName("ab")] string? Ab = null,
    [property: JsonPropertyName("bis")] string? Bis = null,
    [property: JsonPropertyName("level")] Bereich? Level = null,
    [property: JsonPropertyName("gold")] Bereich? Gold = null,
    [property: JsonPropertyName("hp")] Bereich? Hp = null,
    [property: JsonPropertyName("stil")] List<string>? Stil = null,
    [property: JsonPropertyName("units")] List<string>? Units = null,
    [property: JsonPropertyName("sofort")] bool? Sofort = null,
    [property: JsonPropertyName("quelle")] string? Quelle = null,
    [property: JsonPropertyName("patch")] string? Patch = null,
    [property: JsonPropertyName("rang")] List<string>? Rang = null,
    [property: JsonPropertyName("zeitlos")] bool? Zeitlos = null,
    [property: JsonPropertyName("serie")] string? Serie = null)
{
    public string Text(AppLanguage lang) => lang == AppLanguage.En ? En : De;
}

public sealed record GrundlagenText(
    [property: JsonPropertyName("de")] string De,
    [property: JsonPropertyName("en")] string En,
    [property: JsonPropertyName("rang")] List<string>? Rang = null,
    [property: JsonPropertyName("zeitlos")] bool? Zeitlos = null,
    [property: JsonPropertyName("id")] string? Id = null)
{
    public string Text(AppLanguage lang) => Lang.T(De, En, lang);
}

public sealed record WissensBasis(
    [property: JsonPropertyName("patch")] string Patch,
    [property: JsonPropertyName("stand")] string Stand,
    [property: JsonPropertyName("grundlagen")] List<GrundlagenText> Grundlagen,
    [property: JsonPropertyName("regeln")] List<Regel> Regeln)
{
    [JsonPropertyName("starter")] public List<Starter>? Starter { get; init; }
    [JsonIgnore] public List<GrundlagenText> Denkweise { get; init; } = [];

    public static readonly WissensBasis Leer = new("", "", new(), new());

    public WissensBasis OnlyTimeless() => this with
    {
        Grundlagen = Grundlagen.Where(g => g.Zeitlos == true).ToList(),
        Regeln = Regeln.Where(r => r.Zeitlos == true).ToList(),
        Starter = null
    };

    public WissensBasis ForPlan(string planPatch)
    {
        static string Set(string patch) => patch.Split('.')[0];
        return planPatch.Length > 0 && Patch.Length > 0 && Set(planPatch) != Set(Patch) ? OnlyTimeless() : this;
    }

    public WissensBasis ForRank(Rang rang) => this with
    {
        Grundlagen = Grundlagen.Where(g => g.Rang?.Contains(rang.Key()) ?? true).ToList(),
        Regeln = Regeln.Where(r => r.Rang?.Contains(rang.Key()) ?? true).ToList()
    };

    public static WissensBasis Load(string resourcesDir)
    {
        try
        {
            var b = JsonSerializer.Deserialize<WissensBasis>(File.ReadAllText(Path.Combine(resourcesDir, "wissen.json")));
            return b is { Grundlagen: not null, Regeln: not null } ? b : Leer;
        }
        catch { return Leer; }
    }
}

public sealed record SpielLage(Runde? Runde, int? Level, int? Gold, int? Hp, string Stil, IReadOnlySet<string> Units, Serie? Serie = null)
{
    public static SpielLage For(Runde? runde, int? level, int? gold, int? hp, Comp comp, Serie? serie = null) =>
        new(runde, level, gold, hp, StilKey(comp.Stil), comp.Board.Select(u => u.Bild).ToHashSet(StringComparer.OrdinalIgnoreCase), serie);

    public static string StilKey(string text)
    {
        var t = (text ?? "").ToLowerInvariant();
        var last = t.LastOrDefault(char.IsAsciiDigit);
        var ziffer = last == default ? "" : last.ToString();
        if (t.Contains("reroll", StringComparison.Ordinal)) return "reroll" + ziffer;
        if (t.Contains("fast", StringComparison.Ordinal)) return "fast" + ziffer;
        return t;
    }
}

public static class Wissen
{
    public static int? Score(Regel r, SpielLage l, bool certainOnly)
    {
        int punkte = r.Prio * 10;
        if (r.Ab is not null || r.Bis is not null)
        {
            if (l.Runde is not null)
            {
                if (Runde.Parse(r.Ab) is { } ab && l.Runde.CompareTo(ab) < 0) return null;
                if (Runde.Parse(r.Bis) is { } bis && l.Runde.CompareTo(bis) > 0) return null;
                punkte += 6;
            }
            else if (certainOnly) return null;
        }
        foreach (var (bereich, wert) in new[] { (r.Level, l.Level), (r.Gold, l.Gold), (r.Hp, l.Hp) })
        {
            if (bereich is null) continue;
            if (wert is not int w)
            {
                if (certainOnly) return null;
                punkte -= 4;
            }
            else if (!bereich.Contains(w)) return null;
            else punkte += 5;
        }
        if (r.Serie is { } art)
        {
            if (l.Serie is { } s)
            {
                if (!s.Laeuft || !s.Flamme.ToString().Equals(art, StringComparison.OrdinalIgnoreCase)) return null;
                punkte += 10;
            }
            else if (certainOnly) return null;
        }
        if (r.Stil is { Count: > 0 })
        {
            if (!r.Stil.Any(s => s.Length > 0 && l.Stil.StartsWith(s, StringComparison.Ordinal))) return null;
            punkte += 7;
        }
        if (r.Units is { Count: > 0 })
        {
            if (!r.Units.Any(l.Units.Contains)) return null;
            punkte += 7;
        }
        return punkte;
    }

    public static List<Regel> Select(SpielLage lage, WissensBasis basis, int max = 10, int perTopic = 3)
    {
        var counts = new Dictionary<string, int>();
        var result = new List<Regel>();
        var scored = basis.Regeln
            .Select(r => (Regel: r, Punkte: Score(r, lage, certainOnly: false)))
            .Where(x => x.Punkte is not null)
            .OrderByDescending(x => x.Punkte);
        foreach (var (regel, _) in scored)
        {
            int n = counts.GetValueOrDefault(regel.Thema);
            if (n >= perTopic) continue;
            counts[regel.Thema] = n + 1;
            result.Add(regel);
            if (result.Count >= max) break;
        }
        return result;
    }

    public static Regel? Instant(SpielLage lage, WissensBasis basis) => basis.Regeln
        .Where(r => r.Sofort == true)
        .Select(r => (Regel: r, Punkte: Score(r, lage, certainOnly: true)))
        .Where(x => x.Punkte is not null)
        .OrderByDescending(x => x.Punkte)
        .Select(x => x.Regel)
        .FirstOrDefault();
}
