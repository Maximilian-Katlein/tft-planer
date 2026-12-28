using System.IO;
using System.Text.RegularExpressions;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class StartTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    private static IReadOnlyList<Comp> Comps => Store.Plan.Comps;
    private static int Nr(string name) => Store.Plan.Comps.FindIndex(c => c.Name.Contains(name));
    private static List<Starter> Liste => Store.Wissen.Starter ?? [];
    private static ItemLage Lager(params string[] items) => new([], items);

    private static StartLage Lage(string[] gekauft, string[] shop, ItemLage? items = null, int? fest = null) =>
        StartPlaner.Lage(Comps, Store, Liste, gekauft, shop, items, fest);

    private static StartLage Qiyana() => Lage(["qiyana", "gragas"], ["kennen", "draven"], Lager("da_component_sparringgloves"));

    [Fact]
    public void EveryStarterIsKnownAndSourced()
    {
        Assert.True(Liste.Count >= 20);
        Assert.All(Liste, s => Assert.Equal(s.Unit, Store.ChampionKey(s.Name)));
        Assert.All(Liste, s => Assert.StartsWith("https://", s.Quelle));
        Assert.All(Liste.Where(s => s.Wert >= 3), s => Assert.NotNull(Store.FindUnit(s.Unit)));
    }

    [Fact]
    public void PurchasesLeadToTheFittingComp()
    {
        var q = Qiyana();
        Assert.Equal(Nr("Qiyana"), q.Passung[0].Comp);
        Assert.Equal(3, q.Passung[0].Zeichen);
        Assert.True(StartPlaner.Traegt(Nr("Qiyana"), q));
        Assert.Contains(q.Kaeufe, u => u.Bild == "kennen");
        Assert.Superset(new HashSet<string> { "qiyana", "gragas" }, StartPlaner.Schutz(q, Comps));
    }

    [Fact]
    public void WithoutSignsOnlyStrongUnitsAreBought()
    {
        var leer = Lage([], ["seraphine"]);
        Assert.Empty(leer.Kaeufe);
        Assert.False(StartPlaner.Traegt(leer.Passung[0].Comp, leer));
        Assert.Equal(["gnar"], Lage([], ["gnar", "seraphine"]).Kaeufe.Select(u => u.Bild));
    }

    [Fact]
    public void AChosenCompStaysInCharge()
    {
        var fest = Lage(["qiyana", "gragas"], ["kennen", "braum"], fest: Nr("Draven"));
        Assert.Equal(["braum"], fest.Kaeufe.Select(u => u.Bild));
        Assert.Empty(StartPlaner.Schutz(fest, Comps));
        Assert.Equal(["da_component_tearofthegoddess"], StartPlaner.Komponenten(Lager("da_component_tearofthegoddess"), Store.Items));
    }

    [Fact]
    public void WhileTheCompIsOpenOtherCompsStayVisible()
    {
        var q = Qiyana();
        List<StartOption> Offen(string comp, string kaufen = "\"Kennen\"")
        {
            var rat = LiveRat.Parse($$"""{"aktion":"KAUFEN","runde":"2-1","kaufen":[{{kaufen}}],"empfehlung":"x","start":{"comp":{{comp}},"tempo":"SPAREN"} }""", Comps, store: Store)!;
            return StartPlaner.Optionen(q, rat, rat.KaufUnits(Store), Comps);
        }
        Assert.Equal([Nr("Draven")], Offen("null").Single(o => o.Unit.Bild == "draven").Comps);
        Assert.DoesNotContain(Offen("null"), o => o.Unit.Bild == "kennen");
        Assert.Empty(Offen($"\"{Comps[Nr("Qiyana")].Name}\""));
        Assert.Empty(Offen("null", ""));
        Assert.Empty(StartPlaner.Optionen(q, null, [], Comps));
    }

    [Theory]
    [InlineData("Draven", "draven,braum,qiyana,olaf", "Qiyana", "draven", true)]
    [InlineData("Draven", "braum,qiyana,olaf", "Qiyana", "", true)]
    [InlineData("", "qiyana,olaf", "Qiyana", "", true)]
    [InlineData("Qiyana", "qiyana,gragas,kennen", "Gragas", "qiyana,gragas", false)]
    [InlineData("Kai'Sa", "gragas,kennen", "Gragas", "", false)]
    public void TheBuyListFollowsTheCoach(string kaufen, string shop, string treffer, string soll, bool vomCoach)
    {
        var liste = kaufen.Length == 0 ? "" : $"\"{kaufen}\"";
        var rat = LiveRat.Parse($$"""{"aktion":"KAUFEN","kaufen":[{{liste}}],"empfehlung":"x"}""", Comps, store: Store)! with { ShopVorher = ["draven", "braum", "qiyana", "olaf"] };
        var e = Einkaufsliste.Bilde(rat, shop.Split(','), [Store.FindUnit(treffer)!], Comps[Nr("Qiyana")], Store);
        Assert.Equal(soll, string.Join(",", e.Units.Select(u => u.Bild)));
        Assert.Equal(vomCoach, e.VomCoach);
    }

    [Fact]
    public void TheStartPhaseEndsAfterStageTwo()
    {
        Assert.True(StartPlaner.Frueh(new Runde(2, 5), false));
        Assert.False(StartPlaner.Frueh(new Runde(2, 5), true));
        Assert.False(StartPlaner.Frueh(new Runde(2, 6), false));
        Assert.False(StartPlaner.Frueh(null, false));
    }

    [Fact]
    public void TheStartFieldOfTheCoachIsRead()
    {
        LiveRat Antwort(string start) => LiveRat.Parse($$"""{"aktion":"KAUFEN","runde":"2-1","kaufen":["Kennen"],"empfehlung":"x","start":{{start}}}""", Comps, 1)!;
        var name = Comps[Nr("Qiyana")].Name;
        Assert.Equal(new StartUrteil(StartTempo.Stark, Nr("Qiyana")), Antwort($$"""{"tempo":"STARK","comp":"{{name}}"}""").Start);
        Assert.Equal(new StartUrteil(StartTempo.Sparen, null), Antwort("""{"tempo":"SPAREN","comp":null}""").Start);
        Assert.Null(Antwort("null").Start);
        Assert.Null(Antwort("""{"tempo":"EGAL"}""").Start);
    }

    [Fact]
    public void AnOpenStartIsAPlaceholderInThePrompt()
    {
        string Frage(StartLage? start) => ClaudeCoach.BuildUserPrompt(new CoachRequest("", Nr("Vayne"), 0, new Runde(2, 1), null, [], AboAnbieter.Claude,
            CoachModell.Sonnet, "", AppLanguage.De, ItemLage: Lager("da_component_sparringgloves"), Start: start), Store);
        var offen = Frage(Qiyana());
        Assert.Contains("Gewählte Comp (Platzhalter): [", offen);
        Assert.Contains("FRÜHPHASE: Die gewählte Comp ist nur ein Platzhalter. Finde die passende.", offen);
        Assert.Contains("Von der App gezählt (Käufe, Shop, Komponenten): ", offen);
        Assert.DoesNotContain("Item-Reihenfolge", offen);
        Assert.DoesNotContain("Zielboard", offen);
        var fest = Frage(Lage([], [], fest: Nr("Vayne")));
        Assert.Contains("FRÜHPHASE: Die Comp hat der Spieler festgelegt, start.comp ist null.", fest);
        Assert.DoesNotContain("(Platzhalter)", fest);
        Assert.Contains("Item-Reihenfolge", fest);
    }

    private static Comp Reroll => Comps[Nr("Qiyana")];
    private static readonly Runde R32 = new(3, 2);

    private static Sichtung Seh(string gegner, Runde runde, (string, int)[] fremd, (string, int)[]? eigen = null) =>
        new(gegner, runde, [.. fremd.Select(u => new GeseheneUnit(u.Item1, true, u.Item2, 90)), .. (eigen ?? []).Select(u => new GeseheneUnit(u.Item1, false, u.Item2, 90))]);

    private static RivalenWarnung? Rat(IReadOnlyList<Sichtung> s, Runde? runde = null, int gold = 40, bool gewechselt = false) =>
        Rivalen.Warnung(s, Reroll, runde ?? R32, gold, gewechselt);

    private static Sichtung Hinten => Seh("a", R32, [("qiyana", 2), ("gragas", 2)], [("qiyana", 1)]);

    [Fact]
    public void OnlyRerollCompsAreCheckedDuringPlayerFights()
    {
        var kern = Rivalen.Kern(Reroll).Select(u => u.Bild).ToList();
        Assert.Equal("qiyana", kern[0]);
        Assert.Equal(["evelynn", "gragas", "qiyana"], kern.Order(StringComparer.Ordinal));
        Assert.All(Comps.Where(c => !Rivalen.IstReroll(c)), c => Assert.False(Rivalen.Faellig(R32, c)));
        Assert.True(Rivalen.Faellig(R32, Reroll));
        foreach (var r in new[] { new Runde(3, 4), new Runde(3, 7), new Runde(2, 1), new Runde(5, 2) }) Assert.False(Rivalen.Faellig(r, Reroll));
    }

    [Fact]
    public void UnsureAndForeignUnitsAreDropped()
    {
        var s = Rivalen.Lies("""{"gegner":"Test A","units":[{"unit":"Qiyana","seite":"gegner","sterne":2,"sicher":92},{"unit":"Gragas","seite":"gegner","sterne":1,"sicher":60},{"unit":"Olaf","seite":"gegner","sterne":2,"sicher":99},{"unit":"Qiyana","seite":"spieler","sterne":1,"sicher":95}]}""", R32, Reroll, Store)!;
        Assert.Equal(2, s.Units.Count);
        Assert.Equal("test a", s.Gegner);
        Assert.Null(Rivalen.Lies("nichts", R32, Reroll, Store));
    }

    [Fact]
    public void TheWarningSaysRollSwitchOrHold()
    {
        Assert.Equal(RivalenRat.Wechseln, Rat([Hinten])!.Rat);
        Assert.Equal(RivalenRat.Halten, Rat([Hinten], gold: 12)!.Rat);
        Assert.Equal(RivalenRat.Halten, Rat([Hinten], gewechselt: true)!.Rat);
        Assert.Equal(RivalenRat.Halten, Rat([Seh("a", new(3, 6), [("qiyana", 2)])], new(4, 3))!.Rat);
        Assert.Equal(RivalenRat.Rollen, Rat([Seh("a", R32, [("qiyana", 2)], [("qiyana", 2), ("gragas", 2)])])!.Rat);
        Assert.Null(Rat([Seh("a", R32, [("gragas", 1), ("evelynn", 1)])]));
        Assert.Null(Rat([Seh("a", R32, [("gragas", 2)])]));
        Assert.Null(Rat([]));
        Assert.Null(Rat([Seh("a", R32, [("qiyana", 2)], [("qiyana", 3)])]));
        Assert.NotNull(Rat([Hinten], new(4, 2)));
        Assert.Null(Rat([Hinten], new(4, 3)));
        Assert.Null(Rivalen.Warnung([Hinten], Comps[Nr("Draven")], R32, 40));
    }

    [Fact]
    public void RivalsAreCountedOnce()
    {
        var zwei = Rivalen.Merke(Seh("b", new(3, 3), [("qiyana", 2)], [("qiyana", 2), ("gragas", 2)]), [Hinten]);
        Assert.Equal(2, Rat(zwei, new(3, 3))!.Gegner);
        Assert.Equal(RivalenRat.Wechseln, Rat(zwei, new(3, 3))!.Rat);
        Assert.Single(Rivalen.Merke(Seh("a", new(3, 5), [("gragas", 1)]), [Hinten]));
        Assert.Equal(2, Rivalen.Merke(Seh("a", new(3, 5), []), [Hinten]).Count);
        var zeile = Rat([Hinten])!.Zeile(Reroll, Comps, Store);
        Assert.Contains("RIVALEN", zeile);
        Assert.Contains("Qiyana ★★", zeile);
        Assert.Contains("du 1", zeile);
        Assert.Contains("Gegner 6", zeile);
        Assert.DoesNotContain("Test", zeile);
    }

    [Fact]
    public void TheChangelogStartsWithTheShippedVersion()
    {
        var erste = Regex.Match(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "CHANGELOG.md")), @"^## Patch (\d+\.\d+\.\d+)", RegexOptions.Multiline);
        Assert.Equal(typeof(AppState).Assembly.GetName().Version!.ToString(3), erste.Groups[1].Value);
    }
}
