using System.IO;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class ItemTests
{
    private const string Bow = "da_component_recurvebow", Rod = "da_component_needlesslylargerod", Cloak = "da_component_negatroncloak", Glove = "da_component_sparringgloves", Vest = "da_component_chainvest";
    private const string Rage = "da_guinsoosrageblade", Kraken = "da_krakensfury", Whisper = "da_lastwhisper", Gargoyle = "da_gargoylestoneplate", RedBuff = "da_redbuff";
    private const int Phase = 3;

    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-items-" + Guid.NewGuid().ToString("N")));
    private static readonly Comp Vayne = Store.Plan.Comps[2];

    private static Traeger T(string? unit, params string[] items) => new(unit, true, items, 0, 600, 500);
    private static ItemRat Rat(ItemLage lage, int phase = Phase) => ItemPlaner.Rat(Vayne, phase, lage, Store);
    private static ItemLage Lage(Traeger[] traeger, params string[] lager) => new(traeger, lager);
    private static string[] Schritte(ItemRat r) => r.Schritte.Select(s => $"{s.Item.Bild}>{s.Unit.Bild}").ToArray();
    private static ItemZustand[] Zustaende(ItemRat r, int kit = 0) => r.Status[kit].Select(s => s.Zustand).ToArray();

    [Fact]
    public void BookCoversThePlan()
    {
        var rezepte = Store.Items.Alle.Where(e => e.Aus is not null).ToList();
        Assert.Equal(39, rezepte.Count);
        Assert.All(rezepte, e => Assert.All(e.Aus!, a => Assert.True(Store.Items.IstKomponente(a))));
        Assert.All(Store.Items.Alle, e => Assert.True(File.Exists(Store.ImagePath(e.Bild)), e.Bild));
        Assert.All(Store.Plan.Comps.SelectMany(c => c.Items.Concat(c.Phasen.SelectMany(p => p.Halter ?? []))).SelectMany(k => k.Items), i => Assert.NotNull(Store.Items.Rezept(i.Bild)));
    }

    [Fact]
    public void WornItemsAreNotRequestedAgain()
    {
        var r = Rat(Lage([T("vayne", Rage, Whisper)], Bow, Cloak, Rod));
        Assert.Equal([ItemZustand.Da, ItemZustand.Bauen, ItemZustand.Da], Zustaende(r));
        Assert.Equal([$"{Kraken}>vayne"], Schritte(r));

        var fertig = Rat(Lage([T("vayne", Rage, Kraken, Whisper), T("taric", Gargoyle)]));
        Assert.True(fertig.Fertig);
        Assert.Empty(fertig.Schritte);
        Assert.Null(fertig.Naechstes);

        var varus = Rat(Lage([T("varus", Rage, Kraken)], Bow, Glove));
        Assert.Equal([ItemZustand.Anderswo, ItemZustand.Anderswo, ItemZustand.Bauen], Zustaende(varus));
        Assert.Equal("Varus", varus.Status[0][0].Unit);
        Assert.Equal(ItemZustand.Da, Zustaende(Rat(Lage([T("vayne", "da_guinsoosragebladeradiant")])))[0]);

        var qiyana = ItemPlaner.Rat(Store.Plan.Comps[1], 2, Lage([T("qiyana", "da_handofjustice")]), Store);
        Assert.Single(qiyana.Status[0], s => s.Zustand == ItemZustand.Da);
    }

    [Fact]
    public void SlotsAndComponentsAreRespected()
    {
        var voll = Rat(Lage([T("vayne", RedBuff, Rage, "da_infinityedge")], Bow, Cloak, Bow, Glove));
        Assert.Equal([ItemZustand.Da, ItemZustand.Ersetzt, ItemZustand.Ersetzt], Zustaende(voll));
        Assert.DoesNotContain(voll.Schritte, s => s.Unit.Bild == "vayne");

        var zwei = Rat(Lage([T("vayne", RedBuff)], Bow, Rod, Bow, Cloak, Bow, Glove));
        Assert.Equal(2, zwei.Schritte.Count(s => s.Unit.Bild == "vayne"));
        Assert.Equal([$"{Rage}>vayne"], Schritte(Rat(Lage([T("vayne", Bow)], Rod))));
        Assert.Equal([$"{Kraken}>vayne"], Schritte(Rat(Lage([], Bow, Cloak, Vest))));
        Assert.Equal([Gargoyle], Rat(Lage([], Gargoyle)).Schritte.Select(s => s.Item.Bild));

        var fehlt = Rat(Lage([], Bow));
        Assert.Empty(fehlt.Schritte);
        Assert.Equal([Rod], fehlt.Naechstes!.Status.Teile!);
        Assert.Contains("da_spiritvisage>olaf", Schritte(Rat(Lage([T("olaf", "da_component_giantsbelt", Gargoyle)], "da_component_tearofthegoddess"), 4)));
        Assert.Equal(["da_giantslayer>vayne"], Schritte(Rat(Lage([T("vayne", Rage)], "da_giantslayer"))));
    }

    [Fact]
    public void MemorySurvivesFightsAndKeepsNames()
    {
        var g = new ItemGedaechtnis(Store.Items);
        ItemTraeger R(double x, params string[] items) => new(x, 500, items);
        void Neu(ItemStand s) => g.Neu(s, Vayne, Phase);
        Assert.Null(g.Bekannt);
        Neu(new([R(600, Rage, Whisper), R(800, Gargoyle)], [Bow], Balken: 8));
        Assert.Equal(["vayne", "taric"], g.Lage.Traeger.Select(t => t.Unit!));
        Assert.Equal(2, g.Fraglich.Count);
        Neu(new([], [], true, 5));
        Assert.Empty(g.Fraglich);
        Neu(new([], [Bow, Cloak]));
        Neu(new([], [Bow, Cloak]));
        Neu(new([], [], Balken: 90, ImSpiel: false));
        Assert.Equal(2, g.Lage.Traeger.Count);
        Assert.Equal([Bow, Cloak], g.Lage.Lager);
        g.Benannt(g.Lage.Traeger, [BankPlatz.Parse("Varus 90"), BankPlatz.Parse("Taric 40")], Store.ChampionKey);
        Assert.Equal([true, false], g.Lage.Traeger.Select(t => t.Sicher));
        Neu(new([R(900, Rage, Whisper, Kraken), R(500, Gargoyle)], [], Balken: 8));
        Assert.Equal("varus", g.Lage.Traeger[0].Unit);
        var weniger = new ItemStand([R(500, Gargoyle)], [Rage, Whisper, Kraken], Balken: 7);
        Neu(weniger);
        Assert.Equal(2, g.Lage.Traeger.Count);
        Neu(weniger);
        Assert.Single(g.Lage.Traeger);
    }

    [Fact]
    public void CoachLearnsWhatIsWorn()
    {
        var lage = Lage([T("vayne", Rage, Kraken, Whisper)]);
        var rat = Rat(lage);
        Assert.Contains("Vayne = Guinsoo's Rageblade, Kraken's Fury, Last Whisper", string.Join("\n", ItemPlaner.Zeilen(lage, rat, Store)));
        Assert.True(ItemPlaner.Ueberholt("Build Last Whisper on Vayne now", rat, lage, Store.Items));
        Assert.False(ItemPlaner.Ueberholt("Slam Bramble Vest on Taric", rat, lage, Store.Items));
        Assert.Equal("Vayne", LiveRat.Parse("""{"aktion":"HALTEN","empfehlung":"x","traeger":["Vayne 90",null]}""", Store.Plan.Comps)!.Traeger[0]!.Unit);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    [InlineData(3440, 1440)]
    public void ReaderFindsWornAndStoredItems(int breite, int hoehe)
    {
        using var spiel = new Image<Rgba32>(1920, 1080, new Rgba32(92, 70, 140));
        void Kasten(int x, int y, int b, int h, Rgba32 c)
        {
            for (int yy = y; yy < y + h; yy++) for (int xx = x; xx < x + b; xx++) spiel[xx, yy] = c;
        }
        void Icon(string bild, int x, int y, int seite)
        {
            using var i = Bank.LadeWebp(Store.ImagePath(bild))!;
            i.Mutate(c => c.Resize(seite, seite));
            spiel.Mutate(c => c.DrawImage(i, new Point(x, y), 1f));
        }
        void Unit(int x, int y, params string[] items)
        {
            Kasten(x, y, 76, 8, new Rgba32(40, 200, 50));
            for (int n = 0; n < items.Length; n++) Icon(items[n], x - 9 + n * 26, y + 11, 25);
        }
        Kasten(5, 250, 56, 560, new Rgba32(20, 22, 30));
        Icon(Bow, 12, 263, 41);
        Icon(Cloak, 12, 317, 41);
        Unit(700, 420, Rage, Whisper);
        Unit(900, 340, Gargoyle);
        Kasten(900, 340, 10, 1, new Rgba32(92, 70, 140));
        Unit(500, 560);
        using var bild = new Image<Rgba32>(breite, hoehe, new Rgba32(0, 0, 0));
        int b = Math.Min(breite, hoehe * 16 / 9);
        using (var skaliert = spiel.Clone(c => c.Resize(b, hoehe))) bild.Mutate(c => c.DrawImage(skaliert, new Point((breite - b) / 2, 0), 1f));

        var s = Store.ItemLeser.Lesen(bild, SpielFeld.Inhalt(breite, hoehe))!;
        Assert.True(s is { ImSpiel: true, Kampf: false, Balken: 3 }, $"{s.ImSpiel} {s.Kampf} {s.Balken}");
        Assert.Equal([Bow, Cloak], s.Lager);
        Assert.Equal([$"{Gargoyle}", $"{Rage}+{Whisper}"], s.Traeger.Select(t => string.Join("+", t.Items)));
        using var bogen = ItemLeser.Bogen(bild, SpielFeld.Inhalt(breite, hoehe), Lage([T(null, Rage)]).Traeger);
        Assert.NotNull(bogen);
    }
}
