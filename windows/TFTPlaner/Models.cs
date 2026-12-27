using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MediaColor = System.Windows.Media.Color;

namespace TFTPlaner;

public sealed record UnitInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("bild")] string Bild,
    [property: JsonPropertyName("kosten")] int Kosten);

public sealed record ItemInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("bild")] string Bild);

public sealed record Kit(
    [property: JsonPropertyName("unit")] UnitInfo Unit,
    [property: JsonPropertyName("items")] List<ItemInfo> Items);

public sealed record Phase(
    [property: JsonPropertyName("ab")] string Ab,
    [property: JsonPropertyName("aktion")] string Aktion,
    [property: JsonPropertyName("kurz")] string Kurz,
    [property: JsonPropertyName("ziel")] string Ziel,
    [property: JsonPropertyName("board")] List<UnitInfo> Board);

public sealed record Comp(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("stil")] string Stil,
    [property: JsonPropertyName("start")] string Start,
    [property: JsonPropertyName("pivot")] string Pivot,
    [property: JsonPropertyName("pivotKurz")] string PivotKurz,
    [property: JsonPropertyName("schnitt")] string Schnitt,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("pivotZu")] int PivotZu,
    [property: JsonPropertyName("board")] List<UnitInfo> Board,
    [property: JsonPropertyName("items")] List<Kit> Items,
    [property: JsonPropertyName("phasen")] List<Phase> Phasen)
{
    public int IndexForRound(Runde runde)
    {
        for (int i = Phasen.Count - 1; i >= 0; i--)
        {
            var ab = Runde.Parse(Phasen[i].Ab);
            if (ab is not null && ab.CompareTo(runde) <= 0)
                return i;
        }
        return 0;
    }

    public List<UnitInfo> AllUnits(int phaseIndex)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<UnitInfo>();
        IEnumerable<UnitInfo> sources = Enumerable.Empty<UnitInfo>();
        if (phaseIndex >= 0 && phaseIndex < Phasen.Count)
            sources = sources.Concat(Phasen[phaseIndex].Board);
        sources = sources.Concat(Board).Concat(Phasen.SelectMany(p => p.Board));
        foreach (var u in sources)
        {
            if (seen.Add(u.Bild))
                result.Add(u);
        }
        return result;
    }
}

public sealed record Plan(
    [property: JsonPropertyName("patch")] string Patch,
    [property: JsonPropertyName("stand")] string Stand,
    [property: JsonPropertyName("comps")] List<Comp> Comps);

public sealed record Runde(int Stage, int Round) : IComparable<Runde>
{
    private static readonly Regex RoundRegex = new(@"(?:^|[^0-9])([1-9])\s?[-–—]\s?([1-7])0?(?:$|[^0-9])", RegexOptions.Compiled);

    public string Text => $"{Stage}-{Round}";

    public int CompareTo(Runde? other)
    {
        if (other is null) return 1;
        int c = Stage.CompareTo(other.Stage);
        return c != 0 ? c : Round.CompareTo(other.Round);
    }

    public static Runde? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = RoundRegex.Match(text);
        if (!m.Success) return null;
        if (int.TryParse(m.Groups[1].Value, out int s) && int.TryParse(m.Groups[2].Value, out int r))
            return new Runde(s, r);
        return null;
    }
}

public sealed class Bestaetigung
{
    private Runde? _kandidat;

    public Runde? Next(Runde? r)
    {
        if (r is null) return null;
        bool confirmed = r == _kandidat;
        _kandidat = r;
        return confirmed ? r : null;
    }
}

public enum CoachModell
{
    Sonnet,
    Haiku
}

public static class CoachModellExtensions
{
    public static string CliName(this CoachModell m) => m == CoachModell.Haiku ? "haiku" : "sonnet";
    public static string Title(this CoachModell m) => m == CoachModell.Haiku ? "Haiku" : "Sonnet";
}

public enum LiveAktion
{
    Kaufen,
    Rollen,
    Leveln,
    Halten,
    Pivot
}

