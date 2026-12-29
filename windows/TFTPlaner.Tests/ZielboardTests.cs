using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class ZielboardTests
{
    private static readonly DataStore Store =
        new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));

    private static Comp Kayle => Store.Plan.Comps.First(c => c.Name.Contains("Kayle"));
    private static int Phase(string ab) => Kayle.Phasen.FindIndex(p => p.Ab == ab);

    [Fact]
    public void LateBoardsFillTheirLevel()
    {
        foreach (var c in Store.Plan.Comps)
            foreach (var p in c.Phasen)
                if (Regex.Match(p.Kurz, @"Level (\d+)") is { Success: true } m && int.Parse(m.Groups[1].Value) is >= 7 and var level)
                    Assert.True(p.Board.Count == level, $"{c.Name} {p.Ab}: {p.Board.Count} statt {level}");
    }

    [Theory]
    [InlineData("4-2")]
    [InlineData("5-2")]
    public void MelBelongsToTheLevelEightBoard(string ab)
    {
        var ziel = Kayle.ZielBoard(8, Phase(ab));
        Assert.Equal(8, ziel.Count);
        Assert.Contains(ziel, u => u.Bild == "mel");
    }

    [Fact]
    public void MissingUnitsAreCheckedAgainstTheTargetBoard()
    {
        int i = Phase("5-2");
        Assert.Equal(["Mel"], Kayle.Fehlend(["Mel", "mel", "Teemo", "Draven"], 8, i, Store).Select(u => u.Name).ToArray());
        Assert.Empty(Kayle.Fehlend(["Mel"], 8, i, Store, ["mel"]));
        var zeilen = string.Join("\n", Kayle.ZielZeilen(8, i, Kayle.Fehlend(["Mel"], 8, i, Store)));
        Assert.Contains("Zielboard für Level 8", zeilen);
        Assert.Contains("Mel (4)", zeilen);
        Assert.Contains("Fehlte zuletzt im Zielboard: Mel", zeilen);
    }

    [Fact]
    public void StepAndMissingUnitsSurviveTheNextCheck()
    {
        var rat = LiveRat.Parse("""{"aktion":"ROLLEN","schritt":"Rolle bis 20 Gold.","empfehlung":"Mel fehlt.","fehlt":["Mel",null,3]}""", Store.Plan.Comps, 1, Store)!;
        Assert.Equal(["Mel"], rat.Fehlt.ToArray());
        Assert.Equal("Rolle bis 20 Gold", rat.Schritt);
        var teil = LiveRat.ParsePartial("""{"aktion":"ROLLEN","kaufen":[],"schritt":"Rolle bis 10 Gold","empfehlung":"Weiter.",""", rat)!;
        Assert.Equal(["Mel"], teil.Fehlt.ToArray());
        Assert.Equal("Rolle bis 10 Gold", teil.Schritt);
        Assert.Null(LiveRat.Parse($$"""{"aktion":"HALTEN","empfehlung":"x","schritt":"{{new string('x', 60)}}"}""", Store.Plan.Comps, 1, Store)!.Schritt);
    }

    [Fact]
    public void SessionAsksForStepAndMissingUnits()
    {
        var system = ClaudeCoach.BuildSessionPrompt(Store.Plan, AppLanguage.De, Store.Wissen);
        Assert.Contains("aktion, schritt, kaufen, ablauf, empfehlung", system);
        Assert.Contains("traeger, fehlt, items", system);
        Assert.Contains("13. Zielboard", system);
    }

    private static GrauBild Bild(params int[] helle)
    {
        var g = new byte[400 * 100];
        foreach (int i in helle) g[i] = 255;
        return new GrauBild(g, 400, 100);
    }

    [Fact]
    public async Task ReadsOnlyWhenTheTextFieldChanges()
    {
        NormRect[] feld = [new(0, 0, 0.5, 1)];
        int[] ziffer = Enumerable.Range(20 * 400 + 30, 12).ToArray(), daneben = Enumerable.Range(20 * 400 + 300, 40).ToArray();
        var s = new Lesespeicher<int>();
        var t = new DateTime(2026, 12, 28);
        int n = 0;
        Task<int> Lies(GrauBild b, double sek, bool sicher = true) => s.LiesAsync(b, t.AddSeconds(sek), () => Task.FromResult(new Lesung<int>(++n, feld, sicher)));
        Assert.Equal(1, await Lies(Bild(), 0));
        Assert.Equal(1, await Lies(Bild(daneben), 1.5));
        Assert.Equal(2, await Lies(Bild(ziffer), 3, false));
        Assert.Equal(2, await Lies(Bild(ziffer), 4.5));
        Assert.Equal(3, await Lies(Bild(ziffer), 6.1));
        Assert.Equal(3, await Lies(Bild(ziffer), 10.6));
        Assert.Equal(4, await Lies(Bild(ziffer), 12.2));
    }

    [Fact]
    public void PlacementIsSearchedRarelyDuringPlayAndAtOnceAtTheEnd()
    {
        var takt = new PlatzTakt();
        Assert.Equal([false, false, false, true, false, false, false, true], Enumerable.Range(0, 8).Select(_ => takt.Faellig(true, false)).ToArray());
        Assert.True(takt.Faellig(false, false));
        Assert.True(takt.Faellig(null, false));
        Assert.True(takt.Faellig(true, true));
    }
}
