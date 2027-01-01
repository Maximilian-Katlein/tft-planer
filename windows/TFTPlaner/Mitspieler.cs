using System.Text.Json;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public sealed record MitZug(Runde Runde, string? Item, string? Unit, IReadOnlyList<string> Lager, string? Naechste, string? Warum)
{
    public bool Wartet => Item is null;
}

public static class Mitspieler
{
    public const int Zeitlimit = 40, Fragen = 90, Vorschlaege = 4, Textlaenge = 90, JeRunde = 3;
    private static readonly Regex Goldwort = new(@"\b(spar\w*|roll\w*|level\w*|zins\w*|gold|sav(e|ing)|interest|econ\w*)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static string System(DataStore store, WissensBasis? wissen, AppLanguage lang)
    {
        var buch = store.Items;
        var units = store.Strategie.Units.Where(u => store.Traits.Units.ContainsKey(u.Key) && u.Value.Kosten > 0).ToList();
        var rezepte = string.Join("; ", buch.Alle.Where(i => i.Aus is { Count: 2 } && i.Stamm is null).Select(i => $"{i.Name} = {buch.Name(i.Aus![0])} + {buch.Name(i.Aus[1])}"));
        var beste = string.Join("; ", units.Where(u => store.Strategie.Items.ContainsKey(u.Key)).Select(u => $"{store.UnitName(u.Key)}: {buch.Namen(store.Strategie.Items[u.Key].Take(5))}"));
        var kosten = string.Join("; ", units.GroupBy(u => u.Value.Kosten).OrderBy(g => g.Key).Select(g => $"{g.Key}: {string.Join(", ", g.Select(u => u.Value.Name))}"));
        var traits = string.Join("; ", units.Select(u => $"{store.UnitName(u.Key)} ({string.Join(", ", store.Traits.Units[u.Key])})"));
        var comps = string.Join("\n", store.Plan.Comps.Select(c => $"- {c.Name} [{c.Stil}] Board: {string.Join(", ", c.Board.Select(u => u.Name))}. Items: {string.Join("; ", c.Items.Take(3).Select(k => $"{k.Unit.Name}: {string.Join(", ", k.Items.Select(i => i.Name))}"))}"));
        var regeln = string.Join("\n", (wissen?.Grundlagen ?? []).Concat(wissen?.Denkweise ?? []).Select(g => "- " + g.De));
        var sprache = lang == AppLanguage.En ? "English" : "Deutsch";
        return $$"""
        Du spielst Teamfight Tactics Set 19 als Challenger-Spieler mit. Du siehst eine Partie Runde für Runde und behältst deinen Plan über die ganze Partie im Kopf. Du prüfst ihn an jeder neuen Lage und wechselst ihn nur, wenn die Lage es wirklich verlangt.

        AUFGABEN
        Gold und Comp hat der RECHNER entschieden, daran änderst du nichts. Du entscheidest die Items und spielst den nächsten Zug voraus.
        1. Woran gewinnst oder verlierst du diese Partie gerade: HP, Gold, Board-Stärke, Items?
        2. Spiele den Zug des Rechners zwei bis drei Runden weiter: Gold, Level, HP, was wird stärker?
        3. Leite daraus ab, welches Item jetzt auf welche Unit gehört oder welche Teile liegen bleiben, und was du für die nächste Runde vorbereitest.

        GRUNDLAGEN
        {{regeln}}
        - Zinsen: 1 Gold je 10 Gold, höchstens 5. XP: 4 Gold für 4 XP, 2 XP kommen je Runde von selbst.

        ITEMS
        - Plane alle Items als Ganzes. Zuerst drei Items für den Haupt-Carry, dann der Haupttank, erst danach andere.
        - Ein Item gehört auf eine Unit, die es bis zum Schluss trägt, oder auf einen Platzhalter mit derselben Rolle und Schadensart, der später verkauft wird. Verkaufte Units geben ihre Items zurück.
        - AP-Items nie auf AD-Units, Schadensitems nie auf Tanks, Tankitems nie auf Carries.
        - Bevor du etwas baust: Braucht der Carry eine der Komponenten für eines seiner drei Items? Dann baue das nur, wenn die Komponente doppelt da ist oder du mit den HP in Not bist.
        - Früh ein gutes Item anzulegen spart HP. Ab vier losen Komponenten wird gebaut.
        - Ins fertige Team gehören genau ein Antiheal (Red Buff, Morellonomicon oder Sunfire Cape) und eine Senkung von Rüstung oder Magieresistenz passend zum Schaden.
        - Der RECHNER nennt Bauten nach Häufigkeit bei starken Spielern. Er kennt den Zusammenhang nicht, den prüfst du.

        REZEPTE: {{rezepte}}
        BESTE ITEMS JE CHAMPION: {{beste}}
        CHAMPIONS NACH KOSTEN: {{kosten}}
        TRAITS: {{traits}}

        COMPS DER META (Stil):
        {{comps}}

        Eine Comp ist eine Richtung, kein Zwang. Solange sie nicht steht, spielst du das stärkste Board aus dem, was du hast.

        ANTWORT: nur ein JSON-Objekt ohne Markdown, in dieser Reihenfolge:
        {"bauen":{"item":"Name","auf":"Unit auf dem Feld"} oder null,"warum":"höchstens 10 Wörter","naechste":"höchstens 12 Wörter: worauf du dich für die nächste Runde vorbereitest"}
        "bauen" gilt nur, wenn beide Komponenten auf der Item-Bank liegen oder dort ein fertiges Item liegt. Null heißt: Teile liegen lassen.
        "naechste" nennt eine Sache, die der RECHNER nicht sagt: welche Unit du suchst und wen sie ersetzt, auf wen ein Item später wandert, welches Teil du beim Karussell oder bei Monstern brauchst, welcher Tank dahinter rückt. Kein Wort zu Sparen, Rollen, Level, Zinsen oder Gold und nichts, was jetzt sofort zu kaufen oder aufzustellen ist, denn das steht schon darüber.
        Schreibe "warum" und "naechste" auf {{sprache}}, einfach und direkt an den Spieler, ohne Regeln zu zitieren.
        Beginnt die Nachricht mit START, antworte nur mit {}.
        """;
    }

    private static int Einkommen(int gold, int serie) => 5 + Math.Min(5, gold / 10) + Math.Abs(serie) switch { >= 6 => 3, 5 => 2, >= 2 => 1, _ => 0 };

    public static IEnumerable<string> Zuege(EngineLage st, IReadOnlyList<string> ziele, Engine kern, DataStore store)
    {
        int lv = st.Level, g = st.Gold, serie = st.Serie ?? 0;
        int rest = Engine.XpRest(lv, st.Xp ?? 0), xg = (int)Math.Ceiling(Math.Min(rest, 80) / 4.0) * 4;
        string Treffer(int level, int gold)
        {
            var t = ziele.Select(u => (u, Da: st.Stueck?.GetValueOrDefault(u) ?? st.Kopien.GetValueOrDefault(u), Kosten: store.Strategie.Units.GetValueOrDefault(u)?.Kosten ?? 0))
                .Where(x => x.Kosten is >= 1 and <= 5 && x.Da < 9)
                .Select(x => $"{store.UnitName(x.u)}{(x.Da < 3 ? "**" : "***")} {Math.Round(100 * kern.Treffer(Math.Min(level, 10), x.Kosten, x.Da, x.Da < 3 ? 3 : 9, gold))}%").ToList();
            return t.Count > 0 ? string.Join(", ", t) : "keine Ziele";
        }
        yield return $"SPAREN: nächste Runde etwa {g + Einkommen(g, serie)} Gold";
        if (lv < 10) yield return g >= xg ? $"LEVEL {lv + 1} für {xg} Gold: bleiben {g - xg}, nächste Runde etwa {g - xg + Einkommen(g - xg, serie)}" : $"LEVEL {lv + 1}: kostet noch {xg}, nicht bezahlbar";
        foreach (int boden in new[] { 50, 30, 10, 0 })
            if (g - boden >= 6) yield return $"ROLLEN bis {boden}: {(g - boden) / 2} Shops, Treffer {Treffer(lv, g - boden)}";
        if (lv < 10 && g - xg >= 10) yield return $"LEVEL {lv + 1} UND ROLLEN bis 0: {(g - xg) / 2} Shops, Treffer {Treffer(lv + 1, g - xg)}";
    }

    public static string Lage(ZugFrage q, Zugplan plan, Engine kern, DataStore store, IEnumerable<string>? zusatz = null, MitZug? letzter = null)
    {
        var st = q.Lage;
        var buch = store.Items;
        var stand = q.Stand!;
        string Unit(string? u, int sterne) => u is null ? "unerkannte Unit" : store.UnitName(u) + new string('*', Math.Max(1, sterne));
        string Mit(IReadOnlyList<string> items) => items.Count > 0 ? $" [{buch.Namen(items)}]" : "";
        string[] reihen = ["vorne", "zweite Reihe", "dritte Reihe", "hinten"];
        int serie = st.Serie ?? 0;
        var z = new List<string>
        {
            $"RUNDE {st.Runde.Text}: Level {st.Level}{(st.Xp is int xp && st.Level < 10 ? $", XP {xp}/{Engine.XpBedarf[st.Level]}" : "")}, {st.Gold} Gold, {st.Hp} HP, {(serie > 1 ? $"{serie} Siege in Folge" : serie < -1 ? $"{-serie} Niederlagen in Folge" : "keine Serie")}"
        };
        z.AddRange(zusatz ?? []);
        z.Add($"FELD ({stand.Brett.Count} von {st.Level}): " + string.Join("; ", stand.Brett.Select(f => $"{Unit(f.Unit, f.Sterne)} {(f.Row is >= 0 and < 4 ? reihen[f.Row] : "")}{Mit(f.Items)}")));
        z.Add("BANK: " + (stand.Bank.Count > 0 ? string.Join("; ", stand.Bank.Select(b => Unit(b.Unit, b.Sterne) + Mit(b.Items))) : "leer"));
        if (st.Traits.Count > 0) z.Add("TRAITS: " + string.Join(", ", st.Traits.Select(t => $"{t.Key} {t.Value}")));
        var lager = q.Items?.Lager ?? [];
        z.Add("ITEM-BANK: " + (lager.Count > 0 ? buch.Namen(lager) : "leer"));
        if (st.Shop.Any(s => s is not null)) z.Add("SHOP: " + string.Join(", ", st.Shop.Select(s => s is null ? "leer" : $"{store.UnitName(s)} (hast {st.Stueck?.GetValueOrDefault(s) ?? 0})")));
        var richtungen = q.Rat.Kompass.Take(4).Select(k => (Comp: store.Plan.Comps.FirstOrDefault(c => c.Quelle == k.Comp), k.Wert)).Where(k => k.Comp is not null).ToList();
        if (richtungen.Count > 0) z.Add("COMPS, die zu deinen Units und Items passen: " + string.Join(", ", richtungen.Select(k => $"{k.Comp!.Name} {Math.Round(100 * k.Wert)}%")));
        var ziele = richtungen.Take(2).Select(k => k.Comp!.Items.FirstOrDefault()?.Unit.Bild).OfType<string>()
            .Concat((st.Stueck ?? st.Kopien).Where(k => k.Value >= 2).OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key)).Distinct().Take(4).ToList();
        z.Add("MÖGLICHE ZÜGE:\n" + string.Join("\n", Zuege(st, ziele, kern, store).Select(x => "- " + x)));
        z.Add($"RECHNER: Comp: {q.Comp.Name}");
        z.Add("RECHNER: Gold: " + ZugTexte.GoldMarke(plan.Gold, AppLanguage.De) + (ZugTexte.Rollziel(plan.Gold, AppLanguage.De) is { } fuer ? " " + fuer : ""));
        var bauten = ZugPlaner.Bauwahl(q, store).Take(Vorschlaege).ToList();
        if (bauten.Count > 0) z.Add("RECHNER: Items: " + string.Join("; ", bauten.Select(b => $"{buch.Name(b.Item)} auf {store.UnitName(b.Unit)}")));
        if (letzter is not null && letzter.Naechste is { } n) z.Add($"DEIN PLAN AUS {letzter.Runde.Text}: {n}");
        return string.Join("\n", z);
    }