public static class LiveAktionExtensions
{
    public static LiveAktion Parse(string? text)
    {
        return (text ?? "").Trim().ToUpperInvariant() switch
        {
            "KAUFEN" or "BUY" => LiveAktion.Kaufen,
            "ROLLEN" or "REROLL" or "ROLL" => LiveAktion.Rollen,
            "LEVELN" or "LEVEL" or "LEVEL UP" => LiveAktion.Leveln,
            "PIVOT" or "PIVOTEN" or "WECHSELN" => LiveAktion.Pivot,
            _ => LiveAktion.Halten
        };
    }

    public static string Title(this LiveAktion a) => a switch
    {
        LiveAktion.Kaufen => "Kaufen",
        LiveAktion.Rollen => "Rollen",
        LiveAktion.Leveln => "Leveln",
        LiveAktion.Pivot => "Pivot!",
        _ => "Halten"
    };

    public static MediaColor Color(this LiveAktion a) => a switch
    {
        LiveAktion.Kaufen => MediaColor.FromRgb(26, 122, 66),
        LiveAktion.Rollen => MediaColor.FromRgb(184, 74, 0),
        LiveAktion.Leveln => MediaColor.FromRgb(28, 94, 209),
        LiveAktion.Pivot => MediaColor.FromRgb(194, 36, 56),
        _ => MediaColor.FromRgb(69, 84, 105)
    };
}

public sealed record PivotHinweis(bool Empfohlen, string? Comp, string Grund);

public sealed record LiveRat(
    LiveAktion Aktion,
    string? Runde,
    int? Level,
    int? Gold,
    int? Hp,
    List<string> Kaufen,
    string Empfehlung,
    string? ItemsTipp,
    string? BoardTipp,
    PivotHinweis Pivot,
    int? PivotCompIndex,
    int? DauerMs)
{
    public string? StandKurz
    {
        get
        {
            var parts = new List<string>();
            if (Level is int l) parts.Add($"Lv {l}");
            if (Gold is int g) parts.Add($"{g}g");
            if (Hp is int h) parts.Add($"{h} HP");
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }

    public List<UnitInfo> KaufUnits(DataStore store)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<UnitInfo>();
        foreach (var name in Kaufen)
        {
            var u = store.FindUnit(name);
            if (u is not null && seen.Add(u.Bild))
                list.Add(u);
        }
        return list;
    }

    public List<string> UnmappedBuys(DataStore store) =>
        Kaufen.Where(n => store.FindUnit(n) is null).ToList();

    public static LiveRat? Parse(string rawText, IReadOnlyList<Comp> comps, int? dauerMs = null)
    {
        var json = ExtractJsonObject(rawText);
        if (json is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var aktionStr = ReadString(root, "aktion") ?? "HALTEN";
            var aktion = LiveAktionExtensions.Parse(aktionStr);
            var runde = ReadNonEmpty(root, "runde");
            var level = ReadInt(root, "level");
            var gold = ReadInt(root, "gold");
            var hp = ReadInt(root, "hp");

            var kaufen = new List<string>();
            if (root.TryGetProperty("kaufen", out var kEl) && kEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in kEl.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        var s = item.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(s)) kaufen.Add(s);
                    }
                }
            }

            var empfehlung = ReadNonEmpty(root, "empfehlung") ?? ReadNonEmpty(root, "text");
            if (string.IsNullOrWhiteSpace(empfehlung)) return null;

            var itemsTipp = CleanOptional(ReadString(root, "items"));
            var boardTipp = CleanOptional(ReadString(root, "board"));

            bool pivotEmpfohlen = aktion == LiveAktion.Pivot;
            string? pivotComp = null;
            string pivotGrund = "";

            if (root.TryGetProperty("pivot", out var pEl) && pEl.ValueKind == JsonValueKind.Object)
            {
                if (pEl.TryGetProperty("empfohlen", out var eEl) &&
                    (eEl.ValueKind == JsonValueKind.True || eEl.ValueKind == JsonValueKind.False))
                {
                    pivotEmpfohlen = eEl.GetBoolean();
                }
                pivotComp = CleanOptional(ReadString(pEl, "comp"));
                pivotGrund = (ReadString(pEl, "grund") ?? "").Trim();
            }

            int? pivotIdx = pivotComp is not null ? FindCompIndex(pivotComp, comps) : null;
            var finalAktion = pivotEmpfohlen && aktion == LiveAktion.Halten ? LiveAktion.Pivot : aktion;

            return new LiveRat(
                finalAktion,
                runde,
                level,
                gold,
                hp,
                kaufen,
                empfehlung,
                itemsTipp,
                boardTipp,
                new PivotHinweis(pivotEmpfohlen, pivotComp, pivotGrund),
                pivotIdx,
                dauerMs);
        }
        catch
        {
            return null;
        }
    }

    public static int? FindCompIndex(string name, IReadOnlyList<Comp> comps)
    {
        var norm = TextUtil.Normalize(name);
        if (string.IsNullOrEmpty(norm)) return null;

        for (int i = 0; i < comps.Count; i++)
            if (TextUtil.Normalize(comps[i].Name) == norm) return i;

        for (int i = 0; i < comps.Count; i++)
        {
            var cn = TextUtil.Normalize(comps[i].Name);
            if (cn.Contains(norm, StringComparison.Ordinal) || norm.Contains(cn, StringComparison.Ordinal))
                return i;
        }

        var words = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToArray();
        int? bestIdx = null;
        int bestHits = 0;
        for (int i = 0; i < comps.Count; i++)
        {
            var cn = TextUtil.Normalize(comps[i].Name);
            int hits = words.Count(w => cn.Contains(w, StringComparison.Ordinal));
            if (hits > bestHits)
            {
                bestHits = hits;
                bestIdx = i;
            }
        }
        return bestIdx;
    }

    private static string? ExtractJsonObject(string text)
    {
        var cleaned = text.Replace("```json", "", StringComparison.OrdinalIgnoreCase)
                          .Replace("```", "", StringComparison.Ordinal)
                          .Trim();
        int start = cleaned.IndexOf('{');
        int end = cleaned.LastIndexOf('}');
        if (start < 0 || end < start) return null;
        return cleaned[start..(end + 1)];
    }

    private static string? ReadString(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v)) return null;
        return v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    private static string? ReadNonEmpty(JsonElement el, string prop)
    {
        var s = ReadString(el, prop)?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    private static string? CleanOptional(string? s)
    {
        var t = s?.Trim();
        if (string.IsNullOrEmpty(t) ||
            t.Equals("null", StringComparison.OrdinalIgnoreCase) ||
            t.Equals("keine", StringComparison.OrdinalIgnoreCase))
            return null;
        return t;
    }

    private static int? ReadInt(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i)) return i;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d)) return (int)Math.Round(d);
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString()?.Trim(), out int p)) return p;
        return null;
    }
}

