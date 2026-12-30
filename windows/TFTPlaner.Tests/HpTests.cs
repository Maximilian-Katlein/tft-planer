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
}
