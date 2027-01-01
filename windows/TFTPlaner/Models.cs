using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MediaColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfSize = System.Windows.Size;

namespace TFTPlaner;

public enum AppLanguage { De, En }

public static class Lang
{
    public static string T(string de, string en, AppLanguage lang) => lang == AppLanguage.En ? en : de;

    public static string TranslateAction(string aktion, AppLanguage lang) => lang == AppLanguage.En
        ? aktion switch { "Rollen" => "Roll", "Sammeln" => "Collect", "Leveln" => "Level", _ => aktion }
        : aktion;
}

public enum AboAnbieter { Claude, Codex, Gemini, Api }

public static class AboAnbieterExtensions
{
    public static string Title(this AboAnbieter a) => a switch
    {
        AboAnbieter.Claude => "Claude",
        AboAnbieter.Codex => "ChatGPT",
        AboAnbieter.Gemini => "Gemini",
        _ => "API-Key"
    };

    public static string Short(this AboAnbieter a) => a switch
    {
        AboAnbieter.Claude => "Claude",
        AboAnbieter.Codex => "ChatGPT",
        AboAnbieter.Gemini => "Gemini",
        _ => "API"
    };

    public static string LoginCommand(this AboAnbieter a) => a switch
    {
        AboAnbieter.Claude => "claude auth login",
        AboAnbieter.Codex => "codex login",
        AboAnbieter.Gemini => "gemini",
        _ => ""
    };

    public static AboAnbieter Parse(string? s) => (s ?? "").ToLowerInvariant() switch
    {
        "codex" => AboAnbieter.Codex,
        "gemini" => AboAnbieter.Gemini,
        "api" => AboAnbieter.Api,
        _ => AboAnbieter.Claude
    };
}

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

public sealed record ItemAlternative(
    [property: JsonPropertyName("unit")] UnitInfo Unit,
    [property: JsonPropertyName("items")] List<ItemInfo> Items);

public sealed record ItemPlan(
    [property: JsonPropertyName("reihenfolge")] List<ItemInfo> Reihenfolge,
    [property: JsonPropertyName("komponenten")] List<ItemInfo> Komponenten,
    [property: JsonPropertyName("alternativen")] List<ItemAlternative> Alternativen);

public sealed record HexPlatz(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("bild")] string Bild,
    [property: JsonPropertyName("kosten")] int Kosten,
    [property: JsonPropertyName("row")] int Row,
    [property: JsonPropertyName("col")] int Col,
    [property: JsonPropertyName("rolle")] string Rolle,
    [property: JsonPropertyName("sterne")] int? Sterne = 2,
    [property: JsonPropertyName("warnung")] bool? Warnung = false);

public static class HexOrdnung
{
    public static List<HexPlatz> Entzerren(IEnumerable<HexPlatz> plaetze)
    {
        var belegt = new HashSet<int>();
        var result = new List<HexPlatz>();
        foreach (var p in plaetze)
        {
            int row = Math.Clamp(p.Row, 0, 3), col = Math.Clamp(p.Col, 0, 6);
            if (NextFree(row, col, belegt) is not { } frei) break;
            belegt.Add(frei.Row * 7 + frei.Col);
            result.Add(p with { Row = frei.Row, Col = frei.Col });
        }
        return result;
    }

    private static (int Row, int Col)? NextFree(int row, int col, HashSet<int> belegt)
    {
        static double X(int r, int c) => c + (r % 2 == 1 ? 0.5 : 0);
        (int Row, int Col)? best = null;
        double bestDist = double.MaxValue;
        for (int r = 0; r < 4; r++)
            for (int c = 0; c < 7; c++)
            {
                if (belegt.Contains(r * 7 + c)) continue;
                double dx = X(r, c) - X(row, col), dy = (r - row) * 1.5;
                double dist = dx * dx + dy * dy;
                if (dist < bestDist) { bestDist = dist; best = (r, c); }
            }
        return best;
    }
}

public sealed record PhaseText(
    [property: JsonPropertyName("kurz")] string? Kurz = null,
    [property: JsonPropertyName("ziel")] string? Ziel = null);

public sealed record CompText(
    [property: JsonPropertyName("name")] string? Name = null,
    [property: JsonPropertyName("stil")] string? Stil = null,
    [property: JsonPropertyName("start")] string? Start = null,
    [property: JsonPropertyName("pivot")] string? Pivot = null,
    [property: JsonPropertyName("pivotKurz")] string? PivotKurz = null);

