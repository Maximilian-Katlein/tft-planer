using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FehlerArt { Wirtschaft, Level, Rollen, Leben, Items, Board, Stellung, Pivot }

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Urheber { Spieler, Coach }

public static class FehlerArtExtensions
{
    public static string Key(this FehlerArt a) => a.ToString().ToLowerInvariant();

    public static string Title(this FehlerArt a, AppLanguage l) => a switch
    {
        FehlerArt.Wirtschaft => Lang.T("Gold und Zinsen", "Gold and interest", l),
        FehlerArt.Level => Lang.T("Leveln", "Leveling", l),
        FehlerArt.Rollen => Lang.T("Rollen", "Rolling", l),
        FehlerArt.Leben => Lang.T("Lebenspunkte", "Health", l),
        FehlerArt.Board => Lang.T("Board und Units", "Board and units", l),
        FehlerArt.Stellung => Lang.T("Aufstellung", "Positioning", l),
        FehlerArt.Pivot => "Pivot",
        _ => "Items"
    };
}

public sealed record Zweisprachig(string De, string En)
{
    public string Text(AppLanguage l) => Lang.T(De, En, l);
}

public sealed record Fehler(string Runde, FehlerArt Art, int Schwere, Urheber Urheber, Zweisprachig Was, Zweisprachig Besser, string? Regel);

public sealed record Staerke(string? Runde, Zweisprachig Text);

public sealed record PartieAnalyse(string Id, DateTime Zeit, Zweisprachig Fazit, Zweisprachig Fokus, List<Staerke> Staerken, List<Fehler> Fehler);

public sealed record PersoenlicheAnweisung(string Id, FehlerArt Art, Urheber Urheber, string? Ab, string? Bis, Bereich? Level, Bereich? Gold, Bereich? Hp,
    Zweisprachig Text, Zweisprachig Grund, List<string> Belege, bool Aktiv = true)
{
    public Regel Regel() => new(Id, Art.Key(), 3, Text.De, Text.En, Ab, Bis, Level, Gold, Hp);

    public string Bedingung(AppLanguage l)
    {
        string? Spanne(string name, Bereich? b) => (b?.Von, b?.Bis) switch
        {
            (int v, int w) => v == w ? $"{name} {v}" : Lang.T($"{name} {v} bis {w}", $"{name} {v} to {w}", l),
            (int v, null) => Lang.T($"{name} ab {v}", $"{name} {v} or more", l),
            (null, int w) => Lang.T($"{name} bis {w}", $"{name} up to {w}", l),
            _ => null
        };
        var runden = (Ab, Bis) switch
        {
            ({ } a, { } b) => a == b ? a : Lang.T($"{a} bis {b}", $"{a} to {b}", l),
            ({ } a, null) => Lang.T($"ab {a}", $"from {a}", l),
            (null, { } b) => Lang.T($"bis {b}", $"until {b}", l),
            _ => null
        };
        var teile = new[] { runden, Spanne("Level", Level), Spanne("Gold", Gold), Spanne("HP", Hp) }.OfType<string>().ToList();
        return teile.Count == 0 ? Lang.T("Immer", "Always", l) : string.Join(", ", teile);
    }
}

public sealed record Training(DateTime Zeit, List<PersoenlicheAnweisung> Anweisungen, List<string> Ausgewertet);

public sealed record AnalyseAkte(List<PartieAnalyse> Analysen, Training? Training = null);

public sealed record ArtBilanz(FehlerArt Art, int Jetzt, int Vorher);

public sealed class AnalyseSpeicher
{
    public const int Takt = 5;
    public const string TrainingId = "training";
    private readonly string _ordner;
    private readonly Dictionary<string, (int Zahl, DateTime Zuletzt)> _versuche = [];
    private string? _laufend;
    private bool _trainiert;

    public event Action? Geaendert;
    public AnalyseAkte Akte { get; private set; } = new([]);
    public Dictionary<string, string> Fehler { get; } = [];
    public string? Laufend { get => _laufend; set { _laufend = value; Geaendert?.Invoke(); } }
    public bool Trainiert { get => _trainiert; set { _trainiert = value; Geaendert?.Invoke(); } }

