using System.IO;
using SixLabors.ImageSharp;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class CoreTests
{
    private static DataStore LoadStore()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Resources");
        return new DataStore(dir);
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
    public void LiveRatParsesMarkdownJsonAndTips()
    {
        var store = LoadStore();
        var raw = """
        ```json
        {"aktion":"ROLLEN","runde":"3-2","level":6,"gold":54,"hp":78,"kaufen":["Qiyana","Gragas"],"empfehlung":"Über 50g slow-rollen bis Qiyana 3★.","items":"Hand of Justice bauen","board":"K'Sante Mitte","pivot":{"empfohlen":false,"comp":null,"grund":"Items passen."}}
        ```
        """;
        var rat = LiveRat.Parse(raw, store.Plan.Comps, 3100);
        Assert.NotNull(rat);
        Assert.Equal(LiveAktion.Rollen, rat!.Aktion);
        Assert.Equal(54, rat.Gold);
        Assert.Equal(2, rat.KaufUnits(store).Count);
        Assert.Equal("Hand of Justice bauen", rat.ItemsTipp);
        Assert.Equal("K'Sante Mitte", rat.BoardTipp);
        Assert.False(rat.Pivot.Empfohlen);
    }

    [Fact]
    public void StreamJsonExtractsAndResolvesPivotComp()
    {
        var store = LoadStore();
        var stream = "{\"type\":\"result\",\"result\":\"{\\\"aktion\\\":\\\"PIVOT\\\",\\\"runde\\\":\\\"3-5\\\",\\\"level\\\":6,\\\"gold\\\":32,\\\"hp\\\":48,\\\"kaufen\\\":[\\\"Draven\\\",\\\"Braum\\\"],\\\"empfehlung\\\":\\\"Wechsle auf Draven und Kai'Sa.\\\",\\\"pivot\\\":{\\\"empfohlen\\\":true,\\\"comp\\\":\\\"Draven und Kai'Sa\\\",\\\"grund\\\":\\\"Umkämpft\\\"}}\"}";
        var extracted = ClaudeCoach.ExtractStreamAnswer(stream);
        var rat = LiveRat.Parse(extracted, store.Plan.Comps, 3400);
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
    public void AllCompsHaveValidCodesAndDecodableWebpAssets()
    {
        var store = LoadStore();
        Assert.True(store.Plan.Comps.Count >= 5);
        foreach (var c in store.Plan.Comps)
        {
            Assert.Equal(40, c.Code.Length);
            Assert.EndsWith("TFTSet19", c.Code);
            foreach (var u in c.Phasen.SelectMany(p => p.Board).Concat(c.Board))
            {
                var path = store.ImagePath(u.Bild);
                Assert.True(File.Exists(path), $"Missing image {path}");
                using var img = Image.Load(path);
                Assert.True(img.Width > 0 && img.Height > 0);
            }
        }
    }
}
