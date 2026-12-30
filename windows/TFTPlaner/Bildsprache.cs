using System.Text.Json;
using System.Text.RegularExpressions;

namespace TFTPlaner;

public enum AblaufArt { Kaufen, Rollen, Level, Sparen, Suchen, Stellen, Verkaufen, Scouten, Xp }

public sealed record AblaufSchritt(AblaufArt Art, UnitInfo? Unit = null, int? Zahl = null, string? Runde = null)
{
    public static AblaufSchritt? Parse(string text, DataStore store, bool engine = false)
    {
        var teile = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (teile.Count == 0 || !teile[0].All(char.IsLetter) || !Enum.TryParse<AblaufArt>(teile[0], true, out var art)) return null;
        if (art == AblaufArt.Xp && !engine) return null;
        teile.RemoveAt(0);
        string? runde = null;
        if (teile.LastOrDefault() is { } l && l.StartsWith('@'))
        {
            if (!Regex.IsMatch(l, "^@[1-7]-[1-7]$")) return null;
            runde = l[1..];
            teile.RemoveAt(teile.Count - 1);
        }
        if (art == AblaufArt.Scouten) return teile.Count == 0 ? new(art, Runde: runde) : null;
        if (art is AblaufArt.Rollen or AblaufArt.Level or AblaufArt.Sparen)
        {
            if (teile.Count != 1 || !int.TryParse(teile[0], out int n)) return null;
            return (art == AblaufArt.Level ? n is >= 2 and <= 10 : n is >= 0 and <= 100) ? new(art, null, n, runde) : null;
        }
        if (art == AblaufArt.Xp) return teile.Count == 1 && int.TryParse(teile[0], out int mal) && mal is >= 1 and <= 20 ? new(art, null, mal, runde) : null;
        int? sterne = null;
        if (teile.Count > 0 && int.TryParse(teile[^1], out int s))
        {
            if (s is < 2 or > 3) return null;
            sterne = s;
            teile.RemoveAt(teile.Count - 1);
        }
        return teile.Count > 0 && store.UnitOderStart(string.Join(" ", teile)) is { } u ? new(art, u, sterne, runde) : null;
    }

    public string Text(AppLanguage lang)
    {
        var name = Unit?.Name + (Unit is not null && Zahl is int z ? " " + new string('★', z) : "");
        var t = Art switch
        {
            AblaufArt.Kaufen => Lang.T($"{name} kaufen", $"Buy {name}", lang),
            AblaufArt.Rollen => Lang.T($"Rollen bis {Zahl}", $"Roll to {Zahl}", lang),
            AblaufArt.Level => $"Level {Zahl}",
            AblaufArt.Xp => Lang.T($"{Zahl}-mal XP", $"XP {Zahl} times", lang),
            AblaufArt.Sparen => Lang.T($"Sparen bis {Zahl}", $"Save to {Zahl}", lang),
            AblaufArt.Suchen => Lang.T($"{name} suchen", $"Find {name}", lang),
            AblaufArt.Stellen => Lang.T($"{name} aufstellen", $"Field {name}", lang),
            AblaufArt.Verkaufen => Lang.T($"{name} verkaufen", $"Sell {name}", lang),
            _ => Lang.T("Gegner ansehen", "Scout", lang)
        };
        return Runde is null ? t : Lang.T($"{t} auf {Runde}", $"{t} on {Runde}", lang);
    }
}

public sealed record ItemZeichen(string Item, UnitInfo? Unit, IReadOnlyList<string> Teile, bool Halten);

public static class Bildsprache
{
    public static List<AblaufSchritt> Lies(IEnumerable<string> roh, DataStore store, bool engine = false) =>
        roh.Select(t => AblaufSchritt.Parse(t, store, engine)).OfType<AblaufSchritt>().Take(engine ? 5 : 4).ToList();

    public static string Notiz(LiveRat rat, DataStore store)
    {
        var s = string.Join(", dann ", Lies(rat.Ablauf, store, rat.Rechnung is not null).Select(a => a.Text(AppLanguage.De)));
        return s.Length == 0 ? rat.Empfehlung : $"{s}. {rat.Empfehlung}";
    }

