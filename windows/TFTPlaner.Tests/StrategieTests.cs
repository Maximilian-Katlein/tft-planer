using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class StrategieTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    private static StrategieBasis Basis => Store.Strategie;
    private static IReadOnlyList<Comp> Comps => Store.Plan.Comps;
    private static readonly Runde R21 = new(2, 1), R32 = new(3, 2);
    private static int Nr(string name) => Store.Plan.Comps.FindIndex(c => c.Name.Contains(name));
    private static int Qiyana => Nr("Qiyana");
    private static int Vayne => Nr("Vayne");
    private static AugmentInfo Augment(string key) => Basis.Augments.First(a => a.Key == "DA_" + key);
    private static AugmentInfo Invest => Augment("InvestmentStrategyI");
    private static AugmentInfo Dummify => Augment("Dummify");
    private static List<AugmentKarte> Drei => [new(Dummify, 0.27), new(Invest, 0.5), new(Augment("StatsOnStats"), 0.73)];

    private static List<AugmentKarte> Karten(params string[] namen) =>
        AugmentLeser.Lies(namen.SelectMany((n, i) => new[] { new HudZeile(n, 0.2 + i * 0.3, 0.45), new HudZeile("Gain 6 gold now.", 0.2 + i * 0.3, 0.62) }).ToList(), Basis);

    private static LiveRat Rat(string json) => LiveRat.Parse(json, Comps, null, Store)!;

    [Fact]
    public void TheDataIsCompleteAndMatchesThePlan()
    {
        Assert.True(Basis.Augments.Count > 340 && Basis.Openers.Count > 25 && Basis.Items.Count > 90);
        Assert.Equal(Store.Plan.Patch, Basis.Patch);
        Assert.All(Basis.Augments, a =>
        {
            Assert.All(a.Comps, c => Assert.Contains(c, Basis.Comps.Keys));
            Assert.InRange(a.Text.De.Length, 1, 90);
            Assert.NotEmpty(a.Text.En);
        });
        Assert.All(Basis.Openers.SelectMany(o => o.Units).Distinct(), u =>
        {
            Assert.NotNull(Store.UnitOderStart(u));
            Assert.True(File.Exists(Store.ImagePath(u)), u);
        });
        Assert.All(Comps, c => Assert.Contains(c.Quelle!, Basis.Comps.Keys));
    }

    [Fact]
    public void AugmentCardsAreReadDespiteSmallErrors()
    {
        var k = Karten("Investment Strategy II", "Dummify", "Pandora's Items");
        Assert.Equal(3, k.Count);
        Assert.StartsWith("Investment Strategy", k[0].Info.Name);
        Assert.Equal("DA_Dummify", k[1].Info.Key);
        Assert.StartsWith("Investment Strategy", Karten("lnvestment Strategv", "Dummify", "Pandoras Items")[0].Info.Name);
        Assert.Empty(Karten("Investment Strategy", "Shop", "Refresh"));
        Assert.Equal(2, AugmentLeser.Teile("Cloning Il").Zahl);
        Assert.Equal(AugmentLeser.Teile("Cloning"), AugmentLeser.Teile("Cloning I"));
    }

    [Fact]
    public void OneTextLineAcrossAllCardsIsSplitAtTheGaps()
    {
        Wort W(string t, double x, double b) => new(t, x, 300, b, 24);
        var zeilen = AugmentLeser.Bloecke([W("Dummify", 250, 110), W("Investment", 650, 140), W("Strategy", 798, 105), W("Stats", 1130, 65), W("On", 1203, 30), W("Stats", 1241, 65)], 1536, 605);
        Assert.Equal(["Dummify", "Investment Strategy", "Stats On Stats"], zeilen.Select(z => z.Text));
        var k = AugmentLeser.Lies(zeilen, Basis);
        Assert.Equal(["Dummify", "Investment Strategy", "Stats On Stats"], k.Select(x => x.Info.Name));
        Assert.InRange(k[1].X, 0.48, 0.52);
    }

    [Fact]
    public void ANameOnTwoLinesIsJoined()
    {
        var k = AugmentLeser.Lies([new("Investment", 0.2, 0.44), new("Strategy", 0.2, 0.49), new("Dummify", 0.5, 0.45)], Basis);
        Assert.Equal(2, k.Count);
        Assert.StartsWith("Investment Strategy", k[0].Info.Name);
    }

    [Fact]
    public void DummifyIsNeverRecommendedAndInvestmentStrategyWantsReroll()
    {
        var leer = StartPlaner.Passung(Comps, [], [], []);
        var urteil = AugmentPlaner.Bewerte(Drei, R32, Comps, leer, Qiyana, false, Basis);
        Assert.Equal(Dummify, urteil[^1].Karte.Info);
        Assert.True(urteil[^1].Punkte < 0);
        var fuerVayne = AugmentPlaner.Bewerte(Drei, R32, Comps, [], Vayne, true, Basis);
        Assert.Equal("Nimm Stats On Stats", AugmentPlaner.Schritt(fuerVayne, AppLanguage.De));
        Assert.Equal("Reroll the augments", AugmentPlaner.Schritt([fuerVayne[^1]], AppLanguage.En));
        Assert.Null(AugmentPlaner.Schritt([], AppLanguage.De));
        double Punkte(int comp) => AugmentPlaner.Bewerte([Drei[1]], R21, Comps, [], comp, true, Basis)[0].Punkte;
        Assert.True(Punkte(Qiyana) > Punkte(Vayne) + 1);
    }

    [Fact]
    public void InvestmentStrategyMovesTheSearchToRerollComps()
    {
        List<GewaehltesAugment> genommen = [new("2-1", Invest, true)];
        var passung = StartPlaner.Passung(Comps, ["olaf", "taric"], [], [], genommen, Basis);
        Assert.All(passung.Take(2), p => Assert.Equal("reroll", Basis.Stil(Comps[p.Comp])));
        var ziel = AugmentPlaner.Folge(genommen, Comps, passung, Vayne, Basis);
        Assert.Equal("reroll", Basis.Stil(Comps[ziel!.Value]));
        Assert.Null(AugmentPlaner.Folge(genommen, Comps, passung, Qiyana, Basis));
        Assert.Null(AugmentPlaner.Folge([genommen[0] with { Sicher = false }], Comps, passung, Vayne, Basis));
        var zeile = string.Join("", AugmentPlaner.Zeilen(genommen, [], Comps[Vayne], Comps, Basis));
        Assert.Contains("Verlangt Reroll", zeile);
        Assert.Contains("Widerspruch", zeile);
    }

    [Fact]
    public void ThePivotCannotContradictATakenAugment()
    {
        List<GewaehltesAugment> genommen = [new("2-1", Invest, true)];
        var rat = Rat($$"""{"aktion":"PIVOT","schritt":"Wechsle","empfehlung":"x","pivot":{"empfohlen":true,"comp":"{{Comps[Vayne].Name}}","grund":"x"} }""");
        Assert.Equal(Vayne, rat.PivotCompIndex);
        LiveRat Nach(List<GewaehltesAugment> g, Runde r) => AugmentPlaner.OhneWiderspruch(rat, g, Comps, Qiyana, r, Basis, AppLanguage.De);
        var sauber = Nach(genommen, R32);
        Assert.Equal((LiveAktion.Halten, false, null), (sauber.Aktion, sauber.Pivot.Empfohlen, sauber.PivotCompIndex));
        Assert.StartsWith("Investment Strategy passt nicht zu", sauber.Empfehlung);
        Assert.Same(rat, Nach([], R32));
        Assert.Same(rat, Nach([genommen[0] with { Sicher = false }], R32));
        Assert.Same(rat, Nach(genommen, new Runde(5, 1)));
        Assert.Equal(Comps[Qiyana].PivotZu, AugmentPlaner.Ausweg([], Comps, Qiyana, Basis));
        Assert.Equal("reroll", Basis.Stil(Comps[AugmentPlaner.Ausweg(genommen, Comps, Qiyana, Basis)]));
        Assert.Contains(AugmentPlaner.Zeilen(genommen, [], Comps[Qiyana], Comps, Basis), z => z.StartsWith("Kein PIVOT zu") && z.Contains(Comps[Vayne].Name));
    }

    [Fact]
    public void TheClickDecidesWhichAugmentWasTaken()
    {
        var g = new AugmentGedaechtnis();
        Assert.True(g.Neu(R21, Drei, _ => null));
        Assert.False(g.Neu(R21, Drei, _ => null));
        g.Klick(0.51, 0.5);
        Assert.False(g.Neu(R21, [], _ => null));
        Assert.True(g.Neu(R21, [], _ => null));
        Assert.Equal([new GewaehltesAugment("2-1", Invest, true)], g.Genommen);
        Assert.True(g.Weiter());
        Assert.Equal("DA_StatsOnStats", g.Genommen[0].Info.Key);
        Assert.True(g.Neu(R21, Drei, _ => null));
        Assert.Empty(g.Genommen);
        g.Klick(0.51, 0.9);
        g.Neu(R21, [], _ => Invest);
        g.Neu(R21, [], _ => Invest);
        Assert.Equal([new GewaehltesAugment("2-1", Invest, false)], g.Genommen);
    }

    [Fact]
    public void TheOpenerIsFoundAsAWholeBoard()
    {
        StartLage Lage(string[] gekauft, string[] shop) => StartPlaner.Lage(Comps, Store, [], gekauft, shop, new ItemLage([], []), null);
        var l = Lage(["qiyana", "kennen"], ["ekko", "seraphine"]);
        Assert.Equal(["ekko", "evelynn", "kennen", "qiyana"], l.Eroeffnung!.Board.Units.Order());
        Assert.Equal([Qiyana], l.Eroeffnung.Comps);
        Assert.Contains(l.Kaeufe, u => u.Bild == "ekko");
        Assert.Contains(StartPlaner.Zeilen(l, Comps, Store), z => z.StartsWith("ERÖFFNUNG") && z.Contains("Es fehlt: Ekko, Evelynn"));
        Assert.Null(Lage([], ["ekko", "kennen"]).Eroeffnung);
    }

    [Fact]
    public void GunbladeOnVayneIsBlocked()
    {
        var v = Comps[Vayne];
        foreach (var text in new[] { "Baue Hextech Gunblade auf Vayne.", "Vayne: Hextech Gunblade", "Build Hextech Gunblade on Vayne" })
            Assert.Equal("vayne", ItemSperre.Verstoss(text, v, Store)?.Unit);
        Assert.Null(ItemSperre.Verstoss("Guinsoo's Rageblade auf Vayne, Hextech Gunblade auf Ahri", v, Store));
        Assert.Null(ItemSperre.Verstoss("Halte den Bow für Vayne.", v, Store));

        var falsch = Rat("""{"aktion":"HALTEN","schritt":"Hextech Gunblade auf Vayne","empfehlung":"Level auf 7. Baue Hextech Gunblade auf Vayne.","items":"Hextech Gunblade auf Vayne bauen"}""");
        var sauber = ItemSperre.Saeubere(falsch, v, new ItemLage([], ["da_component_recurvebow", "da_component_needlesslylargerod"]), Store, AppLanguage.De);
        Assert.Equal("Level auf 7.", sauber.Empfehlung);
        Assert.StartsWith("Guinsoo's Rageblade auf Vayne", sauber.ItemsTipp);
        Assert.Null(sauber.Schritt);
        Assert.Null(ItemSperre.Saeubere(falsch, v, null, Store, AppLanguage.De).ItemsTipp);
    }

    [Fact]
    public void ThePlanItselfOnlyContainsFittingItems()
    {
        foreach (var c in Comps)
            foreach (var k in c.Items)
                foreach (var i in k.Items)
                    Assert.True(ItemSperre.Erlaubt(k.Unit.Bild, i.Bild, c, Basis), $"{c.Name}: {i.Name} auf {k.Unit.Name}");
    }

    [Fact]
    public void ThePromptKnowsItemsAndAugments()
    {
        var block = ItemSperre.Block(Comps, Store);
        Assert.Contains("- Vayne: Guinsoo's Rageblade", block);
        var prompt = ClaudeCoach.BuildSystemPrompt(Store.Plan, items: block);
        Assert.Contains("ITEMS JE CHAMPION", prompt);
        Assert.Contains("16. Augments", prompt);
    }
}