public sealed record Phase(
    [property: JsonPropertyName("ab")] string Ab,
    [property: JsonPropertyName("aktion")] string Aktion,
    [property: JsonPropertyName("kurz")] string Kurz,
    [property: JsonPropertyName("ziel")] string Ziel,
    [property: JsonPropertyName("board")] List<UnitInfo> Board,
    [property: JsonPropertyName("aufstellung")] List<HexPlatz>? Aufstellung = null,
    [property: JsonPropertyName("en")] PhaseText? En = null,
    [property: JsonPropertyName("halter")] List<Kit>? Halter = null,
    [property: JsonPropertyName("itemText")] GrundlagenText? ItemText = null)
{
    public Phase For(AppLanguage lang) => lang == AppLanguage.En && En is not null
        ? this with { Kurz = En.Kurz ?? Kurz, Ziel = En.Ziel ?? Ziel }
        : this;
}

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
    [property: JsonPropertyName("phasen")] List<Phase> Phasen,
    [property: JsonPropertyName("aufstellung")] List<HexPlatz>? Aufstellung = null,
    [property: JsonPropertyName("en")] CompText? En = null,
    [property: JsonPropertyName("raenge")] Dictionary<string, double>? Raenge = null,
    [property: JsonPropertyName("itemplan")] ItemPlan? ItemPlan = null,
    [property: JsonPropertyName("quelle")] string? Quelle = null)
{
    public IEnumerable<string> ItemLines(int phaseIndex)
    {
        static string Names(IEnumerable<ItemInfo> items) => string.Join(", ", items.Select(i => i.Name));
        static string Holders(IEnumerable<(UnitInfo Unit, List<ItemInfo> Items)> kits) => string.Join("; ", kits.Select(k => $"{k.Unit.Name} = {Names(k.Items)}"));
        if (ItemPlan is { Reihenfolge.Count: > 0 } plan)
            yield return $"Item-Reihenfolge: {string.Join(" > ", plan.Reihenfolge.Select(i => i.Name))}. Komponenten: {Names(plan.Komponenten)}.";
        if (phaseIndex >= 0 && phaseIndex < Phasen.Count)
        {
            var phase = Phasen[phaseIndex];
            if (phase.Halter is { Count: > 0 } halter) yield return $"Jetzt trägt: {Holders(halter.Select(k => (k.Unit, k.Items)))}.";
            if (phase.ItemText is { } text) yield return $"Items in dieser Phase: {text.De}";
        }
        if (ItemPlan is { Alternativen.Count: > 0 } alt) yield return $"Gute Alternativen: {Holders(alt.Alternativen.Select(a => (a.Unit, a.Items)))}.";
    }

    public Comp For(AppLanguage lang) => lang == AppLanguage.En
        ? this with
        {
            Name = En?.Name ?? Name, Stil = En?.Stil ?? Stil, Start = En?.Start ?? Start, Pivot = En?.Pivot ?? Pivot,
            PivotKurz = En?.PivotKurz ?? PivotKurz, Phasen = Phasen.Select(p => p.For(lang)).ToList()
        }
        : this;

    public int IndexForRound(Runde runde)
    {
        int best = 0;
        Runde? bestAb = null;
        for (int i = 0; i < Phasen.Count; i++)
        {
            var ab = Runde.FromPhase(Phasen[i].Ab);
            if (ab is null || ab.CompareTo(runde) > 0) continue;
            if (bestAb is null || ab.CompareTo(bestAb) >= 0) { best = i; bestAb = ab; }
        }
        return best;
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
            if (seen.Add(u.Bild)) result.Add(u);
        return result;
    }

    public List<HexPlatz> CurrentLayout(int phaseIndex)
    {
        if (phaseIndex >= 0 && phaseIndex < Phasen.Count && Phasen[phaseIndex].Aufstellung is { Count: > 0 } p)
            return HexOrdnung.Entzerren(p);
        if (Aufstellung is { Count: > 0 } a)
            return HexOrdnung.Entzerren(a);
        var list = (phaseIndex >= 0 && phaseIndex < Phasen.Count) ? Phasen[phaseIndex].Board : Board;
        return HexOrdnung.Entzerren(list.Select((u, idx) =>
        {
            bool isCarry = Items.Count > 0 && Items[0].Unit.Bild.Equals(u.Bild, StringComparison.OrdinalIgnoreCase);
            return new HexPlatz(u.Name, u.Bild, u.Kosten, isCarry ? 3 : (idx < 5 ? 0 : 3), isCarry ? 0 : (idx % 7), isCarry ? "carry" : "tank");
        }));
    }
}

public sealed record Plan(
    [property: JsonPropertyName("patch")] string Patch,
    [property: JsonPropertyName("stand")] string Stand,
    [property: JsonPropertyName("comps")] List<Comp> Comps,
    [property: JsonPropertyName("basis")] string? Basis = null,
    [property: JsonPropertyName("quelle")] string? Quelle = null)
{
    [JsonIgnore]
    public bool Usable => Comps is { Count: > 0 } && Comps.All(c =>
        c is { Phasen.Count: > 0, Board: not null, Items: not null, Name: not null, Stil: not null, Code: not null }
        && c.Items.All(k => k is { Unit.Bild: not null, Items: not null })
        && c.Board.All(u => u is { Name: not null, Bild: not null })
        && c.Phasen.All(p => p is { Ab: not null, Board: not null } && p.Board.All(u => u is { Name: not null, Bild: not null })));
}

public sealed class NormPunkt
{
    public double X { get; set; }
    public double Y { get; set; }
    public NormPunkt() { }
    public NormPunkt(double x, double y) { X = x; Y = y; }
}

public sealed class BoardTrapez
{
    public NormPunkt TopLeft { get; set; } = new(0.2645, 0.3606);
    public NormPunkt TopRight { get; set; } = new(0.708, 0.3602);
    public NormPunkt BottomLeft { get; set; } = new(0.2322, 0.6429);
    public NormPunkt BottomRight { get; set; } = new(0.7397, 0.643);

    public static BoardTrapez Standard() => new();

    public static BoardTrapez AlterStandard() => new()
    {
        TopLeft = new(0.258, 0.475), TopRight = new(0.722, 0.475), BottomLeft = new(0.205, 0.748), BottomRight = new(0.775, 0.748)
    };

    [JsonIgnore]
    public NormPunkt[] Corners => [TopLeft, TopRight, BottomLeft, BottomRight];

    public BoardTrapez Map(Func<NormPunkt, NormPunkt> f) => new()
    {
        TopLeft = f(TopLeft), TopRight = f(TopRight), BottomLeft = f(BottomLeft), BottomRight = f(BottomRight)
    };

    public WpfPoint Project(double u, double v, WpfSize size)
    {
        double ax = TopRight.X - BottomRight.X, ay = TopRight.Y - BottomRight.Y;
        double bx = BottomLeft.X - BottomRight.X, by = BottomLeft.Y - BottomRight.Y;
        double sx = TopLeft.X - TopRight.X + BottomRight.X - BottomLeft.X;
        double sy = TopLeft.Y - TopRight.Y + BottomRight.Y - BottomLeft.Y;
        double det = ax * by - bx * ay;
        double g = Math.Abs(det) < 1e-9 ? 0 : (sx * by - bx * sy) / det;
        double h = Math.Abs(det) < 1e-9 ? 0 : (ax * sy - sx * ay) / det;
        double w = Math.Max(0.05, g * u + h * v + 1);
        double x = ((TopRight.X - TopLeft.X + g * TopRight.X) * u + (BottomLeft.X - TopLeft.X + h * BottomLeft.X) * v + TopLeft.X) / w;
        double y = ((TopRight.Y - TopLeft.Y + g * TopRight.Y) * u + (BottomLeft.Y - TopLeft.Y + h * BottomLeft.Y) * v + TopLeft.Y) / w;
        return new WpfPoint(x * size.Width, y * size.Height);
    }

    public WpfPoint HexCenter(int row, int col, WpfSize size)
    {
        double shift = (row % 2 == 1) ? 0.5 : 0.0;
        double u = (col + 0.5 + shift) / 7.5;
        double v = (row + 0.5) / 4.0;
        return Project(u, v, size);
    }

    public WpfPoint[] HexPolygon(int row, int col, WpfSize size, double shrink = 0.90)
    {
        double shift = (row % 2 == 1) ? 0.5 : 0.0;
        double uc = (col + 0.5 + shift) / 7.5;
        double vc = (row + 0.5) / 4.0;
        double rx = (0.5 / 7.5) * shrink;
        double ry = (0.56 / 4.0) * shrink;
        (double du, double dv)[] corners =
        [
            (0, -ry),
            (rx, -ry * 0.5),
            (rx, ry * 0.5),
            (0, ry),
            (-rx, ry * 0.5),
            (-rx, -ry * 0.5)
        ];
        return corners.Select(c => Project(uc + c.du, vc + c.dv, size)).ToArray();
    }
}

