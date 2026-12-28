using System.IO;
using Xunit;
using WpfSize = System.Windows.Size;

namespace TFTPlaner.Tests;

public sealed class CoreTests
{
    private static DataStore LoadStore()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Resources");
        return new DataStore(dir, Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    }

    [Theory]
    [InlineData("3-2", "3-2")]
    [InlineData("Stage 4-1", "4-1")]
    [InlineData("2 - 5", "2-5")]
    [InlineData("13-2", null)]
    [InlineData("3-25", null)]
    [InlineData("0:25", null)]
    [InlineData("4-8", null)]
    public void RoundParsingMatchesExpected(string input, string? expected)
    {
        Assert.Equal(expected, Runde.Parse(input)?.Text);
    }

    [Fact]
    public void TwoReadConfirmationPreventsJitter()
    {
        var b = new Bestaetigung();
        var r = new Runde(3, 2);
        Assert.Null(b.Next(r));
        Assert.Null(b.Next(new Runde(8, 2)));
        Assert.Null(b.Next(r));
        Assert.Equal(r, b.Next(r));
    }

    [Fact]
    public void NextRoundIsReadAgainRightAway()
    {
        var b = new Bestaetigung();
        b.Next(new Runde(3, 3));
        Assert.Equal(300, b.Pause(new Runde(3, 2), false).TotalMilliseconds);
        Assert.Equal(600, b.Pause(new Runde(3, 2), true).TotalMilliseconds);
        Assert.Equal(1500, b.Pause(new Runde(4, 6), false).TotalMilliseconds);
        Assert.Equal(1500, b.Pause(null, false).TotalMilliseconds);
        Assert.True(new Runde(1, 4).Folgt(new Runde(2, 1)) && new Runde(2, 7).Folgt(new Runde(3, 1)));
        Assert.False(new Runde(3, 2).Folgt(new Runde(3, 2)) || new Runde(3, 2).Folgt(new Runde(8, 2)));
    }

    [Fact]
    public void CardShowsActionStepAndBuysBeforeTheReason()
    {
        const string frueh = """{"aktion":"KAUFEN","schritt":"Buy Qiyana","kaufen":["Qiyana"],"empfehlung":"Then le""";
        var erste = LiveRat.ParsePartial(frueh, null);
        Assert.Equal((LiveAktion.Kaufen, "Buy Qiyana", "Qiyana", ""), (erste!.Aktion, erste.Schritt, erste.Kaufen.Single(), erste.Empfehlung));
        Assert.Null(LiveRat.ParsePartial(frueh[..60], null));
        Assert.Null(LiveRat.ParsePartial(frueh.Replace("KAUFEN", "PIVOT"), null));
    }

    [Fact]
    public void PhaseIndexingMatchesPlan()
    {
        var store = LoadStore();
        var q = store.Plan.Comps[1];
        (int s, int n, int expected)[] cases =
        [
            (1, 2, 0), (2, 4, 0), (2, 5, 1), (3, 1, 1),
            (3, 2, 2), (4, 1, 2), (4, 2, 3), (5, 1, 4), (7, 3, 4)
        ];
        foreach (var (s, n, exp) in cases)
            Assert.Equal(exp, q.IndexForRound(new Runde(s, n)));
    }

    [Fact]
    public void PerspectiveBoardTrapezoidMatchesGeometry()
    {
        var tr = BoardTrapez.Standard();
        var sz = new WpfSize(1920, 1080);
        var fL = tr.HexCenter(0, 0, sz);
        var fR = tr.HexCenter(0, 6, sz);
        var bL = tr.HexCenter(3, 0, sz);
        var bR = tr.HexCenter(3, 6, sz);
        var r1c0 = tr.HexCenter(1, 0, sz);

        Assert.True((bR.X - bL.X) > (fR.X - fL.X));
        Assert.True(bL.Y > fL.Y);
        Assert.True(r1c0.X > fL.X);
        Assert.Equal(6, tr.HexPolygon(2, 3, sz).Length);
    }

    [Fact]
    public void LiveRatParsesMarkdownJsonTipsAndHexLayout()
    {
        var store = LoadStore();
        var raw = """
        ```json
        {"aktion":"ROLLEN","runde":"3-2","level":6,"gold":54,"hp":78,"kaufen":["Qiyana","Gragas"],"empfehlung":"Über 50g slow-rollen bis Qiyana 3★.","items":"Hand of Justice bauen","board":"K'Sante Mitte","aufstellung":[{"unit":"Qiyana","row":1,"col":0,"rolle":"carry","warnung":true},{"unit":"Gragas","row":0,"col":2,"rolle":"tank","warnung":false}],"pivot":{"empfohlen":false,"comp":null,"grund":"Items passen."}}
        ```
        """;
        var rat = LiveRat.Parse(raw, store.Plan.Comps, 3100, store);
        Assert.NotNull(rat);
        Assert.Equal(LiveAktion.Rollen, rat!.Aktion);
        Assert.Equal(54, rat.Gold);
        Assert.Equal(2, rat.KaufUnits(store).Count);
        Assert.Equal("Hand of Justice bauen", rat.ItemsTipp);
        Assert.Equal("K'Sante Mitte", rat.BoardTipp);
        Assert.Equal(2, rat.Aufstellung.Count);
        Assert.True(rat.Aufstellung[0].Warnung);
        Assert.False(rat.Pivot.Empfohlen);
    }

