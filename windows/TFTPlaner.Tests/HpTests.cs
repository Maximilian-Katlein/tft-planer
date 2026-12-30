using Xunit;

namespace TFTPlaner.Tests;

public sealed class HpTests
{
    private static HudZeile Wort(string text, double x, double y) =>
        new(text, (x / 1000 - HpLeser.Feld.X) / HpLeser.Feld.W, (y / 1000 - HpLeser.Feld.Y) / HpLeser.Feld.H, NurPosition: true);

    private static double Reihe(int reihe) => 184 + reihe * 75.6;

    [Fact]
    public void TheOwnHpIsTheOneNumberInTheOwnColumn()
    {
        List<HudZeile> zeilen =
        [
            Wort("100", 959, Reihe(0)), Wort("96", 958, Reihe(1)), Wort("73", 938, Reihe(2)), Wort("64", 961, Reihe(3)),
            Wort("Name12", 900, Reihe(2)), Wort("Level", 938, Reihe(4)), new("Name 55", NurPosition: false),
        ];
        Assert.Equal(73, HpLeser.Lies(zeilen));
    }

    [Fact]
    public void NoHitOrMoreThanOneHitGivesNoReading()
    {
        Assert.Null(HpLeser.Lies([]));
        Assert.Null(HpLeser.Lies([Wort("96", 958, Reihe(1)), Wort("64", 961, Reihe(3))]));
        Assert.Null(HpLeser.Lies([Wort("73", 938, Reihe(2)), Wort("41", 940, Reihe(5))]));
        Assert.Null(HpLeser.Lies([Wort("73", 929, Reihe(2))]));
        Assert.Null(HpLeser.Lies([Wort("73", 947, Reihe(2))]));
        Assert.Equal(73, HpLeser.Lies([Wort("73", 931, Reihe(2))]));
        Assert.Equal(73, HpLeser.Lies([Wort("73", 945, Reihe(2))]));
        Assert.Null(HpLeser.Lies([new HudZeile("73", NurPosition: false)]));
    }

    [Fact]
    public void OnlyNumbersOnOneOfTheEightPlayerRowsCount()
    {
        for (int r = 0; r < 8; r++)
        {
            Assert.Equal(50, HpLeser.Lies([Wort("50", 938, Reihe(r) + 11)]));
            Assert.Equal(50, HpLeser.Lies([Wort("50", 938, Reihe(r) - 11)]));
            Assert.Null(HpLeser.Lies([Wort("50", 938, Reihe(r) + 14)]));
        }
        Assert.Null(HpLeser.Lies([Wort("50", 938, Reihe(-1))]));
        Assert.Null(HpLeser.Lies([Wort("50", 938, Reihe(8))]));
    }

    [Theory]
    [InlineData("85", 85)]
    [InlineData("•85", 85)]
    [InlineData("85'", 85)]
    [InlineData("a7", 7)]
    [InlineData("0", 0)]
    [InlineData("100", 100)]
    [InlineData("101", null)]
    [InlineData("1OO", null)]
    [InlineData("Nova92", null)]
    [InlineData("Nova 92", null)]
    [InlineData("10o", null)]
    [InlineData("O7", null)]
    [InlineData("1234", null)]
    [InlineData("8%", null)]
    [InlineData("2/6", null)]
    [InlineData("1,5", null)]
    [InlineData("1.5", null)]
    [InlineData("4-2", null)]
    [InlineData("Name", null)]
    public void OnlyOneToThreeDigitsUpToOneHundredAreAnHpValue(string text, int? hp) =>
        Assert.Equal(hp, HpLeser.Lies([Wort(text, 938, Reihe(2))]));

    [Fact]
    public void TheCropFollowsTheSixteenByNineContent()
    {
        Assert.Equal(HpLeser.Feld, HpLeser.Ausschnitt(1920, 1080));
        var breit = HpLeser.Ausschnitt(2560, 1080);
        Assert.Equal(0.125 + 0.885 * 0.75, breit.X, 6);
        Assert.Equal(0.115 * 0.75, breit.W, 6);
        Assert.Equal(HpLeser.Feld.Y, breit.Y, 6);
    }

    private static int?[] Folge(params int?[] lesungen)
    {
        var g = new HpGedaechtnis();
        return lesungen.Select(g.Merke).ToArray();
    }

    [Fact]
    public void TheFirstValueCountsAtOnce()
    {
        Assert.Equal([100, 90], Folge(100, 90));
        Assert.Equal([null, 0], Folge(0, 0));
    }

    [Fact]
    public void SmallStepsCountAtOnceAndJumpsNeedTwoReadings()
    {
        Assert.Equal([80, 35, 37, 37, 40], Folge(80, 35, 37, 40, 40));
        Assert.Equal([90, 90, 90, 90, 44, 44], Folge(90, 40, 93, 44, 44, null));
    }

    [Fact]
    public void ZeroNeedsTwoReadings()
    {
        Assert.Equal([20, 20, 0], Folge(20, 0, 0));
        Assert.Equal([20, 20, 18], Folge(20, 0, 18));
    }

    [Fact]
    public void AMissedReadingDoesNotBreakTheChain() =>
        Assert.Equal([60, 60, 60, 60, 10], Folge(60, null, 10, null, 10));

    [Fact]
    public void ReadsShortlyAfterARoundChangeAndAtMostEveryEightSecondsAfterThat()
    {
        var t = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var takt = new HpTakt();
        Assert.True(takt.Faellig(t));
        Assert.False(takt.Faellig(t.AddSeconds(7.9)));
        Assert.True(takt.Faellig(t.AddSeconds(8)));
        takt.NeueRunde(t.AddSeconds(9));
        Assert.False(takt.Faellig(t.AddSeconds(9.5)));
        Assert.True(takt.Faellig(t.AddSeconds(10)));
        Assert.False(takt.Faellig(t.AddSeconds(11)));
        Assert.True(takt.Faellig(t.AddSeconds(18)));
    }

