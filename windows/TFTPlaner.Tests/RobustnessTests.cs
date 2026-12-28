using System.IO;
using System.Text;
using System.Text.Json;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class RobustnessTests
{
    private static DataStore LoadStore(string? userDir = null) =>
        new(Path.Combine(AppContext.BaseDirectory, "Resources"), userDir ?? Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));

    private static string Answer(string aufstellung = "[]", string gold = "54", string kaufen = "[]") =>
        $$$"""{"aktion":"HALTEN","runde":"3-2","level":6,"gold":{{{gold}}},"hp":70,"kaufen":{{{kaufen}}},"empfehlung":"Halten.","aufstellung":{{{aufstellung}}},"pivot":{"empfohlen":false,"comp":null,"grund":""}}""";

    private static int Fields(IEnumerable<HexPlatz> p) => p.Select(h => h.Row * 7 + h.Col).Distinct().Count();

    [Theory]
    [InlineData(1, 2, 1, 3, 10, null, "lv4")]
    [InlineData(3, 2, 1, 4, 12, null, "jax-seraphine")]
    [InlineData(4, 3, 2, 5, 30, null, "lv6")]
    [InlineData(1, 3, 2, 6, 54, 80, "slowroll6")]
    [InlineData(1, 3, 5, 6, 30, 70, "reroll-sparen")]
    [InlineData(0, 3, 5, 7, 60, 70, "slowroll7")]
    [InlineData(4, 4, 1, 7, 50, 35, "lv8-kritisch")]
    [InlineData(4, 4, 2, 7, 60, 70, "lv8")]
    [InlineData(2, 4, 2, 7, 20, 70, "lv8-arm")]
    [InlineData(2, 4, 2, 8, 40, 70, "roll8")]
    [InlineData(4, 4, 5, 8, 40, 30, "hp-lv8")]
    [InlineData(1, 4, 3, 6, 30, 25, "hp-reroll")]
    [InlineData(4, 5, 1, 8, 60, 70, "lv9")]
    [InlineData(4, 5, 3, 8, 30, 20, "hp-allin")]
    [InlineData(4, 5, 5, 9, 40, 60, "fuenfkosten")]
    [InlineData(1, 2, 2, 4, null, null, null)]
    public void InstantTipFitsTheSituation(int comp, int stage, int round, int level, int? gold, int? hp, string? expected)
    {
        var store = LoadStore();
        Assert.True(store.Wissen.Regeln.Count >= 40);
        Assert.Equal(expected, Wissen.Instant(SpielLage.For(new Runde(stage, round), level, gold, hp, store.Plan.Comps[comp]), store.Wissen)?.Id);
    }

    [Fact]
    public void EveryPlanTextHasAnEnglishVersion()
    {
        var german = new System.Text.RegularExpressions.Regex(@"[äöüÄÖÜß]|\b(und|oder|auf|dazu|bis|sammeln|rollen|Sterne|wechsle|raus)\b");
        foreach (var c in LoadStore().Plan.Comps)
        {
            Assert.NotNull(c.En);
            Assert.All(c.Phasen, p => Assert.False(string.IsNullOrEmpty(p.En?.Kurz) || string.IsNullOrEmpty(p.En?.Ziel)));
            var e = c.For(AppLanguage.En);
            string[] texts = [e.Name, e.Stil, e.Start, e.Pivot, e.PivotKurz, .. e.Phasen.SelectMany(p => new[] { p.Kurz, p.Ziel, Lang.TranslateAction(p.Aktion, AppLanguage.En) })];
            Assert.All(texts, x => Assert.DoesNotMatch(german, x));
            Assert.Same(c, c.For(AppLanguage.De));
        }
    }

    [Fact]
    public void MetaAgentKeepsBothLanguages()
    {
        const string json = """{"comps":[{"slug":"eins","start":"Früh Olaf","en":{"name":"One","start":"Early Olaf"},"phasen":[{"ab":"2-1","ziel":"Paare sammeln","en":{"ziel":"Collect pairs"},"board":["Olaf"]}]},{"slug":"zwei"}]}""";
        var comps = MetaResearchAgent.BuildForTest(json, "eins", "zwei");
        Assert.Equal("Early Olaf", comps[0].For(AppLanguage.En).Start);
        Assert.Equal("Früh Olaf", comps[0].For(AppLanguage.De).Start);
        Assert.Equal("Collect pairs", comps[0].For(AppLanguage.En).Phasen[0].Ziel);
        Assert.Equal("zwei", comps[1].For(AppLanguage.En).Name);
    }

    [Fact]
    public void DuplicateHexesAreSeparated()
    {
        var store = LoadStore();
        var rat = LiveRat.Parse(Answer("""[{"unit":"Qiyana","row":0,"col":3},{"unit":"Gragas","row":0,"col":3},{"unit":"Olaf","row":9,"col":-4}]"""), store.Plan.Comps, 1, store);
        Assert.Equal(3, rat!.Aufstellung.Count);
        Assert.Equal(3, Fields(rat.Aufstellung));
        var many = HexOrdnung.Entzerren(Enumerable.Range(0, 40).Select(i => new HexPlatz($"U{i}", "u", 1, 0, 0, "tank")));
        Assert.Equal(28, many.Count);
        Assert.Equal(28, Fields(many));
    }

    [Theory]
    [InlineData("1e30")]
    [InlineData("-1e30")]
    [InlineData("1e400")]
    [InlineData("99999999999")]
    public void HugeNumbersDoNotBreakTheAnswer(string gold)
    {
        var store = LoadStore();
        var rat = LiveRat.Parse(Answer(gold: gold, kaufen: "[null,3,\"Qiyana\"]"), store.Plan.Comps, 1, store);
        Assert.Null(rat!.Gold);
        Assert.Equal(["Qiyana"], rat.Kaufen.ToArray());
    }

    [Fact]
    public void UnreadableAndUnsortedPhasesAreHandled()
    {
        var q = LoadStore().Plan.Comps[1];
        var p = q.Phasen[0];
        var odd = q with { Phasen = [p with { Ab = "4-1" }, p with { Ab = "später" }, p with { Ab = "Stage 3" }, p with { Ab = "2-1" }] };
        Assert.Equal(2, odd.IndexForRound(new Runde(3, 5)));
        Assert.Equal(0, odd.IndexForRound(new Runde(5, 1)));
        Assert.False(new Plan("", "", [q with { Phasen = [] }]).Usable);
    }

    [Theory]
    [InlineData("""{"patch":"1","stand":"x","comps":[{"name":"A","phasen":[]}]}""")]
    [InlineData("""{"patch":"1","stand":"x","comps":[null]}""")]
    [InlineData("""{"patch":"1"}""")]
    [InlineData("kaputt")]
    public void BrokenUserPlanFallsBackToBundledPlan(string json)
    {
        var dir = Directory.CreateTempSubdirectory("tft-plan-").FullName;
        File.WriteAllText(Path.Combine(dir, "comps.json"), json);
        Assert.True(LoadStore(dir).Plan.Comps.Count >= 5);
        Directory.Delete(dir, recursive: true);
    }

    [Fact]
    public void MetaAgentSkipsUnknownAndDuplicateSlugs()
    {
        var comps = MetaResearchAgent.BuildForTest("""
            {"comps":[{"slug":"gibtsnicht","pivotZu":1},
            {"slug":"eins","pivotZu":2.0,"phasen":[{"ab":"Stage 4","board":["Vayne"]},{"ab":"irgendwann"},7,{"ab":"2-1","board":["Olaf",null,"Taric"]}]},
            {"slug":"ZWEI","pivotZu":"1"},{"slug":"eins"},null]}
            """, "eins", "zwei");
        Assert.Equal(["eins", "zwei"], comps.Select(c => c.Name).ToArray());
        Assert.Equal([1, 0], comps.Select(c => c.PivotZu).ToArray());
        Assert.Equal(["2-1", "4-1"], comps[0].Phasen.Select(p => p.Ab).ToArray());
        Assert.All(comps, c => Assert.Equal(4, Fields(c.Aufstellung!)));
        Assert.True(new Plan("", "", comps).Usable);
        Assert.Empty(MetaResearchAgent.BuildForTest("""{"comps":[{"slug":"x"}]}""", "eins"));
        Assert.Empty(MetaResearchAgent.BuildForTest("""{"comps":7}""", "eins"));
    }

    [Fact]
    public void SmallGoldIsReadByPosition()
    {
        var store = LoadStore();
        var hud = ShopAbgleich.RecognizeHud([new HudZeile("Lvl. 6"), new HudZeile("12"), new HudZeile("4", 0.46, 0.3, NurPosition: true)], store);
        Assert.Equal(4, hud.Gold);
        Assert.Equal(6, hud.Level);
        Assert.Equal(12, ShopAbgleich.RecognizeHud(["Lvl. 6", "4", "12"], store).Gold);
    }

    [Fact]
    public void ApiAnswersAreReadSafely()
    {
        static JsonElement J(string s) => JsonDocument.Parse(s).RootElement;
        Assert.Equal("ja", ClaudeCoach.ReadAnthropic(J("""{"stop_reason":"end_turn","content":[{"type":"thinking","thinking":""},{"type":"text","text":"ja"}]}""")));
        Assert.Throws<CoachException>(() => ClaudeCoach.ReadAnthropic(J("""{"stop_reason":"refusal","content":[]}""")));
        Assert.Throws<CoachException>(() => ClaudeCoach.ReadAnthropic(J("""{"stop_reason":"max_tokens","content":[{"type":"text","text":"{"}]}""")));
        Assert.Throws<CoachException>(() => ClaudeCoach.ReadGemini(J("""{"candidates":[]}""")));
        Assert.Throws<CoachException>(() => ClaudeCoach.ReadOpenAi(J("""{}""")));
        Assert.Equal("ja", ClaudeCoach.ReadGemini(J("""{"candidates":[{"content":{"parts":[{"thought":true,"text":"x"},{"text":"ja"}]}}]}""")));
    }

    [Fact]
    public async Task ApiRequestUsesChosenModelAndKeepsKeysOutOfTheUrl()
    {
        var (anthropic, _) = ClaudeCoach.BuildApiRequest("sk-ant-x", "s", "u", null, CoachModell.Haiku);
        Assert.Contains("claude-haiku-5-5", await anthropic.Content!.ReadAsStringAsync());
        var (gemini, _) = ClaudeCoach.BuildApiRequest("AIzaGeheim", "s", "u", null, CoachModell.Sonnet);
        Assert.DoesNotContain("Geheim", gemini.RequestUri!.ToString());
    }

    [Fact]
    public void CliArgumentsStayShortAndBatchSafe()
    {
        Assert.Equal(["exec", "--skip-git-repo-check", "-i", "b.jpg", "--", "-"], CliHelper.CodexArgs(["b.jpg"]));
        var args = CliHelper.ClaudeArgs(CoachModell.Sonnet, @"C:\Users\Max & Co\system.txt", partial: true);
        var line = CliHelper.BatchArguments(@"C:\npm dir\claude.cmd", args);
        Assert.StartsWith("""/d /s /c ""C:\npm dir\claude.cmd" "-p" """, line);
        Assert.Contains(@"""C:\Users\Max & Co\system.txt""", line);
        Assert.True(line.Length < 1000);
        Assert.Throws<ArgumentException>(() => CliHelper.BatchArguments("a.cmd", ["x\" & calc"]));
    }

    [Fact]
    public void PartialAnswerIsShownOnlyWhenTheAdviceIsComplete()
    {
        const string start = """{"runde":"3-2","level":6,"gold":54,"hp":70,"aktion":"ROLLEN","kaufen":["Qiyana"],"empfehlung":"Rolle bis 50 \"Gold\".","ite""";
        var teil = LiveRat.ParsePartial(start, null);
        Assert.Equal("Rolle bis 50 \"Gold\".", teil!.Empfehlung);
        Assert.Equal(LiveAktion.Rollen, teil.Aktion);
        Assert.Equal(54, teil.Gold);
        Assert.Equal(["Qiyana"], teil.Kaufen.ToArray());
        Assert.Null(LiveRat.ParsePartial(start[..110], null));

        string seen = "";
        var collector = new StreamCollector(t => seen = t);
        collector.Take("""{"type":"stream_event","event":{"delta":{"type":"text_delta","text":"Grö"}}}""");
        collector.Take("kein json");
        collector.Take("""{"type":"stream_event","event":{"delta":{"type":"text_delta","text":"ße"}}}""");
        Assert.Equal("Größe", seen);
    }

    [Fact]
    public void ImagesAndLinksAreChecked()
    {
        Assert.True(DataStore.IsWebp(Encoding.ASCII.GetBytes("RIFF1234WEBPVP8 ")));
        Assert.False(DataStore.IsWebp(Encoding.ASCII.GetBytes("<html>Not found</html>")));
        Assert.Equal("https://cdn.example/a.webp", MetaResearchAgent.ImageUrl("https://cdn.example/a.webp").ToString());
        Assert.Equal("https://tft.build/img/a.webp", MetaResearchAgent.ImageUrl("/img/a.webp").ToString());
    }

    [Fact]
    public void ErrorsSpeakBothLanguages()
    {
        Assert.StartsWith("TFT window", CoachException.Describe(CoachException.GameNotFound(), AppLanguage.En));
        Assert.StartsWith("TFT-Fenster", CoachException.Describe(CoachException.GameNotFound(), AppLanguage.De));
    }

    [Fact]
    public void QuickAdviceWinsOverLaterDetails()
    {
        var store = LoadStore();
        var merged = ClaudeCoach.Merge("""{"runde":"3-2","aktion":"ROLLEN","kaufen":[],"empfehlung":"Rolle bis 50."}""",
            """{"empfehlung":"anders","items":"Slam","aufstellung":[{"unit":"Qiyana","row":1,"col":2}],"pivot":{"empfohlen":false,"comp":null,"grund":"stabil"}}""");
        var rat = LiveRat.Parse(merged, store.Plan.Comps, 1, store);
        Assert.Equal("Rolle bis 50.", rat!.Empfehlung);
        Assert.Equal("Slam", rat.ItemsTipp);
        Assert.Single(rat.Aufstellung);
        Assert.Equal("Rolle bis 50.", LiveRat.Parse(ClaudeCoach.Merge("""{"aktion":"HALTEN","empfehlung":"Rolle bis 50."}""", "kaputt"), store.Plan.Comps, 1, store)!.Empfehlung);
    }

    [Fact]
    public void RulesFollowTheSituation()
    {
        var c = LoadStore().Plan.Comps[1];
        static Regel R(string id, int prio, string thema = "eco", string? ab = null, string? bis = null, Bereich? gold = null, Bereich? hp = null, List<string>? stil = null, bool sofort = false) =>
            new(id, thema, prio, id, id, ab, bis, Gold: gold, Hp: hp, Stil: stil, Sofort: sofort);
        var basis = new WissensBasis("19.2", "", [], [
            R("spaet", 3, ab: "5-1"),
            R("passt", 2, ab: "3-1", bis: "3-7", gold: new Bereich(50), sofort: true),
            R("arm", 3, gold: new Bereich(null, 20), sofort: true),
            R("fast8", 3, stil: ["fast8"]),
            R("reroll", 2, stil: ["reroll"]),
            R("immer", 1),
            R("hp", 2, "hp", hp: new Bereich(null, 40), sofort: true)]);
        var lage = SpielLage.For(new Runde(3, 2), 6, 54, null, c);
        Assert.Equal(["passt", "reroll", "hp", "immer"], Wissen.Select(lage, basis).Select(r => r.Id).ToArray());
        Assert.Equal("passt", Wissen.Instant(lage, basis)!.Id);
        Assert.Equal("reroll6", SpielLage.StilKey("Reroll auf Level 6"));
        Assert.Equal("fast8", SpielLage.StilKey("Fast 8"));
    }
}