    [Fact]
    public void StreamJsonExtractsAndResolvesPivotComp()
    {
        var store = LoadStore();
        var stream = "{\"type\":\"result\",\"result\":\"{\\\"aktion\\\":\\\"PIVOT\\\",\\\"runde\\\":\\\"3-5\\\",\\\"level\\\":6,\\\"gold\\\":32,\\\"hp\\\":48,\\\"kaufen\\\":[\\\"Draven\\\",\\\"Braum\\\"],\\\"empfehlung\\\":\\\"Wechsle auf Draven und Kai'Sa.\\\",\\\"pivot\\\":{\\\"empfohlen\\\":true,\\\"comp\\\":\\\"Draven und Kai'Sa\\\",\\\"grund\\\":\\\"Umkämpft\\\"}}\"}";
        var extracted = ClaudeCoach.ExtractStreamAnswer(stream);
        var rat = LiveRat.Parse(extracted, store.Plan.Comps, 3400, store);
        Assert.NotNull(rat);
        Assert.Equal(LiveAktion.Pivot, rat!.Aktion);
        Assert.True(rat.Pivot.Empfohlen);
        Assert.Equal(0, rat.PivotCompIndex);
    }

    [Fact]
    public void ShopAndHudMatchingDetectsCompHits()
    {
        var store = LoadStore();
        var q = store.Plan.Comps[1];
        var hud = ShopAbgleich.RecognizeHud(["Lvl. 6", "54", "Qiyana", "2", "Olaf", "1", "Ekko 3", "Ziggs", "1", "Gragas", "2"], store);
        var hits = ShopAbgleich.Matches(hud, q, 2, store);
        Assert.Equal(6, hud.Level);
        Assert.Equal(54, hud.Gold);
        Assert.Equal(["Qiyana", "Ekko", "Gragas"], hits.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void LanguageHelpersTranslateActions()
    {
        Assert.Equal("Roll", Lang.TranslateAction("Rollen", AppLanguage.En));
        Assert.Equal("Buy", LiveAktion.Kaufen.Title(AppLanguage.En));
        Assert.Equal("Kaufen", LiveAktion.Kaufen.Title(AppLanguage.De));
    }

    [Fact]
    public void AllCompsHaveValidCodesHexLayoutsAndWebpAssets()
    {
        var store = LoadStore();
        Assert.True(store.Plan.Comps.Count >= 5);
        foreach (var c in store.Plan.Comps)
        {
            Assert.Equal(40, c.Code.Length);
            Assert.EndsWith("TFTSet19", c.Code);
            Assert.NotNull(c.Aufstellung);
            Assert.True(c.Aufstellung!.Count >= 6);
            foreach (var u in c.Phasen.SelectMany(p => p.Board).Concat(c.Board))
            {
                var path = store.ImagePath(u.Bild);
                Assert.True(File.Exists(path), $"Missing image {path}");
                using var img = Pixelbild.LadeWebp(path);
                Assert.True(img is { Width: > 0, Height: > 0 }, path);
            }
        }
    }

    [Fact]
    public void ItemPlanIsCompleteAndReachesTheCoach()
    {
        var store = LoadStore();
        foreach (var c in store.Plan.Comps)
        {
            Assert.Equal(5, c.ItemPlan!.Reihenfolge.Count);
            for (int i = 0; i < c.Phasen.Count; i++)
            {
                Assert.NotEmpty(c.Phasen[i].Halter!);
                Assert.Equal(c.ItemPlan.Alternativen.Count > 0 ? 4 : 3, c.ItemLines(i).Count());
            }
        }
    }

    [Fact]
    public void KnowledgeFollowsRankAndSet()
    {
        var alle = LoadStore().Wissen;
        Assert.Contains(alle.ForRank(Rang.Meister).Regeln, r => r.Id == "rang-nutzen");
        var wissen = alle.ForRank(Rang.Ohne);
        Assert.Contains(wissen.Regeln, r => r.Id == "rang-ohne");
        Assert.DoesNotContain(wissen.Regeln, r => r.Id is "rang-reroll" or "rang-nutzen");
        Assert.Same(wissen, wissen.ForPlan("19.3"));
        var next = wissen.ForPlan("20.1");
        Assert.InRange(next.Regeln.Count, 40, wissen.Regeln.Count - 1);
        Assert.All(next.Regeln, r => Assert.True(r.Zeitlos));
    }

    [Fact]
    public void MetaCheckGetsTimelessKnowledgeAndOpus()
    {
        var wissen = LoadStore().Wissen;
        var prompt = MetaResearchAgent.BuildMetaPrompt("20.1", wissen, Rang.Ohne, ["Guinsoo's Rageblade"]);
        Assert.Contains("Guinsoo's Rageblade", prompt);
        Assert.All(wissen.OnlyTimeless().ForRank(Rang.Ohne).Regeln, r => Assert.Contains(r.De, prompt));
        Assert.Contains("\"phasen\"", prompt);
        Assert.Equal("claude-opus-5-6", CoachModell.Opus.ApiName());
        Assert.Contains("medium", CliHelper.ClaudeArgs(CoachModell.Opus, "x", false));
    }
}
