using System.Globalization;

namespace TFTPlaner;

public static class CompListe
{
    private static readonly string[] Stufen = ["S", "A", "B", "C", "X"];

    public static string? Stufe(Comp c, StrategieBasis basis) => c.Quelle is { } q ? basis.Comps.GetValueOrDefault(q)?.Stufe : null;

    public static List<int> Engine(Plan plan, StrategieBasis basis, Rang rang, string? suche)
    {
        var key = rang.Statistik();
        var frage = suche?.Trim() ?? "";
        double Schnitt(Comp c) => c.Raenge?.TryGetValue(key, out var v) == true ? v : double.TryParse(c.Schnitt, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 9;
        int Rangfolge(Comp c) => Array.IndexOf(Stufen, Stufe(c, basis)) is var i and >= 0 ? i : Stufen.Length;
        bool Passt(Comp c) => frage.Length == 0 || new[] { c.For(AppLanguage.De).Name, c.For(AppLanguage.En).Name, c.Stil }.Any(t => t.Contains(frage, StringComparison.OrdinalIgnoreCase));
        return Enumerable.Range(0, plan.Comps.Count).Where(i => Passt(plan.Comps[i]))
            .OrderBy(i => Rangfolge(plan.Comps[i])).ThenBy(i => Schnitt(plan.Comps[i])).ToList();
    }
}