public sealed record Runde(int Stage, int Round) : IComparable<Runde>
{
    private static readonly Regex RoundRegex = new(@"(?:^|[^0-9])([1-9])\s?[-–—]\s?([1-7])0?(?:$|[^0-9])", RegexOptions.Compiled);
    public string Text => $"{Stage}-{Round}";
    public int CompareTo(Runde? other) => other is null ? 1 : (Stage != other.Stage ? Stage.CompareTo(other.Stage) : Round.CompareTo(other.Round));
    public bool Folgt(Runde n) => n.Stage == Stage ? n.Round == Round + 1 : n.Stage == Stage + 1 && n.Round == 1 && Round >= 3;
    public static Runde? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var m = RoundRegex.Match(text);
        if (!m.Success) return null;
        return int.TryParse(m.Groups[1].Value, out int s) && int.TryParse(m.Groups[2].Value, out int r) ? new Runde(s, r) : null;
    }

    private static readonly Regex PhaseRegex = new(@"(?i)(?:stage|phase|runde|round)\s*([1-9])(?:$|[^0-9])", RegexOptions.Compiled);

    public static Runde? FromPhase(string? text)
    {
        if (Parse(text) is { } r) return r;
        var m = PhaseRegex.Match(text ?? "");
        return m.Success ? new Runde(int.Parse(m.Groups[1].Value), 1) : null;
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

    public TimeSpan Pause(Runde? runde, bool bestaetigt) =>
        TimeSpan.FromMilliseconds(bestaetigt ? 600 : runde is not null && _kandidat is not null && runde.Folgt(_kandidat) ? 300 : 1500);
}

public enum CoachModell { Sonnet, Haiku, Opus }

public static class CoachModellExtensions
{
    public static string CliName(this CoachModell m) => m switch { CoachModell.Haiku => "haiku", CoachModell.Opus => "claude-opus-5-6", _ => "sonnet" };
    public static string ApiName(this CoachModell m) => m switch { CoachModell.Haiku => "claude-haiku-5-5", CoachModell.Opus => "claude-opus-5-6", _ => "claude-sonnet-5-6" };
    public static string Title(this CoachModell m) => m switch { CoachModell.Haiku => "Haiku", CoachModell.Opus => "Opus 5.6", _ => "Sonnet" };
    public static string Effort(this CoachModell m) => m == CoachModell.Opus ? "medium" : "low";
}

public enum LiveAktion { Kaufen, Rollen, Leveln, Halten, Pivot }

public static class LiveAktionExtensions
{
    public static LiveAktion Parse(string? text) => (text ?? "").Trim().ToUpperInvariant() switch
    {
        "KAUFEN" or "BUY" => LiveAktion.Kaufen,
        "ROLLEN" or "REROLL" or "ROLL" => LiveAktion.Rollen,
        "LEVELN" or "LEVEL" or "LEVEL UP" => LiveAktion.Leveln,
        "PIVOT" or "PIVOTEN" or "WECHSELN" => LiveAktion.Pivot,
        _ => LiveAktion.Halten
    };

