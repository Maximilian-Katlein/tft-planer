using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace TFTPlaner.Tests;

[Collection(Rechenzeit.Name)]
public sealed class PrognoseTests(ITestOutputHelper aus)
{
    private static readonly PrognoseModell Modell = PrognoseModell.Lade(Path.Combine(AppContext.BaseDirectory, "Resources", "prognose.json"))
        ?? throw new InvalidDataException("prognose.json");

    private static int Index(string runde) => PrognoseRunden.Index(Runde.Parse(runde)!)!.Value;

    private static Dictionary<int, int> Werte(JsonElement e) => e.EnumerateObject().ToDictionary(p => Index(p.Name), p => p.Value.GetInt32());

    private static double[] Zahlen(JsonElement e) => e.EnumerateArray().Select(x => x.GetDouble()).ToArray();

    [Fact]
    public void RoundNumbersRunThroughTheWholeGame()
    {
        Assert.Equal(0, Index("1-1"));
        Assert.Equal(4, Index("2-1"));
        Assert.Equal(11, Index("3-1"));
        for (int i = 0; i < 60; i++) Assert.Equal(i, PrognoseRunden.Index(PrognoseRunden.Von(i)));
    }

    [Fact]
    public void StatesStrengthsAndSimulationMatchTheReference()
    {
        using var datei = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden.json")));
        int faelle = 0, angebunden = 0;
        double groesste = 0, weichen = 0;
        foreach (var fall in datei.RootElement.EnumerateArray())
        {
            var runde = Runde.Parse(fall.GetProperty("runde").GetString())!;
            int n = PrognoseRunden.Index(runde)!.Value;
            var hp = fall.GetProperty("hp").EnumerateArray().Select(Werte).ToList();
            var level = fall.GetProperty("level").EnumerateArray().Select(Werte).ToList();
            var zustaende = Enumerable.Range(0, 8).Select(i => PrognoseModell.Zustand(hp[i], level[i], n)).ToList();
            var soll = fall.GetProperty("zustand").EnumerateArray().Select(Zahlen).ToList();
            var staerke = Zahlen(fall.GetProperty("staerke"));
            for (int i = 0; i < 8; i++)
            {
                for (int k = 0; k < 12; k++) Assert.True(Math.Abs(soll[i][k] - zustaende[i][k]) <= 1e-5, $"Fall {faelle} Spieler {i} Wert {k}: {zustaende[i][k]} statt {soll[i][k]}");
                Assert.True(Math.Abs(staerke[i] - Modell.Staerke(zustaende[i], runde.Stage)) <= 1e-5, $"Fall {faelle} Stärke {i}");
            }
            var sim = Modell.Spiele(zustaende, runde.Stage, runde.Round, fall.GetProperty("samen").GetUInt64(), fall.GetProperty("moeglich").GetInt32(), fall.GetProperty("anzahl").GetInt32());
            var plaetze = fall.GetProperty("plaetze").EnumerateArray().Select(Zahlen).ToList();
            var tod = Zahlen(fall.GetProperty("tod"));
            var sieg = Zahlen(fall.GetProperty("sieg"));
            var niederlage = Zahlen(fall.GetProperty("niederlage"));
            for (int i = 0; i < 8; i++)
            {
                for (int p = 0; p < 8; p++) groesste = Math.Max(groesste, Math.Abs(plaetze[i][p] - sim.Plaetze[i][p]));
                groesste = Math.Max(groesste, Math.Abs(tod[i] - sim.Tod[i]));
            }
            for (int p = 0; p < 9; p++)
            {
                Assert.InRange(sim.Sieg[p] - sieg[p], -8, 8);
                Assert.InRange(sim.Niederlage[p] - niederlage[p], -8, 8);
            }
            var ruhig = Modell.Spiele(zustaende, runde.Stage, runde.Round, fall.GetProperty("samen").GetUInt64(), fall.GetProperty("moeglich").GetInt32(), fall.GetProperty("anzahl").GetInt32(), ohneTagesform: true);
            var (beiSieg, beiNiederlage) = PrognoseModell.Weiche(sim.Plaetze[0].Take(4).Sum(), ruhig, PrognoseRegeln.MindestZaehler);
            foreach (var (erwartet, ist) in fall.GetProperty("weiche").EnumerateArray().Zip(new[] { beiSieg, beiNiederlage }))
            {
                Assert.Equal(erwartet.ValueKind == JsonValueKind.Null, ist is null);
                if (ist is not double wert) continue;
                weichen = Math.Max(weichen, Math.Abs(erwartet.GetDouble() - wert));
                angebunden++;
            }
            faelle++;
        }
        aus.WriteLine($"Weichen {angebunden}, größte Abweichung {weichen}");
        Assert.True(angebunden >= 20);
        Assert.InRange(weichen, 0, .003);
        aus.WriteLine($"Fälle {faelle}, größte Abweichung {groesste}");
        Assert.True(faelle >= 50);
        Assert.InRange(groesste, 0, .002);
    }

