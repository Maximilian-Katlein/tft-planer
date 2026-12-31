using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class GegnerSeherTests
{
    private const int Breite = 1920, Hoehe = 1080;

    private static readonly Farbpunkt Grund = new(90, 90, 100), Schwarz = new(10, 10, 12), Gruen = new(40, 200, 50), Rot = new(200, 40, 40),
        Gold = new(160, 120, 50), Weiss = new(230, 230, 230), Tuerkis = new(60, 210, 200), Silber = new(150, 165, 180);

    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-seher-" + Guid.NewGuid().ToString("N")));

    private sealed class Bild
    {
        public readonly Farbpunkt[] Punkte = new Farbpunkt[Breite * Hoehe];

        public Bild() => Array.Fill(Punkte, Grund);

        public Bild Flaeche(int x, int y, int b, int h, Farbpunkt farbe)
        {
            for (int yy = y; yy < y + h; yy++)
                for (int xx = x; xx < x + b; xx++)
                    Punkte[yy * Breite + xx] = farbe;
            return this;
        }

        public Bild Balken(int x, int y, Farbpunkt farbe, int laenge = 60)
        {
            Flaeche(x - 6, y - 4, 74, 9, Schwarz);
            return Flaeche(x, y, laenge, 4, farbe);
        }

        public Bild Restzeit(int hell)
        {
            Flaeche(742, 43, 434, 11, Schwarz);
            return Flaeche(742, 43, hell, 11, Tuerkis);
        }

        public Bild Listenrahmen(ListenLeser.Lage lage)
        {
            for (int k = 0; k < 8; k++)
            {
                Flaeche(1826, lage.Mitte(k) - 11, 20, 1, Gold);
                Flaeche(1826, lage.Mitte(k) + 10, 20, 1, Gold);
            }
            return this;
        }

        public Bild Schwerter(int mitte)
        {
            Flaeche(1831, mitte + 12, 19, 16, Schwarz);
            for (int y = 0; y < 10; y++) Flaeche(1835 + y / 2, mitte + 14 + y, 5, 1, Weiss);
            return this;
        }

        public Bild Punktreihe(int mitte)
        {
            Flaeche(1831, mitte + 12, 19, 16, Schwarz);
            for (int k = 0; k < 3; k++) Flaeche(1833 + k * 5, mitte + 19, 2, 2, Weiss);
            return this;
        }

        public ItemLeser.Pixel Px => new(Punkte, Breite, Hoehe);

        public Pixelbild Als()
        {
            var aus = new Pixelbild(Breite, Hoehe, Grund);
            Punkte.CopyTo(aus.Punkte);
            return aus;
        }
    }

    [Fact]
    public void LifeBarsNeedADarkFrame()
    {
        var bild = new Bild().Balken(870, 355, Gruen).Balken(934, 288, Rot, 40).Flaeche(500, 500, 60, 4, Gruen);

        Assert.Equal([new GegnerLeser.Balken(870, 355, 60)], GegnerLeser.Lebensbalken(bild.Px, false));
        Assert.Equal([new GegnerLeser.Balken(934, 288, 40)], GegnerLeser.Lebensbalken(bild.Px, true));
    }

    [Fact]
    public void TheHelmetTellsWhetherTheBoardHasRoom()
    {
        static bool? Mit(Farbpunkt helm)
        {
            var bild = new Bild();
            foreach (var (x, y, innen) in FreiLeser.Punkte)
                if (innen) bild.Punkte[y * Breite + x] = helm;
            return FreiLeser.Frei(bild.Px);
        }

        Assert.False(Mit(new Farbpunkt(50, 50, 58)));
        Assert.True(Mit(new Farbpunkt(80, 130, 230)));
        Assert.Null(FreiLeser.Frei(new Bild().Px));
    }

    [Fact]
    public void BarPositionsLandOnTheirHexes()
    {
        var bild = new Bild().Balken(510, 355, Gruen).Balken(933, 588, Gruen).Balken(934, 288, Rot);

        var figuren = GegnerLeser.Figuren(bild.Px);

        Assert.Equal([(false, 0, 0), (false, 3, 3), (true, 0, 3)], figuren.Select(f => (f.Rot, f.Row, f.Col)).ToArray());
        Assert.All(figuren, f => Assert.True(f.Abstand < 1));
        Assert.Equal((3, 6), GegnerLeser.Feld(566, 111, true) is { } hinten ? (hinten.Row, hinten.Col) : default);
        Assert.Null(GegnerLeser.Feld(300, 700, false));
    }

    [Fact]
    public void AStartPictureNeedsBothBoardsAtRestWithFullEnemyBars()
    {
        static GegnerFigur F(bool rot, double abstand = 3, int fuellung = 60) => new(0, 0, rot, 0, 0, abstand, fuellung);
        var ruhig = new[] { F(true), F(true), F(true), F(false), F(false), F(false) };

        Assert.True(GegnerLeser.AufStart(ruhig));
        Assert.False(GegnerLeser.AufStart(ruhig.Skip(1).ToList()));
        Assert.False(GegnerLeser.AufStart([F(true, fuellung: 30), F(true), F(true), F(false), F(false), F(false)]));
        Assert.False(GegnerLeser.AufStart([F(true), F(true), F(true), F(false, 25), F(false), F(false)]));
    }

    [Fact]
    public void ThePlayerListIsFoundByItsGoldFrames()
    {
        var lage = new ListenLeser.Lage(200, 3);
        var bild = new Bild().Listenrahmen(lage);

        var gefunden = ListenLeser.Finde(bild.Px)!.Value;
        Assert.InRange(gefunden.Basis, 198, 202);
        Assert.Equal(3, gefunden.Eigen);
        Assert.Null(ListenLeser.Finde(new Bild().Px));
    }

    [Fact]
    public void CrossedSwordsAndDotsAreToldApart()
    {
        var bild = new Bild().Schwerter(300).Punktreihe(460).Px;

        var schwerter = ListenLeser.Zeile(bild, 300);
        var punkte = ListenLeser.Zeile(bild, 460);
        var leer = ListenLeser.Zeile(bild, 620);

        Assert.True(schwerter.Marke);
        Assert.False(schwerter.Punkte);
        Assert.True(punkte.Punkte);
        Assert.False(punkte.Marke);
        Assert.False(leer.Marke || leer.Punkte || leer.Fahne);
    }

    [Fact]
    public void TheTimerBarGivesTheRemainingShare()
    {
        Assert.Equal(217 / 434.0, ListenLeser.Restzeit(new Bild().Restzeit(217).Px)!.Value, 6);
        Assert.Null(ListenLeser.Restzeit(new Bild().Px));
    }

    [Fact]
    public void WordsBecomePiecesSplitAtWideGaps()
    {
        HudZeile[] gelesen =
        [
            new("Big Dingus 42", Hoehe: 0.02),
            new("Dingus", 0.30, 0.5, true, 0.02, 0.2),
            new("Big", 0.14, 0.5, true, 0.02, 0.08),
            new("42", 0.95, 0.5, true, 0.02, 0.06)
        ];

        var zeilen = ListenLeser.Zeilenweise(gelesen, 300, 660);
        var stuecke = ListenLeser.Stuecke(zeilen, 1560, 160);

        Assert.Equal(["Big Dingus", "42"], stuecke.Select(s => s.Text).ToArray());
        Assert.Equal(1560 + 30, stuecke[0].Links, 6);
        Assert.Equal(1560 + 120, stuecke[0].Rechts, 6);
        Assert.Equal(160 + 330, stuecke[0].Y, 6);
    }

    [Fact]
    public void ListRowsTakeNameHealthAndMarkFromTheirHeight()
    {
        var lage = new ListenLeser.Lage(200, 1);
        var bild = new Bild().Listenrahmen(lage).Schwerter(lage.Mitte(0)).Schwerter(lage.Mitte(1));
        OcrStueck[] worte =
        [
            new("Nordlicht 7", 1650, 1760, lage.Mitte(0) + 3),
            new("86", 1800, 1830, lage.Mitte(0) - 2),
            new("Du", 1700, 1730, lage.Mitte(1)),
            new("Kupfer", 1640, 1720, lage.Mitte(2)),
            new("104", 1800, 1832, lage.Mitte(2)),
            new("55", 1700, 1720, lage.Mitte(3))
        ];

        var liste = ListenLeser.Zeilen(bild.Px, lage, worte);

        Assert.Equal(8, liste.Count);
        Assert.Equal(new ListenZeile("Nordlicht", 86, true, false), liste[0]);
        Assert.Equal(new ListenZeile("Du", null, false, true), liste[1]);
        Assert.Equal(new ListenZeile("Kupfer", null, false, false), liste[2]);
        Assert.Equal(new ListenZeile("", null, false, false), liste[3]);
    }

    [Fact]
    public void StarsAreReadFromRedBarsOnlyWhenAsked()
    {
        var bild = new Bild().Balken(900, 400, Rot).Flaeche(879, 394, 9, 8, Silber);
        var leser = new ItemLeser(new ItemBuch([]), k => k);

        var gegner = leser.LiesAusruestung(bild.Px, 900, 400, true);
        var eigene = leser.LiesAusruestung(bild.Px, 900, 400, false);

        Assert.Equal(2, gegner.Sterne);
        Assert.Null(eigene.Sterne);
        Assert.Empty(gegner.Items);
        Assert.Equal(0, gegner.Unbekannt);
    }

    [Fact]
    public void TheFigureCropIsResampledAroundTheBar()
    {
        var bild = new Bild().Flaeche(0, 0, Breite, Hoehe, new Farbpunkt(255, 102, 0));
        var ziel = new float[3 * FigurenNetz.Seite * FigurenNetz.Seite];

        FigurenNetz.Ausschnitt(bild.Px, new GegnerFigur(800, 400, false, 0, 0, 0, 60), ziel);

        int flaeche = FigurenNetz.Seite * FigurenNetz.Seite, mitte = 64 * FigurenNetz.Seite + 64;
        Assert.Equal(1, ziel[mitte], 5);
        Assert.Equal(0.4f, ziel[flaeche + mitte], 5);
        Assert.Equal(0, ziel[2 * flaeche + mitte], 5);

        FigurenNetz.Ausschnitt(bild.Px, new GegnerFigur(10, 1070, false, 0, 0, 0, 60), ziel);
        Assert.Equal(0, ziel[0]);
        Assert.Equal(0, ziel[flaeche - 1]);
        Assert.Equal(1, ziel[40], 5);
    }

    [Fact]
    public void TheStarCropIsCentredOnZeroAndBlackOutsideThePicture()
    {
        var bild = new Bild().Flaeche(0, 0, Breite, Hoehe, new Farbpunkt(255, 0, 51));
        var ziel = new float[3 * FigurenNetz.SternHoehe * FigurenNetz.SternBreite];
        int ebene = FigurenNetz.SternHoehe * FigurenNetz.SternBreite;

        FigurenNetz.Sternfeld(bild.Px, new GegnerFigur(20, 400, false, 0, 0, 0, 60), ziel);

        Assert.Equal(-0.5f, ziel[0]);
        Assert.Equal(0.5f, ziel[17]);
        Assert.Equal(-0.5f, ziel[ebene + 17]);
        Assert.Equal(-0.3f, ziel[2 * ebene + 17], 5);
    }

    [Fact]
    public void TheGlanceTellsThePhases()
    {
        static GegnerBlick Blick(Bild b) => GegnerSeher.Blick(b.Px, GegnerLeser.Figuren(b.Px));
        var lage = new ListenLeser.Lage(200, 3);

        Assert.Equal(new GegnerBlick(GegnerPhase.Unklar, 0, false), Blick(new Bild()));
        Assert.Equal(new GegnerBlick(GegnerPhase.Unklar, 0), Blick(new Bild().Restzeit(300)));
        Assert.Equal(new GegnerBlick(GegnerPhase.Planung, 0), Blick(new Bild().Restzeit(300).Listenrahmen(lage)));
        Assert.Equal(new GegnerBlick(GegnerPhase.Planung, 0), Blick(new Bild().Restzeit(40).Listenrahmen(lage)));
        Assert.Equal(new GegnerBlick(GegnerPhase.PlanungEnde, 0), Blick(new Bild().Restzeit(40).Listenrahmen(lage).Schwerter(lage.Mitte(0))));
        Assert.Equal(new GegnerBlick(GegnerPhase.Kampf, 0), Blick(new Bild().Listenrahmen(lage).Punktreihe(lage.Mitte(0)).Punktreihe(lage.Mitte(1))));
        var kampf = Blick(new Bild().Restzeit(300).Balken(934, 288, Rot).Balken(814, 288, Rot).Balken(1054, 288, Rot));
        Assert.Equal((GegnerPhase.Kampf, 3, false), (kampf.Phase, kampf.RoteBalken, kampf.Start));
        Assert.Equal([814, 934, 1054], kampf.Rote.Select(p => p.X).Order());
    }

    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(3840, 2160)]
    [InlineData(1600, 900)]
    [InlineData(1279, 719)]
    public void TheGlanceRegionsMatchTheFullResample(int breite, int hoehe)
    {
        var zufall = new Random(7);
        using var quelle = new Pixelbild(breite, hoehe, Grund);
        foreach (ref var p in quelle.Punkte) p = new Farbpunkt((byte)zufall.Next(256), (byte)zufall.Next(256), (byte)zufall.Next(256));
        using var ganz = quelle.Skaliert(Breite, Hoehe, Abtastung.Dreieck);
        var teile = new Farbpunkt[Breite * Hoehe];

        quelle.Felder(quelle.Bounds, Breite, Hoehe, GegnerSeher.Blickfelder, teile);

        foreach (var feld in GegnerSeher.Blickfelder)
            for (int y = feld.Top; y < feld.Bottom; y++)
                Assert.True(ganz.Punkte.Slice(y * Breite + feld.X, feld.Width).SequenceEqual(teile.AsSpan(y * Breite + feld.X, feld.Width)), $"Zeile {y}");
    }

    [Fact]
    public void WithoutModelsThereIsNoReader() =>
        Assert.Null(GegnerSeher.Lade(Path.Combine(Path.GetTempPath(), "tft-planer-ohne-netz-" + Guid.NewGuid().ToString("N")), () => Store.ItemLeser, [], _ => []));

    [Fact]
    public void TheShippedModelsReadASyntheticBoard()
    {
        var seher = GegnerSeher.Lade(Path.Combine(AppContext.BaseDirectory, "Resources", "stellung"), () => Store.ItemLeser, ["Nordlicht"],
            teil => teil.Width == ListenLeser.Liste.Width ? [[new Wort("Kupfer", 80, 36, 60, 14)], [new Wort("Nordlicht", 80, 116, 70, 14)]] : [])!;
        var lage = new ListenLeser.Lage(200, 3);
        var figuren = new Bild().Restzeit(300).Listenrahmen(lage).Balken(870, 355, Gruen).Balken(934, 288, Rot);
        using var bild = figuren.Als();

        var blick = seher.Blick(bild, NormRect.Full);
        var gelesen = seher.Lies(bild, NormRect.Full, true, true)!;
        var nurEigene = seher.Lies(bild, NormRect.Full, true, false)!;
        using var leer = new Pixelbild(Breite, Hoehe, Grund);

        Assert.Equal(new GegnerBlick(GegnerPhase.Planung, 1), blick);
        Assert.All(gelesen.Eigene, f => Assert.Equal((0, 3), (f.Row, f.Col)));
        Assert.All(gelesen.Gegner, f => Assert.Equal((0, 3), (f.Row, f.Col)));
        Assert.Equal(["Kupfer", "", "", "", "", "", "", ""], gelesen.Liste.Select(z => z.Name).ToArray());
        Assert.False(gelesen.Startbild);
        Assert.Empty(nurEigene.Gegner);
        Assert.Empty(nurEigene.Liste);
        Assert.Null(seher.Lies(leer, NormRect.Full, true, true));
        Assert.False(seher.Blick(leer, NormRect.Full).ImSpiel);
    }
}