    public static string Title(this LiveAktion a, AppLanguage lang = AppLanguage.De) => a switch
    {
        LiveAktion.Kaufen => Lang.T("Kaufen", "Buy", lang),
        LiveAktion.Rollen => Lang.T("Rollen", "Roll", lang),
        LiveAktion.Leveln => Lang.T("Leveln", "Level", lang),
        LiveAktion.Pivot => "Pivot!",
        _ => Lang.T("Halten", "Hold", lang)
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
    List<HexPlatz> Aufstellung,
    PivotHinweis Pivot,
    int? PivotCompIndex,
    int? DauerMs)
{
    public IReadOnlyList<BankPlatz?> Bank { get; init; } = [];
    public IReadOnlyList<Verkauf> Verkaufen { get; init; } = [];
    public IReadOnlyList<BankPlatz?> Traeger { get; init; } = [];
    public IReadOnlyList<string> Fehlt { get; init; } = [];
    public string? Schritt { get; init; }
    public IReadOnlyCollection<string> GekauftVorher { get; init; } = [];
    public IReadOnlyCollection<string>? ShopVorher { get; init; }
    public StartUrteil? Start { get; init; }
    public IReadOnlyList<string> Ablauf { get; init; } = [];
    public EngineAnsicht? Rechnung { get; init; }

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
            var u = store.UnitOderStart(name);
            if (u is not null && seen.Add(u.Bild)) list.Add(u);
        }
        return list;
    }

    public List<string> UnmappedBuys(DataStore store) => Kaufen.Where(n => store.UnitOderStart(n) is null).ToList();

    public static LiveRat? Parse(string rawText, IReadOnlyList<Comp> comps, int? dauerMs = null, DataStore? store = null)
    {
        var json = ExtractJsonObject(rawText);
        if (json is null) return null;

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            var aktion = LiveAktionExtensions.Parse(ReadString(root, "aktion") ?? "HALTEN");
            var runde = ReadNonEmpty(root, "runde");
            var level = ReadInt(root, "level");
            var gold = ReadInt(root, "gold");
            var hp = ReadInt(root, "hp");

            var kaufen = new List<string>();
            if (root.TryGetProperty("kaufen", out var kEl) && kEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in kEl.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                        kaufen.Add(item.GetString()!.Trim());
            }

            var empfehlung = ReadNonEmpty(root, "empfehlung") ?? ReadNonEmpty(root, "text");
            if (string.IsNullOrWhiteSpace(empfehlung)) return null;

            var itemsTipp = CleanOptional(ReadString(root, "items"));
            var boardTipp = CleanOptional(ReadString(root, "board"));

            var aufstellung = new List<HexPlatz>();
            if (root.TryGetProperty("aufstellung", out var aEl) && aEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in aEl.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    var uName = (ReadString(item, "unit") ?? ReadString(item, "name") ?? "").Trim();
                    var row = ReadInt(item, "row");
                    var col = ReadInt(item, "col");
                    if (string.IsNullOrEmpty(uName) || row is null || col is null) continue;
                    var uInfo = store?.UnitOderStart(uName);
                    var rolle = ReadString(item, "rolle") ?? "support";
                    bool warn = item.TryGetProperty("warnung", out var wEl) && wEl.ValueKind == JsonValueKind.True;
                    aufstellung.Add(new HexPlatz(
                        uInfo?.Name ?? uName,
                        uInfo?.Bild ?? TextUtil.Normalize(uName).Replace(" ", ""),
                        uInfo?.Kosten ?? 1,
                        Math.Clamp(row.Value, 0, 3),
                        Math.Clamp(col.Value, 0, 6),
                        rolle,
                        2,
                        warn));
                }
            }

            bool pivotEmpfohlen = aktion == LiveAktion.Pivot;
            string? pivotComp = null;
            string pivotGrund = "";

            if (root.TryGetProperty("pivot", out var pEl) && pEl.ValueKind == JsonValueKind.Object)
            {
                if (pEl.TryGetProperty("empfohlen", out var eEl) &&
                    (eEl.ValueKind == JsonValueKind.True || eEl.ValueKind == JsonValueKind.False))
                    pivotEmpfohlen = eEl.GetBoolean();
                pivotComp = CleanOptional(ReadString(pEl, "comp"));
                pivotGrund = (ReadString(pEl, "grund") ?? "").Trim();
            }

            int? pivotIdx = (pivotComp is not null ? FindCompIndex(pivotComp, comps) : null)
                ?? (pivotEmpfohlen ? GenannteComp(empfehlung, comps) : null);
            var finalAktion = pivotEmpfohlen && aktion == LiveAktion.Halten ? LiveAktion.Pivot : aktion;

            return new LiveRat(
                finalAktion, runde, level, gold, hp, kaufen, empfehlung, itemsTipp, boardTipp, HexOrdnung.Entzerren(aufstellung),
                new PivotHinweis(pivotEmpfohlen, pivotComp, pivotGrund), pivotIdx, dauerMs)
            {
                Schritt = KurzerSchritt(ReadString(root, "schritt")),
                Start = LiesStart(root, comps),
                Ablauf = ReadArray(root, "ablauf").Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList(),
                Fehlt = ReadArray(root, "fehlt").Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!).ToList(),
                Bank = ReadArray(root, "bank").Select(e => e.ValueKind == JsonValueKind.String ? BankPlatz.Parse(e.GetString()!) : null).ToList(),
                Traeger = ReadArray(root, "traeger").Select(e => e.ValueKind == JsonValueKind.String ? BankPlatz.Parse(e.GetString()!) : null).ToList(),
                Verkaufen = ReadArray(root, "verkaufen")
                    .Where(e => e.ValueKind == JsonValueKind.Object && ReadInt(e, "platz") is not null && ReadNonEmpty(e, "unit") is not null)
                    .Select(e => new Verkauf(ReadInt(e, "platz")!.Value, ReadNonEmpty(e, "unit")!, ReadNonEmpty(e, "grund") ?? "")).ToList()
            };
        }
        catch
        {
            return null;
        }
    }

    public static LiveRat? ParsePartial(string text, LiveRat? previous)
    {
        var empfehlung = DoneString(text, "empfehlung") ?? "";
        var schritt = KurzerSchritt(DoneString(text, "schritt"));
        LiveAktion? aktion = DoneString(text, "aktion") is { } a ? LiveAktionExtensions.Parse(a) : null;
        var kaufen = new List<string>();
        var roh = Capture(text, "\"kaufen\"\\s*:\\s*(\\[[^\\]]*\\])");
        if (empfehlung.Length == 0 && (aktion is null or LiveAktion.Pivot || schritt is null || roh is null)) return null;
        if (roh is not null)
        {
            try { kaufen = JsonSerializer.Deserialize<List<string>>(roh)?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? kaufen; }
            catch (JsonException) { }
        }
        List<string> ablauf = [];
        if (Capture(text, "\"ablauf\"\\s*:\\s*(\\[[^\\]]*\\])") is { } kette)
        {
            try { ablauf = JsonSerializer.Deserialize<List<string>>(kette)?.Where(x => !string.IsNullOrWhiteSpace(x)).ToList() ?? ablauf; }
            catch (JsonException) { }
        }
        return new LiveRat(aktion ?? LiveAktion.Halten, DoneString(text, "runde"),
            DoneInt(text, "level"), DoneInt(text, "gold"), DoneInt(text, "hp"), kaufen, empfehlung, null, null,
            previous?.Aufstellung ?? new List<HexPlatz>(), new PivotHinweis(false, null, ""), null, null)
        {
            Schritt = schritt, Fehlt = previous?.Fehlt ?? [], GekauftVorher = previous?.GekauftVorher ?? [], Start = previous?.Start, Ablauf = ablauf
        };
    }

    private static StartUrteil? LiesStart(JsonElement root, IReadOnlyList<Comp> comps)
    {
        if (!root.TryGetProperty("start", out var el) || el.ValueKind != JsonValueKind.Object) return null;
        if (StartTexte.Parse(ReadString(el, "tempo")) is not { } tempo) return null;
        return new StartUrteil(tempo, ReadString(el, "comp") is { } name ? GenannteComp(name, comps) : null);
    }

    private static string? KurzerSchritt(string? s)
    {
        var t = (s ?? "").Trim().Trim('.', '!', ' ');
        return t.Length is 0 or > 48 || t.Equals("null", StringComparison.OrdinalIgnoreCase) ? null : t;
    }

    private static string? Capture(string text, string pattern)
    {
        var m = Regex.Match(text, pattern);
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string? DoneString(string text, string field)
    {
        var roh = Capture(text, "\"" + field + "\"\\s*:\\s*(\"(?:[^\"\\\\]|\\\\.)*\")");
        if (roh is null) return null;
        try { return JsonSerializer.Deserialize<string>(roh); }
        catch (JsonException) { return null; }
    }

    private static int? DoneInt(string text, string field) =>
        int.TryParse(Capture(text, "\"" + field + "\"\\s*:\\s*(-?[0-9]{1,4})\\s*[,}]"), out int v) ? v : null;

    public static int? GenannteComp(string text, IReadOnlyList<Comp> comps)
    {
        var norm = TextUtil.Normalize(text);
        var treffer = Enumerable.Range(0, comps.Count)
            .Where(i => new[] { comps[i].Name, comps[i].For(AppLanguage.En).Name }.Any(n => norm.Contains(TextUtil.Normalize(n), StringComparison.Ordinal)))
            .ToList();
        return treffer.Count == 1 ? treffer[0] : null;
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
            if (cn.Contains(norm, StringComparison.Ordinal) || norm.Contains(cn, StringComparison.Ordinal)) return i;
        }
        var words = norm.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 3).ToArray();
        int? bestIdx = null;
        int bestHits = 0;
        for (int i = 0; i < comps.Count; i++)
        {
            var cn = TextUtil.Normalize(comps[i].Name);
            int hits = words.Count(w => cn.Contains(w, StringComparison.Ordinal));
            if (hits > bestHits) { bestHits = hits; bestIdx = i; }
        }
        return bestIdx;
    }

    public static string? ExtractJsonObject(string text)
    {
        var cleaned = text.Replace("```json", "", StringComparison.OrdinalIgnoreCase)
                          .Replace("```", "", StringComparison.Ordinal)
                          .Trim();
        int start = cleaned.IndexOf('{');
        int end = cleaned.LastIndexOf('}');
        if (start < 0 || end < start) return null;
        return cleaned[start..(end + 1)];
    }

    private static string? ReadString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static IEnumerable<JsonElement> ReadArray(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : [];

    private static string? ReadNonEmpty(JsonElement el, string prop)
    {
        var s = ReadString(el, prop)?.Trim();
        return string.IsNullOrEmpty(s) ? null : s;
    }

    private static string? CleanOptional(string? s)
    {
        var t = s?.Trim();
        return string.IsNullOrEmpty(t) || t.Equals("null", StringComparison.OrdinalIgnoreCase) || t.Equals("keine", StringComparison.OrdinalIgnoreCase) ? null : t;
    }

    internal static int? ReadInt(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i)) return i;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out double d)) return Math.Abs(d) < int.MaxValue ? (int)Math.Truncate(d) : null;
        if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString()?.Trim(), out int p)) return p;
        return null;
    }
}