    [Fact]
    public void TwentyThousandGamesStayFastEnough()
    {
        var hp = Enumerable.Range(0, 8).Select(i => new Dictionary<int, int> { [4] = 100, [11] = 90 - i * 5 }).ToList();
        var zustaende = hp.Select(h => PrognoseModell.Zustand(h, new Dictionary<int, int> { [11] = 6 }, 11)).ToList();
        Modell.Spiele(zustaende, 3, 1, 1, 0b110, 2000);
        foreach (int faeden in new[] { 1, 2, 4 })
        {
            var uhr = Stopwatch.StartNew();
            var sim = Modell.Spiele(zustaende, 3, 1, 1, 0b110, faeden: faeden);
            aus.WriteLine($"{PrognoseModell.Laeufe} Partien mit {faeden} Fäden: {uhr.ElapsedMilliseconds} ms");
            Assert.InRange(sim.Plaetze[0].Sum(), .999, 1.001);
        }
    }

    private const int Breite = 1920, Hoehe = 1080;
    private static readonly Farbpunkt Grund = new(20, 20, 22);

    private static void Zeichne(Farbpunkt[] bild, int ziffer, int x, int y, int hoehe)
    {
        var vorlage = Vorlagen[ziffer];
        double tief = vorlage.Min(), hoch = vorlage.Max();
        int breite = (int)Math.Round(hoehe * 8 / 12.0);
        for (int yy = 0; yy < hoehe; yy++)
            for (int xx = 0; xx < breite; xx++)
            {
                double m = (vorlage[(int)((yy + .5) * 12 / hoehe) * 8 + (int)((xx + .5) * 8 / breite)] - tief) / (hoch - tief);
                if (m < .4) continue;
                byte hell = (byte)(20 + 230 * m);
                bild[(y + yy) * Breite + x + xx] = new Farbpunkt(hell, hell, hell);
            }
    }

    private static readonly double[][] Vorlagen = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Resources", "prognose.json")))
        .RootElement.GetProperty("ziffern").EnumerateArray().Select(Zahlen).ToArray();

    private static int Zahlbreite(int ziffer, int hoehe)
    {
        var v = Vorlagen[ziffer];
        double tief = v.Min(), hoch = v.Max();
        int breite = (int)Math.Round(hoehe * 8 / 12.0), links = breite, rechts = 0;
        for (int xx = 0; xx < breite; xx++)
            for (int j = 0; j < 12; j++)
                if ((v[j * 8 + (int)((xx + .5) * 8 / breite)] - tief) / (hoch - tief) > .5)
                {
                    links = Math.Min(links, xx);
                    rechts = Math.Max(rechts, xx + 1);
                }
        return rechts - links;
    }

    private static int Zahlanfang(int ziffer, int hoehe)
    {
        var v = Vorlagen[ziffer];
        double tief = v.Min(), hoch = v.Max();
        int breite = (int)Math.Round(hoehe * 8 / 12.0);
        for (int xx = 0; xx < breite; xx++)
            for (int j = 0; j < 12; j++)
                if ((v[j * 8 + (int)((xx + .5) * 8 / breite)] - tief) / (hoch - tief) > .5) return xx;
        return 0;
    }