    public static List<AblaufSchritt> Offen(LiveRat rat, int? level, DataStore store)
    {
        var schritte = Lies(rat.Ablauf, store, rat.Rechnung is not null).Where(a => !(a.Art == AblaufArt.Level && a.Zahl <= (level ?? rat.Level ?? 0))).ToList();
        var gekauft = rat.Kaufen.Select(k => store.FindUnit(k)?.Bild).OfType<string>().ToHashSet();
        while (schritte.FirstOrDefault() is { Runde: null } e)
        {
            bool imTitel = e.Zahl is int n && (rat.Rechnung?.Titel ?? rat.Schritt) is { } titel && Regex.IsMatch(titel, $"(?<![0-9]){n}(?![0-9])");
            bool doppelt = e.Art switch
            {
                AblaufArt.Kaufen => gekauft.Contains(e.Unit!.Bild),
                AblaufArt.Rollen => rat.Aktion == LiveAktion.Rollen && imTitel,
                AblaufArt.Level or AblaufArt.Xp => rat.Aktion == LiveAktion.Leveln && imTitel,
                AblaufArt.Sparen => rat.Aktion == LiveAktion.Halten && imTitel,
                _ => false
            };
            if (!doppelt) break;
            schritte.RemoveAt(0);
        }
        return schritte;
    }

    private static readonly HashSet<string> Haltewoerter = ["halte", "halten", "behalte", "behalten", "aufheben", "hold", "keep", "save"];
    private static readonly HashSet<string> Fuellwoerter =
    [
        .. Haltewoerter, "2x", "baue", "bauen", "bau", "auf", "an", "aus", "für", "und", "mit", "als", "item", "erstes", "zweites", "drittes", "jetzt", "dann", "danach", "sofort", "gib", "lege", "der", "die", "das", "den", "dem",
        "build", "on", "onto", "from", "for", "and", "with", "to", "give", "put", "now", "then", "the", "a", "as", "first", "second", "third", "slam", "using"
    ];

    public static List<ItemZeichen>? Items(string? text, DataStore store)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var buch = store.Items;
        var sachen = ItemSperre.Orte(text, buch.Alle.Select(i => (i.Name, i.Bild))).ToList();
        var klar = sachen.Where(a => !sachen.Any(b => (b.Ort, b.Ende) != (a.Ort, a.Ende) && b.Ort <= a.Ort && b.Ende >= a.Ende)).ToList();
        var units = ItemSperre.Orte(text, store.Strategie.Units.Select(u => (u.Value.Name, u.Key))).ToList();
        var namen = klar.Concat(units).ToList();
        var saetze = new List<(int Von, int Bis)>();
        int ab = 0;
        for (int i = 0; i < text.Length; i++)
            if (".;!,".Contains(text[i]) && !namen.Any(n => n.Ort <= i && i < n.Ende)) { saetze.Add((ab, i)); ab = i + 1; }
        saetze.Add((ab, text.Length));
        var aus = new List<ItemZeichen>();
        foreach (var (von, bis) in saetze)
        {
            if (string.IsNullOrWhiteSpace(text[von..bis])) continue;
            var rest = new string(Enumerable.Range(von, bis - von).Select(i => namen.Any(n => n.Ort <= i && i < n.Ende) ? ' ' : text[i]).ToArray());
            var woerter = Regex.Matches(rest.ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(m => m.Value).ToList();
            if (!woerter.All(Fuellwoerter.Contains)) return null;
            var hier = klar.Where(k => k.Ort >= von && k.Ort < bis).OrderBy(k => k.Ort).ToList();
            var wer = units.Where(u => u.Ort >= von && u.Ort < bis).Select(u => u.Was).ToList();
            var fertig = hier.Select(k => k.Was).Where(b => buch.Alle.Any(e => e.Bild == b && e.Art == "fertig")).ToList();
            var teile = hier.Where(k => buch.IstKomponente(k.Was)).SelectMany(k => Enumerable.Repeat(k.Was, text[von..k.Ort].EndsWith("2x ", StringComparison.OrdinalIgnoreCase) ? 2 : 1)).ToList();
            if (hier.Count == 0 || fertig.Count + teile.Distinct().Count() != hier.Count || fertig.Count > 1 || wer.Count > 1) return null;
            var unit = wer.Count == 1 ? store.UnitOderStart(wer[0]) : null;
            bool halten = woerter.Any(Haltewoerter.Contains);
            if (fertig.Count == 1)
            {
                var rezept = buch.Rezept(fertig[0]) ?? [];
                var uebrig = rezept.ToList();
                if (unit is null || !teile.All(uebrig.Remove)) return null;
                aus.Add(new(fertig[0], unit, halten ? teile : rezept, halten));
            }
            else
            {
                if (!halten) return null;
                aus.AddRange(teile.Select(t => new ItemZeichen(t, unit, [], true)));
            }
        }
        return aus.Count == 0 ? null : aus;
    }
}
