namespace TFTPlaner;

public sealed class PlanStimmen
{
    private readonly HashSet<string> _runden = [];
    private int? _ziel;

    public int Mit(int ziel, string runde) => ziel == _ziel ? _runden.Count + (_runden.Contains(runde) ? 0 : 1) : 1;

    public void Merke(int? ziel, string runde)
    {
        if (ziel != _ziel) _runden.Clear();
        _ziel = ziel;
        if (ziel is not null) _runden.Add(runde);
    }
}

public static class Planbindung
{
    public static double Punkte(int comp, IReadOnlyList<StartPassung> passung) => passung.FirstOrDefault(p => p.Comp == comp)?.Punkte ?? 0;

    public static bool Gebunden(int comp, IReadOnlyList<StartPassung> passung) => passung.FirstOrDefault(p => p.Comp == comp)?.Zeichen >= 2;

    public static bool KlarBesser(int ziel, int jetzt, IReadOnlyList<StartPassung> passung) => Punkte(ziel, passung) >= Punkte(jetzt, passung) + 2;

    public static int Noetig(int ziel, int jetzt, IReadOnlyList<StartPassung> passung, bool festgelegt, bool rivale)
    {
        if (rivale) return 1;
        double mehr = Punkte(ziel, passung) - Punkte(jetzt, passung);
        int n = mehr >= 2 ? 1 : mehr > -2 ? 2 : 3;
        return festgelegt ? Math.Max(2, n) : n;
    }

    public static string? Zeile(int jetzt, IReadOnlyList<StartPassung> passung, IReadOnlyList<Comp> comps, DataStore store)
    {
        if (!Gebunden(jetzt, passung)) return null;
        var eigen = passung.First(p => p.Comp == jetzt);
        if (eigen.Punkte <= passung.Where(p => p.Comp != jetzt).Select(p => p.Punkte).DefaultIfEmpty(0).Max() - 2) return null;
        var zeichen = eigen.Units.Select(store.UnitName).Concat(eigen.Komponenten.Select(store.Items.Name)).Concat(eigen.Augments);
        return $"BINDUNG: Für {comps[jetzt].Name} sprechen schon {string.Join(", ", zeichen)}. Keine andere Comp passt klar besser. Bleib dabei.";
    }

    public static LiveRat Halte(LiveRat rat, int jetzt, int ziel, IReadOnlyList<StartPassung> passung, IReadOnlyList<Comp> comps, DataStore store, AppLanguage lang, IEnumerable<string>? dazu = null)
    {
        var comp = comps[jetzt];
        string name = comp.For(lang).Name, neu = comps[ziel].For(lang).Name;
        var units = string.Join(", ", (passung.FirstOrDefault(p => p.Comp == jetzt)?.Units ?? []).Take(3).Select(store.UnitName));
        var eigene = comp.Board.Concat(comp.Phasen.SelectMany(p => p.Board)).Select(u => u.Name).Concat((dazu ?? []).Select(store.UnitName)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return rat with
        {
            Aktion = LiveAktion.Halten, Pivot = new PivotHinweis(false, null, ""), PivotCompIndex = null,
            Kaufen = rat.Kaufen.Where(eigene.Contains).ToList(), ItemsTipp = null, BoardTipp = null, Aufstellung = [], Fehlt = [], Ablauf = [],
            Schritt = Lang.T($"Bleib bei {name}", $"Stay on {name}", lang),
            Empfehlung = Gebunden(jetzt, passung) && !KlarBesser(ziel, jetzt, passung)
                ? Lang.T($"Du hast schon {units}. Mach diese Units stärker.", $"You already have {units}. Upgrade these units.", lang)
                : Lang.T($"{neu} wäre möglich. Die App stellt erst um, wenn es nächste Runde immer noch besser passt.", $"{neu} is possible. The app only switches if it still fits better next round.", lang)
        };
    }
}
