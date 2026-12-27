using System.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;
using WpfSize = System.Windows.Size;

namespace TFTPlaner.Tests;

public sealed class ParityTests
{
    private static readonly WpfSize Eins = new(1, 1);

    private static DataStore LoadStore() =>
        new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));

    [Fact]
    public void ProjectionHitsCornersAndBenchSlots()
    {
        var t = BoardTrapez.Standard();
        foreach (var (u, v, e) in new[] { (0.0, 0.0, t.TopLeft), (1, 0, t.TopRight), (0, 1, t.BottomLeft), (1, 1, t.BottomRight) })
        {
            var p = t.Project(u, v, Eins);
            Assert.Equal(e.X, p.X, 9);
            Assert.Equal(e.Y, p.Y, 9);
        }
        var y = Enumerable.Range(0, 4).Select(r => t.HexCenter(r, 3, Eins).Y).ToArray();
        Assert.True(y[3] - y[2] > y[2] - y[1] && y[2] - y[1] > y[1] - y[0]);
        double[] measured = [425, 542, 658, 778, 892, 1010, 1128, 1244, 1359];
        for (int i = 1; i <= 9; i++)
        {
            Assert.InRange(Bank.Punkt(i).X * 1920 - measured[i - 1], -5, 5);
            Assert.InRange(Bank.Punkt(i).Y * 1080, 772, 782);
        }
    }

    [Fact]
    public void BoardFollowsTheWindowAndKeepsManualCalibration()
    {
        var wide = SpielFeld.Inhalt(3440, 1440);
        Assert.Equal(0.5, wide.X + wide.W / 2, 9);
        Assert.Equal(2560.0 / 3440, wide.W, 6);
        Assert.Equal(1, SpielFeld.Inhalt(1440, 900).W);

        var half = new NormRect(0.1, 0.1, 0.5, 0.5);
        var auto = SpielFeld.Lege(BoardTrapez.Standard(), false, null, half);
        Assert.False(auto.Manuell);
        Assert.Equal(0, auto.Trapez.DistanceTo(BoardTrapez.Standard().PlacedOn(half)), 9);

        var own = BoardTrapez.Standard();
        own.TopLeft = new NormPunkt(0.35, own.TopLeft.Y);
        var kept = SpielFeld.Lege(own, true, null, NormRect.Full);
        Assert.True(kept.Manuell);
        Assert.Equal(0, kept.Trapez.DistanceTo(own), 9);
        var moved = SpielFeld.Lege(kept.Trapez, true, kept.Bezug, new NormRect(0.5, 0.5, 0.5, 0.5));
        Assert.True(moved.Manuell);
        Assert.Equal(0.5 + 0.35 / 2, moved.Trapez.TopLeft.X, 9);
        Assert.False(SpielFeld.Lege(BoardTrapez.Standard(), true, null, NormRect.Full).Manuell);
    }

    [Fact]
    public void RankChangesAveragesAndKeepsHolders()
    {
        var store = LoadStore();
        Assert.Equal(store.Plan.Comps.Count, store.Plan.OrderFor(Rang.Ohne).Distinct().Count());
        foreach (var r in Enum.GetValues<Rang>())
        {
            var order = store.Plan.OrderFor(r).Select(i => double.Parse(store.Plan.Comps[i].AverageFor(r), System.Globalization.CultureInfo.InvariantCulture)).ToList();
            Assert.Equal(order.Order(), order);
            Assert.Equal(r, RangExtensions.Parse(r.Key()));
        }
        Assert.Equal(Rang.Ohne, RangExtensions.Parse("quatsch"));
        var vayne = store.Plan.Comps[2];
        Assert.Contains("varus", vayne.KeepFrom(1));
        Assert.DoesNotContain("varus", vayne.KeepFrom(4));
    }

    [Fact]
    public void SaleAdviceIsChecked()
    {
        var store = LoadStore();
        var stand = new BankStand([true, true, true, false, false, false, false, false, false], Enumerable.Repeat(new double[] { 1, 0 }, 9).ToArray());
        BankPlatz?[] bank = [new("Kennen", 90), new("Olaf", 80), new("Ahri", 50), null, null, null, null, null, null];
        Verkauf[] raw = [new(1, "Kennen", ""), new(2, "Olaf", ""), new(2, "Olaf", ""), new(3, "Teemo", ""), new(4, "Ahri", ""), new(12, "Ahri", ""), new(3, "Unsinn", "")];
        var none = new HashSet<string>();
        Assert.Equal([2], Bank.Pruefe(raw, bank, none, store.Plan.Comps[1].KeepFrom(0), stand, store.ChampionKey).Select(v => v.Platz));
        Verkauf[] unsure = [new(3, "Ahri", "")];
        Assert.Empty(Bank.Pruefe(unsure, bank, none, none, stand, store.ChampionKey));
        Assert.Single(Bank.Pruefe(unsure, bank, new HashSet<string> { "ahri" }, none, stand, store.ChampionKey));

        Assert.Equal(new BankPlatz("Kai'Sa", 72), BankPlatz.Parse("Kai'Sa: 72%"));
        Assert.Equal(0, BankPlatz.Parse("Olaf").Sicher);
        var rat = LiveRat.Parse("""{"aktion":"HALTEN","empfehlung":"x","bank":["Olaf 85",null,3],"verkaufen":[{"platz":"1","unit":"Olaf","grund":"Zins"},7,{"unit":"Olaf"}]}""", store.Plan.Comps, 1, store)!;
        Assert.Equal(new BankPlatz?[] { new("Olaf", 85), null, null }, rat.Bank);
        Assert.Equal([new Verkauf(1, "Olaf", "Zins")], rat.Verkaufen);
    }

    [Fact]
    public void PurchasesAreTrackedFromTheShop()
    {
        var e = new Einkauf();
        e.Neu(["ahri", "garen", "locke", "varus", "viego"]);
        e.Neu(["ahri", "garen", "locke", "viego"]);
        e.Neu([]);
        Assert.Equal(["varus"], e.Gekauft);
        e.Neu(["ahri", "garen", "viego"]);
        e.Neu(["ahri", "garen", "locke", "viego"]);
        Assert.Equal(["varus"], e.Gekauft);
        e.Neu(["draven", "gwen", "olaf", "sona", "zac"]);
        Assert.Equal(["varus"], e.Gekauft);

        var hud = new HudStand(null, null, ["Vayne"]).WithShop(["Garen 4", "Kai'Sa", "Vayne", "Synthwave", "• 4"], LoadStore());
        Assert.Equal(["Vayne", "Kai'Sa"], hud.ShopNamen);
        Assert.Equal(["garen", "kaisa", "vayne"], hud.ShopAlle);
    }

    private static Image<Rgba32> Bench(int width, int height, params int[] slots)
    {
        var img = new Image<Rgba32>(width, height, new Rgba32(40, 50, 90));
        double s = height / 1080.0, left = (width - height * 16 / 9.0) / 2;
        foreach (int slot in slots)
        {
            var p = Bank.Punkt(slot);
            int mx = (int)(left + p.X * 1920 * s), my = (int)(p.Y * 1080 * s);
            for (int y = my - (int)(66 * s); y < my - (int)(58 * s); y++) for (int x = mx - (int)(35 * s); x < mx + (int)(35 * s); x++) img[x, y] = new Rgba32(40, 200, 50);
            for (int y = my - (int)(50 * s); y < my + (int)(30 * s); y++) for (int x = mx - (int)(30 * s); x < mx + (int)(30 * s); x++) img[x, y] = new Rgba32((byte)(slot * 25), 90, 60);
        }
        return img;
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(1280, 720)]
    [InlineData(2560, 1440)]
    [InlineData(3440, 1440)]
    public void BenchIsReadAtEveryResolution(int width, int height)
    {
        using var img = Bench(width, height, 1, 4, 9);
        var area = SpielFeld.Inhalt(width, height);
        var shot = Bank.Aufnahme(img, area)!;
        using var strip = shot.Streifen;
        Assert.Equal([1, 4, 9], shot.Stand.Belegt!);
        Assert.Equal(1400, strip.Width);
        using var both = Bank.Angehaengt(strip, img);
        Assert.Equal(1440, both.Width);

        using var sold = Bench(width, height, 1, 9);
        var later = Bank.Lesen(sold, area)!;
        Assert.True(Bank.Unveraendert(1, shot.Stand, later));
        Assert.False(Bank.Unveraendert(4, shot.Stand, later));
        Assert.False(Bank.Unveraendert(99, shot.Stand, later));
    }

    [Theory]
    [InlineData("4TH PLACE", 4)]
    [InlineData("You finished 2nd", 2)]
    [InlineData("1st Place!", 1)]
    [InlineData("7. Platz", 7)]
    [InlineData("Platz 3", 3)]
    [InlineData("VICTORY", null)]
    [InlineData("Top 4", null)]
    [InlineData("Stage 4-1", null)]
    [InlineData("Platz 12", null)]
    [InlineData("14th place", null)]
    public void PlacementIsRead(string text, int? expected) => Assert.Equal(expected, PlatzLeser.Platz([new HudZeile(text, Hoehe: 0.02)]));

    [Fact]
    public void BarePlacementNeedsLargeType()
    {
        Assert.Equal(5, PlatzLeser.Platz([new HudZeile("5th", Hoehe: 0.06)]));
        Assert.Null(PlatzLeser.Platz([new HudZeile("5th", Hoehe: 0.02)]));
    }

    [Fact]
    public void MatchHistoryFollowsRealGames()
    {
        var dir = Directory.CreateTempSubdirectory("tft-partien-").FullName;
        try
        {
            var c = LoadStore().Plan.Comps;
            var t0 = new DateTime(2026, 12, 1, 18, 0, 0);
            var sp = new PartienSpeicher(dir);
            byte[] bild = [1, 2, 3];
            void Runde(int s, int r, int comp, double min) => sp.NeueRunde(new Runde(s, r), c[comp], "19.2", 6, 50, t0.AddMinutes(min));

            Runde(1, 2, 0, 0);
            Assert.Empty(sp.Partien);
            Assert.False(sp.BildFaellig(c[0]));
            Runde(2, 1, 1, 3);
            Assert.Equal([c[1].Name], Assert.Single(sp.Partien).Comps.Select(k => k.Name));
            Assert.True(sp.BildFaellig(c[1]));
            sp.MerkeBild(bild, c[1]);
            Assert.False(sp.BildFaellig(c[1]));
            Runde(3, 2, 2, 10);
            sp.MerkeBild(bild, c[2]);
            Assert.Equal(["2-1", "3-2"], sp.Partien[0].Aufnahmen.Select(a => a.Runde));
            Runde(3, 4, 2, 12);
            Assert.False(sp.BildFaellig(c[2]));
            Runde(3, 1, 2, 12);
            Assert.Equal("3-4", sp.Partien[0].Stand().Text);
            sp.Beenden();
            Runde(3, 5, 2, 14);
            Assert.True(sp.Laeuft);
            Assert.Single(sp.Partien);
            sp.Gelesen(3, () => bild);
            sp.Gelesen(null, () => bild);
            sp.Gelesen(3, () => bild);
            Assert.Null(sp.Partien[0].Platz);
            sp.Gelesen(3, () => bild, t0.AddMinutes(30));
            Assert.Equal(3, sp.Partien[0].Platz);
            Assert.NotNull(sp.Partien[0].Endbild);
            Assert.False(sp.Laeuft);
            Runde(5, 1, 2, 32);
            Assert.False(sp.Laeuft);
            Runde(1, 1, 3, 40);
            Runde(2, 2, 3, 44);
            Runde(4, 5, 3, 60);
            Runde(2, 1, 0, 80);
            Assert.Equal(3, sp.Partien.Count);
            Assert.Equal("4-5", sp.Partien[1].Stand().Text);
            sp.Beenden();
            sp.SetzePlatz(1, sp.Partien[0].Id);
            Assert.Equal(new PartienBilanz(3, 2, 1, 2, 2), PartienBilanz.Von(sp.Partien));

            var again = new PartienSpeicher(dir);
            Assert.Equal(sp.Partien.Select(p => (p.Id, p.Platz, p.Beginn)), again.Partien.Select(p => (p.Id, p.Platz, p.Beginn)));
            var first = again.Partien[2];
            again.Loesche(first.Id);
            Assert.False(File.Exists(again.BildPfad(first.Endbild!)));
            Assert.Equal(2, again.Partien.Count);

            foreach (var broken in new[] { "kaputt", "[null]", """[{"Id":"x"}]""" })
            {
                File.WriteAllText(Path.Combine(dir, "partien.json"), broken);
                Assert.Empty(new PartienSpeicher(dir).Partien);
                Assert.False(File.Exists(Path.Combine(dir, "partien.json")));
            }
            Assert.Equal(3, Directory.GetFiles(dir, "partien-defekt-*").Length);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void MetaAnswerKeepsItemPlanAndHolders()
    {
        const string json = """{"comps":[{"slug":"eins","reihenfolge":["Guinsoo's Rageblade","Unsinn"],"phasen":[{"ab":"2-1","board":["Olaf"],"halter":[{"unit":"Olaf","items":["guinsoos rageblade"]},{"unit":"Niemand","items":["Guinsoo's Rageblade"]}],"itemText":{"de":"Bogen nehmen","en":"Take a bow"}}]}]}""";
        var comp = Assert.Single(MetaResearchAgent.BuildForTest(json, "eins"));
        Assert.Equal("Guinsoo's Rageblade", Assert.Single(comp.ItemPlan!.Reihenfolge).Name);
        Assert.Equal("Olaf", Assert.Single(comp.Phasen[0].Halter!).Unit.Name);
        Assert.Equal("Take a bow", comp.Phasen[0].ItemText!.Text(AppLanguage.En));
    }
}

[Collection("settings")]
public sealed class SettingsMigrationTests
{
    [Fact]
    public void OldBoardDefaultBecomesAutomatic()
    {
        var old = AppSettings.SettingsPath;
        var dir = Directory.CreateTempSubdirectory("tft-settings-").FullName;
        try
        {
            AppSettings.SettingsPath = Path.Combine(dir, "settings.json");
            File.WriteAllText(AppSettings.SettingsPath, """{"BoardTrapez":{"TopLeft":{"X":0.258,"Y":0.475},"TopRight":{"X":0.722,"Y":0.475},"BottomLeft":{"X":0.205,"Y":0.748},"BottomRight":{"X":0.775,"Y":0.748}},"RegionX":10}""");
            var s = AppSettings.Load();
            Assert.False(s.BoardManuell);
            Assert.True(s.RegionManuell);
            Assert.Equal(0, s.BoardTrapez.DistanceTo(BoardTrapez.Standard()), 9);
        }
        finally
        {
            AppSettings.SettingsPath = old;
            Directory.Delete(dir, recursive: true);
        }
    }
}

public class HudFeldTests
{
    [Theory]
    [InlineData("Round Lvl. 6 Lvl. 6", 6)]
    [InlineData("Round LVI. 10", 10)]
    [InlineData("Round 54 54", null)]
    [InlineData("", null)]
    public void Level(string text, int? soll) => Assert.Equal(soll, HudFeld.Level(text));

    [Theory]
    [InlineData("Round 54 54", 54)]
    [InlineData("Round O o", 0)]
    [InlineData("Round 8", 8)]
    [InlineData("Round", null)]
    public void Gold(string text, int? soll) => Assert.Equal(soll, HudFeld.Gold(text));
}
