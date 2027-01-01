using Xunit;

namespace TFTPlaner.Tests;

public class CoachStilTests
{
    [Fact]
    public void NormalStaysAsItWas()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}"));
        Assert.Same(store.Wissen, store.WissenFuer(CoachStil.Normal));
        Assert.Empty(store.Wissen.Denkweise);
        Assert.Equal(CoachStil.Normal, CoachStilExtensions.Parse(null));
        Assert.Equal(CoachStil.Normal, CoachStilExtensions.Parse("7"));
        Assert.Equal(CoachStil.Sologesang, CoachStilExtensions.Parse("sologesang"));
        Assert.Equal("normal", new AppSettings().CoachStil);
    }

    [Theory]
    [InlineData(null, "engine")]
    [InlineData("normal", "engine")]
    [InlineData("engine", "engine")]
    [InlineData("sologesang", "sologesang")]
    public void EngineBecomesTheStandardOnce(string? vorher, string nachher)
    {
        var s = new AppSettings();
        if (vorher is not null) s.CoachStil = vorher;
        Assert.Equal(nachher, s.MitEngineAlsStandard().CoachStil);
        s.CoachStil = "normal";
        var gespeichert = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        Assert.Equal("normal", gespeichert.MitEngineAlsStandard().CoachStil);
    }

    [Fact]
    public void TargetBoardAndSalesUseTheNewMarks()
    {
        var felder = ZugPlaner.Zielfelder([new HexPlatz("Vayne", "vayne", 4, 3, 0, "carry", 3), new HexPlatz("Zac", "zac", 5, 0, 3, "tank", 2, true)]);
        var bild = ZugPlaner.Zielbild(felder, [new Verkauf(4, "Galio", "")]);
        Assert.Equal(["Vayne 3★", "Zac !"], bild.Stellen.Select(s => s.Unit.Name));
        Assert.Equal([(3, 0), (0, 3)], bild.Stellen.Select(s => (s.Row, s.Col)));
        Assert.Equal(4, Assert.Single(bild.Verkaeufe).Platz);
        Assert.NotNull(bild.Warten);
    }

    [Fact]
    public void StyleReplacesOnlyKnownRules()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}"));
        var stil = StilWissen.Load(store.ResourcesDir, CoachStil.Sologesang)!;
        var solo = store.WissenFuer(CoachStil.Sologesang);
        var ids = store.Wissen.Regeln.Select(r => r.Id).Concat(store.Wissen.Grundlagen.Select(g => g.Id).OfType<string>()).ToHashSet();
        Assert.All(stil.Ohne, id => Assert.Contains(id, ids));
        Assert.DoesNotContain(solo.Regeln, r => stil.Ohne.Contains(r.Id));
        var profi = ids.Where(id => id.StartsWith("profi-", StringComparison.Ordinal)).ToList();
        Assert.True(profi.Count >= 10);
        Assert.All(profi, id => Assert.Contains(id, stil.Ohne));
        Assert.Equal(solo.Regeln.Count, solo.Regeln.Select(r => r.Id).Distinct().Count());
        Assert.All(stil.Regeln, r =>
        {
            if (r.Id.StartsWith("coach-", StringComparison.Ordinal)) { Assert.StartsWith("Coaching-Partie", r.Quelle); return; }
            Assert.True(r.Zeitlos);
            Assert.Contains("youtube.com/watch", r.Quelle);
        });
        Assert.True(stil.Regeln.Count(r => r.Id.StartsWith("coach-", StringComparison.Ordinal)) >= 15);
        Assert.Equal(store.Wissen.Starter!.Count, solo.Starter!.Count);
        Assert.NotEmpty(solo.ForPlan("99.1").ForRank(Rang.Ohne).Denkweise);
    }

    [Fact]
    public void PromptCarriesTheThinkingOnlyWhenChosen()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}"));
        var items = ItemSperre.Block(store.Plan.Comps, store);
        var a = ClaudeCoach.BuildSessionPrompt(store.Plan, AppLanguage.De, store.Wissen, items: items);
        var b = ClaudeCoach.BuildSessionPrompt(store.Plan, AppLanguage.De, store.WissenFuer(CoachStil.Sologesang), items: items);
        Assert.DoesNotContain("SPIELWEISE", a);
        Assert.Contains("SPIELWEISE", b);
        Assert.DoesNotContain("Standard ist Fast 8", b);
        Assert.Contains("ITEMS JE CHAMPION", b);
        Assert.InRange(b.Length - a.Length, 1, 2800);
    }

    [Fact]
    public void EveryStageGetsStyleRules()
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}"));
        var solo = store.WissenFuer(CoachStil.Sologesang);
        foreach (var c in store.Plan.Comps)
            for (int stage = 2; stage <= 7; stage++)
                foreach (var (level, gold, hp) in new[] { (3, 12, 95), (6, 52, 60), (7, 30, 38), (8, 70, 14) })
                {
                    var r = Wissen.Select(SpielLage.For(new Runde(stage, 2), level, gold, hp, c), solo);
                    Assert.Contains(r, x => x.Id.StartsWith("solo-", StringComparison.Ordinal));
                    Assert.InRange(r.Count, 1, 10);
                }
    }

    [Theory]
    [InlineData("3-6", 6, 58, 70, "coach-langsam-leveln")]
    [InlineData("4-1", 7, 40, 70, "coach-teile-warten")]
    [InlineData("4-6", 8, 40, 70, "coach-neun")]
    [InlineData("5-5", 9, 30, 60, "coach-smeech-seite")]
    [InlineData("5-5", 9, 30, 60, "coach-smeech-frei")]
    [InlineData("3-3", 6, 40, 70, "coach-ahri-traene")]
    public void TipsFromTheCoachedGameArriveInTime(string runde, int level, int gold, int hp, string id)
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}"));
        var lage = SpielLage.For(Runde.Parse(runde)!, level, gold, hp, store.Plan.Comps.First(c => c.Name.StartsWith("Ahri", StringComparison.Ordinal)));
        Assert.Contains(Wissen.Select(lage, store.WissenFuer(CoachStil.Sologesang)), r => r.Id == id);
        Assert.DoesNotContain(store.Wissen.Regeln, r => r.Id == id);
    }

    [Fact]
    public void AveragePerCoachNeedsBothAndSkipsMixedGames()
    {
        var ordner = Path.Combine(Path.GetTempPath(), $"tft-stil-{Guid.NewGuid():N}");
        try
        {
            var comp = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}")).Plan.Comps[0];
            var sp = new PartienSpeicher(ordner);
            var t = new DateTime(2026, 12, 29, 12, 0, 0);
            foreach (var (stil, platz) in new[] { (CoachStil.Normal, 5), (CoachStil.Sologesang, 2), (CoachStil.Sologesang, 3) })
            {
                for (int r = 1; r <= 3; r++) { sp.NeueRunde(new Runde(2, r), comp, "19.2", 5, 90, t, stil); t = t.AddMinutes(1); }
                sp.Beenden();
                sp.SetzePlatz(platz, sp.Partien[0].Id);
                t = t.AddHours(2);
            }
            var v = CoachVergleich.Von(new PartienSpeicher(ordner).Partien);
            Assert.Equal([(CoachStil.Normal, 5.0, 1), (CoachStil.Sologesang, 2.5, 2)], v.Select(x => (x.Stil, x.Bilanz.Schnitt!.Value, x.Bilanz.Gewertet)));
            Assert.Empty(CoachVergleich.Von(sp.Partien.Where(p => p.Coach() == CoachStil.Normal)));
            sp.NeueRunde(new Runde(2, 1), comp, "19.2", 5, 90, t, CoachStil.Normal);
            sp.NeueRunde(new Runde(3, 1), comp, "19.2", 5, 90, t, CoachStil.Sologesang);
            Assert.Null(sp.Aktive!.Coach());
            Assert.Equal(["normal", "sologesang"], sp.Aktive.Coaches);
        }
        finally { if (Directory.Exists(ordner)) Directory.Delete(ordner, true); }
    }
}
