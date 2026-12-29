using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class FreischaltTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-frei-" + Guid.NewGuid().ToString("N")));
    private static readonly Comp Vayne = Store.Plan.Comps.First(c => c.Name.Contains("Vayne"));
    private static List<FreischaltTipp> Offen(int phase, int level, string runde, string[]? da = null, string[]? gekauft = null) =>
        Freischalt.Offen(Vayne, phase, level, Runde.Parse(runde), da ?? [], gekauft ?? [], Store);

    [Fact]
    public void EveryPlanUnlocksItsUnitsBeforeUsingThem()
    {
        var regeln = Store.Freischaltungen(Store.Plan.Patch);
        Assert.Equal(28, regeln.Count);
        Assert.All(regeln.Values.SelectMany(r => r.Units.Append(r.Unit)), u => Assert.NotNull(Store.UnitOderStart(u)));
        foreach (var c in Store.Plan.Comps)
            for (int i = 0; i < c.Phasen.Count; i++)
                foreach (var u in c.Phasen[i].Board.Where(u => regeln.TryGetValue(u.Bild, out var r) && r.Units.Count > 0 && c.Phasen.Take(i).All(p => p.Board.All(b => b.Bild != u.Bild))))
                {
                    var r = regeln[u.Bild];
                    Assert.True(c.Phasen.Take(i + 1).Any(p => Reicht(p, r)), $"{c.Name} {c.Phasen[i].Ab}: {u.Name}");
                }
    }

    private static bool Reicht(Phase p, Freischaltung r)
    {
        var level = Regex.Match(p.Kurz, @"Level (\d+)");
        var passend = p.Board.Where(u => r.Units.Contains(u.Bild)).ToList();
        return (r.Level == 0 || level.Success && int.Parse(level.Groups[1].Value) >= r.Level)
            && (r.Art == "anzahl" ? passend.Count : passend.Sum(u => u.Kosten == 1 ? 2 : 1)) >= r.Ziel;
    }

    [Fact]
    public void CarryIsAnnouncedUntilItWasSeen()
    {
        var tipps = Offen(2, 6, "3-5");
        Assert.Equal(["vayne", "zac"], tipps.Select(t => t.Unit.Bild).Order());
        Assert.Superset(new HashSet<string> { "olaf", "gnar", "varus" }, tipps.First(t => t.Unit.Bild == "vayne").Helfer.Select(u => u.Bild).ToHashSet());
        Assert.Equal(5, tipps.First(t => t.Unit.Bild == "zac").Helfer.Count);
        Assert.Superset(new HashSet<string> { "olaf", "gnar", "taric" }, Freischalt.Schutz(tipps));
        Assert.Empty(Offen(0, 4, "2-1"));
        Assert.Equal(["zac"], Offen(3, 7, "4-1", da: ["vayne"]).Select(t => t.Unit.Bild));
        Assert.Equal(["vayne"], Offen(4, 8, "4-2", gekauft: ["zac"]).Select(t => t.Unit.Bild));
        var zeile = Freischalt.Zeilen(tipps).First(z => z.StartsWith("GESPERRT: Vayne"));
        Assert.Contains("Level 7", zeile);
        Assert.Contains("zusammen 5 Sternen", zeile);
        Assert.Contains("Olaf", zeile);
    }

    [Fact]
    public void LockedUnitsAreNotSearched()
    {
        var rat = LiveRat.Parse("""{"aktion":"ROLLEN","kaufen":[],"ablauf":["SUCHEN Vayne","SUCHEN Taric 3"],"fehlt":["Vayne","Taric"],"empfehlung":"x"}""", Store.Plan.Comps, 1, Store)!;
        var sauber = Freischalt.Saeubere(rat, Offen(3, 7, "4-1"), Store);
        Assert.Equal(["SUCHEN Taric 3"], sauber.Ablauf);
        Assert.Equal(["Taric"], sauber.Fehlt);
        Assert.Equal(rat.Ablauf, Freischalt.Saeubere(rat, [], Store).Ablauf);
    }

    [Fact]
    public void ShopMemoryKeepsWhatWasSeen()
    {
        var e = new Einkauf();
        e.Neu(["vayne", "olaf"]);
        e.Neu(["gnar", "taric"]);
        Assert.Contains("vayne", e.Gesehen);
        Assert.DoesNotContain("vayne", e.Gekauft);
    }

    [Fact]
    public void PromptsKnowTheConditions()
    {
        var block = ItemSperre.Block(Store.Plan.Comps, Store);
        Assert.Contains("FREISCHALTUNG", block);
        Assert.Contains("- Vayne: Level 7", block);
        Assert.Contains("18. Freischaltung", ClaudeCoach.BuildSessionPrompt(Store.Plan, AppLanguage.De, null));
        Assert.Contains("- Vayne: Level 7", Freischalt.BlockFuer("19.3", Store));
        Assert.Equal("", Freischalt.BlockFuer("20.1", Store));
    }
}