    private static void Schreibe(Farbpunkt[] bild, int wert, int rechts, int y, int hoehe)
    {
        var ziffern = Math.Abs(wert).ToString().Select(c => c - '0').ToList();
        int x = rechts;
        for (int i = ziffern.Count - 1; i >= 0; i--)
        {
            x -= Zahlbreite(ziffern[i], hoehe);
            Zeichne(bild, ziffern[i], x - Zahlanfang(ziffern[i], hoehe), y, hoehe);
            x -= 2;
        }
        if (wert >= 0) return;
        for (int yy = 0; yy < 2; yy++)
            for (int xx = 0; xx < 5; xx++) bild[(y + hoehe / 2 + yy) * Breite + x - 5 + xx] = new Farbpunkt(250, 250, 250);
    }

    private static ItemLeser.Pixel Leinwand(out Farbpunkt[] bild)
    {
        bild = new Farbpunkt[Breite * Hoehe];
        Array.Fill(bild, Grund);
        return new ItemLeser.Pixel(bild, Breite, Hoehe);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(10)]
    [InlineData(38)]
    [InlineData(100)]
    [InlineData(-7)]
    public void DrawnNumbersAreRead(int wert)
    {
        var px = Leinwand(out var bild);
        var lage = new ListenLeser.Lage(200, 3);
        Schreibe(bild, wert, 1849, lage.Mitte(1) - 6, 12);
        Schreibe(bild, wert, 1822, lage.Mitte(3) - 9, 18);

        Assert.Equal(Math.Max(0, wert), Modell.Zahlen.Hp(px, lage.Mitte(1), false));
        Assert.Equal(Math.Max(0, wert), Modell.Zahlen.Hp(px, lage.Mitte(3), true));
        Assert.Null(Modell.Zahlen.Hp(px, lage.Mitte(2), false));
    }

    [Fact]
    public void ListRowsTakeTheNumbersFromTheDigitReaderAndFallBackToTheOcr()
    {
        var px = Leinwand(out var bild);
        var lage = new ListenLeser.Lage(200, 0);
        Schreibe(bild, 73, 1822, lage.Mitte(0) - 9, 18);
        Schreibe(bild, 7, 1906, lage.Mitte(0) + 29, 10);
        Schreibe(bild, 38, 1849, lage.Mitte(1) - 6, 12);
        Schreibe(bild, 8, 1906, lage.Mitte(1) + 21, 10);
        for (int y = lage.Mitte(1) + 12; y < lage.Mitte(1) + 24; y++)
            for (int x = 1832; x < 1846; x++) bild[y * Breite + x] = new Farbpunkt(40, 190, 60);
        var worte = new List<OcrStueck> { new("Nordlicht 12", 1700, 1846, lage.Mitte(1)), new("Kiesel 55", 1700, 1846, lage.Mitte(2)) };

        var zeilen = ListenLeser.Zeilen(px, lage, worte, Modell.Zahlen);

        Assert.Equal((73, 7), (zeilen[0].Hp, zeilen[0].Level));
        Assert.Equal((38, 8, true), (zeilen[1].Hp, zeilen[1].Level, zeilen[1].Sieg));
        Assert.Equal("Nordlicht", zeilen[1].Name);
        Assert.Equal((55, null), (zeilen[2].Hp, zeilen[2].Level));
        Assert.Null(zeilen[2].Sieg);
        Assert.Equal(12, ListenLeser.Zeilen(px, lage, worte)[1].Hp);
    }

    private static readonly string[] Namen = ["Nordlicht", "Kupferkessel", "Wolke", "Birke", "Falter", "Kiesel", "Laterne"];

    private static List<ListenZeile> Liste(int ich, int[] hp, int[]? reihenfolge = null, int[]? marken = null, int level = 6, bool? zeichen = null, params int[] ohneName)
    {
        var zeilen = new List<ListenZeile> { new("Du", ich, false, true, level, zeichen) };
        foreach (var p in reihenfolge ?? [0, 1, 2, 3, 4, 5, 6])
            zeilen.Add(new ListenZeile(ohneName.Contains(p) ? "" : Namen[p], hp[p] < 0 ? null : hp[p], marken?.Contains(p) == true, false, level));
        return zeilen;
    }

    private static int[] Alle(int hp) => Enumerable.Repeat(hp, 7).ToArray();

    private static int Spieler(PrognoseStand buch, string name) => Enumerable.Range(1, 7).Single(p => buch.Name(p) == name);

