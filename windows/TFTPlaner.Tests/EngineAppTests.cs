using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;
using Xunit.Abstractions;

namespace TFTPlaner.Tests;

[Collection(Rechenzeit.Name)]
public sealed class EngineAppTests(ITestOutputHelper ausgabe)
{
    private static readonly string Ordner = Path.Combine(AppContext.BaseDirectory, "Resources");
    private static readonly Engine Kern = Engine.Lade(Ordner)!;
    private static readonly EngineTexte Texte = EngineTexte.Lade(Ordner, Kern)!;
    private static readonly AppLanguage[] Sprachen = [AppLanguage.De, AppLanguage.En];

    private static DataStore Speicher(CoachStil stil = CoachStil.Engine)
    {
        var store = new DataStore(Ordner, Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
        store.Waehle(stil);
        return store;
    }

    private static IEnumerable<(string Name, List<EngineAnfrage> Schritte)> Ablaeufe()
    {
        var daten = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "engineverlauf.json"))).RootElement;
        foreach (var a in daten.GetProperty("verlaeufe").EnumerateArray())
            yield return (a.GetProperty("name").GetString()!, a.GetProperty("schritte").EnumerateArray().Select(s => new EngineAnfrage(EngineTests.Lage(s.GetProperty("lage")),
                s.GetProperty("bonus").ValueKind == JsonValueKind.Null ? new Dictionary<string, double>() : s.GetProperty("bonus").Deserialize<Dictionary<string, double>>()!,
                s.GetProperty("fest").ValueKind == JsonValueKind.String ? s.GetProperty("fest").GetString() : null, 70)).ToList());
    }

    private static IEnumerable<(string Ort, EngineStand Stand, EngineKontext Kontext)> Raete(DataStore store, AppLanguage lang)
    {
        foreach (var (name, schritte) in Ablaeufe())
        {
            var verlauf = new EngineVerlauf(Kern);
            var stand = new EngineStand();
            int index = 0, n = 0;
            foreach (var a in schritte)
            {
                stand.Setze(new EngineErgebnis(a, verlauf.Neu(a.Lage, a.Bonus, a.Fest), n), a.Fest is not null);
                index = Math.Max(0, store.Plan.Comps.FindIndex(c => c.Quelle == stand.Rechnung!.Comp));
                yield return ($"{name}[{n++}]", stand, new EngineKontext(store, Texte, lang, index, a.Fest is not null));
            }
        }
    }

    private static (EngineStand Stand, EngineKontext Kontext) Beispiel(DataStore store)
    {
        var (_, stand, kontext) = Raete(store, AppLanguage.De).First(x => x.Stand.Lage!.Runde.Stage >= 3 && x.Stand.Lage.Shop.Any(s => s is not null));
        return (stand, kontext);
    }

    private static string Als(LiveRat? r) => JsonSerializer.Serialize(r);

    [Fact]
    public void SwitchingCoachMidGameKeepsTheSameCompAndNeverPointsAtAWrongOne()
    {
        var store = Speicher(CoachStil.Normal);
        var alt = store.Plan;
        var alle = store.PlanFuer(CoachStil.Engine);
        Assert.Equal(50, alle.Comps.Count);
        var s = new AppSettings { CompIndex = 3, Wechsel = new Wechsel(0, 1, 3, "3-2", DateTime.UtcNow) };
        var bisher = alt.Comps[3];

        store.Waehle(CoachStil.Engine);
        int i = Planwahl.Umschalten(s, bisher, store.Plan, true);
        Assert.Equal(bisher.Quelle, store.Plan.Comps[i].Quelle);
        Assert.Null(s.EngineComp);
        Assert.Null(s.Wechsel);
        Assert.Null(s.EngineWechsel);
        Assert.Equal(3, s.CompIndex);

        store.Waehle(CoachStil.Sologesang);
        int zurueck = Planwahl.Umschalten(s, alle.Comps[i], store.Plan, false);
        Assert.Equal(bisher.Quelle, store.Plan.Comps[zurueck].Quelle);
        Assert.Equal(3, s.CompIndex);

        var fremd = alle.Comps.FindIndex(c => alt.Comps.All(a => a.Quelle != c.Quelle));
        Assert.Equal(3, Planwahl.Umschalten(s, alle.Comps[fremd], alt, false));
    }

    [Fact]
    public void ARestartWithAStoredIndexLandsOnTheSameCompForEitherCoach()
    {
        var store = Speicher(CoachStil.Normal);
        var alt = store.Plan;
        var alle = store.PlanFuer(CoachStil.Engine);
        var jetzt = DateTime.UtcNow;
        var s = new AppSettings { CompIndex = 2 };
        Planwahl.Merke(s, alle, true, 41);
        Planwahl.MerkeWechsel(s, true, new Wechsel(3, 3, 41, "4-1", jetzt));
        s = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s))!;

        var (mit, wechsel) = Planwahl.Lade(s, alle, true);
        Assert.Equal(alle.Comps[41].Quelle, alle.Comps[mit].Quelle);
        Assert.Equal(41, wechsel!.Zu);
        var (ohne, altWechsel) = Planwahl.Lade(s, alt, false);
        Assert.Equal(2, ohne);
        Assert.Null(altWechsel);

        var umsortiert = alle with { Comps = alle.Comps.AsEnumerable().Reverse().ToList() };
        var (neu, falsch) = Planwahl.Lade(s, umsortiert, true);
        Assert.Equal(alle.Comps[41].Quelle, umsortiert.Comps[neu].Quelle);
        Assert.Null(falsch);

        var frueher = JsonSerializer.Deserialize<AppSettings>($$$"""{"CompIndex":4,"Wechsel":{"Anfang":0,"Von":4,"Zu":1,"Runde":"3-2","Zeit":"{{{jetzt:O}}}"}}""")!;
        Assert.Equal(1, Planwahl.Lade(frueher, alt, false).Index);
        Assert.Equal((0, null), Planwahl.Lade(frueher, alle, true));
    }

    [Fact]
    public void AnAiAnswerThatWantsSomethingElseDoesNotChangeTheDecision()
    {
        var store = Speicher();
        var (stand, k) = Beispiel(store);
        var vorher = stand.Rat(k)!;
        var antwort = """
        {"aktion":"PIVOT","kaufen":["Ahri","Zed"],"schritt":"Alles verkaufen","ablauf":["ROLLEN 0"],"empfehlung":"Mach etwas anderes","runde":"6-6","level":9,"gold":99,
         "pivot":{"empfohlen":true,"comp":"Andere","grund":"weil"},"start":{"tempo":"stark"},"hp":41,"traeger":["Vayne 90"],"fehlt":["Zed"],"items":"Bogen aufheben","board":"Zac vorne",
         "bank":["Olaf 85",null],"verkaufen":[{"platz":1,"unit":"Olaf","grund":"raus"}]}
        """;
        var ki = EngineKi.Lies(antwort, store.Plan.Comps, store, 1200)!;
        Assert.Null(ki.Hp);
        Assert.Empty(ki.Kaufen);
        Assert.False(ki.Pivot.Empfohlen);
        stand.Details(ki, stand.Lage!.Runde, stand.Rechnung!.Comp);
        var nachher = stand.Rat(k)!;

        Assert.Equal(vorher.Aktion, nachher.Aktion);
        Assert.Equal(vorher.Kaufen, nachher.Kaufen);
        Assert.Equal(vorher.Schritt, nachher.Schritt);
        Assert.Equal(vorher.Ablauf, nachher.Ablauf);
        Assert.Equal(vorher.Empfehlung, nachher.Empfehlung);
        Assert.Equal(vorher.Pivot, nachher.Pivot);
        Assert.Equal((vorher.Runde, vorher.Level, vorher.Gold), (nachher.Runde, nachher.Level, nachher.Gold));
        Assert.Equal(JsonSerializer.Serialize(vorher.Rechnung), JsonSerializer.Serialize(nachher.Rechnung));
        Assert.Equal("Bogen aufheben", nachher.ItemsTipp);
        Assert.Equal(["Zed"], nachher.Fehlt);
        Assert.Single(nachher.Verkaufen);
        Assert.Single(nachher.Traeger);

        Assert.Null(EngineKi.Lies("""{"aktion":"ROLLEN","empfehlung":"x","kaufen":["Ahri"]}""", store.Plan.Comps, store));
        Assert.Null(EngineKi.Lies("kein JSON", store.Plan.Comps, store));
    }

    [Fact]
    public void AnAiErrorLeavesTheAdviceStanding()
    {
        var store = Speicher();
        var (stand, k) = Beispiel(store);
        var vorher = Als(stand.Rat(k));
        stand.Gescheitert("Zeitüberschreitung");
        Assert.Equal(vorher, Als(stand.Rat(k)));
        Assert.True(EngineRat.Gleich(stand.Rat(k), stand.Rat(k)));
        Assert.Equal("Zeitüberschreitung", stand.Fehler);
        stand.Vergiss();
        Assert.Null(stand.Rat(k));
        Assert.Null(stand.Fehler);
    }

    [Fact]
    public void EveryMoveAndMarkerReadsCleanlyInBothLanguages()
    {
        var store = Speicher();
        var offen = new Regex(@"\{[^}]*\}|[–—]");
        var zuege = new HashSet<string>();
        var marker = new HashSet<string>();
        var ueber = new List<string>();
        int gesamt = 0;
        foreach (var lang in Sprachen)
            foreach (var (ort, stand, k) in Raete(store, lang))
            {
                var r = stand.Rechnung!;
                var rat = stand.Rat(k)!;
                var a = rat.Rechnung!;
                gesamt++;
                zuege.Add(r.Zug);
                foreach (var m in r.Marker)
                {
                    marker.Add(m.Id);
                    Assert.False(string.IsNullOrWhiteSpace(Texte.Satz(m, lang)), $"{ort} {m.Id}");
                    Assert.DoesNotMatch(offen, Texte.Satz(m, lang)!);
                }
                foreach (var text in a.Gruende.Concat([a.Titel, a.Beleg, rat.Schritt, rat.Empfehlung, rat.Pivot.Grund]).Concat(a.Kaeufe.Select(x => x.Zusatz)).Concat(a.Richtungen.Select(x => x.Name)).OfType<string>())
                    Assert.DoesNotMatch(offen, text);
                Assert.True(a.Gruende.Count <= 2, ort);
                Assert.True(rat.Kaufen.Count <= 3, ort);
                Assert.InRange(a.Richtungen.Count, 1, 3);
                var erlaubt = r.Zug switch { "SPAREN" => new[] { "SPAREN" }, "ROLLEN" => ["ROLLEN"], "LEVEL_ROLLEN" => ["LEVEL", "ROLLEN"], _ => ["LEVEL"] };
                foreach (var m in EngineRat.Passende(r, rat.Pivot.Empfohlen))
                    Assert.True(erlaubt.Contains(m.Richtung) || m.Richtung == "WECHSELN" || m.Id is "richtung_klar" or "carry_da", $"{ort} {r.Zug} {m.Id} {m.Richtung}");
                Assert.Equal(rat.Ablauf.Count, Bildsprache.Lies(rat.Ablauf, store, true).Count);
                var soll = r.Zug switch { "LEVEL" or "LEVEL_ROLLEN" or "XP_TEIL" => LiveAktion.Leveln, "ROLLEN" => LiveAktion.Rollen, _ => rat.Kaufen.Count > 0 ? LiveAktion.Kaufen : LiveAktion.Halten };
                Assert.Equal(soll, rat.Aktion);
                if (rat.Ablauf.FirstOrDefault(x => x.StartsWith("XP ", StringComparison.Ordinal)) is { } xp)
                {
                    Assert.Null(AblaufSchritt.Parse(xp, store));
                    Assert.Equal(AblaufArt.Xp, AblaufSchritt.Parse(xp, store, true)!.Art);
                }
                Assert.DoesNotMatch(offen, Bildsprache.Notiz(rat, store));
                if (r.Zug != "SPAREN") continue;
                var ziel = int.Parse(rat.Ablauf[^1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
                if (ziel is < 10 or > 85) ueber.Add($"{ort} {ziel}");
            }
        ausgabe.WriteLine($"{gesamt} Räte, Züge {string.Join(",", zuege.Order())}, Marker {string.Join(",", marker.Order())}");
        Assert.Empty(ueber);
        Assert.Superset(new HashSet<string> { "SPAREN", "LEVEL", "ROLLEN" }, zuege);
    }

    [Fact]
    public void AllFiftyCompsRunThroughThePlanners()
    {
        var store = Speicher();
        Assert.Equal(50, store.Plan.Comps.Count);
        var lage = new ItemLage([], store.Items.Alle.Where(i => store.Items.IstKomponente(i.Bild)).Take(4).Select(i => i.Bild).ToList());
        var runde = new Runde(3, 2);
        foreach (var comp in store.Plan.Comps)
        {
            var units = comp.AllUnits(0).Select(u => u.Bild).Take(4).ToList();
            var kopien = units.ToDictionary(u => u, _ => 1);
            for (int phase = 0; phase < comp.Phasen.Count; phase++)
            {
                foreach (var level in new[] { 4, 6, 8, 9 })
                {
                    BrettPlaner.Lage(new BrettFrage(comp, phase, runde, level, 30, BrettPlaner.Bestand(lage, kopien), [1, 1, 2], units, units, lage, null), store);
                    Assert.NotNull(comp.ZielBoard(level, phase));
                    Assert.NotEmpty(comp.ZielZeilen(level, phase, []));
                    Freischalt.Offen(comp, phase, level, runde, units, units, store);
                }
                ItemPlaner.Rat(comp, phase, lage, store);
                comp.CurrentLayout(phase);
                Assert.NotEmpty(comp.KeepFrom(phase));
            }
            comp.IndexForRound(runde);
            var kern = Rivalen.Kern(comp);
            var sichtung = new Sichtung("Gegner", runde, kern.Select(u => new GeseheneUnit(u.Bild, true, 2, 90)).ToList());
            Rivalen.Warnung([sichtung], comp, runde, 30);
            Assert.False(string.IsNullOrWhiteSpace(comp.For(AppLanguage.En).Name));
        }
        var liste = CompListe.Engine(store.Plan, store.Strategie, Rang.Ohne, "");
        Assert.Equal(50, liste.Distinct().Count());
        var stufen = liste.Select(i => Array.IndexOf(new[] { "S", "A", "B", "C", "X" }, CompListe.Stufe(store.Plan.Comps[i], store.Strategie))).ToList();
        Assert.Equal(stufen.Order(), stufen);
        var eine = store.Plan.Comps[liste[7]].For(AppLanguage.De).Name;
        Assert.Contains(liste[7], CompListe.Engine(store.Plan, store.Strategie, Rang.Diamant, " " + eine.ToUpperInvariant() + " "));
        Assert.Empty(CompListe.Engine(store.Plan, store.Strategie, Rang.Ohne, "gibt es nicht"));
    }

    [Fact]
    public void FromTriggerToAdviceTakesLessThanFiftyMilliseconds()
    {
        var store = Speicher();
        foreach (var _ in Raete(store, AppLanguage.De).Select(x => x.Stand.Rat(x.Kontext))) { }
        var zeiten = new List<double>();
        foreach (var (_, schritte) in Ablaeufe())
        {
            var verlauf = new EngineVerlauf(Kern);
            var stand = new EngineStand();
            foreach (var a in schritte)
            {
                var uhr = Stopwatch.StartNew();
                var bonus = EngineLagebau.Bonus([], store.Plan.Comps, store.Strategie);
                stand.Setze(new EngineErgebnis(a, verlauf.Neu(a.Lage, bonus.Count > 0 ? bonus : a.Bonus, a.Fest), 0), a.Fest is not null);
                Assert.NotNull(stand.Rat(new EngineKontext(store, Texte, AppLanguage.De, 0, a.Fest is not null)));
                zeiten.Add(uhr.Elapsed.TotalMilliseconds);
            }
        }
        zeiten.Sort();
        ausgabe.WriteLine($"Rechenzeit ohne Sammelfenster: Median {zeiten[zeiten.Count / 2]:0.0} ms, größte {zeiten[^1]:0.0} ms");
        Assert.True(zeiten[^1] < 50, $"{zeiten[^1]:0.0} ms");
    }

    [Fact]
    public async Task TheCalculatorCollectsTriggersAndDropsStaleResults()
    {
        var anfragen = Ablaeufe().First().Schritte;
        var raus = new List<EngineErgebnis>();
        var rechner = new EngineRechner(Kern, e => { lock (raus) raus.Add(e); }, sammeln: TimeSpan.FromMilliseconds(60));
        foreach (var gold in new[] { 1, 2, 3, 4, 5 })
            _ = rechner.Rechne(anfragen[0] with { Lage = anfragen[0].Lage with { Gold = gold } });
        await rechner.RuheAsync();
        Assert.Equal(5, Assert.Single(raus).Anfrage.Lage.Gold);
        Assert.True(rechner.Aktuell(raus[0].Stand));

        await rechner.Rechne(anfragen[0] with { Lage = anfragen[0].Lage with { Gold = 5 } });
        Assert.Single(raus);
        var offen = rechner.Rechne(anfragen[0] with { Lage = anfragen[0].Lage with { Gold = 6 } });
        rechner.Vergiss();
        await offen;
        Assert.Single(raus);
        Assert.False(rechner.Aktuell(raus[0].Stand));
    }

    [Fact]
    public void TheSituationIsBuiltFromWhatTheAppReads()
    {
        var store = Speicher();
        var comp = store.Plan.Comps[0];
        var runde = new Runde(3, 2);
        var hud = new HudStand(6, 34, []) { ShopAlle = ["ahri", "zed"], Plaetze = [null, "zed", null, null, "ahri"], Xp = 8 };
        var komponente = store.Items.Alle.First(i => store.Items.IstKomponente(i.Bild)).Bild;
        var fertig = store.Items.Alle.First(i => i.Art == "fertig").Bild;
        var items = new ItemLage([new Traeger(null, false, [fertig], 0, 0, 0)], [komponente]);
        var brett = new BrettKenntnis(new Dictionary<string, double> { ["ahri"] = .9, ["zed"] = .1 }, ["ahri"], 1, [new TraitStand("Trait", true, 3), new TraitStand("Ohne", true, null)], false, true, new Runde(3, 1));
        var kopien = new Dictionary<string, int> { ["ahri"] = 2 };
        var e = new EngineEingabe(runde, hud, null, -2, brett, kopien, kopien, items, new FigurenStand([1, 1, 1, 1, 1, 1, 1, 1, 1], runde));
        EngineLage Bau(EngineEingabe x) => EngineLagebau.Baue(x, Kern, store.Items, k => k)!;

        var lage = Bau(e);
        Assert.Equal((6, 34, 8, -2, 7), (lage.Level, lage.Gold, lage.Xp, lage.Serie, lage.Figuren));
        Assert.InRange(lage.Hp, 1, 99);
        Assert.Equal(new string?[] { null, "zed", null, null, "ahri" }, lage.Shop);
        Assert.Equal(["ahri"], lage.Brett.Keys);
        Assert.Equal(new Dictionary<string, int> { ["Trait"] = 3 }, lage.Traits);
        Assert.Equal([komponente], lage.Komponenten);
        Assert.Equal([store.Items.ZaehltAls(fertig)], lage.Fertig);
        Assert.Equal(2, lage.Stueck!["ahri"]);
        kopien["ahri"] = 3;
        Assert.Equal(2, lage.Kopien["ahri"]);

        Assert.Equal(63, Bau(e with { Hp = 63 }).Hp);
        Assert.Empty(Bau(e with { Brett = brett with { Runde = new Runde(2, 1) } }).Brett);
        Assert.Null(Bau(e with { Figuren = new FigurenStand([1, 1, 1], runde) }).Figuren);
        Assert.Null(Bau(e with { Figuren = new FigurenStand([1, 1, 1, 1, 1, 1], new Runde(3, 1)) }).Figuren);
        Assert.Equal(new string?[] { "zed", "ahri", null, null, null }, Bau(e with { Hud = new HudStand(6, 34, []) { ShopAlle = ["zed", "ahri"] } }).Shop);
        Assert.Null(EngineLagebau.Baue(e with { Runde = null }, Kern, store.Items, k => k));
        Assert.Null(EngineLagebau.Baue(e with { Hud = new HudStand(null, 34, []) }, Kern, store.Items, k => k));
        Assert.Null(EngineLagebau.Baue(e with { Hud = new HudStand(6, null, []) }, Kern, store.Items, k => k));

        Assert.Equal("ahri", EngineLagebau.Schluessel("ahri", Kern, comp, store));
        var akali = EngineLagebau.Schluessel("akali", Kern, store.Plan.Comps.First(c => c.Board.Any(u => u.Name == "Akali")), store);
        Assert.True(store.Strategie.Units[akali].Kosten > 0, akali);
    }

    [Fact]
    public void AugmentsShiftTheCompsTheyAskFor()
    {
        var store = Speicher();
        var q = store.Plan.Comps[4].Quelle!;
        var verlangt = JsonSerializer.Deserialize<AugmentInfo>("{\"key\":\"a\",\"name\":\"A\",\"stufe\":1,\"art\":\"comp\"}")! with { Comps = [q] };
        var bonus = EngineLagebau.Bonus([new GewaehltesAugment("2-1", verlangt, true)], store.Plan.Comps, store.Strategie);
        Assert.Equal(.6, bonus[q]);
        var stil = store.Strategie.Stil(store.Plan.Comps[4]);
        var sperrt = verlangt with { Comps = [], Meiden = stil };
        Assert.Equal(-1.0, EngineLagebau.Bonus([new GewaehltesAugment("2-1", verlangt, true), new GewaehltesAugment("3-2", sperrt, true)], store.Plan.Comps, store.Strategie)[q]);
        Assert.Empty(EngineLagebau.Bonus([new GewaehltesAugment("2-1", verlangt, false)], store.Plan.Comps, store.Strategie));
    }

    [Fact]
    public void ShopCardsSeenAreCountedOncePerAppearance()
    {
        var e = new Einkauf();
        e.Neu(["a", "a", "b", "c", "d"]);
        Assert.Equal(2, e.GesehenZahl["a"]);
        e.Neu(["a", "b", "c", "d"]);
        Assert.Equal(2, e.GesehenZahl["a"]);
        Assert.Equal(1, e.Kopien["a"]);
        e.Neu(["a", "b", "f", "g", "h"]);
        Assert.Equal((3, 2, 1), (e.GesehenZahl["a"], e.GesehenZahl["b"], e.GesehenZahl["f"]));
    }

    [Fact]
    public void ShopSlotsComeFromWordPositionsAndTheHudKeepsWhatItOnceRead()
    {
        double N(int platz) => (486 + 201 * platz + 100 - 460.03) / 1064.45;
        var woerter = new[] { new HudZeile("Zed", N(1), .9, true), new HudZeile("Ahri", N(4), .9, true), new HudZeile("Unsinn", N(2), .9, true) };
        Assert.Equal(new string?[] { null, "zed", null, null, "ahri" }, ShopAbgleich.Plaetze(woerter, 1920 * .84, 1080 * .26, t => t.ToLowerInvariant() is "zed" or "ahri" ? t.ToLowerInvariant() : null));

        var hud = new EngineHud();
        var t = new DateTime(2026, 1, 1);
        hud.Lies(new HudStand(6, 30, []) { ShopAlle = ["a"], Xp = 4 });
        Assert.True(hud.Frisch(t));
        hud.Lies(new HudStand(null, null, []));
        Assert.Equal((6, 30, null), (hud.Stand!.Level, hud.Stand.Gold, hud.Stand.Xp));
        Assert.Equal(["a"], hud.Stand.ShopAlle);
        hud.NeueRunde(t);
        Assert.False(hud.Frisch(t.AddSeconds(1)));
        hud.Lies(new HudStand(6, 35, []) { ShopAlle = ["a"] });
        Assert.False(hud.Frisch(t.AddSeconds(1)));
        hud.Lies(new HudStand(6, 35, []) { ShopAlle = ["b"] });
        Assert.True(hud.Frisch(t.AddSeconds(1)));
        hud.NeueRunde(t);
        Assert.False(hud.Frisch(t.AddSeconds(3)));
        hud.Lies(new HudStand(6, 35, []));
        Assert.True(hud.Frisch(t.AddSeconds(3)));
    }

    [Theory]
    [InlineData("Lvl. 7", "10160", 7, 10)]
    [InlineData("Lvl. 6", "2/34", 6, 4)]
    [InlineData("Lvl. 3", "2/6", 3, 2)]
    [InlineData("Lvl. 3", "216", 3, 2)]
    [InlineData("Lvl. 8", "36/68", 8, 36)]
    [InlineData("Lvl. 8", "59/60", 8, 67)]
    public void ExperienceSurvivesAMissingSlashAndCheaperLevels(string marke, string xp, int level, int soll)
    {
        var store = Speicher();
        HudZeile[] zeilen = [new(marke), new(xp), new(marke, .1, .35, true), new(xp, .2, .35, true)];
        var hud = ShopAbgleich.RecognizeHud(zeilen, store);
        Assert.Equal((level, soll, (int?)null), (hud.Level!.Value, hud.Xp!.Value, hud.Gold));
        Assert.Equal(soll, ShopAbgleich.XpStand([new(marke), new(xp)], level));
        Assert.Null(ShopAbgleich.RecognizeHud([new HudZeile(marke), new HudZeile("26"), new HudZeile("26", .2, .35, true)], store).Gold);
    }

    [Theory]
    [InlineData("• 17", 17)]
    [InlineData("•17", 17)]
    [InlineData("a36", 36)]
    [InlineData("811", null)]
    [InlineData("2/6", null)]
    [InlineData("40%", null)]
    [InlineData("abcd5", null)]
    public void GoldSkipsTheCoinButNeverInventsANumber(string text, int? soll)
    {
        Assert.Equal(soll, HudFeld.Gold(text));
        var leiste = ShopAbgleich.Leiste(text.Split(' ').Select((t, i) => new HudZeile(t, .48 + .01 * i, .35, true)).ToList());
        Assert.Equal(soll, leiste.Gold);
        Assert.Null(ShopAbgleich.Leiste([new HudZeile(text, .2, .35, true)]).Gold);
    }

    [Fact]
    public void TheHudLineIsReadAgainWhereTheMacReadsIt()
    {
        HudZeile[] zeilen = [new("Lvl.", .09, .4, true, .08), new("Lvl. 6")];
        var feld = ShopAbgleich.LeistenFeld(zeilen);
        Assert.Equal((0, .62), (feld.X, feld.W));
        Assert.InRange(feld.Y, .31, .313);
        Assert.InRange(feld.H, .175, .177);
        var ohne = ShopAbgleich.LeistenFeld([]);
        Assert.InRange(ohne.Y, .26, .27);

        var gelesen = ShopAbgleich.ImStreifen([new HudZeile("Lvl. 6"), new HudZeile("2/34", .25, .5, true, .4)], feld);
        Assert.Equal(4, ShopAbgleich.Leiste(gelesen, 6).Xp);
        var gold = ShopAbgleich.GoldFeld(gelesen)!.Value;
        Assert.InRange(gold.X, .481, .483);
        Assert.Equal(.04, gold.W);
        Assert.Null(ShopAbgleich.GoldFeld([]));
    }

    [Fact]
    public void UnreadExperienceIsCarriedForwardByRounds()
    {
        var merker = new XpGedaechtnis();
        Assert.Equal(18, merker.Stand(6, null, new Runde(3, 2)));
        Assert.Equal(10, merker.Stand(6, 10, new Runde(3, 2)));
        Assert.Equal(10, merker.Stand(6, null, new Runde(3, 2)));
        Assert.Equal(16, merker.Stand(6, null, new Runde(3, 5)));
        Assert.Equal(20, merker.Stand(6, null, new Runde(3, 7)));
        Assert.Equal(35, merker.Stand(6, null, new Runde(6, 1)));
        Assert.Equal(0, merker.Stand(7, null, new Runde(4, 1)));
        Assert.Equal(4, merker.Stand(7, null, new Runde(4, 3)));
        Assert.Equal(30, merker.Stand(7, 30, new Runde(4, 3)));
        Assert.Equal(32, merker.Stand(7, null, new Runde(4, 4)));
        Assert.Null(merker.Stand(10, null, new Runde(6, 1)));
    }

    [Fact]
    public void TheEnginePromptHasNoCompListAndProtectsWhatTheEngineBuys()
    {
        var store = Speicher();
        var (stand, k) = Beispiel(store);
        var rat = stand.Rat(k)!;
        var items = ItemSperre.Block(store.Plan.Comps, store);
        foreach (var lang in Sprachen)
        {
            var prompt = ClaudeCoach.BuildEngineSessionPrompt(store.Plan.Patch, lang, items);
            ausgabe.WriteLine($"Engine-Prompt {lang}: {prompt.Length} Zeichen, davon Items {items?.Length ?? 0}");
            Assert.DoesNotContain("\"aktion\"", prompt);
            Assert.DoesNotContain("\"pivot\"", prompt);
            Assert.DoesNotContain("\"hp\"", prompt);
            Assert.DoesNotContain("HP,", prompt);
            Assert.Contains("\"traeger\"", prompt);
            Assert.DoesNotContain(store.Plan.Comps[10].Name, prompt);
        }
        var vorgabe = EngineKi.Vorgabe(rat).ToList();
        Assert.Contains(vorgabe, z => z.StartsWith("Zug: ", StringComparison.Ordinal));
        Assert.Single(EngineKi.Vorgabe(null));
        var schutz = EngineKi.Schutz(rat, 0, new Runde(3, 1), store.Plan.Comps, k.CompIndex, ["gekauft"], [], null);
        Assert.Contains("gekauft", schutz);
        Assert.All(rat.Rechnung!.Kaeufe, x => Assert.Contains(x.Unit.Bild, schutz));
        Assert.All(rat.Rechnung.Richtungen, x => Assert.Subset(schutz, store.Plan.Comps[x.Index].KeepFrom(0)));
    }

    private static HudStand Gold(int? gold, params string[] shop) => new(6, gold, []) { ShopAlle = [.. shop] };

    [Fact]
    public void ABigGoldJumpWithinARoundNeedsASecondReading()
    {
        var hud = new EngineHud();
        int? Nach(int? gold, params string[] shop)
        {
            hud.Lies(Gold(gold, shop));
            return hud.Stand!.Gold;
        }
        Assert.Equal(50, Nach(50, "a"));
        Assert.Equal(50, Nach(30, "b"));
        Assert.Equal(["a"], hud.Stand!.ShopAlle);
        Assert.Equal(50, Nach(80, "b"));
        Assert.Equal(85, Nach(85, "b"));
        Assert.Equal(85, Nach(74, "b"));
        Assert.Equal(70, Nach(70, "b"));
        Assert.Equal(70, Nach(40, "b"));
        Assert.Equal(20, Nach(20, "b"));
        Assert.Equal(10, Nach(10, "b"));
        Assert.Equal(30, Nach(30, "b"));
        Assert.Equal(30, Nach(51, "b"));
        Assert.Equal(32, Nach(32, "b"));
        Assert.Equal(32, Nach(11, "b"));
        Assert.Equal(32, Nach(null, "b"));
        Assert.Equal(12, Nach(12, "b"));
        hud.NeueRunde(new DateTime(2026, 1, 1));
        Assert.Equal(60, Nach(60, "c"));
    }

    [Fact]
    public void NothingIsFreshUntilGoldWasReadInTheNewRoundAndAnOldShopIsNotCarriedOver()
    {
        var hud = new EngineHud();
        var t = new DateTime(2026, 1, 1);
        hud.Lies(Gold(30, "a"));
        hud.Lies(Gold(30));
        Assert.Equal(["a"], hud.Stand!.ShopAlle);
        hud.NeueRunde(t);
        Assert.False(hud.Frisch(t.AddSeconds(10)));
        hud.Lies(Gold(null, "b"));
        Assert.False(hud.Frisch(t.AddSeconds(10)));
        hud.NeueRunde(t);
        hud.Lies(Gold(30));
        Assert.Empty(hud.Stand!.ShopAlle);
        Assert.False(hud.Frisch(t.AddSeconds(1)));
        Assert.True(hud.Frisch(t.AddSeconds(3)));
        hud.Lies(Gold(30, "c"));
        hud.Lies(Gold(30));
        Assert.Equal(["c"], hud.Stand!.ShopAlle);
    }

    [Fact]
    public async Task TheStartCompCountsFromStageThreeOnAndShowsTheSwitchAwayFromIt()
    {
        var lauf = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "engineverlauf.json"))).RootElement
            .GetProperty("verlaeufe").EnumerateArray().First(a => a.GetProperty("start").ValueKind == JsonValueKind.String && a.GetProperty("schritte")[0].GetProperty("soll").GetProperty("wechsel").GetBoolean());
        var comp = lauf.GetProperty("start").GetString()!;
        var schritt = lauf.GetProperty("schritte")[0];
        var spaet = new EngineAnfrage(EngineTests.Lage(schritt.GetProperty("lage")), new Dictionary<string, double>(), null, 70, comp);
        var frueh = spaet with { Lage = spaet.Lage with { Runde = new Runde(2, 3) } };

        async Task<EngineErgebnis> Rechne(EngineRechner rechner, List<EngineErgebnis> raus, EngineAnfrage a)
        {
            await rechner.Rechne(a);
            return raus[^1];
        }
        var raus = new List<EngineErgebnis>();
        var rechner = new EngineRechner(Kern, raus.Add, sammeln: TimeSpan.Zero);
        var mit = await Rechne(rechner, raus, spaet);
        Assert.Equal(comp, mit.Rat.Von);
        Assert.True(new EngineStand().Setze(mit, false));
        Assert.False(new EngineStand().Setze(mit, true));

        rechner.Vergiss();
        var ohne = await Rechne(rechner, raus, frueh);
        Assert.Null(ohne.Rat.Von);
        Assert.False(new EngineStand().Setze(ohne, false));
    }

    [Fact]
    public void SwitchingCoachFallsBackToTheStoredIndexWithoutOverwritingIt()
    {
        var store = Speicher(CoachStil.Normal);
        var alt = store.Plan;
        var alle = store.PlanFuer(CoachStil.Engine);
        var fremd = alle.Comps.First(c => alt.Comps.All(a => a.Quelle != c.Quelle));

        var s = new AppSettings { CompIndex = 2, EngineComp = fremd.Quelle };
        int hin = Planwahl.Umschalten(s, alt.Comps[5], alle, true);
        Assert.Equal(alt.Comps[5].Quelle, alle.Comps[hin].Quelle);
        Assert.Equal(fremd.Quelle, s.EngineComp);
        Assert.Equal(2, Planwahl.Umschalten(s, fremd, alt, false));
        Assert.Equal(2, s.CompIndex);

        var gewechselt = new AppSettings { CompIndex = 0, Wechsel = new Wechsel(0, 0, 4, "3-2", DateTime.UtcNow) };
        Assert.Equal(4, Planwahl.Umschalten(gewechselt, fremd, alt, false));
        Assert.Equal(4, gewechselt.CompIndex);

        Assert.Equal(alt.Comps[5].Quelle, Planwahl.Anfang(s, alle, alt.Comps[5].Quelle));
        Assert.Equal(fremd.Quelle, Planwahl.Anfang(s, alle, null));
        Assert.Equal(fremd.Quelle, Planwahl.Anfang(s, alle, "gibt-es-nicht"));
        Assert.Null(Planwahl.Anfang(new AppSettings(), alle, null));

        Assert.True(Planwahl.BleibtFest(true, alt.Comps[5], alle.Comps[hin]));
        Assert.False(Planwahl.BleibtFest(false, alt.Comps[5], alle.Comps[hin]));
        Assert.False(Planwahl.BleibtFest(true, fremd, alt.Comps[0]));
    }

    [Fact]
    public void FromStageThreeEveryEngineSwitchShowsThePivotPanelEvenAtASmallShare()
    {
        var store = Speicher();
        var (basis, k) = Beispiel(store);
        var rat = basis.Rechnung! with { Offen = true };
        var lage = basis.Lage!;
        var andere = store.Plan.Comps.First(c => c.Quelle != rat.Comp).Quelle!;
        EngineErgebnis Ergebnis(string comp, Runde runde) => new(new EngineAnfrage(lage with { Runde = runde }, new Dictionary<string, double>(), null, 70), rat with { Comp = comp }, 0);

        var stand = new EngineStand();
        Assert.False(stand.Setze(Ergebnis(rat.Comp, new Runde(2, 6)), false));
        Assert.False(stand.Setze(Ergebnis(andere, new Runde(2, 6)), false));
        Assert.True(stand.Setze(Ergebnis(rat.Comp, new Runde(3, 2)), false));
        var karte = stand.Rat(k with { CompIndex = store.Plan.Comps.FindIndex(c => c.Quelle == rat.Comp) })!;
        Assert.True(karte.Pivot.Empfohlen);
        Assert.NotEmpty(karte.Pivot.Grund);
        Assert.False(stand.Setze(Ergebnis(andere, new Runde(3, 3)), true));
        Assert.False(stand.Rat(k)!.Pivot.Empfohlen);
    }

    [Fact]
    public void TheAiErrorIsGoneWithTheNextRound()
    {
        var stand = new EngineStand();
        stand.Gescheitert("x");
        stand.NeueRunde();
        Assert.Null(stand.Fehler);
    }

    [Fact]
    public void TheCardNeverSaysAfterLevelingAndAfterTheFightOnlyWhenOneGoldIsMissing()
    {
        var store = Speicher();
        int kampf = 0;
        foreach (var lang in Sprachen)
            foreach (var (ort, stand, k) in Raete(store, lang))
                foreach (var kauf in stand.Rat(k)!.Rechnung!.Kaeufe)
                {
                    Assert.True(kauf.Zusatz is not ("nach dem Leveln" or "after leveling"), ort);
                    if (kauf.Zusatz is not ("nach dem Kampf" or "after the fight")) continue;
                    Assert.True(stand.Rechnung!.Zug == "SPAREN" && kauf.Unit.Kosten == stand.Lage!.Gold + 1 && !kauf.Jetzt, ort);
                    kampf++;
                }
        ausgabe.WriteLine($"nach dem Kampf: {kampf}");
    }

    [Fact]
    public void ABuyRecommendationRemovesTheSellMarkOnTheSameUnit()
    {
        var store = Speicher();
        var unit = store.AllUnits.First(u => store.ChampionKey(u.Name) is not null);
        var andere = store.AllUnits.First(u => store.ChampionKey(u.Name) is not null && u.Bild != unit.Bild);
        var ansicht = new EngineAnsicht("t", [new EngineKauf(unit, null, true)], [], null, [], false);
        List<Verkauf> marker = [new(1, unit.Name, "g"), new(2, andere.Name, "g"), new(3, "", "g")];
        Assert.Equal([2, 3], EngineRat.OhneKaeufe(marker, ansicht, store).Select(v => v.Platz));
        Assert.Equal(3, EngineRat.OhneKaeufe(marker, null, store).Count);
    }

    [Fact]
    public void OnTheStrongestBoardOnlyWhatTheEngineBuysNowSaysBuy()
    {
        var store = Speicher();
        var u = store.AllUnits.Take(8).ToList();
        var ansicht = new EngineAnsicht("t", [new EngineKauf(u[1], null, true), new EngineKauf(u[2], "nach dem Kampf", false), new EngineKauf(u[3], null, true)], [], null, [], false);
        BrettLage Brett(int zahl) => new(new[] { u[0].Bild, u[3].Bild }, u.Select(x => x.Bild).ToList()) { Jetzt = u.Take(zahl).Select(x => new BrettUnit(x.Bild, 1)).ToList() };

        var klein = EngineRat.Brettkacheln(Brett(6), ansicht, store);
        Assert.Equal(6, klein.Count);
        Assert.Equal([u[1].Bild], klein.Where(k => k.Kaufen).Select(k => k.Unit.Bild));
        Assert.Equal([u[0].Bild, u[3].Bild], klein.Where(k => k.Da).Select(k => k.Unit.Bild));
        Assert.Equal([u[0].Bild, u[1].Bild, u[3].Bild], EngineRat.Brettkacheln(Brett(8), ansicht, store).Select(k => k.Unit.Bild));
        Assert.DoesNotContain(EngineRat.Brettkacheln(Brett(6), null, store), k => k.Kaufen);
    }

    [Fact]
    public void TheRivalWarningStatesTheFactAndLeavesTheOrderToTheEngine()
    {
        var store = Speicher();
        var (stand, _) = Beispiel(store);
        var comp = store.Plan.Comps.First(Rivalen.IstReroll);
        var carry = Rivalen.Kern(comp)[0].Name;
        var andere = store.Plan.Comps.First(c => c.Quelle != comp.Quelle);
        var r = stand.Rechnung! with { Kompass = [new EngineAnteil(comp.Quelle!, .5), new EngineAnteil(andere.Quelle!, .3)], Zug = "SPAREN" };
        var warnung = new RivalenWarnung(RivalenRat.Wechseln, 2, [], new Runde(3, 2), 1, 4, 0);
        string Text(RivalenWarnung w, VerlaufRat rat, AppLanguage lang = AppLanguage.De) => EngineRat.Rivalentext(w, rat, comp, store.Plan.Comps, lang);

        Assert.Equal($"2 Gegner spielen {comp.Name}. Deine Chance auf {carry} sinkt. Alternative: {andere.Name}.", Text(warnung, r));
        Assert.Equal($"Ein Gegner spielt {comp.Name}. Deine Chance auf {carry} sinkt.", Text(warnung with { Gegner = 1, Rat = RivalenRat.Rollen }, r));
        Assert.EndsWith(" Rolle jetzt.", Text(warnung with { Rat = RivalenRat.Rollen }, r with { Zug = "ROLLEN" }));
        Assert.EndsWith(" Rolle jetzt.", Text(warnung with { Rat = RivalenRat.Rollen }, r with { Zug = "LEVEL_ROLLEN" }));
        Assert.DoesNotContain("Rolle", Text(warnung, r with { Zug = "ROLLEN" }));
        Assert.DoesNotContain("Alternative", Text(warnung with { Rat = RivalenRat.Halten }, r));
        Assert.StartsWith("2 rivals are playing", Text(warnung, r, AppLanguage.En));
        Assert.DoesNotContain("Ctrl", Text(warnung, r));
    }

    [Fact]
    public void ALeaveAdviceFromRivalsCostsTheCompThirtyPointsForTheRestOfTheGame()
    {
        var warnung = new RivalenWarnung(RivalenRat.Wechseln, 1, [], new Runde(3, 2), 1, 4, 0);
        var malus = new RivalenMalus();
        Dictionary<string, double> Nach(RivalenWarnung? w, string quelle, double? augment = null)
        {
            var bonus = new Dictionary<string, double>();
            if (augment is double a) bonus[quelle] = a;
            malus.Wende(bonus, w, quelle);
            return bonus;
        }
        Assert.Empty(Nach(warnung with { Rat = RivalenRat.Halten }, "a"));
        Assert.Empty(Nach(null, "a"));
        Assert.Equal(-.3, Nach(warnung, "a")["a"], 9);
        Assert.Equal(.3, Nach(null, "a", .6)["a"], 9);
        Assert.Equal(-1.0, Nach(null, "a", -.9)["a"], 9);
        Assert.Equal(-.3, Nach(null, "b")["a"], 9);
    }
}