    public static string Schluessel(ZugFrage q) => string.Join("|",
        q.Lage.Runde.Text, q.Comp.Quelle, string.Join(",", (q.Items?.Lager ?? []).Order(StringComparer.Ordinal)),
        string.Join(",", (q.Stand?.Brett ?? []).Select(f => $"{f.Unit}{f.Sterne}{string.Join("+", f.Items.Order(StringComparer.Ordinal))}").Order(StringComparer.Ordinal)));

    public static MitZug? Lies(string antwort, Runde runde, IReadOnlyList<string> lager, DataStore store)
    {
        if (LiveRat.ExtractJsonObject(antwort) is not { } json) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var w = doc.RootElement;
            string? Text(JsonElement e, string feld) => e.TryGetProperty(feld, out var v) && v.ValueKind == JsonValueKind.String && v.GetString()?.Trim() is { Length: > 0 } s ? s : null;
            if (!w.TryGetProperty("bauen", out var bau)) return null;
            string? item = null, unit = null;
            if (bau.ValueKind == JsonValueKind.Object)
            {
                item = Text(bau, "item") is { } name ? store.Items.Alle.FirstOrDefault(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Bild : null;
                unit = Text(bau, "auf") is { } auf ? store.ChampionKey(auf.TrimEnd('*', ' ')) : null;
                if (item is null || unit is null) return null;
            }
            var naechste = Text(w, "naechste") is { } n && !Goldwort.IsMatch(n) ? n : null;
            return new MitZug(runde, item, unit, lager, naechste is { Length: <= Textlaenge } ? naechste : null, Text(w, "warum"));
        }
        catch (JsonException) { return null; }
    }
}