    private string Datei => Path.Combine(_ordner, "analysen.json");
    public bool Beschaeftigt => Laufend is not null || Trainiert;
    public List<PartieAnalyse> Neue => Akte.Analysen.Where(a => Akte.Training?.Ausgewertet.Contains(a.Id) != true).ToList();
    public bool TrainingFaellig => Neue.Count >= Takt;
    public IReadOnlyList<PersoenlicheAnweisung> Anweisungen => Akte.Training?.Anweisungen ?? [];

    public AnalyseSpeicher(string ordner)
    {
        _ordner = ordner;
        if (!File.Exists(Datei)) return;
        try
        {
            var a = JsonSerializer.Deserialize<AnalyseAkte>(File.ReadAllText(Datei));
            if (a?.Analysen is null || a.Analysen.Any(x => x is not { Id: not null, Fazit: not null, Fokus: not null, Fehler: not null, Staerken: not null })
                || a.Training is { } t && (t.Anweisungen is null || t.Ausgewertet is null || t.Anweisungen.Any(x => x is not { Id: not null, Text: not null, Grund: not null, Belege: not null }))) throw new JsonException();
            Akte = a;
        }
        catch (JsonException)
        {
            File.Move(Datei, Path.Combine(_ordner, $"analysen-defekt-{DateTime.Now:yyyyMMddHHmmssfff}-{Guid.NewGuid().ToString("N")[..6]}.json"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public PartieAnalyse? Analyse(string id) => Akte.Analysen.Find(a => a.Id == id);

    public void Merke(PartieAnalyse a)
    {
        Akte = Akte with { Analysen = [.. Akte.Analysen.Where(x => x.Id != a.Id), a] };
        Fertig(a.Id);
        Sichern();
    }

    public void Merke(IEnumerable<PersoenlicheAnweisung> neu, IEnumerable<PartieAnalyse> aus)
    {
        var abgeschaltet = Anweisungen.Where(a => !a.Aktiv).Select(a => a.Id).ToHashSet();
        Akte = Akte with
        {
            Training = new Training(DateTime.Now, neu.Select(a => a with { Aktiv = !abgeschaltet.Contains(a.Id) }).ToList(),
                [.. (Akte.Training?.Ausgewertet ?? []).Union(aus.Select(a => a.Id))])
        };
        Fertig(TrainingId);
        Sichern();
    }

    private void SetzeAnweisungen(List<PersoenlicheAnweisung> neu)
    {
        if (Akte.Training is not { } t) return;
        Akte = Akte with { Training = t with { Anweisungen = neu } };
        Sichern();
    }

    public void Schalte(string id, bool an) => SetzeAnweisungen(Anweisungen.Select(a => a.Id == id ? a with { Aktiv = an } : a).ToList());

    public void VergissAnweisungen() => SetzeAnweisungen([]);

    public void Loesche(string id)
    {
        Akte = Akte with { Analysen = Akte.Analysen.Where(a => a.Id != id).ToList() };
        Fehler.Remove(id);
        Sichern();
    }

    private void Fertig(string id)
    {
        Fehler.Remove(id);
        _versuche.Remove(id);
    }

    public void Gescheitert(string id, string text, DateTime? jetzt = null)
    {
        Fehler[id] = text;
        _versuche[id] = (_versuche.GetValueOrDefault(id).Zahl + 1, jetzt ?? DateTime.Now);
        Geaendert?.Invoke();
    }

    public bool Darf(string id, DateTime? jetzt = null) =>
        !_versuche.TryGetValue(id, out var v) || (v.Zahl < 3 && (jetzt ?? DateTime.Now) - v.Zuletzt > TimeSpan.FromMinutes(10));

    public Partie? Faellig(PartienSpeicher partien, Rekorder rekorder, DateTime? zeit = null, DateTime? ab = null)
    {
        if (partien.Laeuft) return null;
        var jetzt = zeit ?? DateTime.Now;
        for (int i = partien.Partien.Count - 1; i >= 0; i--)
        {
            var p = partien.Partien[i];
            bool beendet = p.Platz is not null || i > 0 || jetzt - p.Ende > TimeSpan.FromMinutes(15);
            if (beendet && p.Ende > (ab ?? DateTime.MinValue) && jetzt - p.Ende < TimeSpan.FromDays(7) && Analyse(p.Id) is null && Darf(p.Id, jetzt) && rekorder.Lade(p.Id)?.Reicht() == true) return p;
        }
        return null;
    }

    public List<ArtBilanz> Bilanz()
    {
        var l = Akte.Analysen.OrderBy(a => a.Zeit).ToList();
        var jetzt = l.TakeLast(Takt).ToList();
        var vorher = l.SkipLast(Takt).TakeLast(Takt).ToList();
        static int Zahl(List<PartieAnalyse> a, FehlerArt art) => a.Count(x => x.Fehler.Any(f => f.Art == art && f.Urheber == Urheber.Spieler));
        return Enum.GetValues<FehlerArt>().Select(a => new ArtBilanz(a, Zahl(jetzt, a), Zahl(vorher, a))).Where(b => b.Jetzt + b.Vorher > 0)
            .OrderByDescending(b => b.Jetzt).ThenByDescending(b => b.Vorher).ToList();
    }

    private void Sichern()
    {
        try
        {
            Directory.CreateDirectory(_ordner);
            var temp = Datei + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(Akte));
            File.Move(temp, Datei, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Geaendert?.Invoke();
    }
}

public static class Auswertung
{
    private static readonly string Arten = string.Join(" | ", Enum.GetValues<FehlerArt>().Select(a => a.Key()));

    private static string Kurz(string s, int n)
    {
        var t = s.Replace('\n', ' ');
        return t[..Math.Min(n, t.Length)];
    }

    public static string Zeile(Mitschnitt m, int i)
    {
        var n = m.Runden[i];
        static string Spanne(int? a, int? b) => (a, b) switch
        {
            (null, null) => "?",
            (int x, int y) when x != y => $"{x}→{y}",
            _ => $"{b ?? a}"
        };
        var t = new List<string> { $"{n.Id()} | {n.Comp.Name}", $"Level {Spanne(n.LevelStart, n.Level)}", $"Gold {Spanne(n.GoldStart, n.GoldEnde)}", $"HP {n.Hp?.ToString() ?? "?"}" };
        if (n.ShopGelesen) t.Add($"Rolls {n.Rolls}");
        if (n.Gekauft.Count > 0) t.Add($"gekauft {string.Join(", ", n.Gekauft)}");
        if (n.Traeger.Count > 0) t.Add("Items " + string.Join("; ", n.Traeger.Select(x => $"{x.Unit ?? "?"}: {string.Join("+", x.Items)}")));
        if (n.Lager.Count > 0) t.Add($"Item-Bank {string.Join(", ", n.Lager)}");
        if (n.Fehlt.Count > 0) t.Add($"fehlt im Zielboard {string.Join(", ", n.Fehlt)}");
        if (n.Raete.LastOrDefault() is { } r)
        {
            var gefolgt = m.Befolgt(i) switch { true => "befolgt", false => "nicht befolgt", _ => "Befolgung unklar" };
            t.Add($"Coach {r.Aktion}{(r.Gold is int g ? $" bei {g} Gold" : "")}: {Kurz(r.Schritt ?? "", 40)}. {Kurz(r.Empfehlung, 170)}{(r.Kaufen.Count == 0 ? "" : $" Kaufen: {string.Join(", ", r.Kaufen)}.")}{(r.Pivot is { } p ? $" Pivot auf {p}." : "")} ({gefolgt})");
        }
        return string.Join(" | ", t);
    }

    private static string Regeln(WissensBasis basis, Rang rang)
    {
        var w = basis.ForRank(rang);
        return string.Join("\n", w.Grundlagen.Select(g => $"- {g.De}").Concat(w.Regeln.Select(r =>
        {
            var wann = string.Join(" bis ", new[] { r.Ab, r.Bis }.OfType<string>());
            return $"- {r.Id}{(wann.Length == 0 ? "" : $" [{wann}]")}{(r.Stil is { } s ? $" [{string.Join(", ", s)}]" : "")}: {r.De}";
        })));
    }

    public static string PartiePrompt(Plan plan, WissensBasis wissen, Rang rang) =>
        $$$"""
        Du bist ein erfahrener TFT-Analysecoach. Du bekommst den Mitschnitt einer beendeten Partie (Set 19, Patch {{{plan.Patch}}}) und findest die Entscheidungen, die den Spieler am meisten gekostet haben. Rang des Spielers: {{{rang.Title(AppLanguage.De)}}}.

        MASSSTAB, Regeln mit Kennung:
        {{{Regeln(wissen.ForPlan(plan.Patch), rang)}}}

        SO LIEST DU DEN MITSCHNITT:
        - Eine Zeile je Runde. „Gold 34→12“ ist Anfang und Ende der Runde. Rolls, Käufe, Gold, Level und Items hat die App vom Bildschirm gelesen, einzelne Werte können fehlen oder falsch sein. „?“ heißt nicht gelesen.
        - „Coach“ ist der Rat, den der Live-Coach in dieser Runde gab, mit der Messung, ob der Spieler ihm gefolgt ist.
        - Gegner und Kämpfe siehst du nur in Kampfbildern. Fehlen sie oder ist etwas nicht klar zu erkennen, behaupte nichts darüber.
        - Prüfe in den Bildern Aufstellung, Itemträger, Boardstärke und Bank. Ein Bild ist ein Augenblick, kein ganzer Kampf.

        ARBEITSWEISE:
        1. Geh die Partie Runde für Runde durch und vergleiche jede Entscheidung mit den Regeln, die für diese Runde, dieses Level und diese Comp gelten.
        2. Nenne nur Fehler, die du mit Werten aus dem Mitschnitt oder klar aus einem Bild belegen kannst. Ein einzelner unplausibler Wert ist kein Beleg. Lieber zwei sichere Fehler als fünf vermutete.
        3. Trenne die Ursache: Hat der Spieler gegen einen guten Rat oder ohne Rat falsch entschieden, ist der urheber "spieler". War der Rat selbst falsch, zu spät oder fehlte ein wichtiger Hinweis, ist der urheber "coach".
        4. schwere: 3 hat wahrscheinlich Plätze gekostet, 2 spürbar, 1 klein. Der teuerste Fehler steht zuerst.
        5. "besser" nennt die konkrete Handlung für diese Lage mit Runde, Level oder Goldgrenze.
        6. Auch eine gewonnene Partie hat Fehler, und auch eine verlorene hat Stärken. Kein Lob ohne Beleg.
        7. Texte sind kurze, direkte Sätze in der Du-Form ohne Gedankenstriche, auf Deutsch und auf natürlichem Englisch.

        ANTWORTFORMAT, ausschließlich ein valides JSON-Objekt ohne Markdown:
        {
          "fazit": {"de": "höchstens 200 Zeichen: woran die Partie hing", "en": "..."},
          "fokus": {"de": "höchstens 120 Zeichen: die eine Sache für die nächste Partie", "en": "..."},
          "staerken": [{"runde": "3-2" oder null, "text": {"de": "höchstens 140 Zeichen", "en": "..."}}],
          "fehler": [{"runde": "4-2", "art": "{{{Arten}}}", "schwere": 3, "urheber": "spieler | coach", "was": {"de": "höchstens 180 Zeichen mit den Werten", "en": "..."}, "besser": {"de": "höchstens 180 Zeichen", "en": "..."}, "regel": "Kennung der Regel" oder null}]
        }
        Höchstens 2 Stärken und 5 Fehler. "runde" ist immer eine Runde aus dem Mitschnitt.
        """;

    public static string PartieText(Partie p, Mitschnitt m, Plan plan, string? bilder)
    {
        var (ja, von) = m.Gefolgt();
        var z = new List<string>
        {
            $"Ergebnis: {(p.Platz is int n ? $"Platz {n}" : "Platz unbekannt")}, letzte Runde {p.Stand().Text}, {p.Minuten()} Minuten",
            $"Gespielte Comps: {string.Join(" → ", p.Comps.Select(c => c.Name))}"
        };
        if (von > 0) z.Add($"Coach-Rat befolgt: {ja} von {von} messbaren Runden");
        foreach (var name in p.Comps.Select(c => c.Name).Distinct().Order(StringComparer.Ordinal))
            if (plan.Comps.Find(c => c.Name == name) is { } c)
                z.Add($"Plan {c.Name} ({c.Stil}): " + string.Join(" | ", c.Phasen.Select(f => $"{f.Ab} {f.Aktion}: {f.Ziel} (Board: {string.Join(", ", f.Board.Select(u => u.Name))})"))
                    + " | Items: " + string.Join("; ", c.Items.Select(k => $"{k.Unit.Name}: {string.Join(", ", k.Items.Select(i => i.Name))}")));
        if (bilder is not null) z.Add(bilder);
        z.Add("MITSCHNITT:\n" + string.Join("\n", Enumerable.Range(0, m.Runden.Count).Select(i => Zeile(m, i))));
        return string.Join("\n", z);
    }

    private static JsonDocument? Objekt(string antwort)
    {
        try
        {
            var d = LiveRat.ExtractJsonObject(antwort) is { } j ? JsonDocument.Parse(j) : null;
            return d?.RootElement.ValueKind == JsonValueKind.Object ? d : null;
        }
        catch (JsonException) { return null; }
    }

    private static string? Str(JsonElement e, string k) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static JsonElement? Feld(JsonElement e, string k) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(k, out var v) ? v : null;

    private static List<JsonElement>? Liste(JsonElement e, string k) => Feld(e, k) is { ValueKind: JsonValueKind.Array } v ? v.EnumerateArray().ToList() : null;

    private static T? Wert<T>(string? s) where T : struct, Enum =>
        Enum.GetValues<T>().Where(v => v.ToString().Equals(s, StringComparison.OrdinalIgnoreCase)).Select(v => (T?)v).FirstOrDefault();

    private static Zweisprachig? Zwei(JsonElement e, string feld, int max)
    {
        if (Feld(e, feld) is not { ValueKind: JsonValueKind.Object } o) return null;
        string Text(string k)
        {
            var t = string.Join(" ", (Str(o, k) ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (t.Length <= max) return t;
            var kurz = t[..(max - 1)];
            int i = kurz.LastIndexOf(' ');
            return (i < 0 ? kurz : kurz[..i]) + "…";
        }
        string de = Text("de"), en = Text("en");
        return de.Length + en.Length == 0 ? null : new Zweisprachig(de.Length == 0 ? en : de, en.Length == 0 ? de : en);
    }

    public static PartieAnalyse? LiesPartie(string antwort, string partie, Mitschnitt m, WissensBasis wissen)
    {
        using var d = Objekt(antwort);
        if (d is null) return null;
        var o = d.RootElement;
        if (Zwei(o, "fazit", 260) is not { } fazit || Zwei(o, "fokus", 170) is not { } fokus || Liste(o, "fehler") is not { } roh) return null;
        var runden = m.Runden.Select(r => r.Id()).ToHashSet();
        var regeln = wissen.Regeln.Select(r => r.Id).ToHashSet();
        string? Bekannt(JsonElement e) => Runde.Parse(Str(e, "runde"))?.Text is { } r && runden.Contains(r) ? r : null;
        var fehler = new List<Fehler>();
        foreach (var f in roh)
            if (Bekannt(f) is { } r && Wert<FehlerArt>(Str(f, "art")) is { } art && Zwei(f, "was", 240) is { } was && Zwei(f, "besser", 240) is { } besser)
                fehler.Add(new Fehler(r, art, Math.Clamp(LiveRat.ReadInt(f, "schwere") ?? 1, 1, 3), Wert<Urheber>(Str(f, "urheber")) ?? Urheber.Spieler, was, besser,
                    Str(f, "regel") is { } g && regeln.Contains(g) ? g : null));
        var staerken = (Liste(o, "staerken") ?? []).Select(s => (Runde: Bekannt(s), Text: Zwei(s, "text", 190))).Where(s => s.Text is not null).Select(s => new Staerke(s.Runde, s.Text!));
        return new PartieAnalyse(partie, DateTime.Now, fazit, fokus, staerken.Take(2).ToList(), fehler.Take(5).ToList());
    }

    public static string TrainingPrompt(string patch, WissensBasis wissen, Rang rang) =>
        $$$"""
        Du bist der Trainer hinter einem TFT-Live-Coach. Der Live-Coach gibt dem Spieler in jeder Runde innerhalb von drei Sekunden einen Rat. Du liest die Analysen der letzten Partien, findest die Fehler, die sich wiederholen, und schreibst dem Live-Coach dafür persönliche Anweisungen. Rang des Spielers: {{{rang.Title(AppLanguage.De)}}}.

        MASSSTAB, Regeln mit Kennung (Patch {{{patch}}}):
        {{{Regeln(wissen.ForPlan(patch), rang)}}}

        ARBEITSWEISE:
        1. Eine Anweisung braucht dasselbe Muster in mindestens 2 Partien. Ein Fehler aus nur einer Partie ist Zufall und bekommt keine Anweisung.
        2. Schreib höchstens 6 Anweisungen, die teuersten und häufigsten zuerst. Wenige klare Anweisungen wirken besser als viele.
        3. Jede Anweisung richtet sich an den Live-Coach und sagt, was er in dieser Lage früher, deutlicher oder anders sagen soll, mit Runde, Level oder Goldgrenze. Sie wiederholt keine allgemeine Regel, sondern passt sie auf die Gewohnheit dieses Spielers an.
        4. urheber "spieler": Der Spieler macht den Fehler trotz oder ohne Rat. urheber "coach": Der Rat des Coaches war mehrfach falsch, zu spät oder unvollständig.
        5. Widersprich nie den Regeln. Überleben geht vor Zinsen.
        6. Schränke jede Anweisung mit ab, bis, level, gold und hp auf die Lage ein, in der der Fehler passiert. Nicht nötige Grenzen sind null.
        7. Bisherige Anweisungen: Behalte eine mit derselben id, wenn der Fehler noch vorkommt, und schärfe sie, wenn sie nicht gewirkt hat. Lass sie weg, wenn der Fehler in den neuen Partien nicht mehr auftritt.
        8. Findest du kein Muster, gib eine leere Liste zurück.
        9. Texte sind kurze, direkte Sätze ohne Gedankenstriche, auf Deutsch und auf natürlichem Englisch.

        ANTWORTFORMAT, ausschließlich ein valides JSON-Objekt ohne Markdown:
        {
          "anweisungen": [{
            "id": "kurze-kennung",
            "art": "{{{Arten}}}",
            "urheber": "spieler | coach",
            "ab": "3-2" oder null, "bis": "4-1" oder null,
            "level": {"von": 6, "bis": 7} oder null, "gold": {"von": 50, "bis": null} oder null, "hp": {"von": null, "bis": 50} oder null,
            "text": {"de": "höchstens 170 Zeichen: Anweisung an den Coach", "en": "..."},
            "grund": {"de": "höchstens 150 Zeichen in der Du-Form an den Spieler: welche Gewohnheit dahintersteht", "en": "..."},
            "belege": ["P1", "P3"]
          }]
        }
        """;

    public static string TrainingText(IReadOnlyList<PartieAnalyse> analysen, IReadOnlyList<Partie> partien, Func<string, Mitschnitt?> mitschnitt, IReadOnlyList<PersoenlicheAnweisung> bisher, IReadOnlySet<string> neue)
    {
        var z = new List<string>();
        if (bisher.Count > 0)
            z.Add("BISHERIGE ANWEISUNGEN:\n" + string.Join("\n", bisher.Select(a => $"- {a.Id} ({a.Art.Key()}, {a.Urheber.ToString().ToLowerInvariant()}, {a.Bedingung(AppLanguage.De)}{(a.Aktiv ? "" : ", vom Spieler abgeschaltet")}): {a.Text.De}")));
        for (int i = 0; i < analysen.Count; i++)
        {
            var a = analysen[i];
            var p = partien.FirstOrDefault(x => x.Id == a.Id);
            var (ja, von) = mitschnitt(a.Id)?.Gefolgt() ?? (0, 0);
            z.Add($"P{i + 1}{(neue.Contains(a.Id) ? " (neu)" : " (schon früher ausgewertet)")}: {(p?.Platz is int n ? $"Platz {n}" : "Platz unbekannt")}, {(p is null ? "?" : string.Join(" → ", p.Comps.Select(c => c.Name)))}{(von > 0 ? $", Coach-Rat befolgt {ja} von {von}" : "")}\nFazit: {a.Fazit.De}\n"
                + string.Join("\n", a.Fehler.Select(f => $"- {f.Runde} [{f.Art.Key()}, Schwere {f.Schwere}, {f.Urheber.ToString().ToLowerInvariant()}{(f.Regel is { } r ? $", Regel {r}" : "")}] {f.Was.De} Besser: {f.Besser.De}")));
        }
        return string.Join("\n\n", z);
    }

    public static List<PersoenlicheAnweisung>? LiesTraining(string antwort, IReadOnlyList<PartieAnalyse> analysen)
    {
        using var d = Objekt(antwort);
        if (d is null || Liste(d.RootElement, "anweisungen") is not { } roh) return null;
        static bool Spanne(JsonElement a, string k, int min, int max, out Bereich? b)
        {
            b = null;
            if (Feld(a, k) is not { ValueKind: JsonValueKind.Object } o) return true;
            int? von = LiveRat.ReadInt(o, "von"), bis = LiveRat.ReadInt(o, "bis");
            if (von is null && bis is null) return true;
            if ((von ?? min) > (bis ?? max) || von < min || von > max || bis < min || bis > max) return false;
            b = new Bereich(von, bis);
            return true;
        }
        var alle = new List<PersoenlicheAnweisung>();
        foreach (var a in roh)
        {
            if (Wert<FehlerArt>(Str(a, "art")) is not { } art || Zwei(a, "text", 220) is not { } text || Zwei(a, "grund", 200) is not { } grund) continue;
            if (!Spanne(a, "level", 1, 11, out var level) || !Spanne(a, "gold", 0, 200, out var gold) || !Spanne(a, "hp", 0, 100, out var hp)) continue;
            var belege = (Liste(a, "belege") ?? []).Where(b => b.ValueKind == JsonValueKind.String)
                .Select(b => int.TryParse(string.Concat(b.GetString()!.SkipWhile(c => !char.IsDigit(c))), out int n) && n >= 1 && n <= analysen.Count ? analysen[n - 1].Id : null)
                .OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();
            if (belege.Count < 2) continue;
            Runde? ab = Runde.Parse(Str(a, "ab")), bis = Runde.Parse(Str(a, "bis"));
            if (ab is not null && bis is not null && ab.CompareTo(bis) > 0) continue;
            var id = string.Concat((Str(a, "id") ?? "").ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '-').Take(40));
            if (id.Length == 0 || alle.Exists(x => x.Id == id)) continue;
            alle.Add(new PersoenlicheAnweisung(id, art, Wert<Urheber>(Str(a, "urheber")) ?? Urheber.Spieler, ab?.Text, bis?.Text, level, gold, hp, text, grund, belege));
        }
        return alle.Take(6).ToList();
    }

    public static string Profil(IReadOnlyList<PersoenlicheAnweisung> a) => a.Count == 0 ? "" :
        $"""
        SPIELERPROFIL (wiederkehrende Fehler aus den letzten Partien dieses Spielers und Korrekturen an deinem eigenen Rat):
        {string.Join("\n", a.Select(x => $"- [{x.Bedingung(AppLanguage.De)}] {x.Text.De}"))}
        Nennt die Lage "Persönlich", trifft einer dieser Punkte jetzt zu. Richte schritt und empfehlung dann so aus, dass der Fehler nicht wieder passiert, ohne ihn dem Spieler vorzuhalten. Das Bild, Überleben, Grundwissen und Antwortformat gehen vor.

        """;

    public static List<PersoenlicheAnweisung> Passend(IReadOnlyList<PersoenlicheAnweisung> a, SpielLage lage) =>
        a.Select(x => (Anweisung: x, Punkte: Wissen.Score(x.Regel(), lage, certainOnly: true))).Where(x => x.Punkte is not null)
            .OrderByDescending(x => x.Punkte).Take(2).Select(x => x.Anweisung).ToList();
}

public sealed class AnalyseAgent
{
    private readonly ClaudeCoach _ki = new();

    public void Abbrechen() => _ki.CancelRunning();

    public async Task<PartieAnalyse> AnalysiereAsync(Partie p, Mitschnitt m, AnalyseBilder? bilder, Plan plan, WissensBasis wissen, AboAnbieter anbieter, string apiKey, Rang rang)
    {
        var antwort = await _ki.DenkeNachAsync(anbieter, apiKey, Auswertung.PartiePrompt(plan, wissen, rang), Auswertung.PartieText(p, m, plan, bilder?.Text), bilder?.Jpegs.Select(Convert.ToBase64String).ToList() ?? []);
        return Auswertung.LiesPartie(antwort, p.Id, m, wissen) ?? throw CoachException.Unreadable(antwort);
    }

    public async Task<List<PersoenlicheAnweisung>> TrainiereAsync(IReadOnlyList<PartieAnalyse> analysen, string text, string patch, WissensBasis wissen, AboAnbieter anbieter, string apiKey, Rang rang)
    {
        var antwort = await _ki.DenkeNachAsync(anbieter, apiKey, Auswertung.TrainingPrompt(patch, wissen, rang), text, []);
        return Auswertung.LiesTraining(antwort, analysen) ?? throw CoachException.Unreadable(antwort);
    }
}