[Collection("settings")]
public sealed class WindowsOnlyTests
{
    [Fact]
    public void PlainApiKeyIsMigratedToProtectedStorage()
    {
        var old = AppSettings.SettingsPath;
        var dir = Directory.CreateTempSubdirectory("tft-settings-").FullName;
        try
        {
            AppSettings.SettingsPath = Path.Combine(dir, "settings.json");
            File.WriteAllText(AppSettings.SettingsPath, """{"ApiKey":"alt-klartext","Skala":0.8}""");
            Assert.Equal("alt-klartext", AppSettings.Load().ApiKey);
            Assert.DoesNotContain("alt-klartext", File.ReadAllText(AppSettings.SettingsPath));
            var again = AppSettings.Load();
            Assert.Equal("alt-klartext", again.ApiKey);
            Assert.Equal(0.8, again.Skala);
        }
        finally
        {
            AppSettings.SettingsPath = old;
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void OnlyTheGameWindowCounts()
    {
        Assert.True(GameWindow.IsGame("League of Legends", "RiotWindowClass"));
        Assert.False(GameWindow.IsGame("LeagueClientUx", "RCLIENT"));
        Assert.False(GameWindow.IsGame("chrome", "Chrome_WidgetWin_1"));
    }

    [Fact]
    public void RestrictedCliSearchNeverLeavesItsFolder()
    {
        var ordner = Directory.CreateTempSubdirectory("tft-cli-").FullName;
        try
        {
            Assert.Null(CliHelper.FindCli("cmd", ordner));
            Assert.NotNull(CliHelper.FindCli("cmd", null));
            File.WriteAllText(Path.Combine(ordner, "cmd.cmd"), "");
            Assert.Equal(Path.Combine(ordner, "cmd.cmd"), CliHelper.FindCli("cmd", ordner));
        }
        finally { Directory.Delete(ordner, true); }
    }

    [Fact]
    public void OnlyWebpFilesAreDecoded()
    {
        var pfad = Path.GetTempFileName();
        try
        {
            using var bild = new Pixelbild(40, 20, new Farbpunkt(200, 30, 60));
            File.WriteAllBytes(pfad, bild.Png());
            Assert.Null(Pixelbild.LadeWebp(pfad));
            File.WriteAllBytes(pfad, [1, 2, 3]);
            Assert.Null(Pixelbild.LadeWebp(pfad));
            Assert.Null(Pixelbild.LadeWebp(pfad + "-fehlt"));
        }
        finally { File.Delete(pfad); }
    }

    [Fact]
    public void ScalingKeepsColoursAndEdges()
    {
        using var bild = new Pixelbild(400, 200, new Farbpunkt(200, 30, 60));
        for (int y = 0; y < 200; y++) for (int x = 200; x < 400; x++) bild[x, y] = new Farbpunkt(10, 220, 90);
        foreach (var art in Enum.GetValues<Abtastung>())
        {
            using var klein = bild.Skaliert(100, 50, art);
            Assert.Equal(new Farbpunkt(200, 30, 60), klein[10, 25]);
            Assert.Equal(new Farbpunkt(10, 220, 90), klein[90, 25]);
        }
        using var teil = bild.Ausschnitt(new System.Drawing.Rectangle(300, 50, 50, 50), 50, 50);
        Assert.Equal(new Farbpunkt(10, 220, 90), teil[0, 0]);
    }
}
