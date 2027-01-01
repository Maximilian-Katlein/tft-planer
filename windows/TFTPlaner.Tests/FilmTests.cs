using Xunit;

namespace TFTPlaner.Tests;

public sealed class FilmTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 20, 0, 0);

    private static RundenNotiz Notiz(int stage, int round, double sekunden) =>
        new() { Stage = stage, Round = round, Zeit = Start.AddSeconds(sekunden), Comp = new CompKopf("c", "c", null) };

    private static Mitschnitt Gefilmt()
    {
        var runden = Uebungspartie.Verlauf.Select((s, i) =>
        {
            var r = Runde.Parse(s.Runde)!;
            var n = Notiz(r.Stage, r.Round, i * 170);
            return i % 2 == 0 ? n with { KampfAb = n.Zeit.AddSeconds(40), KampfBis = n.Zeit.AddSeconds(70) } : n;
        }).ToList();
        return new Mitschnitt("m", runden) { Filme = [new FilmTeil("a.mp4", runden[0].Zeit), new FilmTeil("b.mp4", runden[6].Zeit.AddSeconds(-10))] };
    }

    [Fact]
    public void SzeneJeKampfrunde()
    {
        var m = Gefilmt();
        var sz = FilmBilder.Szenen(m);
        Assert.Equal(m.Runden.Count(r => r.Stage >= 2 && r.Round != 4), sz.Count);
        var erste = m.Runden.First(r => r.KampfAb is not null);
        var s = sz.First(x => x.Runde == erste.Id());
        Assert.Equal(erste.Zeit.AddSeconds(35), s.Vorher);
        Assert.Equal(erste.Zeit.AddSeconds(61), s.Kampf);
    }

    [Fact]
    public void ZeitTrifftDenRichtigenTeil()
    {
        var m = Gefilmt();
        Assert.Equal(m.Filme[1], FilmBilder.Stelle(m.Filme[1].Beginn.AddSeconds(5), m.Filme)?.Teil);
        Assert.Null(FilmBilder.Stelle(m.Filme[0].Beginn.AddSeconds(-1), m.Filme));
    }

    [Fact]
    public void FehlendesVideoFaelltAufRundenbilderZurueck() =>
        Assert.Null(FilmBilder.Boegen(Gefilmt(), System.IO.Path.GetTempPath() + Guid.NewGuid().ToString("N")));

    [Fact]
    public void OhneBrauchbaresVideoKommenDieRundenbilder()
    {
        var ordner = System.IO.Directory.CreateTempSubdirectory("tft-bogen").FullName;
        void Foto(string name, SkiaSharp.SKColor farbe)
        {
            using var b = new SkiaSharp.SKBitmap(320, 180);
            b.Erase(farbe);
            using var d = b.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(ordner, name), d.ToArray());
        }
        Foto("gut.jpg", new(30, 160, 60));
        Foto("schwarz.jpg", new(0, 0, 0));
        var m = Gefilmt();
        var kampfrunden = m.Runden.Select((r, i) => r with { Bild = i % 2 == 0 ? "gut.jpg" : "schwarz.jpg", KampfBild = null }).ToList();
        var bogen = FilmBilder.Boegen(m with { Runden = kampfrunden }, ordner, n => System.IO.Path.Combine(ordner, n))!;
        Assert.Contains("KEIN BILD", bogen.Text);
        foreach (var s in FilmBilder.Szenen(m)) Assert.Equal(kampfrunden.Any(r => r.Id() == s.Runde && r.Bild == "gut.jpg"), bogen.Text.Contains(s.Runde));
        using var blatt = SkiaSharp.SKBitmap.Decode(bogen.Jpegs[0]);
        for (int y = 20; y < blatt.Height; y += 97)
            for (int x = 20; x < blatt.Width; x += 97) Assert.True(blatt.GetPixel(x, y) is var c && c.Red + c.Green + c.Blue > 60, $"{x},{y}");
        Assert.Null(FilmBilder.Boegen(m with { Runden = kampfrunden.Select(r => r with { Bild = "schwarz.jpg" }).ToList() }, ordner, n => System.IO.Path.Combine(ordner, n)));
        System.IO.Directory.Delete(ordner, true);
    }

    [Fact]
    public void MasseGeradeUndBegrenzt()
    {
        Assert.Equal((1920, 1200), FilmAufnahme.Masse(1440, 900, 2));
        Assert.Equal((1280, 720), FilmAufnahme.Masse(1281, 721));
        Assert.Equal((1280, 720), FilmAufnahme.Masse(2560, 1440, hoechstens: 1280));
    }

    [Fact]
    public void SehrLangePartieBleibtBegrenzt()
    {
        var lang = new Mitschnitt("l", Enumerable.Range(0, 60).Select(i => Notiz(2 + i / 7, 1 + i % 7, i * 40)).ToList());
        Assert.Equal(FilmBilder.MaxRunden, FilmBilder.Szenen(lang).Count);
    }
}