public sealed record HudStand(int? Level, int? Gold, List<string> ShopNamen)
{
    public string? Kurz
    {
        get
        {
            var parts = new List<string>();
            if (Level is int l) parts.Add($"Lv {l}");
            if (Gold is int g) parts.Add($"{g}g");
            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }
}

public static class ShopAbgleich
{
    private static readonly Regex LevelRegex = new(@"(?i)(?:lvl?|level|stufe)\.?\s*([1-9]|10)(?:$|[^0-9])", RegexOptions.Compiled);
    private static readonly Regex GoldRegex = new(@"^([0-9]{1,3})g?$", RegexOptions.Compiled);

    public static HudStand RecognizeHud(IEnumerable<string> lines, DataStore store)
    {
        int? level = null;
        int? gold = null;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shop = new List<string>();

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (string.IsNullOrEmpty(line)) continue;

            if (level is null)
            {
                var lm = LevelRegex.Match(line);
                if (lm.Success && int.TryParse(lm.Groups[1].Value, out int l))
                    level = l;
            }

            if (gold is null)
            {
                var gm = GoldRegex.Match(line);
                if (gm.Success && int.TryParse(gm.Groups[1].Value, out int g) && g is >= 0 and <= 250 && (g == 0 || g >= 6))
                    gold = g;
            }

            var exact = store.FindUnit(line);
            if (exact is not null)
            {
                if (seen.Add(exact.Bild)) shop.Add(exact.Name);
                continue;
            }

            var normLine = TextUtil.Normalize(line);
            foreach (var u in store.AllUnits)
            {
                var normUnit = TextUtil.Normalize(u.Name);
                if (normUnit.Length < 3) continue;
                if (normLine == normUnit || normLine.StartsWith(normUnit + " ", StringComparison.Ordinal))
                {
                    if (seen.Add(u.Bild)) shop.Add(u.Name);
                }
            }
        }

