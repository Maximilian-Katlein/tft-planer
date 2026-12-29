using TFTPlaner;
using Xunit;

public class FensterlageTests
{
    private static readonly Lage Schirm = new(0, 0, 1920, 1080);

    [Theory]
    [InlineData(68, 42, 650, 385)]
    [InlineData(17, 500, 427, 472)]
    [InlineData(17, 20, 427, 900)]
    [InlineData(1400, 20, 500, 900)]
    public void PlanStehtFreiNebenDemCoach(double x, double y, double b, double h)
    {
        var coach = new Lage(x, y, b, h);
        var plan = Fensterlage.Plan(coach, Schirm, 1.1);
        Assert.True(Schirm.Enthaelt(plan));
        Assert.False(plan.Schneidet(coach));
    }

    [Fact]
    public void PlanBleibtAufDemSchirmWennNirgendsPlatzIst() =>
        Assert.True(new Lage(0, 0, 1280, 720).Enthaelt(Fensterlage.Plan(new Lage(40, 0, 1200, 700), new Lage(0, 0, 1280, 720), 1.1)));

    [Theory]
    [InlineData(100, 300, 100)]
    [InlineData(900, 300, 780)]
    [InlineData(900, 1200, 0)]
    public void FensterWaechstNachUntenUndWeichtAmRandAus(double anker, double hoehe, double oben) =>
        Assert.Equal(oben, Fensterlage.Oberkante(anker, hoehe, 0, 1080));

    [Theory]
    [InlineData(24, 445, 650, 165, 24, 600)]
    [InlineData(700, 60, 650, 165, 700, 60)]
    [InlineData(600, 60, 650, 165, 679, 60)]
    public void PlanWeichtDemGewachsenenCoachAus(double x, double y, double b, double h, double xNeu, double yNeu) =>
        Assert.Equal(new Lage(xNeu, yNeu, b, h), Fensterlage.Ausweichen(new Lage(x, y, b, h), new Lage(24, 56, 650, 539), Schirm));

    [Fact]
    public void PlanBleibtWennKeinPlatzFreiIst()
    {
        var plan = new Lage(40, 40, 1200, 165);
        Assert.Equal(plan, Fensterlage.Ausweichen(plan, new Lage(0, 0, 1280, 700), new Lage(0, 0, 1280, 720)));
    }

    [Fact]
    public void GroessenBleibenInDenGrenzen()
    {
        Assert.Equal((280, 1200), (Fensterlage.Breite(10), Fensterlage.Breite(5000)));
        Assert.Equal((24, 4000), (Fensterlage.Hoehe(10), Fensterlage.Hoehe(5000)));
    }
}
