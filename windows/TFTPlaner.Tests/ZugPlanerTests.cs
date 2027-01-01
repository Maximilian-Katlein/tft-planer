using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class ZugPlanerTests
{
    private static readonly DataStore Store = Speicher();
    private static readonly int Index = 0;
    private static readonly Comp Comp = Store.Plan.Comps[Index];
    private static readonly string Plan1 = Comp.Board[0].Bild, Plan2 = Comp.Board[1].Bild, Plan3 = Comp.Board[2].Bild;
    private static readonly string[] Fremd = Store.Strategie.Units.Where(u => u.Value.Kosten == 1 && Store.Traits.Units.ContainsKey(u.Key) && Comp.Board.All(b => b.Bild != u.Key)
        && Comp.Phasen.SelectMany(p => p.Board).All(b => b.Bild != u.Key)).Select(u => u.Key).Order(StringComparer.Ordinal).ToArray();

    private static DataStore Speicher()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-zug-" + Guid.NewGuid().ToString("N")));
        store.Waehle(CoachStil.Engine);
        return store;
    }

    private static VerlaufRat Rat(string zug, IReadOnlyList<VerlaufKarte>? karten = null, int boden = 0, int teil = 0, int noch = 0, int ziellevel = 0, EngineZiel? ziel = null, bool offen = false) =>
        new(zug, Comp.Quelle!, false, null, boden, teil, noch, ziellevel, karten ?? [], false, [], null!, [], ziel ?? new EngineZiel("", 0, 0), offen, 0);

    private static LeserFigur F(string unit, int row, int col, int sterne = 1, params string[] items) => new(unit, sterne, items, row, col, .9);
    private static BankFigur B(string unit, int platz, int sterne = 1) => new(unit, sterne, [], platz, .9);
    private static VerlaufKarte K(string unit, int platz, bool spaeter = false) => new(platz, unit, 1, "", spaeter);

    private static Zugplan Baue(VerlaufRat rat, EigenerStand? stand, int level, int gold, string runde = "3-2", ItemRat? items = null, ItemLage? lager = null, string?[]? shop = null, IReadOnlySet<string>? schutz = null, IReadOnlySet<string>? gesperrt = null) => ZugPlaner.Baue(new ZugFrage(rat,
        new EngineLage(level, 0, gold, 80, 0, new Dictionary<string, double>(), new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], [], null, Runde.Parse(runde)!, shop ?? [], stand is null ? null : Bestand.Kopien(stand)),
        Comp, Index, Comp.IndexForRound(Runde.Parse(runde)!), stand, [], lager, items, null, null, schutz, gesperrt), Store);

    private static EigenerStand Stand(LeserFigur[] brett, BankFigur[] bank, string runde = "3-2") => new(Runde.Parse(runde)!, brett, bank);

    [Fact]
    public void AFreeSlotIsFilledFromTheBenchWithHexAndBenchSlot()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3), F(Fremd[0], 0, 2)], [B(Plan2, 4)]), 3, 20);

        var s = Assert.Single(plan.Stellen);
        Assert.Equal((Plan2, 4, false), (s.Unit.Bild, s.VonBank, s.AusShop));
        Assert.Null(s.Statt);
        Assert.InRange(s.Row, 0, 3);
        Assert.InRange(s.Col, 0, 6);
        Assert.DoesNotContain((s.Row, s.Col), new[] { (0, 3), (0, 2) });
    }

    [Fact]
    public void WaitingKeepsThePathAndGivesNoOrders()
    {
        var runde = Runde.Parse("3-2")!;
        int phase = Comp.IndexForRound(runde);
        var stand = Stand([F(Plan1, 0, 3)], [B(Plan2, 4)]);
        var warten = new ZugWarten("3-2", "liest");
        var plan = ZugPlaner.Warte(Comp, Index, phase, runde, stand, false, false, warten, null);

        Assert.Empty(plan.Kaeufe);
        Assert.Empty(plan.Stellen);
        Assert.Empty(plan.Verkaeufe);
        Assert.Null(plan.Bau);
        Assert.Equal((Comp.Phasen.Count, Comp.Name, 2), (plan.Weg.Schritte.Count, plan.Weg.Comp, plan.Weg.Da));
        Assert.Equal(WegStand.Jetzt, plan.Weg.Schritte[phase].Stand);
        Assert.Equal([ZugTeil.Warten], ZugTexte.Teile(plan, new ZugLage(null, null)));

        var vorschau = ZugPlaner.Warte(Comp, Index, phase, runde, stand, false, true, warten, null);
        Assert.Equal(Comp.CurrentLayout(phase).Count, vorschau.Stellen.Count);
        Assert.Equal([ZugTeil.Warten], ZugTexte.Teile(vorschau, new ZugLage(null, null)));
    }

    [Fact]
    public void AFullBoardIsLeftAloneUnlessTheSwapIsClear()
    {
        var gleich = Baue(Rat("SPAREN"), Stand([F(Fremd[0], 0, 3), F(Fremd[1], 0, 2)], [B(Fremd[2], 1)]), 2, 20);
        Assert.DoesNotContain(gleich.Stellen, s => s.VonBank is not null || s.Statt is not null);

        string stark = Comp.CurrentLayout(Comp.IndexForRound(Runde.Parse("4-2")!)).MaxBy(h => h.Kosten)!.Bild;
        var klar = Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3, 2), F(Fremd[0], 3, 3)], [B(stark, 5, 2)], "4-2"), 2, 20, "4-2");
        var tausch = Assert.Single(klar.Stellen);
        Assert.Equal((stark, Fremd[0], 5), (tausch.Unit.Bild, tausch.Statt!.Bild, tausch.VonBank));
    }

    [Fact]
    public void AUnitWithItemsIsNeverSwappedOut()
    {
        string stark = Comp.Board.MaxBy(h => h.Kosten)!.Bild;
        var plan = Baue(Rat("SPAREN"), Stand([F(Fremd[0], 3, 3, 1, "bf"), F(Fremd[1], 0, 3, 1, "bf")], [B(stark, 5, 2)], "4-2"), 2, 20, "4-2");
        Assert.DoesNotContain(plan.Stellen, s => s.VonBank is not null || s.Statt is not null);
    }

    [Fact]
    public void ABoughtUnitGoesToTheBoardWhenALevelFreesASlot()
    {
        var karten = new[] { K(Plan2, 0), K(Plan3, 3, true) };
        var ohne = Baue(Rat("SPAREN", karten), Stand([F(Plan1, 0, 3)], []), 1, 20);
        Assert.Equal((Plan2, false), (Assert.Single(ohne.Kaeufe).Unit.Bild, ohne.Kaeufe[0].AufsFeld));

        var mit = Baue(Rat("LEVEL", karten, noch: 8, ziellevel: 2), Stand([F(Plan1, 0, 3)], []), 1, 20);
        Assert.True(Assert.Single(mit.Kaeufe).AufsFeld);
        Assert.True(Assert.Single(mit.Stellen).AusShop);
        Assert.Equal((GoldArt.Level, 8, 2), (mit.Gold.Art, mit.Gold.Zahl, mit.Gold.Level));
    }

    [Fact]
    public void TwoCopiesInTheShopCountAsOneOrderAndShowTheUpgrade()
    {
        var plan = Baue(Rat("SPAREN", [K(Plan1, 1), K(Plan1, 4)]), Stand([F(Plan1, 0, 3)], []), 1, 20);
        var kauf = Assert.Single(plan.Kaeufe);
        Assert.Equal(new[] { 1, 4 }, kauf.Plaetze);
        Assert.Equal((2, true), (kauf.Sterne, kauf.AufsFeld));
    }

    [Fact]
    public void OnlyUselessBenchUnitsAreSoldAndNeverOnesBoughtOrPlaced()
    {
        var stand = Stand([F(Plan1, 0, 3), F(Fremd[0], 0, 2)], [B(Plan2, 1), B(Fremd[1], 2), B(Fremd[2], 3)], "4-2");
        var plan = Baue(Rat("SPAREN", [K(Fremd[1], 0)]), stand, 2, 50, "4-2");
        Assert.Equal((Fremd[2], (int?)3), (Assert.Single(plan.Verkaeufe).Unit.Bild, plan.Verkaeufe[0].Platz));
    }

    [Fact]
    public void EveryUselessBenchUnitIsSoldAndTheGoldIsNamed()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3)], [B(Fremd[0], 1), B(Fremd[1], 2), B(Fremd[2], 3), B(Fremd[3], 4)]), 1, 28);
        Assert.Equal([1, 2, 3, 4], plan.Verkaeufe.Select(v => v.Platz).Order());
        Assert.All(plan.Verkaeufe, v => Assert.Equal(1, v.Gold));
        Assert.Equal(32, plan.NachVerkauf);
        Assert.Equal((GoldArt.Sparen, 30), (plan.Gold.Art, plan.Gold.Zahl));
        Assert.Equal("+4 Gold, dann 32", ZugTexte.Erloes(plan, AppLanguage.De));
        Assert.Equal(4, ZugTexte.Verkaufsgruppen(plan).Count);
    }

    [Fact]
    public void CopiesOfAFinishedExpensiveUnitAreSoldAndCheapOnesStayForThreeStars()
    {
        int Kosten(string u) => Store.Strategie.Units[u].Kosten;
        var teuer = Comp.Board.Select(b => b.Bild).First(u => Kosten(u) >= ZugPlaner.Drittsternlos);
        var billig = Comp.Board.Select(b => b.Bild).First(u => Kosten(u) is > 0 and < ZugPlaner.Drittsternlos);
        var plan = Baue(Rat("SPAREN"), Stand([F(teuer, 3, 3, 2), F(billig, 0, 3, 2)], [B(teuer, 1), B(teuer, 2), B(billig, 3)], "4-5"), 2, 34, "4-5");
        Assert.Equal([1, 2], plan.Verkaeufe.Select(v => v.Platz).Order());
        Assert.Equal((teuer, 2), (Assert.Single(ZugTexte.Verkaufsgruppen(plan)).Unit.Bild, ZugTexte.Verkaufsgruppen(plan)[0].Zahl));
    }

    [Fact]
    public void AFinishedMainUnitIsNeverTheReasonToRoll()
    {
        int Kosten(string u) => Store.Strategie.Units[u].Kosten;
        var haupt = Comp.Board.Select(b => b.Bild).First(u => Kosten(u) == 4);
        var fertig = Baue(Rat("ROLLEN", boden: 20, ziel: new EngineZiel(haupt, 3, 3)), Stand([F(haupt, 3, 3, 2)], [], "4-5"), 8, 50, "4-5");
        Assert.NotNull(fertig.Gold.Bis);
        Assert.NotEqual(haupt, fertig.Gold.Bis!.Bild);
        Assert.Equal(2, fertig.Gold.BisSterne);
        var alle = Comp.Board.Where(b => Kosten(b.Bild) > 0).Select((b, i) => F(b.Bild, i / 7, i % 7, 2)).ToArray();
        Assert.Equal(GoldArt.Sparen, Baue(Rat("ROLLEN", boden: 20, ziel: new EngineZiel(haupt, 3, 3)), Stand(alle, [], "4-5"), 8, 50, "4-5").Gold.Art);
    }

    [Fact]
    public void ALockedUnitIsNotARollTargetWhileAnotherOneIsOpen()
    {
        int Kosten(string u) => Store.Strategie.Units[u].Kosten;
        var haupt = Comp.Board.Select(b => b.Bild).First(u => Kosten(u) == 4);
        var rat = Rat("ROLLEN", boden: 20, ziel: new EngineZiel(haupt, 0, 3));
        Assert.Equal(haupt, Baue(rat, Stand([F(Plan1, 0, 3)], [], "4-2"), 8, 50, "4-2").Gold.Bis!.Bild);
        var zu = Baue(rat, Stand([F(Plan1, 0, 3)], [], "4-2"), 8, 50, "4-2", gesperrt: new HashSet<string> { haupt });
        Assert.Equal(GoldArt.Rollen, zu.Gold.Art);
        Assert.NotEqual(haupt, zu.Gold.Bis!.Bild);

        var alle = Comp.Board.Where(b => Kosten(b.Bild) > 0 && b.Bild != haupt).Select((b, i) => F(b.Bild, i / 7, i % 7, 2)).ToArray();
        var letzte = Baue(rat, Stand(alle, [], "4-2"), 8, 50, "4-2", gesperrt: new HashSet<string> { haupt });
        Assert.Equal((GoldArt.Rollen, haupt), (letzte.Gold.Art, letzte.Gold.Bis!.Bild));
    }

    [Fact]
    public void ProtectedUnitsAreSoldOnlyWhenTheBenchIsFull()
    {
        var schutz = new HashSet<string> { Fremd[0] };
        var wenig = Baue(Rat("SPAREN", offen: true), Stand([F(Plan1, 0, 3)], [B(Fremd[0], 1), B(Fremd[1], 2)], "2-3"), 1, 18, "2-3", schutz: schutz);
        Assert.Equal(Fremd[1], Assert.Single(wenig.Verkaeufe).Unit.Bild);
        var voll = Enumerable.Range(1, 9).Select(i => B(Fremd[i - 1], i)).ToArray();
        var alle = voll.Select(b => b.Unit!).ToHashSet();
        Assert.Equal(2, Baue(Rat("SPAREN", offen: true), Stand([F(Plan1, 0, 3)], voll, "2-3"), 1, 18, "2-3", schutz: alle).Verkaeufe.Count);
    }

    [Fact]
    public void ThePlannedItemIsNamedBeforeTheBoardIsRead()
    {
        var kit = Comp.Items[0];
        var schritt = new ItemSchritt(kit.Unit, kit.Items[0], new ItemStatus(ItemZustand.Bauen, Store.Items.Rezept(kit.Items[0].Bild)));
        var rat = new ItemRat(Comp.Items, [], [schritt], null);
        Assert.Equal(kit.Items[0].Bild, Baue(Rat("SPAREN"), null, 4, 20, items: rat).Bau!.Item.Bild);
    }

    [Fact]
    public void AWeakCardNeverCostsInterestWhileSaving()
    {
        var stand = Stand([F(Plan1, 0, 3)], []);
        VerlaufKarte Karte(double wert) => new(0, Fremd[0], wert, "", false);
        Assert.Empty(Baue(Rat("SPAREN", [Karte(.3)]), stand, 1, 30).Kaeufe);
        Assert.Single(Baue(Rat("SPAREN", [Karte(.3)]), stand, 1, 31).Kaeufe);
        Assert.Single(Baue(Rat("SPAREN", [Karte(.5)]), stand, 1, 30).Kaeufe);
        Assert.Single(Baue(Rat("SPAREN", [Karte(.3)]), stand, 1, 60).Kaeufe);
        Assert.Single(Baue(Rat("ROLLEN", [Karte(.3)]), stand, 1, 30).Kaeufe);
    }

    [Fact]
    public void ALoosePairIsSoldOnlyWhenTheNextTenIsWithinReach()
    {
        BankFigur[] bank = [B(Fremd[0], 1), B(Fremd[0], 2)];
        Assert.Single(Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3)], bank, "2-5"), 1, 19, "2-5").Verkaeufe);
        Assert.Empty(Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3)], bank, "2-5"), 1, 17, "2-5").Verkaeufe);
    }

    [Fact]
    public void AMisplacedUnitGetsAMoveFromHexToHex()
    {
        var (unit, feld) = Store.Zuglehre.Felder.Select(f => (f.Key, f.Value["ohne"])).First(f => Zuglehre.Reihe(f.Item2, 3) - Zuglehre.Reihe(f.Item2, 0) > ZugPlaner.Fehlstellung);
        var plan = Baue(Rat("SPAREN"), Stand([F(unit, 0, 3)], [], "4-2"), 1, 20, "4-2");
        var zug = Assert.Single(plan.Stellen);
        Assert.Equal((unit, (0, 3)), (zug.Unit.Bild, zug.VonFeld));
        Assert.True(Zuglehre.Reihe(feld, zug.Row) > Zuglehre.Reihe(feld, 0));

        Assert.Empty(Baue(Rat("SPAREN"), Stand([F(unit, zug.Row, zug.Col)], [], "4-2"), 1, 20, "4-2").Stellen);
        Assert.Empty(Baue(Rat("SPAREN"), Stand([F(unit, 0, 3)], [], "2-2"), 1, 20, "2-2").Stellen);
    }

    private static readonly string[] Tanks = Store.Strategie.Units.Keys.Where(u => Store.Traits.Units.ContainsKey(u) && BrettPlaner.Rolle(u, Store) == "tank" && Store.Zuglehre.Feld(u, "ohne") is not null).Order(StringComparer.Ordinal).Take(3).ToArray();

    [Fact]
    public void BehindAGargoyleHolderTheOtherTanksStepBack()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Tanks[0], 0, 3, 2, "da_gargoylestoneplate"), F(Tanks[1], 0, 2), F(Tanks[2], 0, 4)], [], "3-2"), 3, 20);
        Assert.Equal([Tanks[1], Tanks[2]], plan.Stellen.Select(s => s.Unit.Bild).Order(StringComparer.Ordinal));
        Assert.All(plan.Stellen, s => Assert.True(s.Row > 0 && s.VonFeld is not null));
        Assert.Equal(2, plan.Stellen.Select(s => (s.Row, s.Col)).Distinct().Count());

        var fertig = Baue(Rat("SPAREN"), Stand([F(Tanks[0], 0, 3, 2, "da_gargoylestoneplate"), .. plan.Stellen.Select(s => F(s.Unit.Bild, s.Row, s.Col))], [], "3-2"), 3, 20);
        Assert.Empty(fertig.Stellen);
        Assert.Empty(Baue(Rat("SPAREN"), Stand([F(Tanks[0], 0, 3, 2), F(Tanks[1], 0, 2), F(Tanks[2], 0, 4)], [], "2-5"), 3, 20, "2-5").Stellen);
    }

    [Fact]
    public void TheGargoyleHolderGoesToTheFrontAndANewTankLandsBehind()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Tanks[0], 2, 3, 2, "da_gargoylestoneplate")], [B(Tanks[1], 4)], "3-2"), 2, 20);
        Assert.Equal(0, plan.Stellen.Single(s => s.Unit.Bild == Tanks[0]).Row);
        Assert.True(plan.Stellen.Single(s => s.Unit.Bild == Tanks[1]).Row > 0);
    }

    [Fact]
    public void TheGargoyleHolderMovesFirst()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Tanks[1], 0, 3), F(Tanks[0], 1, 2, 2, "da_gargoylestoneplate"), F(Tanks[2], 0, 2)], [], "3-2"), 3, 20);
        Assert.Equal((Tanks[0], 0), (plan.Stellen[0].Unit.Bild, plan.Stellen[0].Row));
        Assert.All(plan.Stellen.Skip(1), s => Assert.True(s.Row > 0));
    }

    [Fact]
    public void ArrowsThatPutAnotherUnitBesideTheGargoyleHolderAreDropped()
    {
        LeserFigur[] brett = [F(Tanks[0], 0, 3, 2, "da_gargoylestoneplate"), F(Tanks[1], 1, 2), F(Tanks[2], 0, 5)];
        StellungPfeil Pfeil(int row, int col, int zr, int zc, bool tausch = false) => new(1, Tanks[1], row, col, zr, zc, tausch);
        Assert.True(Stellung.StoertGargoyle([Pfeil(1, 2, 0, 2)], brett));
        Assert.True(Stellung.StoertGargoyle([Pfeil(0, 3, 1, 3)], brett));
        Assert.True(Stellung.StoertGargoyle([Pfeil(1, 2, 0, 3, true)], brett));
        Assert.False(Stellung.StoertGargoyle([Pfeil(0, 3, 0, 2)], brett));
        Assert.False(Stellung.StoertGargoyle([Pfeil(1, 2, 2, 2)], brett));
        Assert.False(Stellung.StoertGargoyle([Pfeil(1, 2, 0, 2)], [F(Tanks[0], 0, 3)]));
    }

    [Fact]
    public void AFinishedItemOnTheBenchIsEquippedBeforeAnythingIsBuilt()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3)], []), 1, 20, lager: new ItemLage([], ["da_warmogsarmor", "da_component_bfsword", "da_component_bfsword", "da_component_bfsword"]));
        Assert.Equal(("da_warmogsarmor", 0, Plan1), (plan.Bau!.Item.Bild, plan.Bau.Teile.Count, plan.Bau.Traeger.Bild));
    }

    [Fact]
    public void AComponentTheCarryNeedsIsHeldInsteadOfSpent()
    {
        var (wunsch, teil, fehlt) = Comp.Items[0].Items.Select(i => (i, Store.Items.Rezept(i.Bild))).Where(x => x.Item2 is { Count: 2 } r && r[0] != r[1]).Select(x => (x.i, x.Item2![0], x.Item2[1])).First();
        var plan = Comp.Items.Take(2).SelectMany(k => k.Items).Select(i => i.Bild).ToHashSet();
        var fremd = Store.Items.Alle.First(i => i.Aus is { Count: 2 } r && r.Contains(teil) && !plan.Contains(i.Bild) && r.All(x => x != fehlt)
            && Store.Zuglehre.Item(Comp.Items[0].Unit.Bild, i.Bild) is not null).Aus!;
        var stand = Stand([F(Comp.Items[0].Unit.Bild, 3, 3, 2), F(Fremd[0], 0, 3)], [], "3-2");
        Zugplan Mit(string runde, int hp, params string[] lager)
        {
            var lage = new ItemLage([], lager);
            var frage = new ZugFrage(Rat("SPAREN"), new EngineLage(2, 0, 20, hp, 0, new Dictionary<string, double>(), new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], [], null, Runde.Parse(runde)!, [], Bestand.Kopien(stand)),
                Comp, Index, Comp.IndexForRound(Runde.Parse(runde)!), stand, [], lage, ItemPlaner.Rat(Comp, Comp.IndexForRound(Runde.Parse(runde)!), lage, Store));
            return ZugPlaner.Baue(frage, Store);
        }
        var halten = Mit("3-2", 80, [.. fremd]);
        Assert.Null(halten.Bau);
        Assert.NotNull(halten.Halten);
        Assert.Contains(halten.Halten!.Habe, fremd);
        Assert.Equal([halten.Halten.Habe, halten.Halten.Fehlt], Store.Items.Rezept(halten.Halten.Item.Bild)!.OrderBy(x => x != halten.Halten.Habe));
        Assert.Contains(ZugTeil.Bauen, ZugTexte.Teile(halten, new ZugLage(null, null)));
        Assert.Equal("Aufheben", ZugTexte.Bauwort(halten, AppLanguage.De));
        Assert.NotNull(Mit("5-1", 80, [.. fremd]).Bau);
        var jetzt = Mit("3-2", 80, teil, fehlt);
        Assert.NotNull(jetzt.Bau);
        Assert.Null(jetzt.Halten);
    }

    [Fact]
    public void ASecondAntihealItemIsNeverBuilt()
    {
        var plan = Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3, 1, "da_redbuff"), F(Plan2, 3, 3)], [], "4-2"), 2, 20, "4-2",
            lager: new ItemLage([], [.. Store.Items.Rezept("da_morellonomicon")!]));
        Assert.True(plan.Bau is null || !Antiheal.Ist(plan.Bau.Item.Bild, Store.Items));
    }

    [Fact]
    public void SavingNamesTheNextLevelOnlyWhenItIsStillAhead()
    {
        var gold = new ZugGold(GoldArt.Sparen, 50, Dann: (7, new Runde(3, 5)));
        Assert.Equal("dann Level 7 bei 3-5", ZugTexte.Dann(gold, AppLanguage.De));
        Assert.Null(ZugTexte.Dann(gold with { Dann = null }, AppLanguage.De));
        Assert.Null(ZugTexte.Dann(gold with { Art = GoldArt.Rollen }, AppLanguage.De));
    }

    [Fact]
    public void EarlyPairsStayOnTheBench()
    {
        var plan = Baue(Rat("ROLLEN", boden: 30), Stand([F(Plan1, 0, 3)], [B(Fremd[0], 1), B(Fremd[0], 2)]), 1, 40);
        Assert.Empty(plan.Verkaeufe);
        Assert.Equal((GoldArt.Rollen, 30), (plan.Gold.Art, plan.Gold.Zahl));
    }

    [Fact]
    public void WithoutAReadBoardThereAreOrdersButNoHexes()
    {
        var plan = Baue(Rat("ROLLEN", [K(Plan2, 2)], boden: 20, ziel: new EngineZiel(Plan1, 2, 3)), null, 6, 50);
        Assert.Empty(plan.Stellen);
        Assert.Empty(plan.Verkaeufe);
        Assert.Single(plan.Kaeufe);
        Assert.Equal((Plan1, 2), (plan.Gold.Bis!.Bild, plan.Gold.BisSterne));
    }

    [Fact]
    public void TheGoldenPathHasOneCurrentStepAndCountsOwnedUnits()
    {
        var weg = Baue(Rat("SPAREN"), Stand([F(Plan1, 0, 3)], [B(Plan2, 1)]), 6, 20).Weg;
        Assert.Equal((Index, 2, Comp.Board.Count), (weg.CompIndex, weg.Da, weg.Von));
        Assert.Equal(Comp.Phasen.Count, weg.Schritte.Count);
        Assert.Single(weg.Schritte, s => s.Stand == WegStand.Jetzt);
        Assert.True(weg.Schritte.Zip(weg.Schritte.Skip(1)).All(p => p.First.Stand <= p.Second.Stand));
    }

    [Fact]
    public void FourLooseComponentsBecomeAnItemOnAUnitOnTheBoard()
    {
        string[] teile = ["da_component_needlesslylargerod", "da_component_tearofthegoddess", "da_component_giantsbelt", "da_component_negatroncloak"];
        var stand = Stand([F(Plan1, 0, 3), F(Fremd[0], 3, 2)], []);
        var bau = Baue(Rat("SPAREN"), stand, 2, 20, lager: new ItemLage([], teile)).Bau!;
        Assert.Equal(2, bau.Teile.Count);
        Assert.All(bau.Teile, t => Assert.Contains(t, teile));
        Assert.Contains((bau.Row, bau.Col), new (int?, int?)[] { (0, 3), (3, 2) });
        Assert.Null(Baue(Rat("SPAREN"), stand, 2, 20, lager: new ItemLage([], teile[..2])).Bau);
    }

    [Fact]
    public void TheGameSignForAFullBoardBeatsTheCount()
    {
        var brett = new[] { F(Plan1, 0, 3), F(Fremd[0], 0, 2) };
        Assert.Empty(Baue(Rat("SPAREN"), Stand(brett, [B(Plan2, 4)]) with { Frei = false }, 3, 20).Stellen);
        Assert.Single(Baue(Rat("SPAREN"), Stand(brett, [B(Plan2, 4)]) with { Frei = true }, 2, 20).Stellen);
    }

    [Fact]
    public void AnEmptySlotIsFilledFromTheShopWhenTheBenchHasNothing()
    {
        var stand = Stand([F(Plan1, 0, 3)], []) with { Frei = true };
        var plan = Baue(Rat("SPAREN"), stand, 2, 20, shop: [null, Plan1, Fremd[0], null, null]);
        Assert.Equal((Fremd[0], 2), (Assert.Single(plan.Kaeufe).Unit.Bild, plan.Kaeufe[0].Plaetze[0]));
        Assert.True(Assert.Single(plan.Stellen).AusShop);
        Assert.Empty(Baue(Rat("SPAREN"), stand, 2, 0, shop: [null, Plan1, Fremd[0], null, null]).Kaeufe);
    }

    [Theory]
    [InlineData("SPAREN")]
    [InlineData("ROLLEN")]
    public void ThePathNamesTheSameGoldMoveAsTheOrder(string zug)
    {
        var plan = Baue(Rat(zug), Stand([F(Plan1, 0, 3)], []), 5, 40);
        Assert.Equal(plan.Gold.Art, plan.Weg.Schritte.Single(s => s.Stand == WegStand.Jetzt).Art);
    }

    [Fact]
    public void ThePathNamesTheLevelOfTheLevelOrder() =>
        Assert.Equal(7, Baue(Rat("LEVEL", ziellevel: 7), Stand([F(Plan1, 0, 3)], []), 6, 40).Weg.Schritte.Single(s => s.Stand == WegStand.Jetzt).Level);

    [Fact]
    public void BuyOrdersNeverCostMoreThanTheGoldAtHand()
    {
        var karten = new[] { K(Plan1, 0), K(Plan2, 1), K(Plan3, 2), K(Fremd[0], 3) };
        for (int gold = 0; gold < 14; gold++)
            Assert.True(Baue(Rat("SPAREN", karten), null, 5, gold).Kaeufe.Sum(k => k.Unit.Kosten * k.Plaetze.Count) <= gold);
    }

    private static GegnerBild Bild(LeserFigur[] brett, BankFigur[] bank, bool ruhig = true, GegnerPhase phase = GegnerPhase.Planung) => new(phase, brett, [], []) { Bank = bank, Ruhig = ruhig };

    [Fact]
    public void AMissingUnitIsBelievedOnlyWhenSeenTwice()
    {
        var b = new Bestand();
        var r = Runde.Parse("3-2")!;
        Assert.True(b.Merke(Bild([F(Plan1, 0, 3), F(Plan2, 0, 2), F(Plan3, 3, 3)], [B(Fremd[0], 1)]), r, 5, []));
        Assert.False(b.Merke(Bild([F(Plan1, 0, 3), F(Plan2, 0, 2)], [B(Fremd[0], 1)]), r, 5, []));
        Assert.Equal(3, b.Stand!.Brett.Count);
        Assert.True(b.Merke(Bild([F(Plan1, 0, 3), F(Plan2, 0, 2)], [B(Fremd[0], 1)]), r, 5, []));
        Assert.Equal(2, b.Stand!.Brett.Count);
    }

    [Fact]
    public void FightsWalkingUnitsAndForeignBoardsDoNotReplaceTheOwnBoard()
    {
        var b = new Bestand();
        var r = Runde.Parse("3-2")!;
        b.Merke(Bild([F(Plan1, 0, 3), F(Plan2, 0, 2), F(Plan3, 3, 3)], []), r, 5, []);
        Assert.False(b.Merke(Bild([F(Fremd[0], 0, 3)], [], phase: GegnerPhase.Kampf), r, 5, []));
        Assert.False(b.Merke(Bild([F(Fremd[0], 0, 3)], [], ruhig: false), r, 5, []));
        Assert.False(b.Merke(Bild([F(Fremd[0], 0, 3), F(Fremd[1], 0, 2), F(Fremd[2], 3, 3), F(Fremd[3], 3, 4)], []), r, 5, []));
        Assert.Equal(Plan1, b.Stand!.Brett.First(f => f.Col == 3 && f.Row == 0).Unit);
        var gegner = Bild([F(Fremd[0], 0, 3), F(Fremd[1], 0, 2), F(Fremd[2], 3, 3), F(Fremd[3], 3, 4)], []);
        for (int n = 0; n < Bestand.FremdNoetig; n++) b.Merke(gegner, r, 5, []);
        Assert.Equal(Fremd[0], b.Stand!.Brett.First(f => f.Col == 3 && f.Row == 0).Unit);
        Assert.True(b.Merke(Bild([F(Plan1, 0, 3), F(Plan2, 0, 2), F(Plan3, 3, 3)], []), r, 5, []));
        Assert.Equal(Plan1, b.Stand!.Brett.First(f => f.Col == 3 && f.Row == 0).Unit);
        Assert.NotNull(b.Gueltig(Runde.Parse("3-3")));
        Assert.Null(b.Gueltig(Runde.Parse("4-1")));
    }

    private static (LeserFigur[] Brett, string[] Namen) Runde2(string haupt, int sterne, bool verdeckt = false) =>
        ([new LeserFigur(verdeckt ? null : haupt, sterne, [], 3, 3, .9), F(Plan2, 0, 2), F(Plan3, 0, 3)], [haupt, Plan2, Plan3]);

    [Fact]
    public void AFinishedUnitStaysKnownWhenTheReaderMissesIt()
    {
        var b = new Bestand();
        void Lies(string runde, int sterne, bool verdeckt = false)
        {
            for (int n = 0; n < 2; n++) b.Merke(Bild(Runde2(Plan1, sterne, verdeckt).Brett, []), Runde.Parse(runde)!, 7, []);
        }
        Lies("4-1", 2);
        Assert.Empty(b.Fertig);
        Lies("4-2", 2);
        Assert.Equal(3, b.Fertig[Plan1]);
        Lies("4-3", 0);
        Assert.Equal(2, b.Stand!.Brett.First(f => f.Unit == Plan1).Sterne);
        Lies("4-5", 1);
        Assert.Equal(3, Bestand.Kopien(b.Stand!)[Plan1]);
        Lies("5-1", 2, true);
        Assert.Equal(3, b.Fertig[Plan1]);
        b.Vergiss();
        Assert.Empty(b.Fertig);
    }

    [Fact]
    public void ASoldUnitIsForgottenAfterTwoRounds()
    {
        var b = new Bestand();
        foreach (var r in new[] { "4-1", "4-2" }) b.Merke(Bild(Runde2(Plan1, 2).Brett, []), Runde.Parse(r)!, 7, []);
        Assert.Equal(3, b.Fertig[Plan1]);
        foreach (var r in new[] { "4-3", "4-5" })
            for (int n = 0; n < 3; n++) b.Merke(Bild([F(Plan2, 0, 2), F(Plan3, 0, 3)], []), Runde.Parse(r)!, 7, []);
        Assert.Empty(b.Fertig);
    }
}