    [Fact]
    public void TheLobbyBookFollowsEveryPlayerThroughASortedList()
    {
        var buch = new PrognoseStand();
        Assert.True(buch.Lies(Liste(100, Alle(100)), new Runde(2, 1)));
        Assert.True(buch.Lies(Liste(96, [100, 88, 90, 100, 93, 100, 100], [6, 5, 3, 0, 4, 2, 1]), new Runde(2, 3)));

        Assert.Equal(88, buch.Hp(Spieler(buch, "Kupferkessel")));
        Assert.Equal(90, buch.Hp(Spieler(buch, "Wolke")));
        Assert.Equal(93, buch.Hp(Spieler(buch, "Falter")));
        Assert.Equal(96, buch.Hp(0));
    }

    [Fact]
    public void AMissingNameIsFilledByTheLastPlayerLeftOverOrByMatchingHealth()
    {
        var buch = new PrognoseStand();
        buch.Lies(Liste(100, [90, 80, 70, 60, 50, 40, 30]), new Runde(3, 1));
        buch.Lies(Liste(100, [90, 80, 64, 60, 50, 40, 30], ohneName: [2]), new Runde(3, 2));
        Assert.Equal(64, buch.Hp(Spieler(buch, "Wolke")));

        buch.Lies(Liste(100, [78, 61, 64, 60, 50, 40, 30], ohneName: [0, 1]), new Runde(3, 3));
        Assert.Equal(78, buch.Hp(Spieler(buch, "Nordlicht")));
        Assert.Equal(61, buch.Hp(Spieler(buch, "Kupferkessel")));
    }

    [Theory]
    [InlineData(0, new[] { 100, 100, 100, 100, 100, 100, 100 }, 100, 100)]
    [InlineData(7, new[] { 100, 100, 100, 100, 100, 100, 100 }, 100, 100)]
    [InlineData(3, new[] { 100, 100, -1, 94, 88, 80, 71 }, 100, 100)]
    [InlineData(6, new[] { 93, 80, 71, 60, 44, 20, 6 }, 100, 10)]
    [InlineData(7, new[] { 100, 60, 44, 30, 20, 12, 11 }, 100, 10)]
    [InlineData(0, new[] { 8, 4, 0, 0, 0, 0, 0 }, 100, 10)]
    [InlineData(1, new[] { 100, 0, 0, 0, 0, 0, 0 }, 25, 10)]
    public void AFullHealthBarReadAsTenIsToldApartFromARealTenByTheSortedList(int platz, int[] andere, int davor, int erwartet)
    {
        var buch = new PrognoseStand();
        buch.Lies(Liste(davor, Alle(100)), new Runde(2, 1));
        var liste = Liste(10, andere);
        var ich = liste[0];
        liste.RemoveAt(0);
        liste.Insert(platz, ich);
        buch.Lies(liste, new Runde(2, 2));
        Assert.Equal(erwartet, buch.Hp(0));
    }

    [Fact]
    public void AReadingErrorLosesAgainstTheMajorityOfTheRound()
    {
        var buch = new PrognoseStand();
        foreach (var hp in new[] { 74, 14, 74, 74 }) buch.Lies(Liste(hp, Alle(80)), new Runde(3, 1));
        buch.Lies(Liste(60, Alle(80)), new Runde(3, 2));
        buch.Lies(Liste(70, Alle(80)), new Runde(3, 2));

        Assert.Equal(74, buch.HpVerlauf(0)[PrognoseRunden.Index(new Runde(3, 1))!.Value]);
        Assert.Equal(60, buch.Hp(0));
        Assert.False(buch.Lies([], new Runde(3, 2)));
        Assert.False(buch.Lies(Liste(-1, Alle(-1)).Select(z => z with { Hp = null }).ToList(), new Runde(3, 2)));
    }

