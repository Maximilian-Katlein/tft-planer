using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class MitspielerTests
{
    private static readonly DataStore Store = Speicher();
    private static readonly Comp Comp = Store.Plan.Comps[0];
    private static readonly string Carry = Comp.Items[0].Unit.Bild;
    private static readonly ItemInfo Wunsch = Comp.Items[0].Items[0];
    private static readonly Runde R32 = Runde.Parse("3-2")!;
    private static readonly Engine Kern = Engine.Lade(Path.Combine(AppContext.BaseDirectory, "Resources"))!;

    private static DataStore Speicher()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-mit-" + Guid.NewGuid().ToString("N")));
        store.Waehle(CoachStil.Engine);
        return store;
    }

    private static ZugFrage Frage(string[] lager, MitZug? mit = null, params string[] amCarry)
    {
        var stand = new EigenerStand(R32, [new LeserFigur(Carry, 2, amCarry, 3, 3, .9), new LeserFigur(Comp.Items[1].Unit.Bild, 1, [], 0, 3, .9)], []);
        var rat = new VerlaufRat("SPAREN", Comp.Quelle!, false, null, 0, 0, 0, 0, [], false, [], null!, [new EngineAnteil(Comp.Quelle!, .8)], new EngineZiel("", 0, 0), false, 0);
        var lage = new EngineLage(6, 8, 34, 71, -3, new Dictionary<string, double>(), new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], [], null, R32, [null, Carry], Bestand.Kopien(stand));
        var items = new ItemLage([], lager);
        int phase = Comp.IndexForRound(R32);
        return new ZugFrage(rat, lage, Comp, 0, phase, stand, [], items, ItemPlaner.Rat(Comp, phase, items, Store), null, mit);
    }

    private static string Antwort(string bauen, string comp = "", string naechste = "Sparen, dann Level 7") =>
        $$"""{"bauen":{{bauen}},"comp":"{{comp}}","warum":"passt","naechste":"{{naechste}}"}""";

    [Fact]
    public void TheBriefingKnowsEveryCompRecipeAndTheAnswerFormat()
    {
        var text = Mitspieler.System(Store, Store.WissenFuer(CoachStil.Engine), AppLanguage.De);
        Assert.All(Store.Plan.Comps, c => Assert.Contains($"- {c.Name} [", text));
        Assert.Contains("\"naechste\"", text);
        Assert.Contains("auf Deutsch", text);
        Assert.Contains("auf English", Mitspieler.System(Store, null, AppLanguage.En));
    }

    [Fact]
    public void TheSituationNamesBoardBenchGoldMoveAndCandidates()
    {
        var frage = Frage([.. Store.Items.Rezept(Wunsch.Bild)!]);
        var text = Mitspieler.Lage(frage, ZugPlaner.Baue(frage, Store), Kern, Store, ["CHANCE AUF TOP 4: 55%"], new MitZug(Runde.Parse("3-1")!, null, null, null, [], "Auf 50 sparen", null));
        Assert.StartsWith("RUNDE 3-2: Level 6, XP 8/36, 34 Gold, 71 HP, 3 Niederlagen in Folge", text);
        foreach (var teil in new[] { "FELD (2 von 6)", "ITEM-BANK: ", "MÖGLICHE ZÜGE:", "RECHNER: Gold: Sparen", "RECHNER: Items: ", "CHANCE AUF TOP 4: 55%", "DEIN PLAN AUS 3-1: Auf 50 sparen", $"{Comp.Name} 80%" }) Assert.Contains(teil, text);
        Assert.Contains("SPAREN: nächste Runde etwa 43 Gold", text);
        Assert.Contains("LEVEL 7 für 28 Gold: bleiben 6", text);
    }

    [Fact]
    public void OnlyACompleteAnswerCounts()
    {
        MitZug? Lies(string t) => Mitspieler.Lies(t, R32, [], Store);
        var gut = Lies("Gern: " + Antwort($$"""{"item":"{{Wunsch.Name}}","auf":"{{Store.UnitName(Carry)}}**"}""", Comp.Name))!;
        Assert.Equal((Wunsch.Bild, Carry, Comp.Quelle, "Sparen, dann Level 7"), (gut.Item, gut.Unit, gut.Quelle, gut.Naechste));
        Assert.True(Lies(Antwort("null"))!.Wartet);
        Assert.Null(Lies(Antwort("null"))!.Quelle);
        Assert.Null(Lies(Antwort("""{"item":"Zauberhut","auf":"Niemand"}""")));
        Assert.Null(Lies("{}"));
        Assert.Null(Lies("keine Ahnung"));
        Assert.Null(Lies(Antwort("null", naechste: new string('x', Mitspieler.Textlaenge + 1)))!.Naechste);
    }

    [Fact]
    public void ThePlannerFollowsTheAgentOnlyWhereTheMoveIsPossible()
    {
        string[] teile = [.. Store.Items.Rezept(Wunsch.Bild)!];
        var tank = Comp.Items[1].Unit.Bild;
        var wahl = ZugPlaner.Bauwahl(Frage(teile), Store).Last();
        var plan = ZugPlaner.Baue(Frage(teile, new MitZug(R32, null, wahl.Item, wahl.Unit, teile, "Danach sparen", null)), Store);
        Assert.Equal((wahl.Item, wahl.Unit, "Danach sparen"), (plan.Bau!.Item.Bild, plan.Bau.Traeger.Bild, plan.Naechste));

        var ohne = ZugPlaner.Baue(Frage(teile), Store).Bau;
        Assert.NotNull(ohne);
        var unmoeglich = ZugPlaner.Baue(Frage(teile, new MitZug(R32, null, "da_warmogsarmor", "gibtsnicht", teile, null, null)), Store).Bau;
        Assert.Equal((ohne!.Item.Bild, ohne.Traeger.Bild), (unmoeglich!.Item.Bild, unmoeglich.Traeger.Bild));

        Assert.Null(ZugPlaner.Baue(Frage(teile, new MitZug(R32, null, null, null, teile, null, null)), Store).Bau);
        Assert.NotNull(ZugPlaner.Baue(Frage(teile, new MitZug(R32, null, null, null, [], null, null)), Store).Bau);
        Assert.NotEqual(Carry, tank);
    }

    [Fact]
    public void TheAgentIsAskedAgainOnlyWhenItemsOrBoardChange()
    {
        var a = Frage(["da_component_bfsword"]);
        Assert.Equal(Mitspieler.Schluessel(a), Mitspieler.Schluessel(Frage(["da_component_bfsword"])));
        Assert.Equal(Mitspieler.Schluessel(a), Mitspieler.Schluessel(a with { Lage = a.Lage with { Gold = 3 } }));
        Assert.NotEqual(Mitspieler.Schluessel(a), Mitspieler.Schluessel(Frage(["da_component_chainvest"])));
        Assert.NotEqual(Mitspieler.Schluessel(a), Mitspieler.Schluessel(Frage(["da_component_bfsword"], null, Wunsch.Bild)));
    }
}
