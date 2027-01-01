namespace TFTPlaner;

public static class Bauart
{
    public const double Genug = 2, Sperre = 4, Leicht = .6, Nebentraeger = .5;

    private static readonly HashSet<string> Magie = ["da_jeweledgauntlet", "da_rabadonsdeathcap", "da_voidstaff", "da_morellonomicon", "da_nashorstooth", "da_archangelsstaff", "da_adaptivehelm"];
    private static readonly HashSet<string> Angriff = ["da_deathblade", "da_infinityedge", "da_lastwhisper", "da_krakensfury", "da_steraksgage"];

    private static int Art(string item) => Magie.Contains(item) ? 1 : Angriff.Contains(item) ? -1 : 0;

    private static int Art(string unit, IReadOnlyDictionary<string, string> rollen) => rollen.GetValueOrDefault(unit) switch { "magie" or "nahap" => 1, "schuss" or "nahad" => -1, _ => 0 };

    public static int Art(Comp comp, IReadOnlyDictionary<string, string> rollen)
    {
        foreach (var k in comp.Items)
            if (Art(k.Unit.Bild, rollen) is var a and not 0) return a;
        return Math.Sign(comp.Items.SelectMany(k => k.Items).Sum(i => Art(i.Bild)));
    }

    public static List<string> Gebaut(IEnumerable<string> gelesen, EigenerStand? stand, ItemBuch buch)
    {
        var a = gelesen.Select(buch.ZaehltAls).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());
        var b = (stand?.Brett.SelectMany(f => f.Items) ?? []).Concat(stand?.Bank.SelectMany(f => f.Items) ?? []).Select(buch.ZaehltAls).GroupBy(i => i).ToDictionary(g => g.Key, g => g.Count());
        return a.Keys.Union(b.Keys).Order(StringComparer.Ordinal).SelectMany(i => Enumerable.Repeat(i, Math.Max(a.GetValueOrDefault(i), b.GetValueOrDefault(i)))).ToList();
    }

    public static double Gegen(IReadOnlyCollection<string> gebaut, Comp comp, IReadOnlyDictionary<string, string> rollen)
    {
        int art = Art(comp, rollen);
        if (art == 0) return 0;
        int falsch = gebaut.Count(i => Art(i) == -art), richtig = gebaut.Count(i => Art(i) == art);
        bool neben = comp.Items.Any(k => Art(k.Unit.Bild, rollen) == -art);
        return Math.Max(0, falsch * (neben ? Nebentraeger : 1) - richtig);
    }

    public static List<int> Gesperrt(IReadOnlyCollection<string> gebaut, IReadOnlyList<Comp> comps, int aktuell, IReadOnlyDictionary<string, string> rollen)
    {
        double hier = Gegen(gebaut, comps[aktuell], rollen);
        return Enumerable.Range(0, comps.Count).Where(i => i != aktuell && Gegen(gebaut, comps[i], rollen) is var n && n >= Genug && n > hier).ToList();
    }

    public static void Wende(Dictionary<string, double> bonus, IReadOnlyCollection<string> gebaut, IReadOnlyList<Comp> comps, string? aktuell, Runde runde, IReadOnlyDictionary<string, string> rollen)
    {
        foreach (var c in comps)
        {
            if (c.Quelle is not { } q || Gegen(gebaut, c, rollen) is var n && n <= 0) continue;
            double malus = n >= Genug ? Sperre : n * Leicht;
            bonus[q] = bonus.GetValueOrDefault(q) - (q != aktuell ? malus : runde.Stage <= 2 ? malus / 2 : malus / 4);
        }
    }

    public static LiveRat OhneWiderspruch(LiveRat rat, IReadOnlyCollection<string> gebaut, IReadOnlyList<Comp> comps, int aktuell, DataStore store, AppLanguage lang)
    {
        if (!rat.Pivot.Empfohlen || rat.PivotCompIndex is not int ziel || ziel < 0 || ziel >= comps.Count || !Gesperrt(gebaut, comps, aktuell, store.Traits.Rollen).Contains(ziel)) return rat;
        int art = Art(comps[ziel], store.Traits.Rollen);
        var items = string.Join(Lang.T(" und ", " and ", lang), gebaut.Where(i => Art(i) == -art).Distinct().Take(2).Select(store.Items.Name));
        return rat with
        {
            Aktion = LiveAktion.Halten, Pivot = new PivotHinweis(false, null, ""), PivotCompIndex = null, Ablauf = [],
            Schritt = Lang.T("Bleib bei deiner Comp", "Stay on your comp", lang),
            Empfehlung = Lang.T($"{items} sind schon gebaut und passen nicht zu {comps[ziel].Name}.", $"{items} are already built and do not fit {comps[ziel].For(AppLanguage.En).Name}.", lang)
        };
    }
}
