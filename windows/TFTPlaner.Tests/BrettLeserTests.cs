using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace TFTPlaner.Tests;

[Collection(Rechenzeit.Name)]
public sealed class BrettLeserTests
{
    private static readonly DataStore Store =
        new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));

    private static readonly Dictionary<string, int> Kosten = Store.Strategie.Units.ToDictionary(u => u.Key, u => u.Value.Kosten);

    private static readonly JsonElement Faelle = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "brettfaelle.json"))).RootElement;

    private static List<JsonElement> Liste(string name) => Faelle.GetProperty(name).EnumerateArray().ToList();
    private static int? Zahl(JsonElement e) => e.ValueKind == JsonValueKind.Null ? null : e.GetInt32();
    private static List<TraitStand> Staende(JsonElement e) => e.EnumerateArray().Select(t => new TraitStand(t[0].GetString()!, t[1].GetBoolean(), Zahl(t[2]))).ToList();
    private static T Als<T>(JsonElement e) => e.Deserialize<T>()!;

    [Fact]
    public void SolverMatchesTheReferenceCases()
    {
        var faelle = Liste("loeser");
        Assert.True(faelle.Count >= 30);
        for (int n = 0; n < faelle.Count; n++)
        {
            var q = faelle[n];
            var l = BrettLoeser.Loese(Staende(q.GetProperty("traits")), q.GetProperty("level").GetInt32(), q.GetProperty("mehr").GetBoolean(),
                Als<Dictionary<string, double>>(q.GetProperty("vor")), Store.Traits, Kosten);
            var e = q.GetProperty("erwartet");
            if (e.ValueKind == JsonValueKind.Null) { Assert.True(l is null, $"Fall {n}"); continue; }
            Assert.True(l is not null, $"Fall {n}");
            Assert.Equal(Als<List<string>>(e.GetProperty("units")), l!.Units);
            Assert.Equal(e.GetProperty("anteil").GetDouble(), l.Anteil, 1e-5);
            Assert.Equal(e.GetProperty("loesungen").GetInt32(), l.Loesungen);
            Assert.Equal(e.GetProperty("emblem").GetString(), l.Emblem);
            var je = Als<Dictionary<string, double>>(e.GetProperty("je"));
            Assert.Equal(je.Keys.Order(StringComparer.Ordinal), l.Je.Keys.Order(StringComparer.Ordinal));
            Assert.All(je, p => Assert.Equal(p.Value, l.Je[p.Key], 1e-5));
        }
    }

    [Fact]
    public void DigitTemplatesReadSyntheticPatches()
    {
        var faelle = Liste("ziffern");
        Assert.Subset(faelle.Select(q => Zahl(q.GetProperty("erwartet"))).ToHashSet(), new HashSet<int?> { 8, 9 });
        for (int n = 0; n < faelle.Count; n++)
        {
            var q = faelle[n];
            var f = TraitLeser.Fleck(Convert.FromHexString(q.GetProperty("pixel").GetString()!), q.GetProperty("breite").GetInt32(), q.GetProperty("hoehe").GetInt32(),
                q.GetProperty("x").GetDouble(), q.GetProperty("y").GetDouble(), q.GetProperty("w").GetDouble(), q.GetProperty("h").GetDouble());
            Assert.True(Store.TraitLeser.Ziffer(f) == Zahl(q.GetProperty("erwartet")), $"Fall {n}");
        }
    }

    [Fact]
    public void TraitPanelIsReadFromTextLines()
    {
        foreach (var q in Liste("leser"))
        {
            var zeilen = q.GetProperty("zeilen").EnumerateArray().Select(z => new Textzeile(z[0].GetString()!, z[1].GetDouble(), z[2].GetDouble())).ToList();
            var ziffern = Als<Dictionary<string, int>>(q.GetProperty("ziffern"));
            var l = TraitLeser.Deute(zeilen, Store.Traits, y => ziffern.TryGetValue(((int)Math.Round((y - 277) / 53, MidpointRounding.AwayFromZero)).ToString(), out int z) ? z : null);
            var name = q.GetProperty("name").GetString();
            Assert.True(Staende(q.GetProperty("traits")).SequenceEqual(l.Traits), $"{name}: {string.Join(", ", l.Traits)}");
            Assert.True(q.GetProperty("mehr").GetBoolean() == l.Mehr && q.GetProperty("vollstaendig").GetBoolean() == l.Vollstaendig, name);
        }
    }

    [Fact]
    public void MemoryOnlyAcceptsPlausibleOwnBoards()
    {
        var g = new BrettGedaechtnis();
        int n = 0;
        foreach (var s in Liste("gedaechtnis"))
        {
            g.Neu(new TraitLesung(Staende(s.GetProperty("traits")), false, true), s.GetProperty("level").GetInt32(), Runde.Parse(s.GetProperty("runde").GetString())!,
                s.GetProperty("zeit").GetDouble(), s.GetProperty("eigen").GetBoolean(), new BrettWissen(Als<Dictionary<string, int>>(s.GetProperty("kopien")), [], []), Store.Traits, Kosten);
            var e = s.GetProperty("erwartet");
            Assert.True(e.ValueKind == JsonValueKind.Null ? g.Kenntnis is null : g.Kenntnis is not null && Als<List<string>>(e).SequenceEqual(g.Kenntnis.Beste), $"Schritt {n}");
            n++;
        }
        var k = g.Kenntnis!;
        Assert.Equal(k.Sicher, g.Sicher(k.Runde));
        Assert.Empty(g.Sicher(new Runde(k.Runde.Stage + 1, k.Runde.Round)));
        Assert.Equal(new Dictionary<string, int> { ["sett"] = 2, ["zoe"] = 1 }, BrettPlaner.Bestand(null, new Dictionary<string, int> { ["sett"] = 2 }, ["zoe", "sett"]));
    }

    [Fact]
    public void EmblemsOnTheBoardAreSubtractedBeforeSolving()
    {
        var faelle = Liste("embleme");
        Assert.True(faelle.Count >= 10);
        foreach (var q in faelle)
        {
            var name = q.GetProperty("name").GetString();
            var brett = q.GetProperty("traeger").EnumerateArray().Where(t => !t.GetProperty("bank").GetBoolean()).Select(t => Als<List<string>>(t.GetProperty("items")));
            var n = BrettLoeser.Embleme(brett, Store.TraitLeser.Embleme);
            var erwartet = Als<Dictionary<string, int>>(q.GetProperty("embleme"));
            Assert.True(n.Count == erwartet.Count && erwartet.All(p => n.GetValueOrDefault(p.Key) == p.Value), name);
            var tafel = Staende(q.GetProperty("traits"));
            var rein = BrettLoeser.Ohne(n, tafel);
            Assert.True(Staende(q.GetProperty("rein")).SequenceEqual(rein), name);
            int level = q.GetProperty("level").GetInt32();
            bool mehr = q.GetProperty("mehr").GetBoolean();
            var l = BrettLoeser.Loese(rein, level, mehr, new Dictionary<string, double>(), Store.Traits, Kosten);
            var g = new BrettGedaechtnis();
            foreach (double zeit in new[] { 0.0, 5 })
                g.Neu(new TraitLesung(tafel, mehr, true), level, new Runde(4, 1), zeit, true, new BrettWissen(new Dictionary<string, int>(), [], [], n), Store.Traits, Kosten);
            var w = q.GetProperty("erwartet");
            if (w.ValueKind == JsonValueKind.Null) { Assert.True(l is null && g.Kenntnis is null, name); continue; }
            Assert.True(l is not null, name);
            Assert.Equal(Als<List<string>>(w.GetProperty("units")), l!.Units);
            Assert.Equal(w.GetProperty("anteil").GetDouble(), l.Anteil, 1e-5);
            Assert.Equal(w.GetProperty("loesungen").GetInt32(), l.Loesungen);
            Assert.Equal(w.GetProperty("emblem").GetString(), l.Emblem);
            if (w.GetProperty("sicher").ValueKind != JsonValueKind.Null)
                Assert.Equal(Als<List<string>>(w.GetProperty("sicher")), g.Sicher(new Runde(4, 1)));
        }
    }

    [Fact]
    public void SolverStaysBounded()
    {
        var teuer = Store.Traits.Schwellen.Keys.Order(StringComparer.Ordinal).Take(12).Select(t => new TraitStand(t, true, 2)).ToList();
        var uhr = System.Diagnostics.Stopwatch.StartNew();
        BrettLoeser.Loese(teuer, 10, true, new Dictionary<string, double>(), Store.Traits, Kosten);
        Assert.True(uhr.ElapsedMilliseconds < 2000);
    }
}
