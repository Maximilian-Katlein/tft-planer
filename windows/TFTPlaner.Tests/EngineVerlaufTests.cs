using System.IO;
using System.Text.Json;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class EngineVerlaufTests
{
    private static readonly Engine Kern = Engine.Lade(Path.Combine(AppContext.BaseDirectory, "Resources"))!;

    private static object AlsJson(VerlaufRat r) => new Dictionary<string, object?>
    {
        ["zug"] = r.Zug, ["comp"] = r.Comp, ["wechsel"] = r.Wechsel, ["von"] = r.Von, ["boden"] = r.Boden, ["teil"] = r.Teil, ["noch"] = r.Noch, ["ziellevel"] = r.Ziellevel,
        ["karten"] = r.Karten.Select(k => new { platz = k.Platz, unit = k.Unit, wert = k.Wert, grund = k.Grund, spaeter = k.Spaeter }).ToList(),
        ["erledigt"] = r.Erledigt,
        ["marker"] = r.Marker.Select(m => new { id = m.Id, staerke = m.Staerke, richtung = m.Richtung, werte = m.Werte }).ToList(),
        ["faelle"] = new { n = r.Faelle.N, xp = r.Faelle.Xp, roll = r.Faelle.Roll, sparen = r.Faelle.Sparen },
        ["kompass"] = r.Kompass.Select(k => new object[] { k.Comp, k.Wert }).ToList(),
        ["ziel"] = new { unit = r.Ziel.Unit, habe = r.Ziel.Habe, will = r.Ziel.Will },
        ["offen"] = r.Offen,
    };

    [Fact]
    public void AllReferenceFlowsMatchStepByStep()
    {
        var daten = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "engineverlauf.json"))).RootElement;
        int schritte = 0, verlaeufe = 0;
        foreach (var ablauf in daten.GetProperty("verlaeufe").EnumerateArray())
        {
            var verlauf = new EngineVerlauf(Kern, ablauf.GetProperty("start").ValueKind == JsonValueKind.String ? ablauf.GetProperty("start").GetString() : null);
            string name = ablauf.GetProperty("name").GetString()!;
            int n = 0;
            foreach (var s in ablauf.GetProperty("schritte").EnumerateArray())
            {
                var bonus = s.GetProperty("bonus").ValueKind == JsonValueKind.Null ? null : s.GetProperty("bonus").Deserialize<Dictionary<string, double>>();
                var fest = s.GetProperty("fest").ValueKind == JsonValueKind.String ? s.GetProperty("fest").GetString() : null;
                var ist = verlauf.Neu(EngineTests.Lage(s.GetProperty("lage")), bonus, fest);
                EngineTests.Gleich(s.GetProperty("soll"), JsonSerializer.SerializeToElement(AlsJson(ist)), 0.0011, $"{name}[{n++}]");
                schritte++;
            }
            verlaeufe++;
        }
        Assert.True(verlaeufe >= 32 && schritte >= 378, $"{verlaeufe} Abläufe, {schritte} Schritte");
    }
}