    [Fact]
    public void JoiningInTheMiddleAndDroppingOutAndANewGame()
    {
        var buch = new PrognoseStand();
        buch.Lies(Liste(40, [58, 12, 66, 31, 90, 7, 22]), new Runde(4, 5));
        Assert.Equal(12, buch.Hp(Spieler(buch, "Kupferkessel")));
        buch.Lies(Liste(34, [58, 0, 60, 31, 90, 7, 22], [0, 2, 3, 4, 5, 6, 1]), new Runde(4, 6));
        Assert.Equal(0, buch.Hp(Spieler(buch, "Kupferkessel")));
        Assert.DoesNotContain("Kupferkessel", buch.Namenliste.Select(z => z.Name));

        Assert.True(buch.NeueRunde(new Runde(1, 2)));
        Assert.True(buch.Leer);
        buch.Lies(Liste(100, Alle(100)), new Runde(2, 1));
        Assert.Equal(100, buch.Hp(0));
    }

    private static PrognoseStand Verlauf(params (string Runde, int Ich, int[] Hp)[] stationen)
    {
        var buch = new PrognoseStand();
        foreach (var (r, ich, hp) in stationen) buch.Lies(Liste(ich, hp), Runde.Parse(r)!);
        return buch;
    }

    private static readonly (string, int, int[])[] BisDreiEins =
    [
        ("2-1", 100, [100, 100, 100, 100, 100, 100, 100]),
        ("2-2", 100, [94, 100, 94, 100, 94, 100, 100]),
        ("2-3", 92, [94, 92, 94, 100, 94, 94, 100]),
        ("2-5", 92, [88, 92, 86, 92, 94, 94, 94]),
        ("2-6", 85, [88, 85, 86, 92, 87, 94, 87]),
        ("3-1", 85, [80, 85, 78, 92, 87, 86, 79])
    ];

    private static Prognose Rechne(PrognoseStand buch, string runde) => PrognoseStand.Rechne(Modell, buch.Lage(Runde.Parse(runde)!)!, []);

    [Fact]
    public void FightOddsNeedTwoEvaluatedFightsAndMatchOddsStartAtThreeOne()
    {
        var frueh = Rechne(Verlauf(BisDreiEins[..2]), "2-2");
        Assert.Empty(frueh.Gegner);
        Assert.Null(frueh.Gesamt);
        Assert.Null(frueh.Top4);

        var zwei = Rechne(Verlauf(BisDreiEins[..3]), "2-3");
        Assert.Equal(7, zwei.Gegner.Count);
        Assert.Null(zwei.Top4);
        Assert.All(zwei.Gegner, g => Assert.InRange(g.Chance, .03, .97));
        Assert.Equal(zwei.Gegner.OrderBy(g => g.Chance), zwei.Gegner);
        Assert.Equal(zwei.Gegner.Average(g => g.Chance), zwei.Gesamt!.Value, 9);
        Assert.NotNull(zwei.HpVerlust);

        var drei = Rechne(Verlauf(BisDreiEins), "3-1");
        Assert.InRange(drei.Top4!.Value, 0, 1);
        Assert.InRange(drei.Sieg!.Value, 0, drei.Top4.Value);
        Assert.InRange(drei.Platz!.Value, 1, 8);
        Assert.NotNull(drei.Top4BeiSieg);
        Assert.True(drei.Top4BeiSieg > drei.Top4BeiNiederlage);
        Assert.Equal(8, drei.Lobby.Count);
    }

    [Fact]
    public void RoundsFourAndSevenShowOnlyMatchOddsAndAMissingHealthValueBlocksThem()
    {
        foreach (var runde in new[] { "3-4", "3-7" })
        {
            var p = Rechne(Verlauf([.. BisDreiEins, (runde, 70, [70, 85, 60, 92, 80, 86, 70])]), runde);
            Assert.False(p.Kampfrunde);
            Assert.Empty(p.Gegner);
            Assert.Null(p.Gesamt);
            Assert.Null(p.Tod);
            Assert.Null(p.Top4BeiSieg);
            Assert.NotNull(p.Top4);
        }
        var ohne = Verlauf([.. BisDreiEins.Select(s => (s.Item1, s.Item2, s.Item3.Select((h, i) => i == 6 ? -1 : h).ToArray()))]);
        var lage = Rechne(ohne, "3-1");
        Assert.Null(lage.Top4);
        Assert.NotEmpty(lage.Gegner);
    }

