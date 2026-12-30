using System.Text.Json;
using System.Text.Json.Nodes;

namespace TFTPlaner;

public static class EngineKi
{
    private static readonly string[] Felder = ["hp", "bank", "verkaufen", "traeger", "fehlt", "items", "board", "aufstellung"];

    public static LiveRat? Lies(string antwort, IReadOnlyList<Comp> comps, DataStore store, int? dauerMs = null)
    {
        if (LiveRat.ExtractJsonObject(antwort) is not { } json) return null;
        try
        {
            if (JsonNode.Parse(json) is not JsonObject roh) return null;
            var nur = new JsonObject();
            foreach (var feld in Felder)
                if (roh[feld] is { } wert) nur[feld] = wert.DeepClone();
            if (nur.Count == 0) return null;
            nur["empfehlung"] = "-";
            return LiveRat.Parse(nur.ToJsonString(), comps, dauerMs, store);
        }
        catch (JsonException) { return null; }
    }

    public static IEnumerable<string> Vorgabe(LiveRat? rat)
    {
        if (rat is null)
        {
            yield return "VORGABE DER APP: noch kein Urteil.";
            yield break;
        }
        yield return "VORGABE DER APP (entschieden, nicht ändern):";
        yield return $"Zug: {rat.Rechnung?.Titel ?? rat.Schritt}";
        yield return $"Kaufen: {(rat.Kaufen.Count > 0 ? string.Join(", ", rat.Kaufen) : "nichts")}";
        if (rat.Rechnung is { Gruende.Count: > 0 } a) yield return $"Gründe: {string.Join("; ", a.Gruende.Take(2))}";
    }

    public static HashSet<string> Schutz(LiveRat? rat, int phase, Runde? runde, IReadOnlyList<Comp> comps, int compIndex, IEnumerable<string> gekauftRunde,
        IReadOnlyList<FreischaltTipp>? gesperrt, BrettLage? brett)
    {
        var schutz = comps[compIndex].KeepFrom(phase);
        schutz.UnionWith(gekauftRunde);
        foreach (var kauf in rat?.Rechnung?.Kaeufe ?? []) schutz.Add(kauf.Unit.Bild);
        if (runde?.Stage is 2 or 3)
            foreach (var r in rat?.Rechnung?.Richtungen ?? [])
                if (r.Index >= 0 && r.Index < comps.Count) schutz.UnionWith(comps[r.Index].KeepFrom(0));
        schutz.UnionWith(Freischalt.Schutz(gesperrt));
        schutz.UnionWith(brett?.Schutz ?? []);
        return schutz;
    }
}
