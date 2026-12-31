using Xunit;

namespace TFTPlaner.Tests;

public sealed class ZugKarteTests
{
    private static readonly UnitInfo Olaf = new("Olaf", "olaf", 1), Gnar = new("Gnar", "gnar", 2), Lillia = new("Lillia", "lillia", 1);
    private static readonly ItemInfo Bogen = new("Last Whisper", "da_lastwhisper");

    private static Zugplan Plan(ZugGold? gold = null, bool voll = false, string? hinweis = null) => new(Runde.Parse("3-2")!,
        voll ? [new ZugKauf(Olaf, [0, 2], 2, true)] : [],
        voll ? [new ZugStellen(Olaf, 0, 3, null, true, null), new ZugStellen(Gnar, 3, 6, 4, false, Lillia)] : [],
        voll ? [new ZugVerkauf(Lillia, 5)] : [],
        voll ? new ZugBau(Bogen, [], Gnar, null, null) : null,
        gold ?? new ZugGold(GoldArt.Sparen, 50), new GoldenerWeg(0, "Comp", Gnar, [], 0, 0, false), hinweis);

    private static Prognose Chance(double? top4 = 0.49, bool markiert = true, double? gesamt = null, params PrognoseGegner[] gegner) =>
        new(Runde.Parse("3-2")!, false, markiert, gegner, gesamt, null, top4, 0.13, null, 0.58, 0.42, null, [], []);

    private static AugmentUrteil Urteil(string name, double punkte) =>
        new(new AugmentKarte(new AugmentInfo(name, name, 1, [], "", null, null, [], null, false, new ZweiText("", "")), 0), punkte, null, null, null);

    [Fact]
    public void LeereTeileFallenWeg() => Assert.Equal([ZugTeil.Gold], ZugTexte.Teile(Plan(), new ZugLage(null, null, [])));

    [Fact]
    public void ReihenfolgeDerZeilen()
    {
        var lage = new ZugLage(Chance(gegner: new PrognoseGegner(1, "A", 0.3)), null, [Urteil("Dummify", 2)]);
        Assert.Equal([ZugTeil.Chancen, ZugTeil.Augment, ZugTeil.Kaufen, ZugTeil.Stellen, ZugTeil.Verkaufen, ZugTeil.Bauen, ZugTeil.Gold, ZugTeil.Hinweis, ZugTeil.Naechster],
            ZugTexte.Teile(Plan(voll: true, hinweis: "Neuer Plan"), lage));
    }

    [Fact]
    public void ImKampfOhneStellenUndGegner()
    {
        var lage = new ZugLage(Chance(gegner: new PrognoseGegner(1, "A", 0.3)), new PrognoseKampf(Runde.Parse("3-2")!, 1, "A", 0.34, true));
        Assert.Equal([ZugTeil.Chancen, ZugTeil.Kaufen, ZugTeil.Verkaufen, ZugTeil.Bauen, ZugTeil.Gold], ZugTexte.Teile(Plan(voll: true), lage));
    }

    [Fact]
    public void NurUnitsVonDerBankStehenUnterStellen()
    {
        Assert.Equal(["Gnar"], ZugTexte.Stellen(Plan(voll: true)).Select(s => s.Unit.Name));
        var nurShop = Plan() with { Stellen = [new ZugStellen(Olaf, 0, 3, null, true, null)] };
        Assert.DoesNotContain(ZugTeil.Stellen, ZugTexte.Teile(nurShop, new ZugLage(null, null)));
    }

    [Fact]
    public void OhneTop4KeineChancen() => Assert.DoesNotContain(ZugTeil.Chancen, ZugTexte.Teile(Plan(), new ZugLage(Chance(top4: null), null)));

    [Fact]
    public void NaechsterKampfZeigtDreiOderDenZufall()
    {
        var vier = Enumerable.Range(1, 4).Select(i => new PrognoseGegner(i, $"S{i}", i / 10.0)).ToArray();
        Assert.Equal(["S1", "S2", "S3"], ZugTexte.Naechste(Chance(gegner: vier)).Select(g => g.Name));
        Assert.Equal([-1], ZugTexte.Naechste(Chance(markiert: false, gesamt: 0.5, gegner: vier)).Select(g => g.Spieler));
        Assert.Empty(ZugTexte.Naechste(null));
    }

    [Theory]
    [InlineData(0, 0, "front left", "vorne links")]
    [InlineData(1, 3, "second row middle", "zweite Reihe Mitte")]
    [InlineData(2, 5, "third row right", "dritte Reihe rechts")]
    [InlineData(3, 1, "back left", "hinten links")]
    public void OrtInWorten(int row, int col, string en, string de)
    {
        Assert.Equal(en, ZugTexte.Ort(row, col, AppLanguage.En));
        Assert.Equal(de, ZugTexte.Ort(row, col, AppLanguage.De));
    }

    [Fact]
    public void GoldInKurzenBefehlen()
    {
        string En(ZugGold g) => ZugTexte.GoldMarke(g, AppLanguage.En);
        Assert.Equal("Save 50", En(new(GoldArt.Sparen, 50)));
        Assert.Equal("Buy XP 3×", En(new(GoldArt.Xp, 3)));
        Assert.Equal("Level 7", En(new(GoldArt.Level, 2, 7)));
        Assert.Equal("Roll to 20", En(new(GoldArt.Rollen, 20)));
        Assert.Equal("Level 8, roll to 20", En(new(GoldArt.LevelRollen, 20, 8)));
        Assert.Equal("Sparen 50", ZugTexte.GoldMarke(new(GoldArt.Sparen, 50), AppLanguage.De));
        Assert.Equal("until Olaf ★★", ZugTexte.Rollziel(new(GoldArt.Rollen, 20, null, Olaf, 2), AppLanguage.En));
        Assert.Null(ZugTexte.Rollziel(new(GoldArt.Sparen, 20, null, Olaf, 2), AppLanguage.En));
    }

    [Fact]
    public void MehrereKartenUndSterne()
    {
        Assert.Equal("2×", ZugTexte.Anzahl(new ZugKauf(Olaf, [0, 1], 1, false)));
        Assert.Null(ZugTexte.Anzahl(new ZugKauf(Olaf, [0], 1, false)));
        Assert.Equal("", ZugTexte.Sterne(1));
        Assert.Equal("★★★", ZugTexte.Sterne(3));
    }

    [Fact]
    public void AugmentNehmenOderNeuRollen()
    {
        Assert.Equal("Take Dummify", ZugTexte.Augment([Urteil("Dummify", 1.5), Urteil("Zwei", 1)], AppLanguage.En));
        Assert.Equal("Reroll", ZugTexte.Augment([Urteil("Dummify", 1.4)], AppLanguage.En));
    }

    [Fact]
    public void WegZeigtSchmalJetztDenNaechstenUndDasZiel()
    {
        WegSchritt S(WegStand stand) => new("2-1", 4, GoldArt.Sparen, [], stand);
        WegSchritt[] weg = [S(WegStand.Fertig), S(WegStand.Jetzt), S(WegStand.Kommt), S(WegStand.Kommt), S(WegStand.Kommt)];
        Assert.Equal([false, true, true, false, true], weg.Select((_, i) => ZugTexte.MitBildern(weg, i, true)));
        Assert.All(weg.Select((_, i) => ZugTexte.MitBildern(weg, i, false)), Assert.True);
    }
}
