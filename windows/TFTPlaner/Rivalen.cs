using System.Text.Json;
using PixelRect = System.Drawing.Rectangle;

namespace TFTPlaner;

public sealed record GeseheneUnit(string Unit, bool Gegner, int Sterne, int Sicher)
{
    public int Kopien => Sterne <= 1 ? 1 : Sterne == 2 ? 3 : 9;
}

public sealed record Sichtung(string? Gegner, Runde Runde, IReadOnlyList<GeseheneUnit> Units);

public enum RivalenRat { Rollen, Wechseln, Halten }

public sealed record RivalenWarnung(RivalenRat Rat, int Gegner, IReadOnlyList<GeseheneUnit> Units, Runde Runde, int Eigene, int Fremde, int Ziel)
{
    private string Liste(DataStore store) => string.Join(", ", Units.Select(u => $"{store.FindUnit(u.Unit)?.Name ?? u.Unit} {new string('★', u.Sterne)}"));

    public string Titel(AppLanguage lang) => Gegner > 1
        ? Lang.T($"{Gegner} Gegner auf deiner Reroll-Comp", $"{Gegner} rivals on your reroll comp", lang)
        : Lang.T("Ein Gegner spielt deine Reroll-Comp", "A rival is on your reroll comp", lang);

    public string Kurz(AppLanguage lang) => Titel(lang) + Rat switch
    {
        RivalenRat.Rollen => Lang.T(": jetzt rollen", ": roll now", lang),
        RivalenRat.Wechseln => Lang.T(": wechseln", ": switch", lang),
        _ => Lang.T(": Kopien halten", ": hold your copies", lang)
    };

    public string Text(IReadOnlyList<Comp> comps, DataStore store, AppLanguage lang)
    {
        var gesehen = Lang.T($"Gesehen auf {Runde.Text}: {Liste(store)}.", $"Seen on {Runde.Text}: {Liste(store)}.", lang);
        var name = Ziel >= 0 && Ziel < comps.Count ? comps[Ziel].For(lang).Name : "";
        var was = Rat switch
        {
            RivalenRat.Rollen => Lang.T("Du liegst vorn. Rolle jetzt, bevor die Kopien weg sind.", "You are ahead. Roll now, before the copies are gone.", lang),
            RivalenRat.Wechseln => Lang.T($"Wechsle jetzt auf {name}.", $"Switch to {name} now.", lang),
            _ => Lang.T("Halte alle Kopien. Zum Wechseln fehlt Gold oder Zeit.", "Hold every copy. You lack the gold or time to switch.", lang)
        };
        return gesehen + " " + was;
    }

    public string Zeile(Comp comp, IReadOnlyList<Comp> comps, DataStore store) =>
        $"RIVALEN: {(Gegner == 1 ? "Ein Gegner spielt" : $"{Gegner} Gegner spielen")} auch {comp.Name}. {Text(comps, store, AppLanguage.De)} Kopien der Kernunits, die auf den Boards zu sehen waren: du {Eigene}, stärkster Gegner {Fremde}. Entscheide in dieser Runde zwischen PIVOT und sofortigem ROLLEN, zähle dafür auch deine Bank, und nenne den Rivalen in der empfehlung.";
}

public static class Rivalen
{
    public static readonly Runde Ab = new(2, 5), Bis = new(5, 1);

    public const string Auftrag = """
        Du bekommst das vergrößerte Spielbrett aus Teamfight Tactics. Lebensbalken des Gegners sind rot, die des Spielers grün. Darunter stehen Portraits mit Namen: die gesuchten Units.
        Geh jede Figur mit Lebensbalken einzeln durch und vergleiche Haarfarbe, Bart, Haut, Körperbau, Kleidung und Waffe mit den Portraits und mit dem, was du über diese Champions weißt. Die Figuren tragen ihren Skin aus dem Portrait. Viele Figuren gehören zu keinem Portrait, die lässt du weg.
        Das Zeichen links am Lebensbalken zeigt die Sterne: ein kleiner bronzener Pfeil ist 1, eine silberne Raute 2, ein großer goldener Pfeil 3.
        Antworte ausschließlich mit JSON: {"gegner": "Name über der großen Figur am oberen oder rechten Rand" oder null, "units": [{"unit": "Name", "seite": "gegner" | "spieler", "sterne": 1, "sicher": 0 bis 100}]}
        Der Name links unten gehört dem Spieler selbst und ist nie der Gegner.
        Jede gefundene Figur ist ein eigener Eintrag. "sicher" ist 85 oder mehr, wenn mindestens zwei auffällige Merkmale passen, sonst unter 60.
        """;

    public static bool IstReroll(Comp c) => SpielLage.StilKey(c.Stil).StartsWith("reroll", StringComparison.Ordinal);

    public static List<UnitInfo> Kern(Comp c)
    {
        var drei = (c.Aufstellung ?? []).Where(h => h.Sterne == 3).Select(h => new UnitInfo(h.Name, h.Bild, h.Kosten)).ToList();
        var traeger = c.Items.Select(k => k.Unit).ToList();
        if (drei.Count == 0) return traeger;
        return traeger.Where(t => drei.Any(d => d.Bild == t.Bild)).Concat(drei.Where(d => traeger.All(t => t.Bild != d.Bild))).ToList();
    }

    public static bool Faellig(Runde? r, Comp c) =>
        r is not null && IstReroll(c) && r.CompareTo(Ab) >= 0 && r.CompareTo(Bis) <= 0 && r.Round is not (4 or 7);