    [Fact]
    public void ACutOffHpNumberDoesNotReplaceTheRealOne()
    {
        var g = new HpGedaechtnis();
        g.Merke(80);
        foreach (int _ in Enumerable.Range(0, 3)) Assert.Equal(80, g.Merke(8));
        Assert.Equal(78, g.Merke(78));
        Assert.Equal(7, new[] { 7, 7, 7, 7 }.Select(h => g.Merke(h)).ToList()[^1]);
    }

    [Fact]
    public void AStreakCannotGrowFasterThanTheRounds()
    {
        var g = new SerieGedaechtnis();
        Runde r(string t) => Runde.Parse(t)!;
        Assert.True(g.Gilt(new(Flamme.Niederlage, 3), r("4-2")));
        Assert.False(g.Gilt(new(Flamme.Niederlage, 31), r("4-5")));
        Assert.True(g.Gilt(new(Flamme.Niederlage, 5), r("4-5")));
        Assert.True(g.Gilt(new(Flamme.Sieg, 1), r("4-6")));
        Assert.False(g.Gilt(new(Flamme.Sieg, 11), r("4-6")));
        Assert.Equal([false, false, true], Enumerable.Range(0, 3).Select(_ => g.Gilt(new(Flamme.Sieg, 11), r("4-6"))));
    }

    private static Pixelbild Leiste(Func<int, int, (byte R, byte G, byte B)> farbe)
    {
        const int b = 163, h = 48;
        var bytes = new byte[b * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < b; x++)
            {
                var (r, g, bl) = farbe(x, y);
                (bytes[(y * b + x) * 4], bytes[(y * b + x) * 4 + 1], bytes[(y * b + x) * 4 + 2]) = (bl, g, r);
            }
        return Pixelbild.AusBgrx(bytes, b, h);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void TheCoinIsNotReadAsADigit(int ziffern, bool himmel)
    {
        using var bild = Leiste((x, y) =>
            himmel && x > 95 + y ? ((byte)190, (byte)230, (byte)232)
            : y is >= 40 and < 44 ? ((byte)150, (byte)118, (byte)60)
            : x is >= 30 and < 48 && y is >= 16 and < 30 ? ((byte)205, (byte)175, (byte)110)
            : x >= 54 && x < 54 + ziffern * 12 && (x - 54) % 12 < 10 && y is >= 15 and < 30 ? ((byte)236, (byte)228, (byte)208)
            : ((byte)24, (byte)32, (byte)32));
        var fund = Muenze.Finde(bild)!.Value;
        Assert.Equal((ziffern, 54, ziffern * 12 - 2), (fund.Ziffern, fund.X, fund.Breite));
        Assert.Equal(new[] { 1, 91, 105 }[ziffern - 1], Muenze.Stimme(["1", "91", "105", "Round"], fund));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(8, false)]
    [InlineData(9, false)]
    public void ZeroIsRecognisedByItsShape(int zahl, bool istNull)
    {
        bool Ring(int x, int y) => x < 3 || x > 7 || y < 3 || y > 12;
        bool Teil(int x, int y) => zahl switch { 8 => Ring(x, y) || y is 7 or 8, 9 => Ring(x, y) && !(x < 3 && y > 8), _ => Ring(x, y) };
        using var bild = Leiste((x, y) =>
            x is >= 30 and < 48 && y is >= 16 and < 30 ? ((byte)205, (byte)175, (byte)110)
            : x is >= 54 and < 65 && y is >= 15 and < 31 && Teil(x - 54, y - 15) ? ((byte)236, (byte)228, (byte)208)
            : ((byte)24, (byte)32, (byte)32));
        Assert.Equal(istNull, Muenze.Finde(bild)!.Value.Null);
    }

    [Theory]
    [InlineData("0", 1, true)]
    [InlineData("8", 1, false)]
    [InlineData("11", 2, false)]
    public void ThinStrokesDoNotSplitADigit(string zahl, int ziffern, bool istNull)
    {
        byte Hell(int x, int y) => y == 16 ? zahl != "11" && x is >= 3 and <= 7 ? (byte)120 : (byte)34
            : x is < 4 or > 6 || zahl == "8" && y == 8 ? (byte)226 : zahl == "11" ? y == 15 ? (byte)120 : (byte)34 : y == 0 ? (byte)120 : (byte)34;
        using var bild = Leiste((x, y) =>
        {
            if (x is >= 30 and < 48 && y is >= 16 and < 30) return (205, 175, 110);
            byte h = x is >= 54 and < 65 && y is >= 15 and < 32 ? Hell(x - 54, y - 15) : (byte)32;
            return (h, h, h);
        });
        Assert.Equal(new MuenzFeld(ziffern, 54, 15, 11, 16, istNull), Muenze.Finde(bild)!.Value);
    }

    [Fact]
    public void MergedDigitsAndSceneryAreNoCoin()
    {
        using var halb = Leiste((x, y) =>
            x is >= 30 and < 48 && y is >= 16 and < 30 ? ((byte)205, (byte)175, (byte)110)
            : (x is >= 54 and < 64 or >= 66 and < 90) && y is >= 15 and < 30 ? ((byte)236, (byte)228, (byte)208)
            : ((byte)24, (byte)32, (byte)32));
        using var wiese = Leiste((x, y) => x is >= 54 and < 64 && y is >= 15 and < 30 ? ((byte)236, (byte)228, (byte)208) : ((byte)170, (byte)140, (byte)90));
        Assert.Null(Muenze.Finde(halb));
        Assert.Null(Muenze.Finde(wiese));
    }
}
