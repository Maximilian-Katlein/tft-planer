using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class ItemTests
{
    private const string Bow = "da_component_recurvebow", Rod = "da_component_needlesslylargerod", Cloak = "da_component_negatroncloak", Glove = "da_component_sparringgloves", Vest = "da_component_chainvest";
    private const string Rage = "da_guinsoosrageblade", Kraken = "da_krakensfury", Whisper = "da_lastwhisper", Gargoyle = "da_gargoylestoneplate", RedBuff = "da_redbuff";
    private const int Phase = 3;

    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-items-" + Guid.NewGuid().ToString("N")));
    private static readonly Comp Vayne = MitVayneAb41(Store.Plan.Comps[2]);

    internal static Comp MitVayneAb41(Comp c)
    {
        var phasen = c.Phasen.ToList();
        phasen[3] = phasen[3] with { Halter = [new Kit(phasen[4].Halter![0].Unit, phasen[4].Halter![0].Items), phasen[3].Halter![1]] };
        return c with { Phasen = phasen };
    }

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
        Assert.Contains("da_sunfirecape>olaf", Schritte(Rat(Lage([T("olaf", "da_component_giantsbelt", Gargoyle)], "da_component_chainvest"), 4)));
        Assert.Equal(["da_giantslayer>vayne"], Schritte(Rat(Lage([T("vayne", Rage)], "da_giantslayer"))));
    }

    [Fact]
    public void OneAntihealOneCutAndGargoyleInFront()
    {
        const string belt = "da_component_giantsbelt", sonne = "da_sunfirecape";
        ItemRat Rat4(ItemLage l) => ItemPlaner.Rat(Vayne, 4, l, Store);
        var lage = Lage([T("vayne", RedBuff), T("zac", Gargoyle)], belt, Vest);
        var rat = Rat4(lage);
        Assert.DoesNotContain(rat.Schritte, s => s.Item.Bild == sonne);
        Assert.Contains(rat.Status.SelectMany(s => s), s => s.Zustand == ItemZustand.Ersetzt);
        Assert.Contains(Rat4(Lage([T("zac", Gargoyle)], belt, Vest)).Schritte, s => s.Item.Bild == sonne);
        Assert.Contains(Rat4(Lage([T("katarina", RedBuff), T("zac", Gargoyle)], belt, Vest)).Schritte, s => s.Item.Bild == sonne);

        Assert.Equal(sonne, ItemSperre.Verstoss("Baue Sunfire Cape auf Zac.", Vayne, Store, lage)?.Item);
        Assert.Null(ItemSperre.Verstoss("Baue Sunfire Cape auf Zac.", Vayne, Store, ItemLage.Leer));
        Assert.Null(ItemSperre.Verstoss("Kein Sunfire Cape, Red Buff reicht.", Vayne, Store, lage));
        Assert.Null(ItemSperre.Verstoss("Sunfire Cape auf Zac lassen.", Vayne, Store, Lage([T("zac", sonne)])));
        foreach (var c in Store.Plan.Comps)
            foreach (var kits in c.Phasen.Select(p => p.Halter ?? c.Items))
                Assert.True(kits.SelectMany(k => k.Items).Count(i => Antiheal.Ist(i.Bild, Store.Items)) <= 1, c.Name);

        HexPlatz H(string bild, int row, int col) => new(bild, bild, 1, row, col, "tank");
        List<HexPlatz> hinten = [H("zac", 1, 0), H("olaf", 0, 3), H("taric", 0, 2), H("yorick", 0, 4)];
        var vorn = Stellung.Richte(hinten, lage, Store.Items);
        Assert.Equal((0, 3, 1, 0), (vorn[0].Row, vorn[0].Col, vorn[1].Row, vorn[1].Col));
        Assert.Equal(hinten, Stellung.Richte(hinten, null, Store.Items));
        Assert.Equal(vorn, Stellung.Richte(vorn, lage, Store.Items));

        var texte = string.Join("\n", ItemPlaner.Zeilen(lage, rat, Store, Vayne));
        Assert.Contains("Antiheal ist im Team: Red Buff auf Vayne", texte);
        Assert.Contains("Gargoyle Stoneplate trägt: Zac", texte);
        Assert.Contains("Resistenz-Senkung fehlt noch. Zu dieser Comp passt: Last Whisper (Recurve Bow + Sparring Gloves) oder Evenshroud (Giant's Belt + Negatron Cloak). Falsche Schadensart, nicht dafür bauen: Void Staff und Ionic Spark.", texte);
        Assert.Contains("Resistenz-Senkung ist im Team: Evenshroud auf Taric.", ItemPlaner.Zeilen(Lage([T("taric", "da_evenshroud")]), rat, Store, Vayne));
        Assert.Equal("Resistenz-Senkung liegt fertig auf der Item-Bank: Last Whisper. Jetzt anlegen.", Senkung.Zeile(Lage([], Whisper), Vayne, Store));
        Assert.Equal([2, 4, 2, 2, 2, 2], Store.Plan.Comps.Select(c => Senkung.Passend(c).Count));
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
        Assert.Contains("Vayne = Guinsoo's Rageblade, Kraken's Fury, Last Whisper", string.Join("\n", ItemPlaner.Zeilen(lage, rat, Store, Vayne)));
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
        using var spiel = new Pixelbild(1920, 1080, new Farbpunkt(92, 70, 140));
        void Kasten(int x, int y, int b, int h, Farbpunkt c)
        {
            for (int yy = y; yy < y + h; yy++) for (int xx = x; xx < x + b; xx++) spiel[xx, yy] = c;
        }
        void Icon(string bild, int x, int y, int seite)
        {
            using var voll = Pixelbild.LadeWebp(Store.ImagePath(bild))!;
            using var i = voll.Skaliert(seite, seite);
            spiel.Zeichne(i, x, y);
        }
        void Unit(int x, int y, params string[] items)
        {
            Kasten(x, y, 76, 8, new Farbpunkt(40, 200, 50));
            for (int n = 0; n < items.Length; n++) Icon(items[n], x - 9 + n * 26, y + 11, 25);
        }
        Kasten(5, 250, 56, 560, new Farbpunkt(20, 22, 30));
        Icon(Bow, 12, 263, 41);
        Icon(Cloak, 12, 317, 41);
        Unit(700, 420, Rage, Whisper);
        Unit(900, 340, Gargoyle);
        Kasten(900, 340, 10, 1, new Farbpunkt(92, 70, 140));
        Unit(500, 560);
        using var bild = new Pixelbild(breite, hoehe, new Farbpunkt(0, 0, 0));
        int b = Math.Min(breite, hoehe * 16 / 9);
        using (var skaliert = spiel.Skaliert(b, hoehe)) bild.Zeichne(skaliert, (breite - b) / 2, 0);

        var s = Store.ItemLeser.Lesen(bild, SpielFeld.Inhalt(breite, hoehe))!;
        Assert.True(s is { ImSpiel: true, Kampf: false, Balken: 3 }, $"{s.ImSpiel} {s.Kampf} {s.Balken}");
        Assert.Equal([Bow, Cloak], s.Lager);
        Assert.Equal([$"{Gargoyle}", $"{Rage}+{Whisper}"], s.Traeger.Select(t => string.Join("+", t.Items)));
        using var bogen = ItemLeser.Bogen(bild, SpielFeld.Inhalt(breite, hoehe), Lage([T(null, Rage)]).Traeger);
        Assert.NotNull(bogen);
    }

    [Theory]
    [InlineData(1920, 1080)]
    [InlineData(2560, 1440)]
    public void ReaderCountsStarsAndIgnoresTacticians(int breite, int hoehe)
    {
        using var spiel = new Pixelbild(1920, 1080, new Farbpunkt(92, 70, 140));
        void Kasten(int x, int y, int b, int h, Farbpunkt c)
        {
            for (int yy = y; yy < y + h; yy++) for (int xx = x; xx < x + b; xx++) spiel[xx, yy] = c;
        }
        void Unit(int x, int y, int sterne)
        {
            Kasten(x - 2, y - 4, 72, 16, new Farbpunkt(10, 12, 14));
            Kasten(x, y, 66, 5, new Farbpunkt(40, 220, 50));
            if (sterne == 1) Kasten(x - 14, y - 1, 10, 9, new Farbpunkt(120, 80, 60));
            if (sterne == 2) Kasten(x - 19, y - 3, 13, 9, new Farbpunkt(150, 200, 210));
            if (sterne == 3)
            {
                Kasten(x - 20, y - 4, 13, 12, new Farbpunkt(200, 180, 60));
                Kasten(x - 4, y - 5, 16, 3, new Farbpunkt(200, 180, 60));
            }
        }
        Kasten(5, 250, 56, 560, new Farbpunkt(20, 22, 30));
        Unit(700, 320, 3);
        Unit(900, 340, 2);
        Unit(500, 400, 1);
        Unit(1100, 720, 2);
        Kasten(1000, 498, 76, 2, new Farbpunkt(10, 12, 14));
        Kasten(1000, 500, 70, 12, new Farbpunkt(40, 200, 50));
        using var bild = spiel.Skaliert(breite, hoehe);
        Assert.Equal([3, 2, 1], Store.ItemLeser.Lesen(bild, SpielFeld.Inhalt(breite, hoehe))!.Sterne);
    }
}