    public static Pixelbild Brett(Pixelbild bild, NormRect spielfeld)
    {
        var flaeche = new NormRect(0.2, 0.145, 0.62, 0.62).Within(spielfeld);
        var teil = PixelRect.Intersect(bild.Bounds, new PixelRect((int)Math.Round(flaeche.X * bild.Width), (int)Math.Round(flaeche.Y * bild.Height),
            Math.Max(1, (int)Math.Round(flaeche.W * bild.Width)), Math.Max(1, (int)Math.Round(flaeche.H * bild.Height))));
        return bild.Ausschnitt(teil, 1900, Math.Max(1, 1900 * teil.Height / teil.Width));
    }

    public static Pixelbild Bogen(Pixelbild bild, NormRect spielfeld, Comp c, DataStore store)
    {
        using var brett = Brett(bild, spielfeld);
        var kern = Kern(c);
        const int spalten = 14;
        int zelle = brett.Width / spalten, zeile = zelle + 24;
        var ganz = new Pixelbild(brett.Width, brett.Height + (kern.Count + spalten - 1) / spalten * zeile, new Farbpunkt(255, 255, 255));
        ganz.Zeichne(brett, 0, 0);
        for (int i = 0; i < kern.Count; i++)
        {
            int x = i % spalten * zelle, y = brett.Height + i / spalten * zeile;
            using var portraet = Pixelbild.LadeWebp(store.ImagePath(kern[i].Bild));
            using var klein = portraet?.Skaliert(zelle - 6, zelle - 6);
            if (klein is not null) ganz.Zeichne(klein, x + 3, y);
            ganz.Schreibe(store.FindUnit(kern[i].Bild)?.Name ?? kern[i].Name, x + 4, y + zelle + 12, 17);
        }
        return ganz;
    }

    public static Sichtung? Lies(string antwort, Runde runde, Comp comp, DataStore store)
    {
        if (LiveRat.ExtractJsonObject(antwort) is not { } json) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("units", out var roh) || roh.ValueKind != JsonValueKind.Array) return null;
            var gesucht = Kern(comp).Select(u => u.Bild).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var units = new List<GeseheneUnit>();
            foreach (var u in roh.EnumerateArray())
            {
                if (u.ValueKind != JsonValueKind.Object) continue;
                if (Text(u, "unit") is not { } name || store.FindUnit(name)?.Bild is not { } bild || !gesucht.Contains(bild)) continue;
                if (Text(u, "seite") is not { } seite || LiveRat.ReadInt(u, "sicher") is not { } sicher || sicher < 75) continue;
                units.Add(new GeseheneUnit(bild, seite.Equals("gegner", StringComparison.OrdinalIgnoreCase), Math.Clamp(LiveRat.ReadInt(u, "sterne") ?? 1, 1, 3), sicher));
            }
            var gegner = Text(root, "gegner")?.Trim().ToLowerInvariant();
            return new Sichtung(string.IsNullOrEmpty(gegner) || gegner == "null" ? null : gegner, runde, units);
        }
        catch (JsonException) { return null; }
    }

    private static string? Text(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static List<Sichtung> Merke(Sichtung s, IEnumerable<Sichtung> alle) => alle
        .Where(a => a.Runde != s.Runde && (s.Gegner is null || a.Gegner != s.Gegner || !s.Units.Any(u => u.Gegner)))
        .Append(s).ToList();

    private static int Abstand(Runde a, Runde b) => (b.Stage - a.Stage) * 7 + b.Round - a.Round;

    private static bool Rivale(Sichtung s, List<UnitInfo> kern)
    {
        var da = s.Units.Where(u => u.Gegner).ToList();
        return da.Select(u => u.Unit).Distinct().Count() >= 2 && da.Sum(u => u.Kopien) >= 4
            || da.Any(u => u.Sterne >= 2 && u.Unit == kern.FirstOrDefault()?.Bild);
    }

    public static RivalenWarnung? Warnung(IReadOnlyList<Sichtung> alle, Comp comp, Runde? runde, int? gold, bool gewechselt = false)
    {
        if (runde is null || !IstReroll(comp) || runde.CompareTo(Bis) > 0) return null;
        var kern = Kern(comp);
        var namen = kern.Select(u => u.Bild).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var frisch = alle.Where(s => Abstand(s.Runde, runde) <= 7)
            .Select(s => s with { Units = s.Units.Where(u => namen.Contains(u.Unit)).ToList() }).ToList();
        var rivalen = frisch.Where(s => Rivale(s, kern)).ToList();
        static int Kopien(Sichtung s, bool gegner) => s.Units.Where(u => u.Gegner == gegner).Sum(u => u.Kopien);
        if (rivalen.MaxBy(s => Kopien(s, true)) is not { } staerkster) return null;
        var eigen = frisch.MaxBy(s => s.Runde)!;
        if (kern.FirstOrDefault() is { } carry && eigen.Units.Any(u => !u.Gegner && u.Unit == carry.Bild && u.Sterne == 3)) return null;
        var zahl = rivalen.Select(s => s.Gegner ?? "").Distinct().Count();
        int meine = Kopien(eigen, false), seine = Kopien(staerkster, true);
        var kannWechseln = !gewechselt && runde.CompareTo(new Runde(4, 2)) <= 0 && (gold ?? 30) >= 30;
        var rat = zahl == 1 && meine >= seine ? RivalenRat.Rollen : kannWechseln ? RivalenRat.Wechseln : RivalenRat.Halten;
        return new RivalenWarnung(rat, zahl, staerkster.Units.Where(u => u.Gegner).ToList(), staerkster.Runde, meine, seine, comp.PivotZu);
    }
}