public static class HudFeld
{
    private static readonly Regex LevelRegex = new(@"(?i)l[vyu][l1i|]?[.,]?\s*(1[01]|[1-9])(?![0-9])", RegexOptions.Compiled);

    public static int? Level(string text) => LevelRegex.Match(text) is { Success: true } m ? int.Parse(m.Groups[1].Value) : null;

    private static readonly Regex GoldToken = new(@"^[^0-9%/]{0,3}([0-9]{1,3})$", RegexOptions.Compiled);

    public static string? GoldZiffern(string text) =>
        GoldToken.Match(text) is { Success: true } m && int.Parse(m.Groups[1].Value) <= 250 ? m.Groups[1].Value : null;

    public static int? Gold(string text)
    {
        var werte = text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t is "O" or "o" or "()" ? "0" : t)
            .Select(GoldZiffern).OfType<string>().ToList();
        return werte.Count == 0 ? null : int.Parse(werte.GroupBy(t => t).OrderByDescending(g => g.Count()).First().Key);
    }
}

public sealed record HudStand(int? Level, int? Gold, List<string> ShopNamen)
{
    public List<string> ShopAlle { get; init; } = [];

    public IReadOnlyList<string?>? Plaetze { get; init; }

    public int? Xp { get; init; }

    public bool Equals(HudStand? b) => b is not null && Level == b.Level && Gold == b.Gold && Equals(ShopNamen, b.ShopNamen) && Equals(ShopAlle, b.ShopAlle);

    public override int GetHashCode() => HashCode.Combine(Level, Gold, ShopNamen, ShopAlle);

    public bool Vollstaendig => Level is not null && Gold is not null;

    public bool Steht(HudStand? vorher, HudStand? alteRunde) =>
        Vollstaendig && ShopAlle.Count > 0 && Gleicht(vorher) && alteRunde is not null
        && Gold != alteRunde.Gold && !ShopAlle.SequenceEqual(alteRunde.ShopAlle);

    public bool Gleicht(HudStand? b) => b is not null && Level == b.Level && Gold == b.Gold && ShopNamen.SequenceEqual(b.ShopNamen) && ShopAlle.SequenceEqual(b.ShopAlle);

    public HudStand WithShop(IEnumerable<string> lines, DataStore store)
    {
        var keys = lines.SelectMany(l => ShopAbgleich.NamesIn(l, store.ChampionKey)).Order(StringComparer.Ordinal).ToList();
        var known = ShopNamen.Select(n => store.FindUnit(n)?.Bild).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var more = keys.Distinct().Where(k => !known.Contains(k)).Select(k => store.FindUnit(k)?.Name).OfType<string>();
        return this with { ShopNamen = [.. ShopNamen, .. more], ShopAlle = keys };
    }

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

public sealed record HudZeile(string Text, double? X = null, double? Y = null, bool NurPosition = false, double Hoehe = 0, double Breite = 0)
{
    public bool InGoldField => X is >= 0.38 and <= 0.56 && Y is >= 0.18 and <= 0.5;
}

public static class ShopAbgleich
{
    private static readonly Regex LevelRegex = new(@"(?i)(?:lvl?|level|stufe)\.?\s*([1-9]|10)(?:$|[^0-9])", RegexOptions.Compiled);
    private static readonly Regex GoldRegex = new(@"^([0-9]{1,3})g?$", RegexOptions.Compiled);
    private static readonly Regex XpRegex = new(@"([0-9]{1,2}) ?/ ?([0-9]{1,2})", RegexOptions.Compiled);
    private static readonly Regex ZifferFolge = new(@"^[0-9]{3,6}$", RegexOptions.Compiled);
    private static readonly Regex MarkenWort = new(@"(?i)^l?v[l1i|]", RegexOptions.Compiled);
    private const double XpFeld = .3;

    public static HudStand RecognizeHud(IEnumerable<string> lines, DataStore store) =>
        RecognizeHud(lines.Select(l => new HudZeile(l)).ToList(), store);

    private static int? GoldNumber(string text) =>
        GoldRegex.Match(text.Trim()) is { Success: true } m && int.TryParse(m.Groups[1].Value, out int g) && g is >= 0 and <= 250 ? g : null;

    public static HudStand RecognizeHud(IReadOnlyList<HudZeile> lines, DataStore store)
    {
        int? level = lines.Where(l => !l.NurPosition).Select(l => LevelRegex.Match(l.Text.Trim())).Where(m => m.Success).Select(m => (int?)int.Parse(m.Groups[1].Value)).FirstOrDefault();
        int? gold = lines.Where(l => l.InGoldField).Select(l => HudFeld.GoldZiffern(l.Text.Trim()) is { } z ? GoldNumber(z) : GoldNumber(l.Text)).FirstOrDefault(g => g is not null);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var shop = new List<string>();

        foreach (var raw in lines.Where(l => !l.NurPosition))
        {
            var line = raw.Text.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            if (gold is null && GoldNumber(line) is int g && (g == 0 || g >= 6) && !AusXpFeld(raw, lines, level)) gold = g;

            foreach (var name in NamesIn(line, t => store.FindUnit(t)?.Name))
                if (seen.Add(store.FindUnit(name)!.Bild)) shop.Add(name);
        }
        return new HudStand(level, gold, shop) { Xp = level is int lv ? XpStand(lines, lv) : null };
    }

