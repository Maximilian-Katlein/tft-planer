using System.Globalization;

namespace TFTPlaner;

public enum Rang { Ohne, Eisen, Gold, Platin, Smaragd, Diamant, Meister }

public static class RangExtensions
{
    public static string Key(this Rang r) => r.ToString().ToLowerInvariant();
    public static string Statistik(this Rang r) => (r == Rang.Ohne ? Rang.Eisen : r).Key();
    public static Rang Parse(string? text) => Enum.TryParse<Rang>(text, true, out var r) && Enum.IsDefined(r) ? r : Rang.Ohne;

    public static string Title(this Rang r, AppLanguage lang) => r switch
    {
        Rang.Eisen => Lang.T("Eisen bis Silber", "Iron to Silver", lang),
        Rang.Gold => "Gold",
        Rang.Platin => Lang.T("Platin", "Platinum", lang),
        Rang.Smaragd => Lang.T("Smaragd", "Emerald", lang),
        Rang.Diamant => Lang.T("Diamant", "Diamond", lang),
        Rang.Meister => Lang.T("Master und höher", "Master and above", lang),
        _ => Lang.T("Ohne Rang", "Unranked", lang)
    };

    public static string AverageFor(this Comp c, Rang rang) =>
        c.Raenge is not null && c.Raenge.TryGetValue(rang.Statistik(), out var v) ? v.ToString("0.00", CultureInfo.InvariantCulture) : c.Schnitt;

    public static HashSet<string> KeepFrom(this Comp c, int phaseIndex)
    {
        var coming = c.Phasen.Skip(Math.Clamp(phaseIndex, 0, c.Phasen.Count - 1)).ToList();
        return coming.SelectMany(p => p.Board).Concat(c.Board)
            .Concat(c.Items.Concat(coming.SelectMany(p => p.Halter ?? [])).Select(k => k.Unit))
            .Select(u => u.Bild).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static List<int> OrderFor(this Plan plan, Rang rang)
    {
        var key = rang.Statistik();
        var all = Enumerable.Range(0, plan.Comps.Count).ToList();
        double Wert(Comp c) => c.Raenge?.TryGetValue(key, out var v) == true ? v : double.TryParse(c.Schnitt, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 9;
        return plan.Comps.Any(c => c.Raenge?.ContainsKey(key) == true) ? all.OrderBy(i => Wert(plan.Comps[i])).ToList() : all;
    }
}
