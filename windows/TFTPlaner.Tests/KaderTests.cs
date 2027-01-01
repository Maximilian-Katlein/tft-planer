using Xunit;

namespace TFTPlaner.Tests;

public sealed class KaderTests
{
    private static readonly Runde R = Runde.Parse("3-2")!;
    private static readonly KaderWissen Nichts = KaderWissen.Leer with { Kosten = _ => 1, Level = 6 };

    private static LeserFigur F(int row, int col, int sterne, string[] items, params (string Unit, double Wert)[] p) =>
        new(p.Length > 0 && p[0].Wert >= .5 ? p[0].Unit : null, sterne, items, row, col, p.Length > 0 ? p[0].Wert : 0, p.Select(x => new UnitWert(x.Unit, x.Wert)).ToList());

    private static GegnerBild Bild(params LeserFigur[] brett) => new(GegnerPhase.Planung, brett, [], []) { Ruhig = true };

    private static readonly LeserFigur[] Rest = [F(0, 3, 1, [], ("amumu", .95)), F(1, 1, 1, [], ("garen", .95)), F(2, 5, 1, [], ("jinx", .95))];

    private static string? Wer(GegnerBild b, int row, int col) => b.Eigene.FirstOrDefault(f => (f.Row, f.Col) == (row, col))?.Unit;

    [Fact]
    public void AKnownChampionKeepsItsNameWhenTheLookGetsUnclear()
    {
        var k = new Kader();
        k.Lies(Bild([.. Rest, F(2, 0, 2, ["da_bluebuff"], ("kayn", .94))]), R, Nichts);
        for (int i = 0; i < 10; i++) Assert.Equal("kayn", Wer(k.Lies(Bild([.. Rest, F(2, 0, 2, ["da_bluebuff"], ("kayn", .3), ("olaf", .25))]), Runde.Parse("3-3")!, Nichts), 2, 0));
    }

    [Fact]
    public void ManyUnclearLooksAddUpToOneName()
    {
        var k = new Kader();
        string? name = "?";
        foreach (var r in new[] { "3-1", "3-2", "3-3", "3-5" })
            for (int i = 0; i < 4; i++) name = Wer(k.Lies(Bild([.. Rest, F(3, 2, 1, [], ("briar", .35), ("olaf", .12), ("kayn", .1))]), Runde.Parse(r)!, Nichts), 3, 2);
        Assert.Equal("briar", name);
    }

    [Fact]
    public void OneWrongLookDoesNotRenameAChampion()
    {
        var k = new Kader();
        foreach (var r in new[] { "3-1", "3-2" })
            for (int i = 0; i < 4; i++) k.Lies(Bild([.. Rest, F(3, 2, 1, [], ("camille", .9))]), Runde.Parse(r)!, Nichts);
        Assert.Equal("camille", Wer(k.Lies(Bild([.. Rest, F(3, 2, 1, [], ("katarina", .55), ("camille", .3))]), R, Nichts), 3, 2));
    }

    [Fact]
    public void AClearlyDifferentChampionInTheSamePlaceIsNew()
    {
        var k = new Kader();
        foreach (var r in new[] { "3-1", "3-2" })
            for (int i = 0; i < 6; i++) k.Lies(Bild([.. Rest, F(3, 2, 1, [], ("lillia", .95))]), Runde.Parse(r)!, Nichts);
        var getauscht = k.Lies(Bild([.. Rest, F(3, 2, 1, [], ("neeko", .85), ("lillia", .02)), F(3, 6, 1, [], ("lillia", .4), ("yunara", .3))]), R, Nichts);
        Assert.Equal(("neeko", "lillia"), (Wer(getauscht, 3, 2), Wer(getauscht, 3, 6)));
    }

    [Fact]
    public void AChampionKeepsItsNameWhenItMoves()
    {
        var k = new Kader();
        for (int i = 0; i < 3; i++) k.Lies(Bild([.. Rest, F(2, 0, 2, ["da_bluebuff", "da_warmogsarmor"], ("kayn", .9))]), R, Nichts);
        Assert.Equal("kayn", Wer(k.Lies(Bild([.. Rest, F(3, 6, 2, ["da_bluebuff", "da_warmogsarmor"], ("kayn", .3), ("olaf", .28))]), R, Nichts), 3, 6));
    }