    public static string?[] Plaetze(IEnumerable<HudZeile> woerter, double breite, double hoehe, Func<string, string?> bekannt)
    {
        double w = breite / 0.84, h = hoehe / 0.26, k = Math.Min(w / 1920, h / 1080), links = (w - 1920 * k) / 2 + 486 * k;
        var plaetze = new string?[5];
        foreach (var gruppe in woerter.Where(z => z.X is not null).GroupBy(z => (int)Math.Floor(((0.08 + 0.84 * (0.19 + 0.66 * z.X!.Value)) * w - links) / (201 * k))))
            if (gruppe.Key is >= 0 and < 5)
                plaetze[gruppe.Key] = NamesIn(string.Join(" ", gruppe.OrderBy(z => z.X).Select(z => z.Text)), bekannt).FirstOrDefault();
        return plaetze;
    }

    public static int? XpStand(IReadOnlyList<HudZeile> lines, int level)
    {
        if (level < 2 || level >= Engine.XpBedarf.Length) return null;
        int voll = Engine.XpBedarf[level];
        var marke = lines.FirstOrDefault(l => LevelRegex.IsMatch(l.Text));
        foreach (var z in lines)
        {
            if (z.X < marke?.X) continue;
            foreach (Match m in XpRegex.Matches(z.Text))
                if (XpWert(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), voll) is int stand) return stand;
        }
        foreach (var z in lines)
            if (!(Ort(z, lines) >= XpFeld) && OhneStrich(z.Text.Trim(), voll) is int stand) return stand;
        return null;
    }

    private static int? XpWert(int ist, int soll, int voll) =>
        soll >= Math.Max(2, voll - 8) && soll <= voll && ist < soll ? Math.Min(ist + voll - soll, voll - 1) : null;

    private static int? OhneStrich(string text, int voll)
    {
        if (!ZifferFolge.IsMatch(text)) return null;
        for (int soll = voll; soll >= Math.Max(2, voll - 8); soll--)
        {
            var ende = "1" + soll;
            if (text.EndsWith(ende, StringComparison.Ordinal) && text.Length - ende.Length is 1 or 2 && XpWert(int.Parse(text[..^ende.Length]), soll, voll) is int stand) return stand;
        }
        return null;
    }

    private static double? Ort(HudZeile z, IReadOnlyList<HudZeile> lines) =>
        z.X ?? lines.FirstOrDefault(w => w.X is not null && w.Text == z.Text)?.X;

    private static bool AusXpFeld(HudZeile z, IReadOnlyList<HudZeile> lines, int? level) =>
        Ort(z, lines) < XpFeld || level is int l && l >= 2 && l < Engine.XpBedarf.Length && OhneStrich(z.Text.Trim(), Engine.XpBedarf[l]) is not null;

    public static (int? Level, int? Gold, int? Xp) Leiste(IReadOnlyList<HudZeile> lines, int? bekannt = null)
    {
        var level = lines.Where(l => !l.NurPosition).Select(l => HudFeld.Level(l.Text)).FirstOrDefault(l => l is not null);
        var gold = lines.Where(l => l.X is >= .44 and <= .56).OrderBy(l => l.X).Select(l => HudFeld.GoldZiffern(l.Text.Trim())).FirstOrDefault(g => g is not null);
        return (level, gold is null ? null : int.Parse(gold), (level ?? bekannt) is int stufe ? XpStand(lines, stufe) : null);
    }

    public static NormRect LeistenFeld(IReadOnlyList<HudZeile> lines)
    {
        var marke = lines.FirstOrDefault(l => l is { X: not null, Y: not null, Hoehe: > 0 } && l.X < XpFeld && MarkenWort.IsMatch(l.Text));
        double mitte = marke?.Y ?? .345, hoch = marke?.Hoehe ?? .07, oben = Math.Max(0, mitte - 1.1 * hoch);
        return new NormRect(0, oben, .62, Math.Min(1 - oben, 2.2 * hoch));
    }

    public static (double X, double Y)? XpOrt(IReadOnlyList<HudZeile> zeilen) =>
        zeilen.FirstOrDefault(l => l is { X: not null, Y: not null } && XpRegex.IsMatch(l.Text)) is { X: double x, Y: double y } ? (x, y) : null;

    public static NormRect? GoldFeld(IReadOnlyList<HudZeile> leiste)
    {
        if (leiste.FirstOrDefault(l => l is { X: not null, Y: not null, Hoehe: > 0 } && XpRegex.IsMatch(l.Text)) is not { X: double x, Y: double y, Hoehe: var h }) return null;
        double links = Math.Min(x + .327, .96), oben = Math.Max(0, y - h);
        return new NormRect(links, oben, .04, Math.Min(1 - oben, 2.2 * h));
    }

    public static List<HudZeile> ImStreifen(IEnumerable<HudZeile> lines, NormRect feld) => lines.Select(l => l with
    {
        X = l.X is double x ? feld.X + x * feld.W : null, Y = l.Y is double y ? feld.Y + y * feld.H : null, Hoehe = l.Hoehe * feld.H
    }).ToList();

    public static List<string> NamesIn(string line, Func<string, string?> known)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<string>();
        for (int i = 0; i < words.Length;)
        {
            int used = 1;
            for (int n = Math.Min(3, words.Length - i); n >= 1; n--)
            {
                if (known(string.Join(" ", words[i..(i + n)])) is not { } hit) continue;
                found.Add(hit);
                used = n;
                break;
            }
            i += used;
        }
        return found;
    }

    public static List<UnitInfo> Matches(HudStand hud, Comp comp, int phaseIndex, DataStore store)
    {
        var targets = comp.AllUnits(phaseIndex);
        var byKey = targets.DistinctBy(u => u.Bild, StringComparer.OrdinalIgnoreCase).ToDictionary(u => u.Bild, StringComparer.OrdinalIgnoreCase);
        var prio = phaseIndex >= 0 && phaseIndex < comp.Phasen.Count
            ? new HashSet<string>(comp.Phasen[phaseIndex].Board.Select(u => u.Bild), StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hits = new List<UnitInfo>();
        foreach (var name in hud.ShopNamen)
        {
            var u = store.FindUnit(name);
            if (u is not null && byKey.TryGetValue(u.Bild, out var target) && seen.Add(target.Bild)) hits.Add(target);
        }
        return hits.OrderBy(u => prio.Contains(u.Bild) ? 0 : 1).ToList();
    }
}

public sealed record Einkaufsliste(IReadOnlyList<UnitInfo> Units, bool VomCoach)
{
    public static Einkaufsliste Bilde(LiveRat? rat, IReadOnlyList<string> shop, IReadOnlyList<UnitInfo> treffer, Comp? comp, DataStore store, IReadOnlyCollection<string>? dazu = null)
    {
        if (rat is null) return new(treffer.Take(5).ToList(), false);
        var coach = rat.KaufUnits(store).DistinctBy(u => u.Bild).ToList();
        if (shop.Count == 0 || rat.ShopVorher is not { } vorher) return new(coach.Take(5).ToList(), true);
        var jetzt = shop.ToHashSet();
        if (jetzt.Except(vorher).Count() < 2)
            return new(coach.Where(u => jetzt.Contains(u.Bild) || !vorher.Contains(u.Bild)).Take(5).ToList(), true);
        var eigene = comp?.AllUnits(0).Select(u => u.Bild).Concat(dazu ?? []).ToHashSet();
        bool andereComp = coach.Count > 0 && eigene is not null && !coach.Any(u => eigene.Contains(u.Bild));
        return new(coach.Where(u => jetzt.Contains(u.Bild)).Concat(andereComp ? [] : treffer).DistinctBy(u => u.Bild).Take(5).ToList(), false);
    }
}

