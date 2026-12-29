using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class SerieTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-serie-" + Guid.NewGuid().ToString("N")));
    private static readonly Farbpunkt Zahl = new(235, 230, 215), Grund = new(22, 28, 34);
    private static readonly Farbpunkt Rot = new(236, 104, 72), Blau = new(110, 220, 232);

    private static Flamme? Lies(Farbpunkt flamme, int x = 1115, Farbpunkt? zahl = null, double k = 1, NormRect? ausschnitt = null)
    {
        var teil = ausschnitt ?? NormRect.Full;
        using var bild = new Pixelbild((int)(1920 * k * teil.W), (int)(1080 * k * teil.H), Grund);
        for (int py = 0; py < bild.Height; py++)
            for (int px = 0; px < bild.Width; px++)
            {
                double rx = (px + 0.5) / k + 1920 * teil.X, ry = (py + 0.5) / k + 1080 * teil.Y;
                if (Math.Abs(rx - x) < 6 && Math.Abs(ry - 891) < 9) bild[px, py] = flamme;
                else if (Math.Abs(rx - x - 34) < 3 && Math.Abs(ry - 891) < 8) bild[px, py] = zahl ?? Zahl;
            }
        return SerieLeser.Finde(bild, ausschnitt)?.Flamme;
    }

    [Fact]
    public void RedIsAWinStreakAndBlueIsALossStreak()
    {
        Assert.Equal(Flamme.Sieg, Lies(new(190, 90, 30)));
        Assert.Equal(Flamme.Sieg, Lies(Rot));
        Assert.Equal(Flamme.Niederlage, Lies(new(70, 130, 185)));
        Assert.Equal(Flamme.Niederlage, Lies(Blau));
        Assert.Equal(Flamme.Keine, Lies(new(205, 205, 205)));
    }

    [Theory]
    [InlineData(0.75)]
    [InlineData(1.3333)]
    [InlineData(2)]
    public void FlameIsFoundInEverySizeAndWhenShifted(double k)
    {
        Assert.Equal(Flamme.Sieg, Lies(Rot, k: k));
        Assert.Equal(Flamme.Niederlage, Lies(Blau, 1048, k: k, ausschnitt: SerieLeser.Streifen));
    }

    [Fact]
    public void NoNumberDimmedOrNoFlameMeansNoAnswer()
    {
        Assert.Null(Lies(Rot, zahl: Grund));
        Assert.Null(Lies(new(60, 40, 30), zahl: new(90, 90, 88)));
        Assert.Null(Lies(Grund));
        Assert.Null(SerieLeser.Serie(Flamme.Sieg, 0));
        Assert.Null(SerieLeser.Serie(Flamme.Keine, 3));
        Assert.Null(SerieLeser.Serie(Flamme.Sieg, null));
        Assert.Equal(-3, SerieLeser.Serie(Flamme.Niederlage, 3)?.Wert);
    }

    [Theory]
    [InlineData("Round 5 S", 5)]
    [InlineData("Round 12 12", 12)]
    [InlineData("Round I 1", 1)]
    [InlineData("Round O 0", 0)]
    [InlineData("Round () 0", 0)]
    [InlineData("Round 1 7", null)]
    [InlineData("Round", null)]
    public void LengthIsRead(string text, int? erwartet) => Assert.Equal(erwartet, SerieLeser.Zahl(text));

    [Fact]
    public void RulesFollowTheMeasuredStreak()
    {
        var comp = Store.Plan.Comps.First(c => c.Name.Contains("Vayne"));
        HashSet<string> Ids(Serie? s) => Wissen.Select(SpielLage.For(new Runde(3, 1), 5, 40, 55, comp, s), Store.Wissen, 60, 60).Select(r => r.Id).ToHashSet();
        var sieg = Ids(new(Flamme.Sieg, 4));
        var pech = Ids(new(Flamme.Niederlage, 3));
        Assert.Contains("winstreak-31", sieg);
        Assert.DoesNotContain("serie-ende", sieg);
        Assert.Superset(new HashSet<string> { "serie-ende", "profi-serie-hp", "vayne-serie" }, pech);
        Assert.DoesNotContain("winstreak-31", pech);
        Assert.Superset(new HashSet<string> { "winstreak-31", "serie-ende" }, Ids(null));
        Assert.DoesNotContain("serie-ende", Ids(new(Flamme.Niederlage, 1)));
        Assert.Contains("Siegesserie, 4 Siege", new Serie(Flamme.Sieg, 4).Zeile);
        Assert.Contains("Niederlagenserie, 3 Niederlagen", new Serie(Flamme.Niederlage, 3).Zeile);
    }
}
