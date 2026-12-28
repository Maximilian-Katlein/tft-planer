using System.IO;
using System.Text.Json;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class AkademieTests
{
    private static readonly string Html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "tftacademy.html"));
    private static DataStore Store(string? dir = null) => new(Path.Combine(AppContext.BaseDirectory, "Resources"), dir ?? Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
    private static List<AkademieComp> Comps => Akademie.Lies(Html, Store().AllUnits.Select(u => u.Bild).ToHashSet()).Comps;

    [Fact]
    public void ReadsPublicCompsInTierOrder()
    {
        Assert.Equal("19.2b", Akademie.Lies(Html, new HashSet<string>()).Patch);
        Assert.Equal(["set-19-draven-kaisa", "set-19-ahri-yuumi", "set-19-zweite"], Comps.Select(c => c.Slug).ToArray());
        var draven = Comps[0];
        Assert.Equal(8, draven.Final.Count);
        Assert.Equal(["draven", "kaisa", "braum"], draven.Traeger.Select(u => u.Key).ToArray());
        Assert.Equal((3, 5), (draven.Final.Single(u => u.Key == "draven").Reihe, draven.Final.Single(u => u.Key == "draven").Spalte));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Patch 19.3</html>")]
    [InlineData("<script type=\"application/json\" data-url=\"/api/tierlist/comps?set=19\">kaputt</script>")]
    [InlineData("<script type=\"application/json\" data-url=\"/api/tierlist/comps?set=19\">{\"body\":null}</script>")]
    public void UnreadablePageGivesNoComps(string html) => Assert.Empty(Akademie.Lies(html, new HashSet<string> { "ahri" }).Comps);

    [Fact]
    public void PinnedCompsAreChosenFirst()
    {
        Assert.Equal(["set-19-zweite"], Akademie.Waehle(Comps, ["set-19-zweite"], 1).Select(c => c.Slug).ToArray());
        Assert.Equal(["set-19-draven-kaisa", "set-19-zweite"], Akademie.Waehle(Comps, ["set-19-zweite"], 2).Select(c => c.Slug).ToArray());
    }

    [Fact]
    public void PinnedCompsStayWhenTheAnswerLeavesThemOut()
    {
        var neu = MetaResearchAgent.BaueAkademie("""{"comps":[{"slug":"set-19-zweite","phasen":[{"ab":"2-1","board":["Olaf"]}]}]}""", Html, Store(), Akademie.Standard);
        Assert.Equal(["set-19-zweite", .. Akademie.Standard], neu.Select(c => c.Quelle ?? "").ToArray());
        Assert.Equal("–", neu[0].Schnitt);
        Assert.All(neu.Select((c, i) => (c.PivotZu, i)), x => Assert.True(x.PivotZu >= 0 && x.PivotZu < neu.Count && x.PivotZu != x.i));
        Assert.Contains(neu[neu[1].PivotZu].Name, neu[1].Pivot);
        Assert.Contains(neu[neu[1].PivotZu].For(AppLanguage.En).Name, neu[1].For(AppLanguage.En).Pivot);
        Assert.True(new Plan("", "", neu).Usable);
    }

    [Fact]
    public void BuiltInPlanHasBothPinnedCompsInBothLanguages()
    {
        var store = Store();
        foreach (var slug in Akademie.Standard)
        {
            var c = store.Standard.Comps.Single(x => x.Quelle == slug);
            Assert.True(c.Phasen.Count >= 5 && c.Aufstellung!.Count == c.Board.Count && c.En?.Name is not null);
            Assert.All(c.Phasen, p => Assert.True(p.Halter!.Count > 0 && p.En?.Ziel is not null));
            Assert.All(c.Board.Concat(c.Phasen.SelectMany(p => p.Board)), u => Assert.True(File.Exists(store.ImagePath(u.Bild)) && u.Kosten > 0));
        }
    }

    [Fact]
    public void NewBuiltInCompsReplaceAnOlderMetaCheck()
    {
        var dir = Directory.CreateTempSubdirectory("tft-basis-").FullName;
        try
        {
            var standard = Store(dir).Standard;
            var alt = standard with { Comps = standard.Comps.Take(1).ToList(), Basis = null };
            File.WriteAllText(Path.Combine(dir, "comps.json"), JsonSerializer.Serialize(alt));
            var store = Store(dir);
            Assert.True(store.PlanErneuert);
            Assert.Equal(standard.Comps.Count, store.Plan.Comps.Count);
            Assert.True(File.Exists(store.AlterPlanPath));
            store.SaveUserPlan(alt);
            var danach = Store(dir);
            Assert.False(danach.PlanErneuert);
            Assert.Single(danach.Plan.Comps);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void ChampionPageGivesNamesAndCosts()
    {
        var c = Akademie.LiesChampions("""<img src="/assets/art/da_drmundo19-wide-popart.webp?v=1"/><span class="grade cost-5">5</span><h3 class="card-name"><span>Dr.</span> <span>Mundo</span></h3><img src="/assets/art/da_ksante19-wide-popart.webp"/><span class="grade cost-3">3</span><h3><span>K&#x27;Sante</span></h3>""", "/c");
        Assert.Equal(new Champion("Dr. Mundo", 5, "/c/da_drmundo19.webp"), c["drmundo"]);
        Assert.Equal(new Champion("K'Sante", 3, "/c/da_ksante19.webp"), c["ksante"]);
    }
}