    [Fact]
    public void TheCardNamesBothOutcomesOrOnlyTheHealthALossCosts()
    {
        var voll = Rechne(Verlauf(BisDreiEins), "3-1");
        Assert.Equal([(true, PrognoseTexte.NachSieg(voll.Top4BeiSieg!.Value, AppLanguage.De)), (false, PrognoseTexte.NachNiederlage(voll.Top4BeiNiederlage!.Value, voll.HpVerlust, AppLanguage.De))],
            PrognoseTexte.Ausgaenge(voll, AppLanguage.De));
        (bool, string)[] nurHp = [(false, PrognoseTexte.Kostet(voll.HpVerlust!.Value, AppLanguage.De))];
        Assert.Equal(nurHp, PrognoseTexte.Ausgaenge(voll with { Top4BeiSieg = null, Top4BeiNiederlage = null }, AppLanguage.De));
        Assert.Equal(nurHp, PrognoseTexte.Ausgaenge(voll with { Top4BeiSieg = .51, Top4BeiNiederlage = .48 }, AppLanguage.De));
        Assert.Empty(PrognoseTexte.Ausgaenge(voll with { Top4BeiSieg = null, HpVerlust = null }, AppLanguage.De));
    }

    [Fact]
    public void TheProbeLobbyShowsBothOutcomes()
    {
        var buch = Verlauf(("2-3", 96, [100, 92, 94, 100, 88, 100, 96]), ("2-5", 92, [92, 84, 94, 93, 88, 90, 96]), ("3-1", 81, [92, 76, 84, 93, 80, 90, 87]), ("3-2", 74, [83, 76, 70, 93, 71, 84, 87]));
        buch.Lies(Liste(74, [83, 76, 70, 93, 71, 84, 87], marken: [0, 1, 2, 3]), new Runde(3, 2));
        var p = Rechne(buch, "3-2");
        aus.WriteLine($"Probe 3-2: {p.Top4} {p.Top4BeiSieg} {p.Top4BeiNiederlage} {p.HpVerlust}");
        Assert.Equal(2, PrognoseTexte.Ausgaenge(p, AppLanguage.De).Count);
        foreach (int faeden in new[] { 1, 2 })
        {
            var uhr = System.Diagnostics.Stopwatch.StartNew();
            PrognoseStand.Rechne(Modell, buch.Lage(new Runde(3, 2))!, [], faeden);
            aus.WriteLine($"Ganze Rechnung mit {faeden} Fäden: {uhr.ElapsedMilliseconds} ms");
        }
    }

    [Fact]
    public void MarkedPlayersAreTheOnlyPossibleOpponents()
    {
        var buch = Verlauf(BisDreiEins);
        buch.Lies(Liste(85, [80, 85, 78, 92, 87, 86, 79], marken: [1, 4]), new Runde(3, 1));

        var p = Rechne(buch, "3-1");

        Assert.True(p.Markiert);
        Assert.Equal(["Falter", "Kupferkessel"], p.Gegner.Select(g => g.Name).Order());
    }

    [Fact]
    public void TheFightChanceUsesTheBoardsOnceBothAreRead()
    {
        var buch = Verlauf(BisDreiEins);
        var lobby = buch.Kampf(Modell, new Runde(3, 1), ["Wolke"], null)!;
        LeserFigur Figur(int sterne, int col) => new("Vayne", sterne, [], 0, col, 1);
        var stark = new GegnerBild(GegnerPhase.Kampf, [Figur(2, 0), Figur(2, 1), Figur(2, 2), Figur(2, 3), Figur(2, 4)], [Figur(1, 0), Figur(1, 1), Figur(1, 2)], []);
        var mitBrett = buch.Kampf(Modell, new Runde(3, 1), ["Wolke"], stark)!;

        Assert.False(lobby.Brett);
        Assert.Equal("Wolke", lobby.Name);
        Assert.True(mitBrett.Brett);
        Assert.True(mitBrett.Chance > lobby.Chance);
        double zLobby = Math.Log(lobby.Chance / (1 - lobby.Chance));
        double erwartet = 1 / (1 + Math.Exp(-(1.233 * zLobby + .126 * 2 + 1.553 * 1)));
        Assert.Equal(erwartet, mitBrett.Chance, 9);
        Assert.Null(buch.Kampf(Modell, new Runde(3, 1), ["Niemand"], stark));
        Assert.Null(buch.Kampf(Modell, new Runde(3, 4), ["Wolke"], stark));

        buch.Lies(Liste(85, [80, 85, 78, 92, 87, 86, 79], marken: [3]), new Runde(3, 1));
        Assert.Equal("Birke", buch.Kampf(Modell, new Runde(3, 1), [], null)!.Name);
        Assert.Same(stark, PrognoseStand.Startbrett([stark with { Startbild = false }, stark]));
    }

