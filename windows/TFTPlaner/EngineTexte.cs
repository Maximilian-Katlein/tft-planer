using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed class EngineTexte
{
    private sealed record ZweiText([property: JsonPropertyName("de")] string De, [property: JsonPropertyName("en")] string En);

    private sealed record Datei([property: JsonPropertyName("marker")] Dictionary<string, ZweiText> Marker, [property: JsonPropertyName("zuege")] Dictionary<string, ZweiText> Zuege);

    private readonly Datei _datei;
    private readonly Engine _engine;

    private EngineTexte(Datei datei, Engine engine) => (_datei, _engine) = (datei, engine);

    public static EngineTexte? Lade(string ordner, Engine engine)
    {
        try
        {
            return JsonSerializer.Deserialize<Datei>(File.ReadAllText(Path.Combine(ordner, "engine_texte.json"))) is { Marker: not null, Zuege: not null } d ? new(d, engine) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    private static string? Setze(Dictionary<string, ZweiText> texte, string id, AppLanguage sprache, IEnumerable<KeyValuePair<string, string>> werte) =>
        texte.TryGetValue(id, out var t) ? werte.Aggregate(Lang.T(t.De, t.En, sprache), (s, w) => s.Replace("{" + w.Key + "}", w.Value)) : null;

    private static KeyValuePair<string, string> Wert(string k, object v) => new(k, Convert.ToString(v, CultureInfo.InvariantCulture)!);

    public string? Satz(EngineMarker m, AppLanguage sprache, Func<string, string?>? comp = null) => Setze(_datei.Marker, m.Id, sprache, m.Werte.Select(w => Wert(w.Key, w.Value switch
    {
        string s => comp?.Invoke(s) ?? _engine.Anzeigename(s),
        IEnumerable<string> l => string.Join(", ", l.Select(s => comp?.Invoke(s) ?? _engine.Anzeigename(s))),
        int z when z < 1 && w.Key is "chance" or "jetzt" or "danach" => Lang.T("unter 1", "under 1", sprache),
        var z => z,
    })));

    public string? Zug(EngineUrteil u, AppLanguage sprache) => Zug(u.Zug, u.Boden, u.Teil, sprache);

    public string? Zug(string zug, int boden, int teil, AppLanguage sprache) => Setze(_datei.Zuege, zug, sprache, [Wert("boden", boden), Wert("zahl", teil)]);

    public string? Wechsel(EngineUrteil u, AppLanguage sprache) => u.Wechsel ? Wechsel(u.Plan, sprache) : null;

    public string? Wechsel(string comp, AppLanguage sprache) => Setze(_datei.Zuege, "WECHSEL", sprache, [Wert("comp", _engine.Anzeigename(comp))]);

    public string? Beleg(EngineUrteil u, AppLanguage sprache) => Beleg(u.Zug, u.Faelle, sprache);

    public string? Beleg(string zug, EngineFaelle f, AppLanguage sprache) =>
        Anteil(zug, f) is { } a && f.N > 0
            ? Setze(_datei.Zuege, a.Id, sprache, [Wert("n", f.N), Wert("p", (int)Math.Round(a.Zahl * 100.0 / f.N, MidpointRounding.AwayFromZero))]) : null;

    public static (string Id, int Zahl)? Anteil(string zug, EngineFaelle f) => zug switch
    {
        "LEVEL" or "XP_TEIL" => ("BELEG_XP", f.Xp),
        "ROLLEN" or "LEVEL_ROLLEN" => ("BELEG_ROLL", f.Roll),
        "SPAREN" => ("BELEG_SPAREN", f.Sparen),
        _ => null
    };
}