        return new HudStand(level, gold, shop);
    }

    public static List<UnitInfo> Matches(HudStand hud, Comp comp, int phaseIndex, DataStore store)
    {
        var targets = comp.AllUnits(phaseIndex);
        var byKey = targets.ToDictionary(u => u.Bild, u => u, StringComparer.OrdinalIgnoreCase);
        var prio = phaseIndex >= 0 && phaseIndex < comp.Phasen.Count
            ? new HashSet<string>(comp.Phasen[phaseIndex].Board.Select(u => u.Bild), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hits = new List<UnitInfo>();
        foreach (var name in hud.ShopNamen)
        {
            var u = store.FindUnit(name);
            if (u is not null && byKey.TryGetValue(u.Bild, out var target) && seen.Add(target.Bild))
                hits.Add(target);
        }

        return hits.OrderBy(u => prio.Contains(u.Bild) ? 0 : 1).ToList();
    }
}

public static class TextUtil
{
    public static string Normalize(string text) =>
        text.ToLowerInvariant()
            .Replace("'", "")
            .Replace("’", "")
            .Replace("-", " ")
            .Replace(".", "")
            .Trim();
}

public sealed class DataStore
{
    public Plan Plan { get; }
    public string ResourcesDir { get; }
    public List<UnitInfo> AllUnits { get; }
    private readonly Dictionary<string, UnitInfo> _byKey;

    public DataStore(string resourcesDir)
    {
        ResourcesDir = resourcesDir;
        var jsonPath = Path.Combine(resourcesDir, "comps.json");
        var json = File.ReadAllText(jsonPath);
        Plan = JsonSerializer.Deserialize<Plan>(json)
               ?? throw new InvalidOperationException($"Failed to parse {jsonPath}");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AllUnits = new List<UnitInfo>();
        foreach (var c in Plan.Comps)
        {
            foreach (var u in c.Board.Concat(c.Phasen.SelectMany(p => p.Board)).Concat(c.Items.Select(k => k.Unit)))
            {
                if (seen.Add(u.Bild)) AllUnits.Add(u);
            }
        }

        _byKey = new Dictionary<string, UnitInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in AllUnits)
        {
            _byKey[u.Bild] = u;
            _byKey[TextUtil.Normalize(u.Name)] = u;
        }
    }

    public UnitInfo? FindUnit(string name)
    {
        var norm = TextUtil.Normalize(name);
        if (_byKey.TryGetValue(norm, out var u)) return u;
        var compact = norm.Replace(" ", "");
        return _byKey.TryGetValue(compact, out var u2) ? u2 : null;
    }

    public string ImagePath(string key) => Path.Combine(ResourcesDir, "img", $"{key}.webp");

    public static MediaColor ActionColor(string aktion) => aktion switch
    {
        "Rollen" => MediaColor.FromRgb(184, 74, 0),
        "Sammeln" => MediaColor.FromRgb(26, 122, 66),
        _ => MediaColor.FromRgb(28, 94, 209)
    };

    public static MediaColor CostColor(int cost) => cost switch
    {
        1 => MediaColor.FromRgb(138, 145, 156),
        2 => MediaColor.FromRgb(31, 163, 89),
        3 => MediaColor.FromRgb(43, 122, 224),
        4 => MediaColor.FromRgb(176, 59, 214),
        _ => MediaColor.FromRgb(224, 158, 13)
    };
}

public sealed class AppSettings
{
    public int CompIndex { get; set; } = 0;
    public double Skala { get; set; } = 0.9;
    public bool LiveAktiv { get; set; } = true;
    public bool AutoBeiRunde { get; set; } = true;
    public bool Gesperrt { get; set; } = false;
    public string Modell { get; set; } = "sonnet";
    public double? OverlayLeft { get; set; }
    public double? OverlayTop { get; set; }
    public int RegionX { get; set; } = 680;
    public int RegionY { get; set; } = 0;
    public int RegionW { get; set; } = 360;
    public int RegionH { get; set; } = 60;

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TFT-Planer", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (loaded is not null) return loaded;
            }
        }
        catch { }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(SettingsPath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