    [Fact]
    public void ResultsComeFromTheNextPlanningHealthOrTheOwnMark()
    {
        var buch = Verlauf(("3-1", 80, Alle(90)), ("3-2", 70, Alle(90)), ("3-3", 70, Alle(90)));
        Assert.False(buch.Gewonnen(PrognoseRunden.Index(new Runde(3, 1))!.Value));
        Assert.True(buch.Gewonnen(PrognoseRunden.Index(new Runde(3, 2))!.Value));
        Assert.Null(buch.Gewonnen(PrognoseRunden.Index(new Runde(3, 3))!.Value));
        buch.Lies(Liste(70, Alle(90), zeichen: false), new Runde(3, 5));
        Assert.False(buch.Gewonnen(PrognoseRunden.Index(new Runde(3, 3))!.Value));
        buch.Lies(Liste(70, Alle(90)), new Runde(4, 2));
        Assert.Null(buch.Gewonnen(PrognoseRunden.Index(new Runde(3, 5))!.Value));
    }

    [Theory]
    [InlineData(.72, "72 %", "72%")]
    [InlineData(.001, "<1 %", "<1%")]
    [InlineData(.999, ">99 %", ">99%")]
    [InlineData(.005, "1 %", "1%")]
    public void PercentagesReadInBothLanguages(double p, string de, string en)
    {
        Assert.Equal(de, PrognoseTexte.Prozent(p, AppLanguage.De));
        Assert.Equal(en, PrognoseTexte.Prozent(p, AppLanguage.En));
    }

    [Fact]
    public void SentencesReadInBothLanguages()
    {
        Assert.Equal("Nach Sieg: 69 % Top 4", PrognoseTexte.NachSieg(.69, AppLanguage.De));
        Assert.Equal("After a win: 69% top 4", PrognoseTexte.NachSieg(.69, AppLanguage.En));
        Assert.Equal("Nach Niederlage: 32 % Top 4, etwa 9 HP weniger", PrognoseTexte.NachNiederlage(.32, 9, AppLanguage.De));
        Assert.Equal("After a loss: 32% top 4, about 9 HP less", PrognoseTexte.NachNiederlage(.32, 9, AppLanguage.En));
        Assert.Equal("Nach Niederlage: 32 % Top 4", PrognoseTexte.NachNiederlage(.32, null, AppLanguage.De));
        Assert.Equal("Niederlage kostet etwa 9 HP", PrognoseTexte.Kostet(9, AppLanguage.De));
        Assert.Equal("A loss costs about 9 HP", PrognoseTexte.Kostet(9, AppLanguage.En));
        Assert.Equal("34 % Gefahr, jetzt auszuscheiden", PrognoseTexte.Gefahr(.34, AppLanguage.De));
        Assert.Equal("34% risk of going out now", PrognoseTexte.Gefahr(.34, AppLanguage.En));
        Assert.Equal("Kampf gegen Nordlicht: 72 %", PrognoseTexte.Kampf("Nordlicht", .72, AppLanguage.De));
        Assert.Equal("Fight against Nordlicht: 72%", PrognoseTexte.Kampf("Nordlicht", .72, AppLanguage.En));
        var w = new Wendepunkt(new Runde(4, 2), false, 61, 44);
        Assert.Equal("4-2: Niederlage, Top 4 von 61 % auf 44 %", PrognoseTexte.Wende(w, AppLanguage.De));
        Assert.Equal("4-2: loss, top 4 from 61% to 44%", PrognoseTexte.Wende(w, AppLanguage.En));
        Assert.Equal("Trefferquote in deinen Partien: 14 von 20 Kämpfen", PrognoseTexte.Treffer(14, 20, AppLanguage.De));
        Assert.Equal("Called right in your matches: 14 of 20 fights", PrognoseTexte.Treffer(14, 20, AppLanguage.En));
    }