    [Fact]
    public void ACoveredChampionStaysForAMomentAndThenGoes()
    {
        var k = new Kader();
        for (int i = 0; i < 3; i++) k.Lies(Bild([.. Rest, F(2, 0, 1, [], ("kayn", .9))]), R, Nichts);
        Assert.Equal("kayn", Wer(k.Lies(Bild(Rest), R, Nichts), 2, 0));
        GegnerBild b = Bild(Rest);
        for (int i = 0; i < 8; i++) b = k.Lies(Bild(Rest), R, Nichts);
        Assert.Null(Wer(b, 2, 0));
    }

    [Fact]
    public void NothingIsAddedWhenTheBoardIsFull()
    {
        var k = new Kader();
        for (int i = 0; i < 3; i++) k.Lies(Bild([.. Rest, F(2, 0, 1, [], ("kayn", .9))]), R, Nichts);
        Assert.Null(Wer(k.Lies(Bild(Rest), R, Nichts with { Level = 3 }), 2, 0));
    }

    [Fact]
    public void WhatWasBoughtSettlesAnUnclearLook()
    {
        var unklar = Bild([.. Rest, F(3, 2, 1, [], ("briar", .3), ("olaf", .3))]);
        Assert.Null(Wer(new Kader().Lies(unklar, R, Nichts), 3, 2));
        Assert.Equal("olaf", Wer(new Kader().Lies(unklar, R, Nichts with { Kopien = new Dictionary<string, int> { ["olaf"] = 1 } }), 3, 2));
    }

    [Fact]
    public void TheRightClickWinsOverEverythingSeenBefore()
    {
        var k = new Kader();
        foreach (var r in new[] { "3-1", "3-2" })
            for (int i = 0; i < 5; i++) k.Lies(Bild([.. Rest, F(3, 3, 1, [], ("kayn", .95))]), Runde.Parse(r)!, Nichts);
        var gesagt = F(3, 3, 1, [], ("kayn", .95)) with { Unit = "yone", Sicher = Kader.Gewiss };
        Assert.Equal("yone", Wer(k.Lies(Bild([.. Rest, gesagt]), R, Nichts), 3, 3));
        Assert.Equal("yone", Wer(k.Lies(Bild(Rest), R, Nichts), 3, 3));
    }

    [Fact]
    public void AnotherPlayersBoardDoesNotChangeTheMemory()
    {
        var k = new Kader();
        for (int i = 0; i < 3; i++) k.Lies(Bild(Rest), R, Nichts);
        k.Lies(Bild(F(3, 0, 2, [], ("ahri", .95)), F(3, 1, 2, [], ("zoe", .95)), F(0, 0, 2, [], ("sett", .95)), F(0, 6, 1, [], ("bard", .95))), R, Nichts);
        Assert.Equal("amumu", Wer(k.Lies(Bild(F(0, 3, 1, [], ("amumu", .3), ("zac", .3)), Rest[1], Rest[2]), R, Nichts), 0, 3));
    }

    [Fact]
    public void ANameWithoutOtherCandidatesCounts()
    {
        var k = new Kader();
        LeserFigur[] brett = [new("zoe", 2, [], 3, 2, .8), new("taric", 1, [], 0, 3, .97), new("gnar", 2, [], 0, 2, .97)];
        GegnerBild Mit(LeserFigur[] b) => Bild(b) with { Bank = [new BankFigur("jinx", 1, [], 4, .7)] };
        var b = k.Lies(Mit(brett), R, Nichts);
        Assert.Equal(["zoe", "taric", "gnar"], b.Eigene.Select(f => f.Unit));
        Assert.Equal("jinx", b.Bank[0].Unit);
        for (int i = 0; i < 4; i++) k.Lies(Mit(brett), R, Nichts);
        Assert.Equal("ahri", Wer(k.Lies(Mit([brett[0] with { Unit = "ahri", Sicher = Kader.Gewiss }, .. brett[1..]]), R, Nichts), 3, 2));
    }
}
