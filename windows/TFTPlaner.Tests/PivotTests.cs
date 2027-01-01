using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

[Collection("settings")]
public sealed class PivotTests
{
    private static DataStore LoadStore() =>
        new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));

    private static LiveRat PivotTo(IReadOnlyList<Comp> comps, int ziel) =>
        LiveRat.Parse($$$"""{"aktion":"PIVOT","empfehlung":"x","pivot":{"empfohlen":true,"comp":"{{{comps[ziel].Name}}}","grund":""}}""", comps, 1)!;

    [Fact]
    public void RecommendedPivotStaysForTheMatch()
    {
        var comps = LoadStore().Plan.Comps;
        var jetzt = DateTime.UtcNow;
        var rat = PivotTo(comps, 0);
        var pivot = new PivotVerlauf();

        Assert.Equal(0, PivotVerlauf.Ziel(rat, 1, comps.Count));
        Assert.False(pivot.VonSelbst(0, null));
        Assert.True(pivot.VonSelbst(0, new Runde(4, 1)));
        pivot.Gewechselt(1, 0, "4-1", jetzt);
        Assert.False(PivotVerlauf.NeuePartie(new Runde(5, 6), new Runde(4, 1), pivot.Aktiv));
        Assert.Equal(1, pivot.Aktiv!.Von);
        Assert.Equal("4-1", pivot.Aktiv.Runde);
        Assert.Contains($"von {comps[1].Name} auf {comps[0].Name}", pivot.Aktiv.Zeile(comps));
        Assert.Contains(comps[1].Name, pivot.Aktiv.Hinweis(comps, AppLanguage.De));
        Assert.Contains("Alt+P to undo", pivot.Aktiv.Hinweis(comps, AppLanguage.En));

        var zurueck = LiveRat.Parse("""{"aktion":"PIVOT","empfehlung":"Pivot to Renegade Qiyana now.","pivot":{"empfohlen":true,"comp":null,"grund":""}}""", comps, 1)!;
        Assert.Equal(1, zurueck.PivotCompIndex);
        Assert.False(pivot.VonSelbst(1, new Runde(5, 6)));
        Assert.Null(PivotVerlauf.Ziel(rat, 0, comps.Count));

        Assert.Equal(1, pivot.Zurueck(0));
        Assert.Null(pivot.Aktiv);
        Assert.Null(pivot.Zurueck(1));
        Assert.False(pivot.VonSelbst(0, new Runde(6, 1)));

        Assert.True(PivotVerlauf.NeuePartie(new Runde(1, 1), new Runde(6, 1), pivot.Aktiv));
        pivot.Vergiss();
        Assert.True(pivot.VonSelbst(0, new Runde(3, 5)));
        pivot.Gewechselt(1, 0, "3-5", jetzt);
        Assert.False(pivot.VonSelbst(2, new Runde(3, 7)));
        Assert.True(pivot.VonSelbst(2, new Runde(4, 1)));
        pivot.Gewechselt(0, 2, "4-1", jetzt);
        Assert.Equal(1, pivot.Aktiv!.Anfang);
        Assert.Equal(0, pivot.Zurueck(2));
        Assert.Equal(new Wechsel(1, 1, 0, "4-1", jetzt), pivot.Aktiv);
        Assert.True(PivotVerlauf.NeuePartie(new Runde(1, 2), null, pivot.Aktiv));
        Assert.True(PivotVerlauf.NeuePartie(new Runde(2, 1), null, pivot.Aktiv));
        Assert.False(PivotVerlauf.NeuePartie(new Runde(2, 1), new Runde(1, 4), null));
    }

    [Fact]
    public void PivotSurvivesARestartOfTheApp()
    {
        var comps = LoadStore().Plan.Comps;
        var old = AppSettings.SettingsPath;
        var dir = Directory.CreateTempSubdirectory("tft-settings-").FullName;
        try
        {
            AppSettings.SettingsPath = Path.Combine(dir, "settings.json");
            var w = new Wechsel(1, 1, 0, "4-1", DateTime.UtcNow);
            new AppSettings { CompIndex = 1, Wechsel = w }.Save();
            var geladen = AppSettings.Load();
            Assert.Equal(1, geladen.CompIndex);
            Assert.Equal(w, geladen.Wechsel);
            Assert.True(geladen.Wechsel!.Gilt(comps.Count));
            Assert.False(geladen.Wechsel.Gilt(comps.Count, w.Zeit.AddHours(1)));
            Assert.False((w with { Zu = comps.Count }).Gilt(comps.Count));
            Assert.False((w with { Zu = 1 }).Gilt(comps.Count));
            var pivot = new PivotVerlauf();
            pivot.Lade(geladen.Wechsel);
            Assert.False(pivot.VonSelbst(1, new Runde(5, 1)));
        }
        finally
        {
            AppSettings.SettingsPath = old;
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void CoachHearsAboutTheSwitch()
    {
        var store = LoadStore();
        var w = new Wechsel(1, 1, 0, "4-1", DateTime.UtcNow);
        CoachRequest Anfrage(int comp, Wechsel? wechsel) =>
            new("", comp, 0, null, null, [], AboAnbieter.Claude, CoachModell.Sonnet, "", AppLanguage.De, Wechsel: wechsel);
        Assert.Contains(w.Zeile(store.Plan.Comps), ClaudeCoach.BuildUserPrompt(Anfrage(0, w), store));
        Assert.DoesNotContain("PLANWECHSEL", ClaudeCoach.BuildUserPrompt(Anfrage(1, w), store));
        Assert.DoesNotContain("PLANWECHSEL", ClaudeCoach.BuildUserPrompt(Anfrage(0, null), store));
        var system = ClaudeCoach.BuildSystemPrompt(store.Plan);
        Assert.Contains("11. PIVOT stellt den ganzen Plan", system);
        Assert.Contains("12. Kein halber Wechsel", system);
        Assert.Contains("sonst \"FREMD\"", system);
    }

    [Fact]
    public void ForeignUnitsAreMarkedWithoutAGuessedName()
    {
        var store = LoadStore();
        var stand = new BankStand([true, true, true, false, false, false, false, false, false], Enumerable.Repeat(new double[] { 1, 0 }, 9).ToArray());
        BankPlatz?[] bank = [BankPlatz.Parse("FREMD 85"), BankPlatz.Parse("FREMD 60"), BankPlatz.Parse("FREMD 90"), null, null, null, null, null, null];
        Verkauf[] roh = [new(1, "Nasus", "a"), new(2, "Nasus", ""), new(3, "Kennen", "")];
        var rein = Bank.Pruefe(roh, bank, new HashSet<string>(), new HashSet<string> { "kennen" }, stand, store.ChampionKey);
        Assert.Equal([new Verkauf(1, "", "a")], rein);
        Assert.Equal("Bankplatz 1, a", rein[0].Zeile(AppLanguage.De));
        Assert.Equal("Sell", rein[0].Marke(AppLanguage.En));
        Assert.Equal("Olaf (slot 2)", new Verkauf(2, "Olaf", "").Zeile(AppLanguage.En));
        Assert.Equal("Verkaufen Olaf", new Verkauf(2, "Olaf", "").Marke(AppLanguage.De));
    }

    [Fact]
    public void EverySpareUnitOnTheBenchIsMarked()
    {
        var store = LoadStore();
        var stand = new BankStand(Enumerable.Repeat(true, 9).ToArray(), Enumerable.Repeat(new double[] { 1, 0 }, 9).ToArray());
        var bank = Enumerable.Repeat(BankPlatz.Parse("FREMD 90"), 9).ToArray();
        var roh = Enumerable.Range(1, 6).Select(n => new Verkauf(n, "Nasus", "")).ToArray();
        Assert.Equal([1, 2, 3, 4, 5, 6], Bank.Pruefe(roh, bank, new HashSet<string>(), new HashSet<string>(), stand, store.ChampionKey).Select(v => v.Platz));
    }

    [Fact]
    public void NeededPortraitsHangUnderTheBench()
    {
        var store = LoadStore();
        Assert.All(store.Plan.Comps.SelectMany(c => c.KeepFrom(0)), k => Assert.True(File.Exists(store.ImagePath(k)), k));

        using var streifen = new Pixelbild(1400, 300, new Farbpunkt(255, 255, 255));
        using var leer = Bank.Bogen(streifen, []);
        Assert.Equal(300, leer.Height);
        using var bogen = Bank.Bogen(streifen, Enumerable.Repeat(store.ImagePath("olaf"), 15).ToList());
        Assert.Equal(300 + 2 * 100, bogen.Height);
        Assert.Contains(Enumerable.Range(0, 100), x => bogen[x, 350] != new Farbpunkt(255, 255, 255));
        Assert.Contains(Enumerable.Range(0, 100), x => bogen[x, 450] != new Farbpunkt(255, 255, 255));

        var comp = store.Plan.Comps[1];
        var rat = LiveRat.Parse("""{"aktion":"PIVOT","empfehlung":"Pivot auf Juggernaut Vayne: kauf Varus."}""", store.Plan.Comps, 1)!;
        var beide = ClaudeCoach.Schutz(comp, 0, rat, store.Plan.Comps);
        Assert.Superset(store.Plan.Comps[2].KeepFrom(0), beide);
        Assert.Superset(comp.KeepFrom(0), beide);
        Assert.Equal(comp.KeepFrom(0), ClaudeCoach.Schutz(comp, 0, null, store.Plan.Comps));

        var anfrage = new BankAnfrage(streifen, streifen, new BankStand(new bool[9], []), []);
        var (ohne, kurz) = ClaudeCoach.BankBogen(anfrage, comp, 0, null, store);
        var (mit, lang) = ClaudeCoach.BankBogen(anfrage, comp, 0, rat, store);
        using (ohne)
        using (mit)
        {
            var namen = beide.Order(StringComparer.Ordinal).Select(k => store.FindUnit(k)!.Name);
            Assert.Contains($"Reihe für Reihe: {string.Join(", ", namen)}. Nie verkaufen.", lang);
            Assert.True(lang.Length > kurz.Length);
            Assert.True(mit.Height >= ohne.Height);
        }
    }
}