public static class TextUtil
{
    public static string Normalize(string text) =>
        text.ToLowerInvariant().Replace("'", "").Replace("’", "").Replace("-", " ").Replace(".", "").Trim();

    public static string Key(string text) => Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9]", "");
}

public sealed class DataStore
{
    private sealed record Snapshot(Plan Plan, List<UnitInfo> AllUnits, Dictionary<string, UnitInfo> ByKey);

    private volatile Snapshot _snapshot = null!;
    private readonly Lazy<Snapshot?> _alle;
    private volatile bool _engine;
    private Snapshot Aktiv => _engine && _alle.Value is { } a ? a : _snapshot;
    private readonly Lazy<HashSet<string>> _champions;
    private readonly Lazy<ItemLeser> _itemLeser;

    public string? ChampionKey(string name) => TextUtil.Key(name) is { Length: > 1 } k && _champions.Value.Contains(k) ? k : null;

    public Plan Plan => Aktiv.Plan;
    public Plan AlterPlan => _snapshot.Plan;
    public Plan? AlleComps => _alle.Value?.Plan;
    public Plan PlanFuer(CoachStil stil) => stil == CoachStil.Engine && AlleComps is { } a ? a : AlterPlan;
    public void Waehle(CoachStil stil) => _engine = stil == CoachStil.Engine;
    public Plan Standard { get; }
    public bool PlanErneuert { get; private set; }
    public string AlterPlanPath => Path.Combine(UserDataDir, "comps.alt.json");
    public List<UnitInfo> AllUnits => Aktiv.AllUnits;
    public List<UnitInfo> AlteUnits => _snapshot.AllUnits;
    public WissensBasis Wissen { get; }
    private readonly (string Patch, IReadOnlyDictionary<string, Freischaltung> Regeln) _frei;
    private static readonly IReadOnlyDictionary<string, Freischaltung> KeineFreischaltung = new Dictionary<string, Freischaltung>();
    public IReadOnlyDictionary<string, Freischaltung> Freischaltungen(string patch) => patch.Split('.')[0] == _frei.Patch.Split('.')[0] ? _frei.Regeln : KeineFreischaltung;
    private readonly Dictionary<CoachStil, WissensBasis> _stile;
    public WissensBasis WissenFuer(CoachStil stil) => _stile[stil];
    public ItemBuch Items { get; }
    public TraitBuch Traits { get; }
    public StrategieBasis Strategie { get; }
    public Zuglehre Zuglehre { get; }
    private readonly Dictionary<string, string> _nachName;
    public ItemLeser ItemLeser => _itemLeser.Value;
    private readonly Lazy<TraitLeser> _traitLeser;
    public TraitLeser TraitLeser => _traitLeser.Value;
    public string ResourcesDir { get; }
    public string UserDataDir { get; }
    public string UserCompsPath => Path.Combine(UserDataDir, "comps.json");
    public string UserImgDir => Path.Combine(UserDataDir, "img");

    public DataStore(string resourcesDir, string? userDataDir = null)
    {
        ResourcesDir = resourcesDir;
        _champions = new(() => LoadChampionIds().Keys.Append("akali").ToHashSet(StringComparer.OrdinalIgnoreCase));
        _alle = new(LadeAlle);
        Wissen = WissensBasis.Load(resourcesDir);
        _stile = Enum.GetValues<CoachStil>().ToDictionary(s => s, s => StilWissen.Load(resourcesDir, s)?.Auf(Wissen) ?? Wissen);
        Items = ItemBuch.Load(resourcesDir);
        Strategie = StrategieBasis.Load(resourcesDir);
        Zuglehre = Zuglehre.Lade(resourcesDir);
        _nachName = Strategie.Units.GroupBy(u => TextUtil.Key(u.Value.Name)).ToDictionary(g => g.Key, g => g.Select(u => u.Key).Min(StringComparer.Ordinal)!);
        _frei = Freischalt.Lade(resourcesDir);
        Traits = TraitBuch.Lade(resourcesDir);
        _itemLeser = new(() => new ItemLeser(Items, ImagePath));
        _traitLeser = new(() => new TraitLeser(resourcesDir));
        UserDataDir = userDataDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TFT-Planer");
        var bundlePath = Path.Combine(ResourcesDir, "comps.json");
        Standard = JsonSerializer.Deserialize<Plan>(File.ReadAllText(bundlePath)) ?? throw new InvalidOperationException($"Failed to parse {bundlePath}");
        Reload();
    }