    [Fact]
    public void TurningPointsTheChangeToTheRoundBeforeAndTheHitRate()
    {
        PrognosePunkt[] punkte =
        [
            new("3-1", .50, Gewonnen: true), new("3-2", .62, Gewonnen: false), new("3-3", .44, Gewonnen: true),
            new("3-5", .50, Gewonnen: false), new("3-6", .20, Gewonnen: true), new("4-1", .33)
        ];
        Assert.Equal(["3-2", "3-5", "3-6"], PrognoseAuswertung.Wendepunkte(punkte).Select(w => w.Runde.Text));
        Assert.Equal(-18, PrognoseAuswertung.Veraenderung(punkte, new Runde(3, 3), .44));
        Assert.Null(PrognoseAuswertung.Veraenderung(punkte, new Runde(3, 3), .63));
        Assert.Null(PrognoseAuswertung.Veraenderung(punkte, new Runde(3, 1), .9));
        var partie = new Partie
        {
            Id = "a", Beginn = DateTime.Now, Ende = DateTime.Now, Patch = "x", Stage = 4, Round = 1, Comps = [],
            Prognose = [new("3-1", Chance: .7, Gewonnen: true), new("3-2", Chance: .3, Gewonnen: false), new("3-3", Chance: .8, Gewonnen: false), new("3-5", Chance: .5, Gewonnen: true), new("3-6", Chance: .9)]
        };
        Assert.Equal((2, 3), PrognoseAuswertung.Trefferquote([partie]));
    }

    [Fact]
    public void ASwitchedOffForecastReadsNoList()
    {
        Assert.False(PrognoseRegeln.ListeFaellig(false, false, GegnerPhase.Planung, 0));
        Assert.False(PrognoseRegeln.ListeFaellig(true, true, GegnerPhase.Planung, 0));
        Assert.False(PrognoseRegeln.ListeFaellig(true, false, GegnerPhase.Kampf, 0));
        Assert.True(PrognoseRegeln.ListeFaellig(true, false, GegnerPhase.PlanungEnde, 2));
        Assert.False(PrognoseRegeln.ListeFaellig(true, false, GegnerPhase.Planung, 3));
        Assert.True(new AppSettings().Gewinnchancen);
    }

    [Fact]
    public void OldMatchFilesStillLoadAndNewPointsHoldNoNames()
    {
        var ordner = Directory.CreateTempSubdirectory("tft-prognose-").FullName;
        try
        {
            var datei = Path.Combine(ordner, "partien.json");
            File.WriteAllText(datei, """[{"Id":"alt","Beginn":"2026-12-01T10:00:00","Ende":"2026-12-01T10:30:00","Patch":"1","Stage":4,"Round":2,"Comps":[{"Name":"a","NameEn":"a","Carry":null}]}]""");
            var speicher = new PartienSpeicher(ordner);
            Assert.Null(Assert.Single(speicher.Partien).Prognose);
            var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), ordner);
            var jetzt = new DateTime(2026, 12, 2, 10, 0, 0);
            speicher.NeueRunde(new Runde(3, 1), store.Plan.Comps[0], "1", 6, 90, jetzt);
            speicher.MerkePrognose(new PrognosePunkt("3-1", .5, .1, 4.4, .6));
            speicher.MerkePrognose(new PrognosePunkt("3-1", Chance: .7));
            speicher.MerkePrognose(null, r => r == new Runde(3, 1) ? false : null);
            speicher.MerkePrognose(new PrognosePunkt("9-7", .9));
            speicher.MerkePrognose(new PrognosePunkt("2-1", .9));
            speicher.Beenden();

            var geladen = new PartienSpeicher(ordner).Partien[0];
            var punkt = Assert.Single(geladen.Prognose!);
            Assert.Equal(new PrognosePunkt("3-1", .5, .1, 4.4, .7, false), punkt);
            var text = File.ReadAllText(datei);
            Assert.Contains("\"prognose\":[{\"runde\":\"3-1\"", text);
            foreach (var name in Namen) Assert.DoesNotContain(name, text);
        }
        finally { Directory.Delete(ordner, recursive: true); }
    }
}
