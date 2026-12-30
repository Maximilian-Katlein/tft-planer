using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed record TraitWeg(IReadOnlyList<string> Raus, IReadOnlyList<string> Rein);

public sealed record TraitLuecke(string Trait, IReadOnlyList<string> Units);

public sealed record TraitPlan(int Ziel, IReadOnlyList<string> Aktiv, IReadOnlyList<TraitLuecke> Fast, TraitWeg? Weg);

public sealed class TraitBuch
{
    private sealed record Datei(
        [property: JsonPropertyName("patch")] string Patch,
        [property: JsonPropertyName("traits")] Dictionary<string, int> Traits,
        [property: JsonPropertyName("units")] Dictionary<string, List<string>> Units,
        [property: JsonPropertyName("rollen")] Dictionary<string, string>? Rollen = null,
        [property: JsonPropertyName("einzeln")] Dictionary<string, string>? Einzeln = null,
        [property: JsonPropertyName("zufaellig")] List<string>? Zufaellig = null,
        [property: JsonPropertyName("sterne")] List<string>? Sterne = null);

    private readonly ConcurrentDictionary<string, List<TraitWeg>> _merker = new();

    public IReadOnlyDictionary<string, int> Schwellen { get; private init; } = new Dictionary<string, int>();
    public IReadOnlyDictionary<string, List<string>> Units { get; private init; } = new Dictionary<string, List<string>>();
    public IReadOnlyDictionary<string, string> Rollen { get; private init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> Einzeln { get; private init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, string> Eindeutig { get; private init; } = new Dictionary<string, string>();
    public IReadOnlyDictionary<string, int> BrettSchwellen { get; private init; } = new Dictionary<string, int>();
    public IReadOnlyDictionary<string, List<string>> BrettUnits { get; private init; } = new Dictionary<string, List<string>>();
    public IReadOnlySet<string> Sterne { get; private init; } = new HashSet<string>();
    public IReadOnlyDictionary<string, int> FreiAb { get; private init; } = new Dictionary<string, int>();

    public static readonly IReadOnlyDictionary<string, string> Stufennamen = new Dictionary<string, string> { ["Rising Star"] = "Indie", ["Superstar"] = "Indie" };

    private static TraitBuch Aus(Datei d, Dictionary<string, int> t, Dictionary<string, List<string>> u, IReadOnlyDictionary<string, int> frei)
    {
        var einzeln = d.Einzeln ?? [];
        var eindeutig = einzeln.Where(e => !Stufennamen.ContainsKey(e.Key)).ToDictionary(e => e.Key, e => e.Value);
        var zufaellig = (d.Zufaellig ?? []).ToHashSet();
        var schwellen = new Dictionary<string, int>(t);
        foreach (var name in eindeutig.Keys) schwellen.TryAdd(name, 1);
        foreach (var name in zufaellig) schwellen.Remove(name);
        var units = u.ToDictionary(x => x.Key, x => x.Value.Where(n => !zufaellig.Contains(n)).ToList());
        foreach (var (name, unit) in eindeutig.OrderBy(e => e.Key, StringComparer.Ordinal))
            if (units.TryGetValue(unit, out var l) && !l.Contains(name)) l.Add(name);
        return new TraitBuch
        {
            Schwellen = t, Units = u, Rollen = d.Rollen ?? [], Einzeln = einzeln, Eindeutig = eindeutig, BrettSchwellen = schwellen, BrettUnits = units, FreiAb = frei,
            Sterne = (d.Sterne ?? []).ToHashSet(),
        };
    }

    public static TraitBuch Lade(string ordner)
    {
        try
        {
            if (JsonSerializer.Deserialize<Datei>(File.ReadAllText(Path.Combine(ordner, "traits.json"))) is not { Traits: { } t, Units: { } u } d) return new TraitBuch();
            var (patch, regeln) = Freischalt.Lade(ordner);
            var frei = d.Patch?.Split('.')[0] == patch.Split('.')[0] ? regeln.ToDictionary(r => r.Key, r => r.Value.Level) : [];
            return Aus(d, t, u, frei);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new TraitBuch(); }
    }

    public Dictionary<string, int> Zaehle(IEnumerable<string> board) =>
        board.Distinct().SelectMany(u => Units.GetValueOrDefault(u) ?? []).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());

    public List<string> Aktiv(IEnumerable<string> board) =>
        Zaehle(board).Where(z => z.Value >= Schwellen.GetValueOrDefault(z.Key, int.MaxValue)).Select(z => z.Key).Order(StringComparer.Ordinal).ToList();

    public TraitPlan Plan(Comp comp, string ohne, int ziel, int plaetze, IReadOnlyCollection<string> gesperrt, IReadOnlyCollection<string> gekauft, DataStore store)
    {
        var board = comp.Board.Select(u => u.Bild).Where(u => u != ohne && Units.ContainsKey(u)).ToList();
        var frei = Units.Keys.Where(u => u != ohne && !board.Contains(u) && (!gesperrt.Contains(u) || gekauft.Contains(u)))
            .Select(store.UnitOderStart).OfType<UnitInfo>().Where(u => u.Kosten <= 4)
            .OrderBy(u => u.Kosten).ThenBy(u => u.Bild, StringComparer.Ordinal).ToList();
        var fast = Zaehle(board).Where(z => z.Value == Schwellen.GetValueOrDefault(z.Key, int.MaxValue) - 1).Select(z => z.Key).Order(StringComparer.Ordinal)
            .Select(t => new TraitLuecke(t, frei.Where(u => Units[u.Bild].Contains(t)).Take(3).Select(u => u.Bild).ToList())).Where(l => l.Units.Count > 0).ToList();
        var carrys = (comp.Aufstellung ?? []).Where(u => u.Rolle == "carry").Select(u => u.Bild).ToHashSet();
        var traeger = comp.Items.Select(i => i.Unit.Bild).ToHashSet();
        var kosten = frei.GroupBy(u => u.Bild).ToDictionary(g => g.Key, g => gekauft.Contains(g.Key) ? 0 : g.First().Kosten);
        var weg = Wege(board, frei.Select(u => u.Bild).ToList(), carrys, ziel, plaetze)
            .OrderBy(w => w.Raus.Count(traeger.Contains)).ThenBy(w => w.Rein.Sum(u => kosten.GetValueOrDefault(u, 9)))
            .ThenBy(w => string.Join(",", w.Raus.Concat(w.Rein)), StringComparer.Ordinal).FirstOrDefault();
        return new TraitPlan(ziel, Aktiv(board), fast, weg);
    }

    public IReadOnlyList<TraitWeg> Wege(IReadOnlyList<string> board, IReadOnlyList<string> frei, IReadOnlySet<string> fest, int ziel, int plaetze) =>
        _merker.GetOrAdd($"{string.Join(",", board)}|{string.Join(",", frei)}|{string.Join(",", fest.Order(StringComparer.Ordinal))}|{ziel}|{plaetze}", _ => Suche(board, frei, fest, ziel, plaetze));

    private List<TraitWeg> Suche(IReadOnlyList<string> board, IReadOnlyList<string> frei, IReadOnlySet<string> fest, int ziel, int plaetze)
    {
        var namen = Schwellen.Keys.Order(StringComparer.Ordinal).ToList();
        var schwelle = namen.Select(n => Schwellen[n]).ToArray();
        int[] Ids(string u) => (Units.GetValueOrDefault(u) ?? []).Select(n => namen.IndexOf(n)).Where(i => i >= 0).ToArray();
        var freiIds = frei.Select(Ids).ToArray();
        var aus = new List<TraitWeg>();
        for (int raus = 0; raus <= 2 && aus.Count == 0; raus++)
            foreach (var weg in Auswahl(board.Where(u => !fest.Contains(u)).ToList(), raus))
            {
                var rest = board.Where(u => !weg.Contains(u)).ToList();
                int offen = plaetze - rest.Count, aktiv = 0;
                if (offen is < 1 or > 3) continue;
                var zahl = new int[namen.Count];
                void Dazu(int[] t) { foreach (int i in t) if (++zahl[i] == schwelle[i]) aktiv++; }
                void Ab(int[] t) { foreach (int i in t) if (zahl[i]-- == schwelle[i]) aktiv--; }
                foreach (var u in rest) Dazu(Ids(u));
                var rein = new Stack<int>();
                void Tiefer(int ab, int tiefe)
                {
                    if (tiefe == 0)
                    {
                        if (aktiv >= ziel) aus.Add(new TraitWeg(weg, rein.Reverse().Select(i => frei[i]).ToList()));
                        return;
                    }
                    for (int i = ab; i < frei.Count; i++)
                    {
                        Dazu(freiIds[i]);
                        rein.Push(i);
                        Tiefer(i + 1, tiefe - 1);
                        rein.Pop();
                        Ab(freiIds[i]);
                    }
                }
                Tiefer(0, offen);
            }
        return aus;
    }

    private static IEnumerable<List<string>> Auswahl(IReadOnlyList<string> a, int n)
    {
        if (n == 0) { yield return []; yield break; }
        for (int i = 0; i < a.Count; i++)
            foreach (var rest in Auswahl(a.Skip(i + 1).ToList(), n - 1)) yield return [a[i], .. rest];
    }
}