    public void Reload()
    {
        Plan? loaded = null;
        try
        {
            if (File.Exists(UserCompsPath))
                loaded = JsonSerializer.Deserialize<Plan>(File.ReadAllText(UserCompsPath));
        }
        catch { }

        if (loaded is { Usable: true } && loaded.Basis != Standard.Basis)
        {
            loaded = null;
            PlanErneuert = true;
            try { File.Move(UserCompsPath, AlterPlanPath, overwrite: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        if (loaded is null || !loaded.Usable) loaded = Standard;
        _snapshot = Aufbauen(loaded);
    }

    private Snapshot? LadeAlle()
    {
        try
        {
            var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(Path.Combine(ResourcesDir, "comps_alle.json")));
            return plan is { Usable: true } ? Aufbauen(plan) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static Snapshot Aufbauen(Plan loaded)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var units = new List<UnitInfo>();
        foreach (var c in loaded.Comps)
            foreach (var u in c.Board.Concat(c.Phasen.SelectMany(p => p.Board)).Concat(c.Items.Select(k => k.Unit)))
                if (seen.Add(u.Bild)) units.Add(u);
        var map = new Dictionary<string, UnitInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in units)
        {
            map[u.Bild] = u;
            map[TextUtil.Normalize(u.Name)] = u;
        }
        return new Snapshot(loaded, units, map);
    }

    public void SaveUserPlan(Plan newPlan)
    {
        if (!newPlan.Usable) throw new InvalidOperationException("Plan has no usable comps.");
        Directory.CreateDirectory(UserDataDir);
        if (File.Exists(UserCompsPath))
            File.Copy(UserCompsPath, Path.Combine(UserDataDir, "comps.backup.json"), overwrite: true);
        var temp = UserCompsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(newPlan with { Basis = Standard.Basis }, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temp, UserCompsPath, overwrite: true);
        Reload();
    }

    public void RestoreDefaultPlan()
    {
        if (File.Exists(UserCompsPath)) File.Delete(UserCompsPath);
        Reload();
    }

    public Dictionary<string, int> LoadChampionIds()
    {
        var path = Path.Combine(ResourcesDir, "champion_ids_set19.json");
        var res = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return res;
        var raw = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(path));
        if (raw is null) return res;
        foreach (var (k, v) in raw)
        {
            var clean = Regex.Replace(k.ToLowerInvariant(), @"^da_(19_)?|19(_indie)?$", "");
            res[clean] = v;
        }
        return res;
    }

    public UnitInfo? FindUnit(string name)
    {
        var byKey = Aktiv.ByKey;
        var norm = TextUtil.Normalize(name);
        if (byKey.TryGetValue(norm, out var u)) return u;
        var compact = norm.Replace(" ", "");
        return byKey.TryGetValue(compact, out var u2) ? u2 : null;
    }

    public string UnitName(string key) => UnitOderStart(key)?.Name ?? key;

    public UnitInfo? UnitOderStart(string key)
    {
        if (FindUnit(key) is { } eigen) return eigen;
        var k = Strategie.Units.ContainsKey(key) ? key : _nachName.GetValueOrDefault(TextUtil.Key(key), TextUtil.Key(key));
        return Strategie.Units.TryGetValue(k, out var u) ? new UnitInfo(u.Name, k, u.Kosten) : null;
    }

    public string ImagePath(string key)
    {
        var userPath = Path.Combine(UserImgDir, $"{key}.webp");
        return IsWebp(userPath) ? userPath : Path.Combine(ResourcesDir, "img", $"{key}.webp");
    }

    public static bool IsWebp(ReadOnlySpan<byte> d) =>
        d.Length > 12 && d[..4].SequenceEqual("RIFF"u8) && d.Slice(8, 4).SequenceEqual("WEBP"u8);

    public static bool IsWebp(string path)
    {
        try
        {
            using var f = File.OpenRead(path);
            var head = new byte[16];
            int n = f.Read(head, 0, head.Length);
            return IsWebp(head.AsSpan(0, n));
        }
        catch { return false; }
    }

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
    public double Skala { get; set; } = 1.1;
    public bool SchriftNeu { get; set; }
    public double Deckkraft { get; set; } = 0.95;
    public bool LiveAktiv { get; set; } = true;
    public bool AutoBeiRunde { get; set; } = true;
    public bool Gesperrt { get; set; } = false;
    public bool BoardAktiv { get; set; } = false;
    public bool ZugmarkenAus { get; set; }
    public bool StellungAktiv { get; set; } = false;
    public bool FilmOhneGpu { get; set; }
    public bool TafelAus { get; set; }
    public bool GegnerMerken { get; set; } = true;
    public bool Gewinnchancen { get; set; } = true;
    public string Anbieter { get; set; } = "claude";
    public string Modell { get; set; } = "sonnet";
    public string Sprache { get; set; } = "de";
    public string Rang { get; set; } = "ohne";
    public string CoachStil { get; set; } = "normal";
    public bool EngineStandard { get; set; }
    public string MetaModell { get; set; } = "opus";
    public bool AnalyseAktiv { get; set; } = true;
    public DateTime? AnalyseAb { get; set; }
    public bool CompSuche { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    public bool? Teilen { get; set; }
    public DateTime? TeilenAb { get; set; }
    public string? Installation { get; set; }
    public List<string> FesteComps { get; set; } = [.. Akademie.Standard];
    public bool VideoAktiv { get; set; } = true;
    public int VideosFuer { get; set; } = 5;
    public bool? BoardManuell { get; set; }
    public NormRect? BoardBezug { get; set; }
    public bool? RegionManuell { get; set; }
    public Wechsel? Wechsel { get; set; }
    public string? EngineComp { get; set; }
    public Wechsel? EngineWechsel { get; set; }
    [JsonIgnore]
    public string ApiKey { get; set; } = "";
    public string? ApiKeyProtected { get; set; }
    [JsonPropertyName("ApiKey"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyApiKey { get; set; }
    public double? OverlayLeft { get; set; }
    public double? OverlayTop { get; set; }
    public double OverlayWidth { get; set; } = 650;
    public double OverlayHeight { get; set; } = 385;
    public double? PlanLeft { get; set; }
    public double? PlanTop { get; set; }
    public double PlanWidth { get; set; }
    public double PlanHeight { get; set; }
    public int RegionX { get; set; } = 680;
    public int RegionY { get; set; } = 0;
    public int RegionW { get; set; } = 360;
    public int RegionH { get; set; } = 60;
    public BoardTrapez BoardTrapez { get; set; } = BoardTrapez.Standard();

    public static string SettingsPath { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TFT-Planer", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (loaded is not null)
                {
                    loaded.BoardTrapez ??= BoardTrapez.Standard();
                    loaded.BoardManuell ??= loaded.BoardTrapez.DistanceTo(BoardTrapez.AlterStandard()) > 0.001 && loaded.BoardTrapez.DistanceTo(BoardTrapez.Standard()) > 0.001;
                    if (loaded.BoardManuell == false && loaded.BoardTrapez.DistanceTo(BoardTrapez.AlterStandard()) <= 0.001) loaded.BoardTrapez = BoardTrapez.Standard();
                    loaded.RegionManuell ??= (loaded.RegionX, loaded.RegionY, loaded.RegionW, loaded.RegionH) != (680, 0, 360, 60);
                    loaded.ApiKey = SecretStore.Unprotect(loaded.ApiKeyProtected) ?? loaded.LegacyApiKey ?? "";
                    if (loaded.LegacyApiKey is not null) loaded.Save();
                    return loaded.MitEngineAlsStandard();
                }
            }
        }
        catch { }
        return new AppSettings().MitEngineAlsStandard();
    }

    public AppSettings MitEngineAlsStandard()
    {
        if (EngineStandard) return this;
        if (CoachStilExtensions.Parse(CoachStil) != TFTPlaner.CoachStil.Sologesang) CoachStil = TFTPlaner.CoachStil.Engine.Key();
        EngineStandard = true;
        return this;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            ApiKeyProtected = string.IsNullOrEmpty(ApiKey) ? null : SecretStore.Protect(ApiKey);
            LegacyApiKey = ApiKeyProtected is null && !string.IsNullOrEmpty(ApiKey) ? ApiKey : null;
            var temp = SettingsPath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, SettingsPath, overwrite: true);
        }
        catch { }
    }
}
