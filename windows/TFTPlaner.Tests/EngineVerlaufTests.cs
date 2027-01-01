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

    private static readonly StrategieBasis Basis = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N"))).Strategie;

    private static bool Stark(string comp) => Basis.Comps[comp].Stufe is "S" or "A";

    private static List<List<EngineLage>> Partien() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "engineverlauf.json"))).RootElement.GetProperty("verlaeufe").EnumerateArray()
            .Where(a => a.GetProperty("name").GetString()!.StartsWith("partie", StringComparison.Ordinal))
            .Select(a => a.GetProperty("schritte").EnumerateArray().Select(s => EngineTests.Lage(s.GetProperty("lage"))).ToList()).ToList();

    [Fact]
    public void WithTwentyHealthOrLessTheGoldIsSpent()
    {
        int faelle = 0;
        foreach (var lage in Partien().SelectMany(p => p).Where(l => l.Runde.Stage >= 4))
            foreach (int hp in new[] { 2, 20 })
                foreach (int gold in new[] { 7, 24, 45 })
                {
                    var verlauf = new EngineVerlauf(Kern, nurStark: true);
                    var rat = verlauf.Neu(lage with { Hp = hp, Gold = gold });
                    Assert.True(rat.Zug is "ROLLEN" or "LEVEL" or "LEVEL_ROLLEN", $"{lage.Runde.Text} {hp} HP {gold} Gold: {rat.Zug}");
                    Assert.Equal(0, rat.Zug == "LEVEL" ? 0 : rat.Boden);
                    faelle++;
                }
        Assert.True(faelle >= 300, $"{faelle} Fälle");
        var ruhig = Partien().SelectMany(p => p).Where(l => l.Runde.Stage >= 4).Select(l => new EngineVerlauf(Kern, nurStark: true).Neu(l with { Hp = 60, Gold = 24 }).Zug).ToList();
        Assert.Contains("SPAREN", ruhig);
    }

    [Fact]
    public void WholeGamesStayOnSAndATierWithoutMoreSwitches()
    {
        int vorher = 0, nachher = 0, schritte = 0;
        foreach (var partie in Partien())
        {
            var (frei, stark) = (new EngineVerlauf(Kern), new EngineVerlauf(Kern, nurStark: true));
            foreach (var lage in partie)
            {
                if (frei.Neu(lage).Wechsel) vorher++;
                var rat = stark.Neu(lage);
                if (rat.Wechsel) nachher++;
                Assert.True(Stark(rat.Comp), rat.Comp);
                Assert.All(rat.Kompass, k => Assert.True(Stark(k.Comp), k.Comp));
                schritte++;
            }
        }
        Assert.True(schritte >= 200);
        Assert.True(nachher <= vorher, $"{nachher} statt {vorher} Wechsel");
    }

    [Fact]
    public void AFixedOrRunningCompBelowATierIsKeptUntilAStrongOneIsBetter()
    {
        var schwach = Basis.Comps.First(c => c.Value.Stufe == "B").Key;
        var lagen = Partien()[0];
        var fest = new EngineVerlauf(Kern, nurStark: true);
        foreach (var lage in lagen) Assert.Equal(schwach, fest.Neu(lage, fest: schwach).Comp);
        var laufend = new EngineVerlauf(Kern, schwach, true);
        foreach (var lage in lagen)
        {
            var rat = laufend.Neu(lage);
            Assert.True(rat.Comp == schwach || Stark(rat.Comp), rat.Comp);
        }
        var spaet = lagen.First(l => l.Runde.Stage >= 3) with { Brett = new Dictionary<string, double>() };
        var gewechselt = new EngineVerlauf(Kern, nurStark: true);
        gewechselt.Neu(spaet);
        Assert.Equal(schwach, gewechselt.Neu(spaet, fest: schwach).Comp);
    }

    [Fact]
    public void AugmentsThatRuleOutEveryStrongCompNeitherOpenWeakOnesNorCauseSwitches()
    {
        var zu = Basis.Comps.Where(c => c.Value.Stufe is "S" or "A").ToDictionary(c => c.Key, _ => -1.0);
        Assert.All(Kern.Auswahl(), c => Assert.True(Stark(c), c));
        foreach (var partie in Partien())
        {
            var (ohne, mit) = (new EngineVerlauf(Kern, nurStark: true), new EngineVerlauf(Kern, nurStark: true));
            foreach (var lage in partie) Assert.Equal(ohne.Neu(lage).Comp, mit.Neu(lage, zu).Comp);
        }
    }

    [Fact]
    public void ALateAugmentDoesNotThrowOutARunningCompAtOnce()
    {
        int sofort = 0, faelle = 0;
        foreach (var partie in Partien())
            foreach (var spaet in partie.Where(l => l.Runde is { Stage: 4, Round: 2 }).Take(1))
            {
                var v = new EngineVerlauf(Kern, nurStark: true);
                foreach (var lage in partie.TakeWhile(l => l != spaet)) v.Neu(lage);
                var vorher = v.Neu(spaet);
                if (vorher.Anteil < .9) continue;
                faelle++;
                if (v.Neu(spaet with { Runde = new Runde(4, 3) }, new Dictionary<string, double> { [vorher.Comp] = -EngineLagebau.Augmentmalus("4-2") }).Wechsel) sofort++;
            }
        Assert.True(faelle > 0);
        Assert.Equal(0, sofort);
        Assert.Equal([1.0, .6, .3], new[] { "2-1", "3-2", "4-2" }.Select(EngineLagebau.Augmentmalus));
    }

    [Fact]
    public void EveryWrittenPivotLeadsToSOrATier()
    {
        foreach (var datei in new[] { "comps.json", "comps_alle.json" })
        {
            var comps = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", datei))).RootElement.GetProperty("comps").EnumerateArray().ToList();
            Assert.All(comps, c =>
            {
                var ziel = comps[c.GetProperty("pivotZu").GetInt32()];
                Assert.True(Stark(ziel.GetProperty("quelle").GetString()!), c.GetProperty("name").GetString());
                Assert.NotEqual(c.GetProperty("quelle").GetString(), ziel.GetProperty("quelle").GetString());
            });
        }
    }
}
