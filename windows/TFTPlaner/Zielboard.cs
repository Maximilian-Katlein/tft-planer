namespace TFTPlaner;

public static class Zielboard
{
    public static List<UnitInfo> ZielBoard(this Comp comp, int? level, int phaseIndex)
    {
        if (comp.Phasen.Count == 0) return comp.Board.ToList();
        int jetzt = Math.Clamp(phaseIndex, 0, comp.Phasen.Count - 1);
        if (level is not int l) return comp.Phasen[jetzt].Board.ToList();
        int i = Enumerable.Range(0, jetzt + 1).Where(n => comp.Phasen[n].Board.Count <= l).DefaultIfEmpty(jetzt).Last();
        var ziel = comp.Phasen[i].Board.ToList();
        foreach (var u in comp.Phasen.Skip(i + 1).SelectMany(p => p.Board).Concat(comp.Board))
            if (ziel.Count < l && ziel.All(z => z.Bild != u.Bild)) ziel.Add(u);
        return ziel;
    }

    public static List<UnitInfo> Fehlend(this Comp comp, IEnumerable<string> namen, int? level, int phaseIndex, DataStore store, IReadOnlyCollection<string>? gekauft = null)
    {
        var ziel = comp.ZielBoard(level, phaseIndex);
        return namen.Select(store.FindUnit).OfType<UnitInfo>()
            .Where(u => gekauft?.Contains(u.Bild) != true)
            .Select(u => ziel.FirstOrDefault(z => z.Bild == u.Bild)).OfType<UnitInfo>()
            .DistinctBy(u => u.Bild).ToList();
    }

    public static List<string> ZielZeilen(this Comp comp, int? level, int phaseIndex, IReadOnlyList<UnitInfo> fehlt)
    {
        var fuer = level is int l ? $" für Level {l}" : "";
        var zeilen = new List<string> { $"Zielboard{fuer}: {string.Join(", ", comp.ZielBoard(level, phaseIndex).Select(u => $"{u.Name} ({u.Kosten})"))}" };
        if (fehlt.Count > 0) zeilen.Add($"Fehlte zuletzt im Zielboard: {string.Join(", ", fehlt.Select(u => u.Name))}");
        return zeilen;
    }
}
