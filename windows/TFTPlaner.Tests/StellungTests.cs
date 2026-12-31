using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class StellungTests
{
    private static readonly Runde R32 = new(3, 2), R33 = new(3, 3), R45 = new(4, 5);

    private static LeserFigur F(string? unit, int row, int col, double sicher = 0.9, int sterne = 2, params string[] items) => new(unit, sterne, items, row, col, sicher);

    private static ListenZeile Z(string name, bool marke = false, int? hp = 60, bool eigen = false) => new(name, hp, marke, eigen);

    private static readonly ListenZeile[] Liste =
        [Z("Nordlicht", true), Z("Kupfer", true), Z("Wolke", true), Z("Ahorn"), Z("Basalt", hp: 0), Z("Ich", eigen: true)];

    private static GegnerBild Kampfbild(string? name, params LeserFigur[] gegner) => new(GegnerPhase.Kampf, [], gegner, Liste, name);

    private static GegnerBild Planbild(IReadOnlyList<LeserFigur> eigene, IReadOnlyList<ListenZeile>? liste = null) => new(GegnerPhase.Planung, eigene, [], liste ?? Liste);

    private static readonly LeserFigur[] Meine = [F("qiyana", 0, 2), F("kennen", 0, 4), F("graves", 3, 5)];
    private static readonly LeserFigur[] Fremde = [F("ahri", 3, 0, sterne: 2, items: ["da_rabadonsdeathcap"]), F("gragas", 0, 3), F("ekko", 0, 2)];

    private static readonly StellungGegner[] Feld = [new("feld1", 1, 0, true, 6, [new("jax", 2, [], 0, 3)])];

    private static StellungUmfeld Umfeld(Runde r, bool merken = true) => new(r, 6, 70, 32, ["DA_DanceParty"], merken, Feld);

    private static StellungStand Stand() => new(k => k switch { "ahri" => 4, "gragas" => 2, "ekko" => 3, _ => 1 });

    private static StellungAnfrage? Zweimal(StellungStand s, GegnerBild bild, StellungUmfeld u)
    {
        Assert.Null(s.Planung(bild, u));
        return s.Planung(bild, u);
    }

    [Fact]
    public void AnUnreadUnitKeepsItsLastNameAndBlocksItsHexUntilItIsKnown()
    {
        LeserFigur Figur(string? unit, int sterne, int col, params string[] items) => new(unit, sterne, items, 0, col, 1);
        var s = Stand();
        s.Planung(Planbild([Figur("ahri", 2, 1, "da_deathblade"), Figur(null, 1, 4)]), Umfeld(R32));
        var anfrage = s.Planung(Planbild([Figur(null, 0, 1), Figur(null, 1, 4)]), Umfeld(R32))!;

        Assert.Equal([("ahri", 2, 1), ("?", 1, 4)], anfrage.Ich.Units.Select(u => (u.Unit, u.Sterne, u.Col)).ToArray());
        Assert.Equal(["da_deathblade"], anfrage.Ich.Units[0].Items);
        Assert.Null(StellungZuege.Ergaenzt([Figur(null, 1, 1)], [Figur("ahri", 2, 1)])[0].Unit);
        Assert.Null(Zweimal(Stand(), Planbild([Figur(null, 1, 1)]), Umfeld(R32)));
    }

    private static void MitGegner(StellungStand s, Runde runde, string name = "Nordlicht")
    {
        s.Planung(Planbild(Meine), Umfeld(runde));
        for (int i = 0; i < 3; i++) s.Kampf(Kampfbild(name, Fremde), runde, true);
    }

    private static StellungAntwort Antwort(int nr, bool sicher = true, params StellungZug[] zuege) =>
        new(StellungAntwort.Fertig, nr, 800, 1400, new(0.41, 300), new(0.63, 300), zuege, sicher);

    [Fact]
    public void AnfrageHatDieFelderDerSchnittstelle()
    {
        var a = new StellungAnfrage(7, 4, 5, 1800, 1, 3, new(8, 60, 30, ["DA_X"], [new("kaisa", 2, ["da_guinsoosrageblade"], 3, 6)]),
            [new("g1", 1, 2, true, 8, [new("jax", 3, [], 0, 1)])]);
        using var doc = JsonDocument.Parse(a.Json());
        var w = doc.RootElement;
        Assert.Equal(["nr", "stage", "round", "budgetMs", "samen", "maxZuege", "ich", "gegner"], w.EnumerateObject().Select(p => p.Name));
        Assert.Equal(["level", "hp", "gold", "augments", "units"], w.GetProperty("ich").EnumerateObject().Select(p => p.Name));
        Assert.Equal(["unit", "sterne", "items", "row", "col", "fest"], w.GetProperty("ich").GetProperty("units")[0].EnumerateObject().Select(p => p.Name));
        Assert.Equal(["name", "gewicht", "alter", "bekannt", "level", "units"], w.GetProperty("gegner")[0].EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public void AntwortAusDerSpezifikationWirdGelesen()
    {
        var a = StellungAntwort.Lies("""
            {"art":"fertig","nr":7,"ms":850,"kaempfe":1400,"vorher":{"quote":0.41,"n":300,"je":{"g1":0.3}},"nachher":{"quote":0.63,"n":300,"je":{"g1":0.55}},
             "zuege":[{"unit":0,"von":[3,6],"nach":[3,0],"tausch":4},{"unit":1,"von":[0,0],"nach":[1,1],"tausch":null}],"frei":{"zuege":[]},"sicher":true,"ohne":["x",{"unit":"y"}]}
            """)!;
        Assert.Equal((7, 0.41, 0.63, true), (a.Nr, a.Vorher!.Quote, a.Nachher!.Quote, a.Sicher));
        Assert.Equal([4, null], a.Zuege!.Select(z => z.Tausch));
        Assert.Equal([3, 0], a.Zuege![0].Nach!);
        Assert.Equal(0.55, a.Nachher.Je!["g1"]);
        Assert.Null(StellungAntwort.Lies("kaputt"));
        Assert.Null(StellungAntwort.Lies(""));
        Assert.Null(StellungAntwort.Lies("{}"));
    }

    [Fact]
    public void BilderWerdenJeFeldNachSicherheitGemischt()
    {
        var u = Gegnergedaechtnis.Mische(
        [
            [F("ahri", 3, 0, 0.6, items: ["da_deathblade"]), F("gragas", 0, 3, 0.9), F(null, 1, 1)],
            [F("lulu", 3, 0, 0.5), F("ekko", 0, 2, 0.8), F("gragas", 0, 3, 0.7, 3)],
            [F("ahri", 3, 0, 0.95), F("gragas", 1, 3, 0.99)]
        ]);
        Assert.Equal(["ekko", "gragas", "?", "ahri"], u.Select(x => x.Unit));
        Assert.Equal((1, 1), (u[2].Row, u[2].Col));
        var ahri = u.Single(x => x.Unit == "ahri");
        Assert.Equal(["da_deathblade"], ahri.Items);
        Assert.Equal((0, 3), (u.Single(x => x.Unit == "gragas").Row, u.Single(x => x.Unit == "gragas").Col));
    }

    [Fact]
    public void ZweiGleicheUnitsBleibenZwei()
    {
        var u = Gegnergedaechtnis.Mische([[F("jax", 0, 1), F("jax", 0, 5)], [F("jax", 1, 1, 0.99), F("jax", 0, 5)]]);
        Assert.Equal([(0, 1), (0, 5)], u.Select(x => (x.Row, x.Col)));
    }

    [Theory]
    [InlineData("Nordlicht", "Nordlicht")]
    [InlineData("N0rdlicht", "Nordlicht")]
    [InlineData("nordllcht ", "Nordlicht")]
    [InlineData("Kupter", "Kupfer")]
    [InlineData("Ahorn", "Ahorn")]
    [InlineData("Ich", null)]
    [InlineData("Basalt", null)]
    [InlineData("xq", null)]
    [InlineData(null, null)]
    public void NamenWerdenUngefaehrZugeordnet(string? gelesen, string? erwartet) =>
        Assert.Equal(erwartet, Namensabgleich.Gegner([gelesen], Liste));

    [Fact]
    public void UnleserlicherNameNimmtDieEinzigeMarke()
    {
        Assert.Equal("Wolke", Namensabgleich.Gegner([null, ""], [Z("Nordlicht"), Z("Wolke", true)]));
        Assert.Null(Namensabgleich.Gegner([null], Liste));
        Assert.Equal("Kupfer", Namensabgleich.Gegner([null, "Kupfer", "Kupfe"], Liste));
    }

    [Fact]
    public void GedaechtnisMerktJeGegnerDasLetzteBrettUndLeertBeiNeuemSpiel()
    {
        var g = new Gegnergedaechtnis();
        Assert.NotNull(g.Merke([Kampfbild("Nordlicht", Fremde)], [], R32));
        Assert.NotNull(g.Merke([Kampfbild("N0rdlicht", F("jax", 0, 0))], [], R45));
        var brett = g.Finde("Nordlicht")!;
        Assert.Equal((R45, "jax", 1), (brett.Runde, brett.Units.Single().Unit, brett.Level));
        Assert.Single(g.Bretter);
        Assert.Null(g.Merke([Kampfbild(null, Fremde)], [], R45));
        Assert.Null(g.Merke([Kampfbild("Kupfer", F(null, 0, 0))], [], R45));
        Assert.Equal(3, g.Merke([Kampfbild("Kupfer", F("ahri", 3, 0), F(null, 0, 1), F(null, 0, 2))], [], R45)!.Level);
        g.Leere();
        Assert.Empty(g.Bretter);
        Assert.Null(g.Finde("Nordlicht"));
    }

    [Fact]
    public void MoeglicheSindDieMarkiertenSonstAlleLebenden()
    {
        Assert.Equal(["Nordlicht", "Kupfer", "Wolke"], Gegnergedaechtnis.Moegliche(Liste).Select(z => z.Name));
        Assert.Equal(["Nordlicht", "Kupfer", "Wolke", "Ahorn"], Gegnergedaechtnis.Moegliche(Liste.Select(z => z with { Marke = false }).ToList()).Select(z => z.Name));
    }

    [Fact]
    public void AnfrageNennbarGegnerMitAlterUndUnbekannte()
    {
        var s = Stand();
        MitGegner(s, R32);
        var a = Zweimal(s, Planbild(Meine), Umfeld(R45))!;
        Assert.Equal(["g1", "g2", "g3"], a.Gegner.Select(x => x.Name));
        Assert.Equal((true, 10, 3, 3), (a.Gegner[0].Bekannt, a.Gegner[0].Alter, a.Gegner[0].Units.Count, a.Gegner[0].Level));
        Assert.Equal(3, a.Gegner[1].Level);
        Assert.Equal((false, 0, 0), (a.Gegner[1].Bekannt, a.Gegner[1].Alter, a.Gegner[1].Units.Count));
        Assert.All(a.Gegner, x => Assert.Equal(1, x.Gewicht));
        Assert.Equal((4, 5, 1800, 1, 3), (a.Stage, a.Round, a.BudgetMs, a.Samen, a.MaxZuege));
        Assert.Equal((6, 70, 32, "DA_DanceParty"), (a.Ich.Level, a.Ich.Hp, a.Ich.Gold, a.Ich.Augments.Single()));
        Assert.True(s.Antwort(Antwort(a.Nr)));
        Assert.False(s.Rat!.GegenFeld);
        var karte = s.Karte!;
        Assert.Equal([("Nordlicht", true), ("Kupfer", false), ("Wolke", false)], karte.Rivalen.Select(r => (r.Name, r.Bekannt)));
        var erster = karte.Rivalen[0];
        Assert.Equal(["ahri", "ekko", "gragas"], erster.Staerkste.Select(u => u.Unit));
        Assert.Equal(("ahri", 3, R32), (erster.Traeger!.Unit, erster.Units.Count, erster.Aus!));
        Assert.Equal("gesehen in 3-2", StellungTexte.Alter(erster, AppLanguage.De));
        Assert.Equal("not seen yet", StellungTexte.Alter(karte.Rivalen[1], AppLanguage.En));
        s.Verwerfe();
        Assert.Null(s.Karte);
    }

    [Fact]
    public void DieKarteStehtNachEinerLesungOhneRechnerUndOhneEigeneUnits()
    {
        var s = Stand();
        MitGegner(s, R32);
        var u = Umfeld(R45) with { Rechnen = false };
        Assert.Null(s.Planung(Planbild([]), u));
        Assert.True(s.Karte!.Rivalen[0].Bekannt);
        Assert.Null(s.Rat);
        s.Planung(Planbild([], Liste.Select(z => z with { Marke = false }).ToList()), u);
        Assert.Null(s.Karte);
        s.Planung(Planbild([], Liste.Select(z => z with { Marke = z.Name == "Kupfer" }).ToList()), u);
        Assert.Null(s.Karte);
        s.Planung(Planbild([], Liste), Umfeld(R45, false) with { Rechnen = false });
        Assert.Null(s.Karte);
    }

    [Theory]
    [InlineData(0, 0, 6.5, 3)]
    [InlineData(0, 6, 0.5, 3)]
    [InlineData(3, 0, 6, 0)]
    [InlineData(3, 6, 0, 0)]
    public void DasGegnerbrettIstSoGezeichnetWieManEsAufDemSchirmSieht(int row, int col, double x, int y) =>
        Assert.Equal((x, y), StellungRivale.Platz(new StellungUnit("x", 1, [], row, col)));

    [Fact]
    public void OhneBekanntenGegnerZaehltNurDasFeld()
    {
        var s = Stand();
        var a = Zweimal(s, Planbild(Meine), Umfeld(R32))!;
        Assert.Equal(["feld1"], a.Gegner.Select(x => x.Name));
        Assert.True(s.Antwort(Antwort(a.Nr)));
        Assert.True(s.Rat!.GegenFeld);
        Assert.Null(s.Karte);
    }

    [Fact]
    public void AusgeschaltetesMerkenLiestUndMerktNichtsUeberGegner()
    {
        var s = Stand();
        s.Planung(Planbild(Meine), Umfeld(R32, false));
        for (int i = 0; i < 3; i++) s.Kampf(Kampfbild("Nordlicht", Fremde), R32, false);
        s.Abschliessen();
        Assert.Empty(s.Gedaechtnis.Bretter);
        var a = Zweimal(s, Planbild(Meine), Umfeld(R33, false))!;
        Assert.Equal(["feld1"], a.Gegner.Select(x => x.Name));
        Assert.True(s.Antwort(Antwort(a.Nr)));
        Assert.Null(s.Karte);
    }

    [Fact]
    public void GerechnetWirdErstNachZweiGleichenLesungenUndNurBeiAenderung()
    {
        var s = Stand();
        var u = Umfeld(R32);
        Assert.Null(s.Planung(Planbild(Meine), u));
        Assert.NotNull(s.Planung(Planbild(Meine), u));
        Assert.Null(s.Planung(Planbild(Meine), u));
        Assert.Null(s.Planung(Planbild(Meine), u with { Gold = 2, Hp = 3 }));
        var bewegt = new[] { F("qiyana", 1, 2), Meine[1], Meine[2] };
        Assert.Null(s.Planung(Planbild(bewegt), u));
        Assert.Equal(2, s.Planung(Planbild(bewegt), u)!.Nr);
        var mitItem = new[] { bewegt[0] with { Items = ["da_deathblade"] }, bewegt[1], bewegt[2] };
        Assert.NotNull(Zweimal(s, Planbild(mitItem), u));
        var marke = Liste.Select(z => z.Name == "Wolke" ? z with { Marke = false } : z).ToList();
        Assert.NotNull(Zweimal(s, Planbild(mitItem, marke), u));
        Assert.NotNull(Zweimal(s, Planbild(mitItem, marke), Umfeld(R33)));
    }

    [Fact]
    public void SpontaneFehllesungRechnetNichtNeu()
    {
        var s = Stand();
        var u = Umfeld(R32);
        Assert.NotNull(Zweimal(s, Planbild(Meine), u));
        Assert.Null(s.Planung(Planbild([Meine[0]]), u));
        Assert.Null(s.Planung(Planbild(Meine), u));
        Assert.Null(s.Planung(Planbild(Meine), u));
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(3, 4)]
    [InlineData(3, 7)]
    public void OhneKampfGegenSpielerWirdNichtGerechnet(int stage, int round)
    {
        var s = Stand();
        Assert.Null(Zweimal(s, Planbild(Meine), Umfeld(new Runde(stage, round))));
    }

    [Fact]
    public void PfeileVerschwindenSobaldDerZugGetanIst()
    {
        var s = Stand();
        var a = Zweimal(s, Planbild(Meine), Umfeld(R32))!;
        var gefragt = a.Ich.Units;
        Assert.Equal("qiyana", gefragt[0].Unit);
        Assert.True(s.Antwort(Antwort(a.Nr, true, new StellungZug(0, [0, 2], [3, 0]), new StellungZug(2, [3, 5], [3, 6]))));
        Assert.Equal([(1, "qiyana", 0, 2, 3, 0, false), (2, "graves", 3, 5, 3, 6, false)], s.Rat!.Pfeile.Select(p => (p.Nr, p.Unit, p.Row, p.Col, p.ZielRow, p.ZielCol, p.Tausch)));
        Assert.Equal([(0, 4), (3, 0), (3, 6)], s.Vorrang!.Select(f => (f.Row, f.Col)));
        s.Planung(Planbild([F("qiyana", 3, 0), Meine[1], Meine[2]]), Umfeld(R32));
        Assert.Equal(2, Assert.Single(s.Rat!.Pfeile).Nr);
        s.Planung(Planbild([F("qiyana", 3, 0), Meine[1], F("graves", 3, 6)]), Umfeld(R32));
        Assert.True(s.Rat!.Passt);
        Assert.NotNull(s.Vorrang);
    }

    [Fact]
    public void PfeilStartetAmJetzigenFeldUndFaelltWegWennDieUnitFehlt()
    {
        var s = Stand();
        var a = Zweimal(s, Planbild(Meine), Umfeld(R32))!;
        s.Antwort(Antwort(a.Nr, true, new StellungZug(0, [0, 2], [3, 0])));
        s.Planung(Planbild([F("qiyana", 2, 2), Meine[1], Meine[2]]), Umfeld(R32));
        Assert.Equal((2, 2), (s.Rat!.Pfeile[0].Row, s.Rat.Pfeile[0].Col));
        s.Planung(Planbild([Meine[1], Meine[2]]), Umfeld(R32));
        Assert.Null(s.Rat);
        s.Planung(Planbild([Meine[0], F(null, 3, 0), Meine[2]]), Umfeld(R32));
        Assert.Null(s.Rat);
    }

    [Fact]
    public void TauschZeigtEinenDoppelpfeilAuchWennBeideZuegeGenanntSind()
    {
        var gefragt = new[] { new StellungUnit("qiyana", 2, [], 0, 2), new StellungUnit("kennen", 2, [], 0, 4) };
        var zuege = new[] { new StellungZug(0, [0, 2], [0, 4], 1), new StellungZug(1, [0, 4], [0, 2]) };
        var p = Assert.Single(StellungZuege.Offen(zuege, gefragt, [F("qiyana", 0, 2), F("kennen", 0, 4)]));
        Assert.True(p.Tausch);
        Assert.Empty(StellungZuege.Offen(zuege, gefragt, [F("qiyana", 0, 4), F("kennen", 0, 2)]));
        Assert.Equal([("kennen", 2), ("qiyana", 4)], StellungZuege.Ziel([F("qiyana", 0, 2), F("kennen", 0, 4)], [p]).Select(f => (f.Unit!, f.Col)));
    }

    [Fact]
    public void KaputteZuegeWerdenUebergangen()
    {
        var gefragt = new[] { new StellungUnit("qiyana", 2, [], 0, 2) };
        var zuege = new[] { new StellungZug(5, [0, 2], [0, 4]), new StellungZug(0, null, [0, 4]), new StellungZug(0, [0, 2], [4, 9]), new StellungZug(0, [0, 2], [0]) };
        Assert.Empty(StellungZuege.Offen(zuege, gefragt, [F("qiyana", 0, 2)]));
    }

    [Fact]
    public void OhneGesichertenVorteilGibtEsKeinenRat()
    {
        var s = Stand();
        var a = Zweimal(s, Planbild(Meine), Umfeld(R32))!;
        Assert.False(s.Antwort(Antwort(a.Nr, false) with { Art = StellungAntwort.Zwischen }));
        Assert.Null(s.Rat);
        Assert.False(s.Antwort(Antwort(a.Nr + 1)));
        Assert.True(s.Antwort(Antwort(a.Nr, false, new StellungZug(0, [0, 2], [3, 0]))));
        Assert.True(s.Rat!.Passt);
        Assert.Null(s.Vorrang);
        Assert.True(s.Antwort(new(StellungAntwort.Fehler, a.Nr)));
        Assert.Null(s.Rat);
    }

    [Fact]
    public void RundeUndNeuesSpielRaeumenDenRatAb()
    {
        var s = Stand();
        MitGegner(s, R32);
        var a = Zweimal(s, Planbild(Meine), Umfeld(R33))!;
        s.Antwort(Antwort(a.Nr));
        Assert.NotNull(s.Rat);
        s.NeueRunde(R45);
        Assert.Null(s.Rat);
        Assert.False(s.Antwort(Antwort(a.Nr)));
        s.Vergiss();
        Assert.Empty(s.Gedaechtnis.Bretter);
    }

    [Fact]
    public void EinKurzerKampfWirdBeimRundenwechselGemerkt()
    {
        var s = Stand();
        s.Planung(Planbild(Meine), Umfeld(R32));
        s.Kampf(Kampfbild("Kupfer", Fremde), R32, true);
        Assert.Empty(s.Gedaechtnis.Bretter);
        s.NeueRunde(R33);
        Assert.Equal(R32, s.Gedaechtnis.Finde("Kupfer")!.Runde);
    }

    private static readonly DateTime Mittag = new(2026, 12, 31, 12, 0, 0);

    private static (TaktSchritt, TimeSpan) Weiter(StellungTakt t, Runde r, GegnerPhase p, int rot, double s, bool merken = true, bool start = true, int versatz = 0) =>
        t.Weiter(r, new(p, rot, Start: start && rot >= 3) { Rote = Enumerable.Range(0, rot).Select(i => new BildPunkt(400 + i * 120 + versatz, 200)).ToList() }, merken, Mittag.AddSeconds(s));

    [Fact]
    public void TaktHaeltDasLetzteRuhigeBildUndWertetBeimErstenSchrittAus()
    {
        var t = new StellungTakt();
        Assert.Equal((TaktSchritt.Planung, StellungTakt.Planung), Weiter(t, R32, GegnerPhase.Planung, 0, 0));
        Assert.Equal((TaktSchritt.Planung, StellungTakt.Schnell), Weiter(t, R32, GegnerPhase.PlanungEnde, 0, 1));
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Wachsam), Weiter(t, R32, GegnerPhase.Kampf, 2, 2));
        Assert.Equal((TaktSchritt.Halten, StellungTakt.Halten), Weiter(t, R32, GegnerPhase.Kampf, 3, 2.5));
        Assert.Equal((TaktSchritt.Halten, StellungTakt.Halten), Weiter(t, R32, GegnerPhase.Kampf, 5, 3));
        Assert.Equal((TaktSchritt.Halten, StellungTakt.Halten), Weiter(t, R32, GegnerPhase.Kampf, 5, 3.5, versatz: 5));
        Assert.False(t.Fertig);
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Halten), Weiter(t, R32, GegnerPhase.Kampf, 5, 3.6, start: false));
        Assert.Equal((TaktSchritt.Halten, StellungTakt.Halten), Weiter(t, R32, GegnerPhase.Kampf, 5, 3.7));
        Assert.False(t.Frisch);
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Halten), Weiter(t, R32, GegnerPhase.Kampf, 5, 4, versatz: 30));
        Assert.Equal((TaktSchritt.Auswerten, StellungTakt.Schnell), Weiter(t, R32, GegnerPhase.Kampf, 5, 4.1, versatz: 40));
        Assert.True(t.Fertig);
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Ruhe), Weiter(t, R32, GegnerPhase.Kampf, 8, 6));
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Ruhe), Weiter(t, R33, GegnerPhase.Kampf, 8, 7, false));
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Ruhe), t.Weiter(R33, new(GegnerPhase.Kampf, 8, false), true, Mittag));
    }

    [Fact]
    public void TaktWertetNachFuenfSekundenStillstandAus()
    {
        var t = new StellungTakt();
        Assert.Equal(TaktSchritt.Halten, Weiter(t, R32, GegnerPhase.Kampf, 5, 0).Item1);
        Assert.Equal(TaktSchritt.Halten, Weiter(t, R32, GegnerPhase.Kampf, 5, 5).Item1);
        Assert.Equal(TaktSchritt.Auswerten, Weiter(t, R32, GegnerPhase.Kampf, 5, 5.5).Item1);
    }

    [Fact]
    public void TaktHaeltMittenImKampfNichts()
    {
        var t = new StellungTakt();
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Wachsam), Weiter(t, R32, GegnerPhase.Kampf, 5, 0, start: false));
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Schnell), Weiter(t, R32, GegnerPhase.Kampf, 5, 6, start: false));
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Schnell), Weiter(t, R32, GegnerPhase.Kampf, 5, 21, start: false));
        Assert.True(t.Fertig);
    }

    [Fact]
    public void TaktWertetAusWennDieBalkenVerschwinden()
    {
        var t = new StellungTakt();
        Assert.Equal(TaktSchritt.Halten, Weiter(t, R32, GegnerPhase.Kampf, 5, 0).Item1);
        Assert.Equal(TaktSchritt.Halten, Weiter(t, R32, GegnerPhase.Kampf, 5, 0.3).Item1);
        Assert.Equal(TaktSchritt.Nichts, Weiter(t, R32, GegnerPhase.Kampf, 2, 0.4, start: false).Item1);
        Assert.Equal(TaktSchritt.Auswerten, Weiter(t, R32, GegnerPhase.Kampf, 2, 0.5, start: false).Item1);
    }

    [Fact]
    public void OhneKurzenStillstandWarEsKeinKampfbeginn()
    {
        var t = new StellungTakt();
        Assert.Equal(TaktSchritt.Halten, Weiter(t, R32, GegnerPhase.Kampf, 5, 0).Item1);
        Assert.True(t.Frisch);
        Assert.Equal(TaktSchritt.Nichts, Weiter(t, R32, GegnerPhase.Kampf, 5, 0.1, versatz: 30).Item1);
        Assert.Equal(TaktSchritt.Halten, Weiter(t, R32, GegnerPhase.Kampf, 5, 0.2, versatz: 60).Item1);
        Assert.True(t.Frisch);
        Assert.False(t.Fertig);
    }

    [Fact]
    public void BrettWartetAufDenNamen()
    {
        var s = Stand();
        s.Planung(Planbild(Meine), Umfeld(R32));
        for (int i = 0; i < 3; i++) s.Kampf(Kampfbild(null, Fremde), R32, true);
        Assert.True(s.KampfGelesen && s.NameFehlt);
        Assert.Empty(s.Gedaechtnis.Bretter);
        s.Benenne("Ahorn");
        Assert.True(s.NameFehlt);
        s.Benenne("Nordlicht");
        Assert.False(s.NameFehlt);
        Assert.Equal(R32, s.Gedaechtnis.Finde("Nordlicht")!.Runde);

        s = Stand();
        s.Planung(Planbild(Meine), Umfeld(R32));
        for (int i = 0; i < 3; i++) s.Kampf(Kampfbild(null, Fremde), R32, true);
        s.NeueRunde(R33);
        s.Benenne("Nordlicht");
        Assert.False(s.NameFehlt);
        Assert.Empty(s.Gedaechtnis.Bretter);
    }

    [Fact]
    public void NurBilderVomKampfbeginnZaehlen()
    {
        var s = Stand();
        s.Planung(Planbild(Meine), Umfeld(R32));
        for (int i = 0; i < 3; i++) s.Kampf(Kampfbild("Nordlicht", Fremde) with { Startbild = false }, R32, true);
        s.Kampf(Kampfbild("Nordlicht", Fremde[0], Fremde[1]), R32, true);
        s.Abschliessen();
        Assert.Empty(s.Gedaechtnis.Bretter);
        Assert.False(s.KampfGelesen);
    }

    [Fact]
    public void FeldDeckeltSterneJeStufe()
    {
        var comp = new Comp("Probe", "", "", "", "", "3.0", "", 0, [], [], [], Aufstellung: [new HexPlatz("A", "a", 1, 0, 0, "tank", 3), new HexPlatz("B", "b", 5, 3, 6, "carry", 3)]);
        var plan = new Plan("", "", [comp]);
        int[] Sterne(int stufe) => StellungFeld.Aus(plan, new Runde(stufe, 2), Rang.Ohne)[0].Units.Select(u => u.Sterne).ToArray();
        Assert.Equal([2, 1], Sterne(2));
        Assert.Equal([2, 2], Sterne(3));
        Assert.Equal([3, 2], Sterne(4));
        Assert.Equal([3, 3], Sterne(5));
        Assert.Equal(StellungRegeln.FeldAlter, StellungFeld.Aus(plan, R32, Rang.Ohne)[0].Alter);
    }

    [Fact]
    public void TaktGibtOhneRoteBalkenAuf()
    {
        var t = new StellungTakt();
        var jetzt = new DateTime(2026, 12, 31, 12, 0, 0);
        t.Weiter(R32, new(GegnerPhase.Kampf, 0), true, jetzt);
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Schnell), t.Weiter(R32, new(GegnerPhase.Kampf, 0), true, jetzt.AddSeconds(25)));
        Assert.True(t.Fertig);
        Assert.Equal((TaktSchritt.Nichts, StellungTakt.Ruhe), t.Weiter(R32, new(GegnerPhase.Kampf, 5), true, jetzt.AddSeconds(26)));
    }

    [Fact]
    public void FeldKommtAusStarkenCompsMitAufstellungDerStufe()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
        var feld = StellungFeld.Aus(store.AlleComps, R45, Rang.Ohne);
        Assert.Equal(StellungFeld.Anzahl, feld.Count);
        Assert.All(feld, g =>
        {
            Assert.True(g.Bekannt);
            Assert.InRange(g.Units.Count, 5, 10);
            Assert.All(g.Units, u => Assert.True(StellungRegeln.AufDemBrett(u.Row, u.Col) && u.Sterne is >= 1 and <= 3));
            Assert.Equal(g.Units.Count, g.Units.Select(u => (u.Row, u.Col)).Distinct().Count());
        });
        Assert.Contains(feld.SelectMany(g => g.Units), u => u.Items.Count > 0);
        Assert.Empty(StellungFeld.Aus(null, R45, Rang.Ohne));
    }

    [Fact]
    public void TexteSindZweisprachigUndOhneGedankenstrich()
    {
        var eine = new StellungKarte([new("x", [], [], null, null)]);
        foreach (var lang in new[] { AppLanguage.De, AppLanguage.En })
            foreach (var text in new[] { StellungTexte.Schalter(lang), StellungTexte.SchalterHinweis(lang), StellungTexte.Merken(lang), StellungTexte.MerkenHinweis(lang), StellungTexte.Feld(lang), StellungTexte.Zuege(lang), StellungTexte.Titel(eine, lang), StellungTexte.Titel(new([]), lang) }
                .Concat(Enum.GetValues<RechnerAus>().Select(g => StellungTexte.Aus(g, lang))))
            {
                Assert.NotEmpty(text);
                Assert.DoesNotContain('—', text);
                Assert.DoesNotContain('–', text);
                Assert.DoesNotContain('%', text);
            }
        Assert.NotEqual(StellungTexte.MerkenHinweis(AppLanguage.De), StellungTexte.MerkenHinweis(AppLanguage.En));
    }

    private sealed class Seite : IRechnerSeite
    {
        public event Action<string>? Nachricht;
        public event Action? Abgestuerzt;
        public List<string> Anfragen { get; } = [];
        public TaskCompletionSource Geladen { get; } = new();
        public Exception? StartFehler { get; init; }
        public bool Zu { get; private set; }
        public int Stopps { get; private set; }

        public async Task StarteAsync(string spieldaten, int kerne)
        {
            await Geladen.Task;
            if (StartFehler is not null) throw StartFehler;
        }

        public Task RechneAsync(string anfrage) { Anfragen.Add(anfrage); return Task.CompletedTask; }
        public Task StoppAsync() { Stopps++; return Task.CompletedTask; }
        public void Sende(string text) => Nachricht?.Invoke(text);
        public void Stuerze() => Abgestuerzt?.Invoke();
        public void Dispose() => Zu = true;
    }

    private sealed class Aufbau
    {
        public List<Seite> Seiten { get; } = [];
        public List<StellungAntwort> Antworten { get; } = [];
        public List<RechnerAus> Aus { get; } = [];
        public StellungRechner Rechner { get; }

        public Aufbau(Func<Seite>? neu = null, Func<string>? daten = null) =>
            Rechner = new(() => { var s = neu?.Invoke() ?? new Seite(); Seiten.Add(s); return s; }, daten ?? (() => "{}"), Antworten.Add, Aus.Add, 4);
    }

    private static StellungAnfrage Anfrage(int nr) => new(nr, 3, 2, 1800, 1, 3, new(6, 70, 30, [], []), []);

    [Fact]
    public async Task RechnerStartetErstBeiBedarfUndSchicktDieNeuesteAnfrage()
    {
        var a = new Aufbau();
        Assert.Empty(a.Seiten);
        a.Rechner.Rechne(Anfrage(1));
        a.Rechner.Rechne(Anfrage(2));
        var seite = Assert.Single(a.Seiten);
        Assert.Empty(seite.Anfragen);
        seite.Geladen.SetResult();
        await a.Rechner.Lauf;
        Assert.Equal(2, JsonDocument.Parse(Assert.Single(seite.Anfragen)).RootElement.GetProperty("nr").GetInt32());
        seite.Sende("""{"art":"fertig","nr":1}""");
        seite.Sende("Unsinn");
        seite.Sende("""{"art":"fertig","nr":2}""");
        Assert.Equal(2, Assert.Single(a.Antworten).Nr);
        a.Rechner.Stopp();
        Assert.Equal(1, seite.Stopps);
        seite.Sende("""{"art":"fertig","nr":2}""");
        Assert.Single(a.Antworten);
        a.Rechner.Freigeben();
        Assert.True(seite.Zu);
        Assert.False(a.Rechner.Offen);
        a.Rechner.Rechne(Anfrage(3));
        Assert.Equal(2, a.Seiten.Count);
    }

    [Fact]
    public async Task NachDemDrittenAbsturzIstDerRechnerAus()
    {
        var a = new Aufbau();
        a.Rechner.Rechne(Anfrage(1));
        for (int i = 0; i < 3; i++)
        {
            a.Seiten[i].Geladen.SetResult();
            await a.Rechner.Lauf;
            Assert.Single(a.Seiten[i].Anfragen);
            a.Seiten[i].Stuerze();
        }
        Assert.Equal(3, a.Seiten.Count);
        Assert.All(a.Seiten, s => Assert.True(s.Zu));
        Assert.Equal([RechnerAus.Absturz], a.Aus);
        a.Rechner.Rechne(Anfrage(2));
        Assert.Equal(3, a.Seiten.Count);
        Assert.Equal(RechnerAus.Absturz, a.Rechner.Grund);
    }

    [Theory]
    [InlineData(true, RechnerAus.Laufzeit, 1)]
    [InlineData(false, RechnerAus.Absturz, 3)]
    public async Task FehlendeLaufzeitSchaltetSofortAus(bool laufzeit, RechnerAus grund, int versuche)
    {
        var a = new Aufbau(() =>
        {
            var s = new Seite { StartFehler = laufzeit ? new LaufzeitFehlt(new InvalidOperationException()) : new InvalidOperationException() };
            s.Geladen.SetResult();
            return s;
        });
        a.Rechner.Rechne(Anfrage(1));
        await a.Rechner.Lauf;
        Assert.Equal([grund], a.Aus);
        Assert.Equal(versuche, a.Seiten.Count);
    }

    [Fact]
    public async Task FehlendeDatenSchaltenAus()
    {
        var a = new Aufbau(daten: () => throw new FileNotFoundException());
        a.Rechner.Rechne(Anfrage(1));
        await a.Rechner.Lauf;
        Assert.Equal([RechnerAus.Daten], a.Aus);
        Assert.Empty(a.Seiten);
    }

    [Fact]
    public void KerneSindBegrenzt()
    {
        Assert.Equal([1, 1, 2, 4, 4], new[] { 1, 2, 4, 8, 32 }.Select(StellungRegeln.Kerne));
    }

    [Fact]
    public void ProbeStubSprichtDieSchnittstelle()
    {
        var node = new[] { "node", "/opt/homebrew/bin/node", "/usr/local/bin/node" }.FirstOrDefault(Laeuft);
        if (node is null) return;
        var s = Stand();
        var a = Zweimal(s, Planbild(Meine), Umfeld(R32))!;
        var stub = Path.Combine(AppContext.BaseDirectory, "stellung-stub", "rechner.js");
        var start = new ProcessStartInfo(node) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardInputEncoding = new System.Text.UTF8Encoding(false) };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add("globalThis.stellungRueckruf=t=>process.stdout.write(t);require(process.argv[1]);stellung.start('{}',{kerne:4});stellung.rechne(JSON.parse(require('fs').readFileSync(0,'utf8')))");
        start.ArgumentList.Add(stub);
        using var p = Process.Start(start)!;
        p.StandardInput.Write(a.Json());
        p.StandardInput.Close();
        var text = p.StandardOutput.ReadToEnd();
        var fehler = p.StandardError.ReadToEnd();
        Assert.True(p.WaitForExit(10000));
        Assert.True(text.Length > 0, fehler);
        Assert.True(s.Antwort(StellungAntwort.Lies(text)!));
        Assert.Contains("ZielRow", s.Rat!.Schluessel);
        Assert.Equal((2, 3, 0), (s.Rat!.Pfeile.Count, s.Rat.Pfeile[0].ZielRow, s.Rat.Pfeile[0].ZielCol));
        Assert.True(s.Rat.Pfeile[1].Tausch);
    }

    private static bool Laeuft(string programm)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(programm, "--version") { RedirectStandardOutput = true })!;
            return p.WaitForExit(5000) && p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
