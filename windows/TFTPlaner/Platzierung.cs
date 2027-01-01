namespace TFTPlaner;

public sealed record PlatzUnit(string Unit, string Rolle, bool Carry, bool Gargoyle, IReadOnlyList<int>? Feld, (int Row, int Col)? Von);

public static class Platzierung
{
    public const double Planwert = 150, Planweit = 4, Plandeckung = .5, Umzug = 450, Verbot = 2000, Luecke = 10, Schutz = 10, Fremdweg = 60;

    public static double Mitte((int Row, int Col) h) => h.Col + (h.Row % 2 == 0 ? 0 : .5);

    public static double Weg((int Row, int Col) a, (int Row, int Col) b) => Math.Abs(a.Row - b.Row) * 1.6 + Math.Abs(Mitte(a) - Mitte(b));

    private static double Einzeln(PlatzUnit u, (int Row, int Col) h, IReadOnlyDictionary<string, (int Row, int Col)> plan, bool gargoyle, Zuglehre lehre)
    {
        double w = u.Feld is { } f ? f[h.Row * 7 + h.Col] : -Fremdweg * Weg(h, u.Rolle == "tank" ? (0, 3) : u.Rolle.StartsWith("nah", StringComparison.Ordinal) ? (2, 1) : (3, 5));
        if (plan.TryGetValue(u.Unit, out var ziel)) w -= Planwert * Math.Min(Planweit, Weg(h, ziel));
        if (gargoyle && u.Gargoyle != (h.Row == 0)) w -= Verbot;
        if (gargoyle && !u.Gargoyle) w += lehre.Dahinter(u.Rolle, h.Row);
        return w;
    }

    private static double Paar(PlatzUnit a, (int Row, int Col) ha, PlatzUnit b, (int Row, int Col) hb)
    {
        double weit = Math.Abs(Mitte(ha) - Mitte(hb));
        double w = ha.Row <= 1 && hb.Row <= 1 ? -Luecke * Math.Max(0, weit - 1) : 0;
        if (a.Rolle == "tank" && b.Carry && hb.Row >= 2 || b.Rolle == "tank" && a.Carry && ha.Row >= 2) w -= Schutz * Math.Max(0, weit - 2);
        return w;
    }

    private static double Wert(IReadOnlyList<PlatzUnit> units, (int Row, int Col)[] orte, IReadOnlyDictionary<string, (int Row, int Col)> plan, bool gargoyle, Zuglehre lehre)
    {
        double w = 0;
        for (int i = 0; i < units.Count; i++)
        {
            w += Einzeln(units[i], orte[i], plan, gargoyle, lehre);
            if (units[i].Von is { } von && von != orte[i]) w -= Umzug;
            for (int j = 0; j < i; j++) w += Paar(units[i], orte[i], units[j], orte[j]);
        }
        return w;
    }

    private static int Umzuege(IReadOnlyList<PlatzUnit> units, (int Row, int Col)[] orte) => Enumerable.Range(0, units.Count).Count(i => units[i].Von is { } von && von != orte[i]);

    private static (double Wert, (int Row, int Col)[] Orte) Suche(IReadOnlyList<PlatzUnit> units, IReadOnlySet<(int Row, int Col)> gesperrt, IReadOnlyDictionary<string, (int Row, int Col)> plan, int umzuege, Zuglehre lehre)
    {
        bool gargoyle = units.Any(u => u.Gargoyle);
        var orte = new (int Row, int Col)[units.Count];
        var belegt = gesperrt.Concat(units.Where(u => u.Von is not null).Select(u => u.Von!.Value)).ToHashSet();
        var alle = Enumerable.Range(0, 28).Select(i => (Row: i / 7, Col: i % 7)).ToList();
        for (int i = 0; i < units.Count; i++)
        {
            orte[i] = units[i].Von ?? alle.Where(h => !belegt.Contains(h)).MaxBy(h => Einzeln(units[i], h, plan, gargoyle, lehre));
            belegt.Add(orte[i]);
        }
        double wert = Wert(units, orte, plan, gargoyle, lehre);
        while (true)
        {
            (int Row, int Col)[]? bestes = null;
            double hoch = wert + .001;
            for (int i = 0; i < units.Count; i++)
                foreach (var h in alle)
                {
                    if (h == orte[i] || gesperrt.Contains(h)) continue;
                    int j = Array.IndexOf(orte, h);
                    if (j >= 0 && j < i) continue;
                    var neu = ((int Row, int Col)[])orte.Clone();
                    if (j >= 0) neu[j] = orte[i];
                    neu[i] = h;
                    if (Umzuege(units, neu) > umzuege) continue;
                    double w = Wert(units, neu, plan, gargoyle, lehre);
                    if (w > hoch) (bestes, hoch) = (neu, w);
                }
            if (bestes is null) return (wert, orte);
            (orte, wert) = (bestes, hoch);
        }
    }

    public static IReadOnlyList<(int Row, int Col)> Ordne(IReadOnlyList<PlatzUnit> units, IReadOnlySet<(int Row, int Col)> gesperrt, IReadOnlyDictionary<string, (int Row, int Col)> layout, int umzuege, Zuglehre lehre)
    {
        if (units.Count == 0 || units.Count + gesperrt.Count > 28) return units.Select(u => u.Von ?? (0, 0)).ToList();
        var plan = units.Count(u => layout.ContainsKey(u.Unit)) >= Plandeckung * units.Count ? layout : new Dictionary<string, (int Row, int Col)>();
        var gerade = Suche(units, gesperrt, plan, umzuege, lehre);
        if (plan.Count == 0) return gerade.Orte;
        var gespiegelt = Suche(units, gesperrt, plan.ToDictionary(p => p.Key, p => (p.Value.Row, 6 - p.Value.Col)), umzuege, lehre);
        return gespiegelt.Wert > gerade.Wert + .001 ? gespiegelt.Orte : gerade.Orte;
    }
}
