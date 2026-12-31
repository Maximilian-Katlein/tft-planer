using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TFTPlaner;

public sealed class Zuglehre
{
    public sealed record Gewichte(
        [property: JsonPropertyName("eins")] double Eins, [property: JsonPropertyName("zwei")] double Zwei, [property: JsonPropertyName("kosten")] double Kosten, [property: JsonPropertyName("stern")] double Stern,
        [property: JsonPropertyName("satz")] double Satz, [property: JsonPropertyName("satzunit")] double Satzunit, [property: JsonPropertyName("ende")] double Ende);

    private static readonly HashSet<string> Tankitems =
    [
        "da_gargoylestoneplate", "da_warmogsarmor", "da_bramblevest", "da_dragonsclaw", "da_sunfirecape", "da_protectorsvow", "da_crownguard", "da_ionicspark", "da_evenshroud", "da_spiritvisage", "da_steadfastheart"
    ];

    [JsonPropertyName("gewicht")] public Gewichte Gewicht { get; init; } = new(0, 0, 0, 0, 0, 0, 0);
    [JsonPropertyName("items")] public Dictionary<string, Dictionary<string, int>> Items { get; init; } = [];
    [JsonPropertyName("felder")] public Dictionary<string, Dictionary<string, int[]>> Felder { get; init; } = [];

    [JsonPropertyName("hinter")] public Dictionary<string, int[]> Hinter { get; init; } = [];

    public int Dahinter(string rolle, int row) =>
        Hinter.GetValueOrDefault(rolle == "tank" ? "tank" : rolle.StartsWith("nah", StringComparison.Ordinal) ? "nah" : "fern") is { Length: 4 } h ? h[row] : 0;

    public static Zuglehre Lade(string ordner)
    {
        try { return JsonSerializer.Deserialize<Zuglehre>(File.ReadAllText(Path.Combine(ordner, "zuglehre.json"))) ?? new Zuglehre(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new Zuglehre(); }
    }

    public static string Klasse(IReadOnlyList<string> items, ItemBuch buch)
    {
        var fertig = items.Where(i => !buch.IstKomponente(i) && !buch.IstWerkzeug(i)).ToList();
        return fertig.Count == 0 ? "ohne" : fertig.Count(i => Tankitems.Contains(buch.ZaehltAls(i))) * 2 >= fertig.Count ? "tank" : "schaden";
    }

    public int[]? Feld(string unit, string klasse) => Felder.GetValueOrDefault(unit)?.GetValueOrDefault(klasse) is { Length: 28 } f ? f : null;

    public double? Item(string unit, string item) => Items.GetValueOrDefault(unit)?.TryGetValue(item, out int w) == true ? w / 100.0 : null;

    public static double Reihe(int[] feld, int row) => Math.Log(Enumerable.Range(0, 7).Sum(c => Math.Exp(feld[row * 7 + c] / 100.0)));
}
