using System.IO;
using SkiaSharp;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class TafelTests
{
    private static readonly string Quelle = Path.Combine(AppContext.BaseDirectory, "Resources");
    private static readonly DataStore Store = new(Quelle, Path.Combine(Path.GetTempPath(), "tft-tafel-" + Guid.NewGuid().ToString("N")));
    private static readonly Runde R = Runde.Parse("3-2")!;
    private static readonly List<(string, string)> Units = Store.Strategie.Units.Select(u => (u.Key, u.Value.Name)).ToList();

    private static LeserFigur F(string? unit, int sterne, int row, int col, double sicher = .95, params string[] items) => new(unit, sterne, items, row, col, sicher);
    private static BankFigur B(string? unit, int platz, int sterne = 1) => new(unit, sterne, [], platz, .95);
    private static GegnerBild Bild(LeserFigur[] brett, params BankFigur[] bank) => new(GegnerPhase.Planung, brett, [], []) { Bank = bank };
    private static readonly LeserFigur[] Rest = [F("taric", 1, 0, 3), F("gnar", 2, 0, 2), F("varus", 1, 3, 5)];

    private static GegnerLeser.Platz[] Auf(int row, int col) => [new(row, col, null, .2)];

    private static Bestand Gesagt(LeserFigur falsch, TafelFigur t, out GegnerBild bild)
    {
        var b = new Bestand();
        bild = Bild([.. Rest, falsch]);
        b.Merke(bild, R, 6, []);
        Assert.NotNull(b.Bestaetige(bild, t, Auf(falsch.Row, falsch.Col), R, []));
        b.Merke(b.Zugesagt(bild, R, []), R, 6, []);
        return b;
    }

    private static string? Wer(Bestand b, int row, int col) => b.Stand!.Brett.FirstOrDefault(f => (f.Row, f.Col) == (row, col))?.Unit;

    private static void Lies(Bestand b, GegnerBild bild, string runde = "3-2", int mal = 2)
    {
        for (int i = 0; i < mal; i++) b.Merke(b.Zugesagt(bild, Runde.Parse(runde)!, []), Runde.Parse(runde)!, 6, []);
    }

    [Fact]
    public void AReadChampionReplacesTheMisreadOneAndStays()
    {
        var b = Gesagt(F("zoe", 2, 3, 2), new TafelFigur("ahri", 2, []), out var bild);
        Assert.Equal("ahri", Wer(b, 3, 2));
        Assert.Equal(3, b.Fertig["ahri"]);
        Lies(b, bild);
        Lies(b, bild, "3-3");
        Assert.Equal("ahri", Wer(b, 3, 2));
        Assert.DoesNotContain("zoe", b.Stand!.Brett.Select(f => f.Unit));
    }

    [Fact]
    public void AReadChampionIsFollowedToItsNewPlace()
    {
        var b = Gesagt(F("zoe", 2, 3, 2), new TafelFigur("ahri", 2, []), out _);
        Lies(b, Bild([.. Rest, F("zoe", 2, 3, 0)]));
        Assert.Equal("ahri", Wer(b, 3, 0));
        Lies(b, Bild(Rest, B("zoe", 4, 2)));
        Assert.Equal("ahri", b.Stand!.Bank.Single().Unit);
    }

    [Fact]
    public void ARealUnitOfTheMisreadNameKeepsItsName()
    {
        var b = new Bestand();
        var bild = Bild([.. Rest, F("zoe", 1, 3, 2), F("zoe", 1, 3, 0)]);
        b.Merke(bild, R, 6, []);
        b.Bestaetige(bild, new TafelFigur("ahri", 1, []), Auf(3, 2), R, []);
        Lies(b, bild);
        Assert.Equal(("ahri", "zoe"), (Wer(b, 3, 2), Wer(b, 3, 0)));
        Lies(b, Bild([.. Rest, F("zoe", 1, 3, 0)]), mal: Bestand.ZusageLocker + 1);
        Assert.Equal("zoe", Wer(b, 3, 0));
    }

    [Fact]
    public void AnotherUnitOnTheSameHexIsNotRenamed()
    {
        var b = Gesagt(F("zoe", 1, 3, 2), new TafelFigur("ahri", 1, []), out _);
        Lies(b, Bild([.. Rest, F("jinx", 1, 3, 2, .97)]), mal: 3);
        Assert.Equal("jinx", Wer(b, 3, 2));
    }

    [Fact]
    public void UpgradesKeepTheName()
    {
        var b = Gesagt(F("zoe", 1, 3, 2), new TafelFigur("ahri", 1, []), out _);
        Lies(b, Bild([.. Rest, F(null, 2, 3, 2, .4)]));
        Assert.Equal("ahri", Wer(b, 3, 2));
    }

    [Fact]
    public void ClicksOnEmptyHexesOtherBoardsAndFightsDoNothing()
    {
        var b = new Bestand();
        var bild = Bild(Rest);
        b.Merke(bild, R, 6, []);
        var t = new TafelFigur("ahri", 2, []);
        Assert.Null(b.Bestaetige(bild, t, Auf(2, 2), R, []));
        Assert.Null(b.Bestaetige(bild with { Phase = GegnerPhase.Kampf }, t, Auf(0, 3), R, []));
        Assert.Null(b.Bestaetige(Bild([F("jinx", 1, 0, 3), F("kayn", 1, 1, 1), F("sett", 2, 2, 2)]), t, Auf(0, 3), R, []));
    }

    [Fact]
    public void AReadChampionOutlastsManyReadsWithoutIt()
    {
        var b = Gesagt(F("zoe", 2, 3, 2, .95, "da_bluebuff"), new TafelFigur("ahri", 2, ["da_bluebuff"]), out var bild);
        Lies(b, Bild(Rest), mal: 5);
        Lies(b, bild);
        Assert.Equal("ahri", Wer(b, 3, 2));
        Lies(b, Bild([.. Rest, F("jinx", 1, 1, 1)]), mal: 30);
        Lies(b, Bild([.. Rest, F("ahri", 1, 3, 2, .6)]), "3-3");
        Assert.Equal(2, b.Stand!.Brett.Single(f => f.Unit == "ahri").Sterne);
    }

    [Fact]
    public void AClickOnAFigureTheReaderMissedAddsIt()
    {
        var b = new Bestand();
        var bild = Bild(Rest);
        b.Merke(bild, R, 6, []);
        var t = new TafelFigur("ahri", 2, []);
        Assert.Null(Bestand.Getroffen(bild, Auf(3, 2)));
        Assert.NotNull(Bestand.Getroffen(bild, Auf(3, 5)));
        Assert.Same(bild, Bestand.Ergaenzt(bild, t, Auf(3, 5)));
        var mit = Bestand.Ergaenzt(bild, t, Auf(3, 2));
        Assert.NotNull(b.Bestaetige(mit, t, Auf(3, 2), R, []));
        b.Merke(b.Zugesagt(mit, R, []), R, 6, []);
        Assert.Equal("ahri", Wer(b, 3, 2));
    }

    [Fact]
    public void AKnownChampionIsAcceptedEvenWhenTheRestLooksForeign()
    {
        var b = new Bestand();
        b.Merke(Bild(Rest), R, 6, []);
        var fremd = Bild([F("jinx", 1, 0, 3), F("kayn", 1, 1, 1), F("sett", 2, 2, 2)]);
        Assert.NotNull(b.Bestaetige(fremd, new TafelFigur("ahri", 1, []), Auf(0, 3), R, ["ahri"]));
    }

    [Theory]
    [InlineData(new short[] { 0, 1, 0 }, 1)]
    [InlineData(new short[] { -32768, -32768, -32768, 0 }, 1)]
    [InlineData(new short[] { -32767, -32768, 0, -32767, 0 }, 2)]
    [InlineData(new short[] { 0, 0 }, 0)]
    public void ShortAndLongClicksCountOnce(short[] zustaende, int klicks)
    {
        var taste = new Klicktaste();
        Assert.Equal(klicks, zustaende.Count(taste.Neu));
    }

    [Fact]
    public void BetweenTwoNeighboursStarsAndItemsDecide()
    {
        var b = new Bestand();
        var bild = Bild([.. Rest, F("zoe", 1, 2, 2), F("jinx", 2, 2, 3)]);
        b.Merke(bild, R, 6, []);
        Assert.Equal(3, b.Bestaetige(bild, new TafelFigur("ahri", 2, []), [new(2, 2, null, .6), new(2, 3, null, .75)], R, [])?.Col);
    }

    [Fact]
    public void EveryClickOnAUnitFindsItsHexAndBenchSlot()
    {
        var hex = GegnerLeser.Punkt(BoardTrapez.Standard(), 4.5 / 7.5, 2.5 / 4);
        Assert.Equal((2, 4), GegnerLeser.Plaetze(hex.X + 6, hex.Y - 30).Select(p => (p.Row, p.Col)).First());
        var bank = GegnerLeser.Punkt(BoardTrapez.Standard(), Bank.U(6), Bank.Tiefe);
        Assert.Equal(6, GegnerLeser.Plaetze(bank.X, bank.Y - 25)[0].Bank);
        Assert.Empty(GegnerLeser.Plaetze(1700, 400));
    }

    private static Pixelbild Zeichne(Action<SKCanvas> male)
    {
        using var b = new SKBitmap(new SKImageInfo(1920, 1080, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using (var c = new SKCanvas(b))
        {
            c.Clear(new SKColor(70, 110, 60));
            male(c);
        }
        return Pixelbild.AusBgrx(b.Bytes, 1920, 1080);
    }

    [Fact]
    public void WindowStarsAndItemsAreReadFromThePicture()
    {
        string[] soll = ["da_guinsoosrageblade", "da_warmogsarmor"];
        var items = soll.Select(i => SKBitmap.Decode(Store.ImagePath(i)).Resize(new SKImageInfo(132, 132), new SKSamplingOptions(SKCubicResampler.Mitchell))).ToList();
        for (int sterne = 1; sterne <= 3; sterne++)
        {
            using var bild = Zeichne(c => Tafelbild.Male(c, "Ahri", sterne, items));
            var px = ItemLeser.Pixel.Aus(bild);
            var lage = TafelLeser.Finde(px);
            Assert.NotNull(lage);
            Assert.Equal(sterne, TafelLeser.Sterne(px, lage.Value));
            Assert.Equal(soll, Store.ItemLeser.LiesFelder(px, TafelLeser.Itemfelder(lage.Value)).Items);
        }
        using var leer = Zeichne(_ => { });
        Assert.Null(TafelLeser.Finde(ItemLeser.Pixel.Aus(leer)));
    }

    [Theory]
    [InlineData("Viego 3", "viego")]
    [InlineData("K'Sante", "ksante")]
    [InlineData("Kai'5a", "kaisa")]
    [InlineData("MeI", "mel")]
    [InlineData("Me1", "mel")]
    [InlineData("Me", null)]
    [InlineData("Attack Fighter", null)]
    public void NamesSurviveSmallReadingErrors(string text, string? unit) =>
        Assert.Equal(unit, TafelLeser.Unit([new OcrStueck(text, 1687, 1750, 362)], Tafelbild.Lage, Units));

    [Fact]
    public void LookAlikeLettersNeverJoinTwoChampions() =>
        Assert.All(Units.Select(u => u.Item2).Distinct().GroupBy(TafelLeser.Form), g => Assert.Single(g));

    [Fact]
    public void TraitsTellTheTwoAkaliApart()
    {
        var traits = new Dictionary<string, string> { ["akalikda"] = "K/DA", ["akali_truedamage"] = "True Damage" };
        OcrStueck[] Mit(string trait) => [new(trait, 1725, 1800, 284), new("Akali", 1687, 1730, 362)];
        Assert.Equal("akali_truedamage", TafelLeser.Unit(Mit("True Damage"), Tafelbild.Lage, Units, traits));
        Assert.Equal("akalikda", TafelLeser.Unit(Mit("K/DA"), Tafelbild.Lage, Units, traits));
        Assert.Null(TafelLeser.Unit(Mit("Freestyle"), Tafelbild.Lage, Units, traits));
    }

    [Theory]
    [InlineData(158)]
    [InlineData(134)]
    public void TheTextAreaHoldsTheNameWithAndWithoutAManaBar(int ueberDerLinie)
    {
        var feld = TafelLeser.Textfeld(Tafelbild.Lage);
        int y = Tafelbild.Lage.Y - ueberDerLinie;
        Assert.True(feld.Top < y - 14 && feld.Bottom > y + 14);
        Assert.Equal("kennen", TafelLeser.Unit([new OcrStueck("Kennen", 1687, 1750, y)], Tafelbild.Lage, Units));
    }

    [Theory]
    [InlineData(1696, 520, 208)]
    [InlineData(1671, 511, 201)]
    public void TheNameStripsStayInsideThePictureAndHoldBothHeights(int x, int y, int breite)
    {
        var l = Tafelbild.Lage with { X = x, Y = y, Breite = breite };
        var felder = TafelLeser.Namensfelder(l).ToList();
        Assert.Equal(4, felder.Count);
        Assert.All(felder, f => Assert.True(f.Feld.Left >= 0 && f.Feld.Right <= 1920 && f.Feld.Top > 0));
        foreach (int ueber in new[] { 158, 134 })
            Assert.Contains(felder, f => f.Umgekehrt && f.Feld.Top < y - ueber * l.Mass - 14 && f.Feld.Bottom > y - ueber * l.Mass + 14);
    }

    [Fact]
    public void TurningTheStripMakesLightTextDark()
    {
        using var bild = new Pixelbild(2, 1, new Farbpunkt(0, 0, 0));
        bild.Punkte[0] = new Farbpunkt(255, 240, 230);
        bild.Punkte[1] = new Farbpunkt(25, 30, 70);
        TafelLeser.Kehre(bild);
        Assert.Equal(new Farbpunkt(0, 0, 0), bild.Punkte[0]);
        Assert.Equal(new Farbpunkt(185, 185, 185), bild.Punkte[1]);
    }
}
