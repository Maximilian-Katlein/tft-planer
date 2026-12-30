using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class BrettTests
{
    private static readonly DataStore Store =
        new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));

    private static Comp Ahri => Store.Plan.Comps.First(c => c.Items[0].Unit.Bild == "ahri");
    private static BrettUnit U(string bild, int sterne = 1) => new(bild, sterne);
    private static Dictionary<string, int> Besitz(IEnumerable<BrettUnit> b) => b.ToDictionary(u => u.Bild, u => u.Sterne == 2 ? 3 : 1);

    private static BrettLage? Frage(string runde, int level, Dictionary<string, int> bestand, IReadOnlyList<BrettUnit>? lesung = null, string[]? shop = null, string[]? gesehen = null, ItemLage? items = null, Serie? serie = null)
    {
        var r = Runde.Parse(runde)!;
        return BrettPlaner.Lage(new BrettFrage(Ahri, Ahri.IndexForRound(r), r, level, 20, bestand, lesung?.Select(u => u.Sterne).ToList() ?? [], shop ?? [], gesehen ?? [], items, serie), Store);
    }

    private static readonly BrettUnit[] Schwach = [U("zoe"), U("taric"), U("lucian"), U("illaoi"), U("galio"), U("annie")];
    private static readonly BrettUnit[] Stark = [U("zoe", 2), U("taric", 2), U("lucian", 2), U("illaoi", 2), U("galio", 2), U("annie")];
    private static ItemLage Items(int n) => new([new Traeger("zoe", true, Enumerable.Repeat("da_spearofshojin", n).ToList(), 0, 0, 0)], []);

    [Fact]
    public void CoachStartsOnceGoldAndShopHaveSettled()
    {
        HudStand Hud(int? gold, params string[] shop) => new(5, gold, []) { ShopAlle = [.. shop] };
        var (alt, neu, halb, ohne) = (Hud(20, "annie", "zac"), Hud(27, "jax", "zoe"), Hud(20, "jax", "zoe"), Hud(null, "jax", "zoe"));
        Assert.True(neu.Steht(neu, alt));
        Assert.False(neu.Steht(alt, alt) || alt.Steht(alt, alt) || halb.Steht(halb, alt) || ohne.Steht(ohne, alt) || neu.Steht(neu, null));
        Assert.Contains("Gold", ClaudeCoach.Ansporn(true));
        Assert.DoesNotContain("Gold", ClaudeCoach.Ansporn(false));
    }

    [Fact]
    public void NoStandInForAUnitThatIsInTheShop()
    {
        var bestand = new Dictionary<string, int> { ["taric"] = 3, ["karthus"] = 1, ["lucian"] = 1, ["illaoi"] = 2 };
        Assert.DoesNotContain(Frage("2-5", 5, bestand, shop: ["zoe", "olaf"])!.Ersatz, e => e.Fuer.Bild == "zoe");
        Assert.Contains(Frage("2-5", 5, bestand, shop: ["olaf"])!.Ersatz, e => e.Fuer.Bild == "zoe");
    }

    [Fact]
    public void EveryChampionHasRoleNameAndPicture()
    {
        Assert.All(Store.Traits.Units.Keys, k =>
        {
            Assert.NotEqual("", BrettPlaner.Rolle(k, Store));
            Assert.NotNull(Store.UnitOderStart(k));
            Assert.True(File.Exists(Store.ImagePath(k)), k);
        });
        Assert.Equal("missfortune", Store.UnitOderStart("Miss Fortune")?.Bild);
        Assert.Equal("lux", Store.UnitOderStart("Lux")?.Bild);
        Assert.Null(Store.UnitOderStart("Quatsch"));
    }

    [Fact]
    public void KarthusAndZiggsStandInForZoe()
    {
        var l = Frage("2-5", 5, new() { ["taric"] = 3, ["karthus"] = 1, ["lucian"] = 1, ["illaoi"] = 2 }, shop: ["ziggs", "camille", "olaf"])!;
        var statt = l.Ersatz.First(e => e.Fuer.Bild == "zoe");
        Assert.Equal("karthus", statt.Units[0].Bild);
        Assert.Contains(statt.Units, u => u.Bild == "ziggs");
        Assert.Contains("da_spearofshojin", statt.Items);
        Assert.True(l.Uebergang);
        Assert.Contains(l.Kaeufe, u => u.Bild == "ziggs");
        Assert.DoesNotContain(l.Kaeufe, u => u.Bild == "camille");
        Assert.Contains("karthus", l.Schutz);
        Assert.DoesNotContain("ziggs", l.Schutz);
    }

    [Fact]
    public void StandInsAreAffordableAndUnlocked()
    {
        var zu = Store.Freischaltungen(Store.Plan.Patch);
        Assert.All(Frage("2-5", 5, new() { ["taric"] = 1 })!.Ersatz.SelectMany(e => e.Units), u => Assert.True(u.Kosten <= 2 && !zu.ContainsKey(u.Bild), u.Name));
        foreach (var c in Store.Plan.Comps)
            for (int p = 0; p < c.Phasen.Count; p++)
            {
                if (Runde.Parse(c.Phasen[p].Ab) is not { } r) continue;
                var l = BrettPlaner.Lage(new BrettFrage(c, p, r, c.Phasen[p].Board.Count, 20, new Dictionary<string, int> { ["gnar"] = 1 }, [], [], [], null, null), Store);
                var ziel = c.Phasen[p].Board.Select(u => u.Bild).ToHashSet();
                Assert.True(l is null || l.Ersatz.Count == 2 && l.Ersatz.All(e => e.Units.Count > 0 && e.Units.All(u => !ziel.Contains(u.Bild))), $"{c.Name} {c.Phasen[p].Ab}");
            }
    }

    [Fact]
    public void WeakAndStrongBoardsAreToldApart()
    {
        BrettUrteil? Urteil(BrettUnit[] b, string runde = "3-2", ItemLage? items = null, Serie? serie = null) => Frage(runde, 6, Besitz(b), b, items: items, serie: serie)?.Urteil;
        Assert.Equal(BrettUrteil.Schwach, Urteil(Schwach));
        Assert.Equal(BrettUrteil.Schwach, Urteil(Schwach, items: Items(0)));
        Assert.Equal(BrettUrteil.Stark, Urteil(Stark, items: Items(3)));
        Assert.Equal(BrettUrteil.Stark, Urteil(Stark, serie: new Serie(Flamme.Sieg, 3)));
        Assert.Equal(BrettUrteil.Ok, Urteil(Stark, items: Items(3), serie: new Serie(Flamme.Niederlage, 2)));
        Assert.Equal(BrettUrteil.Ok, Urteil(Schwach, serie: new Serie(Flamme.Sieg, 3)));
        Assert.NotEqual(BrettUrteil.Stark, Urteil(Stark, "5-1", Items(3)));
        Assert.Null(Frage("3-2", 6, Besitz(Schwach))!.Urteil);
        Assert.Null(Frage("1-3", 3, new() { ["zoe"] = 1 }));
    }

    [Fact]
    public void StartedMidGameThereIsAVerdictButNoFalseGaps()
    {
        var l = Frage("4-2", 7, new() { ["taric"] = 1 }, Schwach)!;
        Assert.Equal(BrettUrteil.Schwach, l.Urteil);
        Assert.False(l.Uebergang);
        Assert.Empty(l.Ersatz);
        Assert.Empty(l.Jetzt);
        Assert.Equal(BrettUrteil.Schwach, Frage("3-2", 6, new(), Schwach)!.Urteil);
    }

    [Fact]
    public void TransitionEndsWhenTheCompStands()
    {
        var fertig = Ahri.Phasen[4].Board;
        var ganz = Frage("4-2", 8, fertig.ToDictionary(u => u.Bild, _ => 3), fertig.Select(u => U(u.Bild, 2)).ToList())!;
        Assert.False(ganz.Uebergang);
        Assert.Empty(ganz.Ersatz);
        Assert.False(ganz.ZeigtBoard(false));
        var bestand = fertig.Where(u => u.Bild != "ahri").ToDictionary(u => u.Bild, _ => 1);
        bestand["karthus"] = 3;
        var ohne = Frage("4-2", 8, bestand)!;
        Assert.True(ohne.Uebergang);
        Assert.Equal("ahri", ohne.Fehlt[0].Bild);
        Assert.Equal("ahri", ohne.Ersatz[0].Fuer.Bild);
        Assert.Equal("karthus", ohne.Ersatz[0].Units[0].Bild);
    }

    [Fact]
    public void UpgradesOutsideTheCompReachTheBoard()
    {
        var l = Frage("3-2", 6, new() { ["ashe"] = 3, ["sett"] = 3, ["elise"] = 3, ["zoe"] = 1, ["karthus"] = 1, ["annie"] = 1, ["taric"] = 1, ["lux"] = 1 }, shop: ["olaf"])!;
        Assert.Equal(6, l.Jetzt.Count);
        Assert.All(new[] { "ashe", "sett", "elise" }, b => Assert.Contains(l.Jetzt, u => u.Bild == b));
        Assert.True(l.Jetzt.Count(u => BrettPlaner.Rolle(u.Bild, Store) == "tank") >= 2);
    }

    [Fact]
    public void OwnershipComesFromPurchasesAndKnownCarriers()
    {
        var sicher = new ItemLage([new Traeger("zoe", true, [], 0, 0, 0), new Traeger("lux", false, [], 0, 0, 0)], []);
        Assert.Equal(new Dictionary<string, int> { ["sett"] = 2, ["zoe"] = 1 }, BrettPlaner.Bestand(sicher, new Dictionary<string, int> { ["sett"] = 2 }));
        var stand = new FigurenStand([1], new Runde(3, 2));
        Assert.Equal([1], BrettPlaner.Frisch(stand, new Runde(3, 3)));
        Assert.Empty(BrettPlaner.Frisch(stand, new Runde(3, 6)));
        var e = new Einkauf();
        e.Neu(["ahri", "zoe", "zoe"]);
        e.Neu(["ahri"]);
        Assert.Equal(2, e.Kopien["zoe"]);
        e.Neu(["ahri", "zoe"]);
        Assert.Equal(1, e.Kopien["zoe"]);
    }

    [Fact]
    public void CoachBuysAnyChampion()
    {
        var rat = LiveRat.Parse("""{"aktion":"KAUFEN","empfehlung":"x","kaufen":["Lux","Karthus"]}""", Store.Plan.Comps, null, Store)!;
        Assert.Equal(["lux", "karthus"], rat.KaufUnits(Store).Select(u => u.Bild));
        Assert.Empty(rat.UnmappedBuys(Store));
    }

    [Fact]
    public void PromptCarriesVerdictTransitionAndStandIns()
    {
        var brett = Schwach.Where(u => u.Bild != "zoe").Append(U("karthus")).ToArray();
        var z = string.Join("\n", BrettPlaner.Zeilen(Frage("3-2", 6, Besitz(brett), brett)!, Ahri, 6, false, Store));
        Assert.Contains("BRETT: SCHWACH", z);
        Assert.Contains("ÜBERGANG: Ahri", z);
        Assert.Contains("STÄRKSTES BOARD", z);
        Assert.Contains("statt Zoe: Karthus (gekauft)", z);
        var prompt = ClaudeCoach.BuildSessionPrompt(Store.Plan, AppLanguage.De, null);
        Assert.Contains("20. Stärkstes Board", prompt);
        Assert.Contains("traeger, fehlt, items", prompt);
    }
}
