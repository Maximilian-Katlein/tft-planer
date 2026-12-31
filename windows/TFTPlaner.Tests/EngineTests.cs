using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace TFTPlaner.Tests;

[Collection(Rechenzeit.Name)]
public sealed class EngineTests(ITestOutputHelper ausgabe)
{
    private static readonly string Ordner = Path.Combine(AppContext.BaseDirectory, "Resources");
    private static readonly DataStore Store = new(Ordner, Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    private static readonly Engine Kern = Engine.Lade(Ordner)!;
    private static readonly JsonElement Faelle = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "enginefaelle.json"))).RootElement;

    private static List<JsonElement> Liste(string name) => Faelle.GetProperty(name).EnumerateArray().ToList();
    private static T Als<T>(JsonElement e) => e.Deserialize<T>()!;
    private static int? Zahl(JsonElement o, string name) => o.TryGetProperty(name, out var e) && e.ValueKind != JsonValueKind.Null ? e.GetInt32() : null;

    internal static EngineLage Lage(JsonElement l)
    {
        var r = l.GetProperty("runde");
        return new EngineLage(l.GetProperty("level").GetInt32(), Zahl(l, "xp"), l.GetProperty("gold").GetInt32(), l.GetProperty("hp").GetInt32(), Zahl(l, "serie"),
            Als<Dictionary<string, double>>(l.GetProperty("brett")), Als<Dictionary<string, int>>(l.GetProperty("traits")), Als<Dictionary<string, int>>(l.GetProperty("kopien")),
            Als<Dictionary<string, int>>(l.GetProperty("gesehen")), Als<List<string>>(l.GetProperty("komponenten")), Als<List<string>>(l.GetProperty("fertig")), Zahl(l, "figuren"),
            new Runde(r[0].GetInt32(), r[1].GetInt32()), Als<List<string?>>(l.GetProperty("shop")),
            l.TryGetProperty("stueck", out var s) && s.ValueKind == JsonValueKind.Object ? Als<Dictionary<string, int>>(s) : null);
    }

    private static EngineUrteil Urteil(JsonElement f) => Kern.Urteil(Lage(f.GetProperty("lage")), f.GetProperty("comp").GetString(),
        f.GetProperty("bonus").ValueKind == JsonValueKind.Null ? null : Als<Dictionary<string, double>>(f.GetProperty("bonus")),
        f.TryGetProperty("fest", out var fest) && fest.ValueKind == JsonValueKind.True);

    private static void Werte(JsonElement soll, IEnumerable<double> ist, string wo)
    {
        var s = soll.EnumerateArray().Select(x => x.GetDouble()).ToList();
        var i = ist.ToList();
        Assert.True(s.Count == i.Count, wo);
        for (int n = 0; n < s.Count; n++) Assert.True(Math.Abs(s[n] - i[n]) <= 1e-6, $"{wo} [{n}]: {s[n]} != {i[n]}");
    }

    internal static void Gleich(JsonElement soll, JsonElement ist, double genau, string wo)
    {
        Assert.True(soll.ValueKind == ist.ValueKind, $"{wo}: {soll} != {ist}");
        switch (soll.ValueKind)
        {
            case JsonValueKind.Number:
                Assert.True(Math.Abs(soll.GetDouble() - ist.GetDouble()) <= genau, $"{wo}: {soll} != {ist}");
                break;
            case JsonValueKind.String:
                Assert.True(soll.GetString() == ist.GetString(), $"{wo}: {soll} != {ist}");
                break;
            case JsonValueKind.Array:
                Assert.True(soll.GetArrayLength() == ist.GetArrayLength(), $"{wo}: {soll} != {ist}");
                for (int n = 0; n < soll.GetArrayLength(); n++) Gleich(soll[n], ist[n], genau, $"{wo}[{n}]");
                break;
            case JsonValueKind.Object:
                Assert.True(soll.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(ist.EnumerateObject().Select(p => p.Name).Order()), $"{wo}: {soll} != {ist}");
                foreach (var p in soll.EnumerateObject()) Gleich(p.Value, ist.GetProperty(p.Name), genau, $"{wo}.{p.Name}");
                break;
        }
    }

    private static JsonElement AlsJson(EngineUrteil u) => JsonSerializer.SerializeToElement(new Dictionary<string, object?>
    {
        ["zug"] = u.Zug, ["xp"] = u.Xp, ["level"] = u.Level, ["teil"] = u.Teil, ["roll"] = u.Roll, ["plan"] = u.Plan, ["wechsel"] = u.Wechsel,
        ["kompass"] = u.Kompass.Select(k => new object[] { k.Comp, k.Wert }).ToList(), ["boden"] = u.Boden, ["xpgold"] = u.Xpgold,
        ["treffer"] = u.Treffer, ["trefferNachLevel"] = u.TrefferNachLevel,
        ["ziel"] = new { unit = u.Ziel.Unit, habe = u.Ziel.Habe, will = u.Ziel.Will },
        ["karten"] = u.Karten.Select(k => new { platz = k.Platz, unit = k.Unit, wert = k.Wert, spaeter = k.Spaeter, grund = k.Grund }).ToList(),
        ["faelle"] = new { n = u.Faelle.N, xp = u.Faelle.Xp, roll = u.Faelle.Roll, sparen = u.Faelle.Sparen },
        ["marker"] = u.Marker.Select(m => new { id = m.Id, staerke = m.Staerke, richtung = m.Richtung, werte = m.Werte }).ToList(),
    });

    [Fact]
    public void RawValuesMatchTheReferenceCases()
    {
        var faelle = Liste("faelle");
        Assert.True(faelle.Count >= 118);
        for (int n = 0; n < faelle.Count; n++)
        {
            var f = faelle[n];
            var st = Lage(f.GetProperty("lage"));
            var (basis, baum) = Kern.KompassMerkmale(st);
            Werte(f.GetProperty("kompassMerkmale")[0], basis[n % basis.Length], $"Fall {n} Merkmale");
            Werte(f.GetProperty("kompassMerkmale")[1], baum[n % baum.Length], $"Fall {n} Baummerkmale");
            var bonus = f.GetProperty("bonus").ValueKind == JsonValueKind.Null ? null : Als<Dictionary<string, double>>(f.GetProperty("bonus"));
            var kompass = Kern.Kompass(st, bonus);
            var soll = f.GetProperty("kompass");
            Assert.Equal(soll.GetArrayLength(), kompass.Count);
            for (int i = 0; i < kompass.Count; i++)
            {
                Assert.True(soll[i][0].GetString() == kompass[i].Comp, $"Fall {n} Kompass {i}");
                Assert.True(Math.Abs(soll[i][1].GetDouble() - kompass[i].Wert) <= 1e-6, $"Fall {n} Kompass {i}");
            }
            var tempo = Kern.TempoMerkmale(st);
            Werte(f.GetProperty("tempoMerkmale"), tempo, $"Fall {n} Tempo");
            Assert.Equal(f.GetProperty("xp").GetDouble(), Kern.BaumXp(tempo), 1e-6);
            Assert.Equal(f.GetProperty("level").GetDouble(), Kern.BaumLevel(tempo), 1e-6);
            Assert.Equal(f.GetProperty("roll").GetDouble(), Kern.BaumRoll(tempo), 1e-6);
            var kauf = Kern.KaufMerkmale(st);
            var sollMerkmale = f.GetProperty("kaufMerkmale");
            var sollKauf = f.GetProperty("kauf");
            Assert.Equal(sollMerkmale.GetArrayLength(), kauf.Count);
            for (int i = 0; i < kauf.Count; i++)
            {
                if (kauf[i] is not { } v)
                {
                    Assert.Equal(JsonValueKind.Null, sollMerkmale[i].ValueKind);
                    continue;
                }
                Werte(sollMerkmale[i], v, $"Fall {n} Kauf {i}");
                Assert.Equal(sollKauf[i].GetDouble(), Kern.BaumKauf(v), 1e-6);
            }
        }
    }

    [Fact]
    public void JudgementsMatchTheReferenceCases()
    {
        var faelle = Liste("faelle");
        for (int n = 0; n < faelle.Count; n++)
        {
            var soll = faelle[n].GetProperty("urteil");
            var ist = AlsJson(Urteil(faelle[n]));
            Assert.Equal(soll.EnumerateObject().Count(), ist.EnumerateObject().Count());
            foreach (var p in soll.EnumerateObject())
                Gleich(p.Value, ist.GetProperty(p.Name), p.Name is "xp" or "level" or "roll" or "kompass" or "treffer" or "trefferNachLevel" or "karten" ? 0.0011 : 1e-9, $"Fall {n} {p.Name}");
        }
    }

    [Fact]
    public void HitChancesMatchTheReference()
    {
        foreach (var f in Liste("treffer"))
            Assert.Equal(f.GetProperty("p").GetDouble(), Kern.Treffer(f.GetProperty("level").GetInt32(), f.GetProperty("kosten").GetInt32(), f.GetProperty("habe").GetInt32(),
                f.GetProperty("will").GetInt32(), f.GetProperty("gold").GetInt32(), f.GetProperty("weg").GetInt32()), 1e-6);
    }

    [Fact]
    public void BoardSolutionsMatchTheReference()
    {
        var kosten = Store.Strategie.Units.ToDictionary(u => u.Key, u => u.Value.Kosten);
        var faelle = Liste("bretter");
        for (int n = 0; n < faelle.Count; n++)
        {
            var f = faelle[n];
            var traits = f.GetProperty("traits").EnumerateObject().Select(t => new TraitStand(t.Name, t.Value[0].GetInt32() != 0,
                t.Value[1].ValueKind == JsonValueKind.Null ? null : t.Value[1].GetInt32())).ToList();
            var l = BrettLoeser.Loese(traits, f.GetProperty("level").GetInt32(), f.GetProperty("mehr").GetBoolean(), Als<Dictionary<string, double>>(f.GetProperty("vor")),
                Store.Traits, kosten, Zahl(f, "figuren"));
            var e = f.GetProperty("loesung");
            if (e.ValueKind == JsonValueKind.Null)
            {
                Assert.True(l is null, $"Brett {n}");
                continue;
            }
            Assert.True(l is not null, $"Brett {n}");
            Assert.True(e.GetProperty("zahl").GetInt32() == l!.Loesungen, $"Brett {n}: {l.Loesungen}");
            var beste = Als<List<string>>(e.GetProperty("beste")).Order(StringComparer.Ordinal).ToList();
            Assert.True(beste.SequenceEqual(l.Units.Order(StringComparer.Ordinal)), $"Brett {n}: {string.Join(", ", l.Units)}");
            Assert.Equal(e.GetProperty("emblem").GetString(), l.Emblem);
            Assert.Equal(e.GetProperty("anteil").GetDouble(), l.Anteil, 1e-6);
            var p = Als<Dictionary<string, double>>(e.GetProperty("p"));
            Assert.Equal(p.Keys.Order(StringComparer.Ordinal), l.Je.Keys.Order(StringComparer.Ordinal));
            Assert.All(p, x => Assert.Equal(x.Value, l.Je[x.Key], 1e-6));
        }
    }

    [Fact]
    public void OrderOfInputsNeverChangesTheJudgement()
    {
        foreach (var f in Liste("faelle"))
        {
            var st = Lage(f.GetProperty("lage"));
            var gedreht = st with
            {
                Brett = st.Brett.Reverse().ToDictionary(x => x.Key, x => x.Value), Traits = st.Traits.Reverse().ToDictionary(x => x.Key, x => x.Value),
                Kopien = st.Kopien.Reverse().ToDictionary(x => x.Key, x => x.Value),
            };
            Gleich(AlsJson(Kern.Urteil(st)), AlsJson(Kern.Urteil(gedreht)), 0, "gedreht");
        }
    }

    [Fact]
    public void EveryMarkerAndMoveHasASentenceInBothLanguages()
    {
        var texte = EngineTexte.Lade(Ordner, Kern)!;
        foreach (var f in Liste("faelle"))
        {
            var u = Urteil(f);
            foreach (var sprache in new[] { AppLanguage.De, AppLanguage.En })
            {
                foreach (var m in u.Marker)
                {
                    var satz = texte.Satz(m, sprache);
                    Assert.True(satz is not null && !satz.Contains('{') && !satz.Contains("set-19-"), $"{m.Id}: {satz}");
                }
                Assert.True(texte.Zug(u, sprache) is { } zug && !zug.Contains('{'), u.Zug);
                Assert.True(texte.Wechsel(u, sprache) is null == !u.Wechsel);
                Assert.True(texte.Beleg(u, sprache)?.Contains('{') != true);
            }
        }
    }

    [Fact]
    public void JudgementRunsFast()
    {
        var faelle = Liste("faelle").Select(f => (Lage: Lage(f.GetProperty("lage")), Comp: f.GetProperty("comp").GetString())).ToList();
        foreach (var f in faelle) Kern.Urteil(f.Lage, f.Comp);
        var zeiten = new List<double>();
        for (int n = 0; n < 5; n++)
            foreach (var f in faelle)
            {
                long von = Stopwatch.GetTimestamp();
                Kern.Urteil(f.Lage, f.Comp);
                zeiten.Add(Stopwatch.GetElapsedTime(von).TotalMilliseconds);
            }
        zeiten.Sort();
        ausgabe.WriteLine($"Urteil: Mittel {zeiten.Average():F3} ms, Median {zeiten[zeiten.Count / 2]:F3} ms, P99 {zeiten[zeiten.Count * 99 / 100]:F3} ms, Max {zeiten[^1]:F3} ms");
        Assert.True(zeiten[zeiten.Count / 2] < 20);
    }

    [Fact]
    public void ExperienceIsOnlyReadWhenItFitsTheLevel()
    {
        HudZeile[] zeilen = [new("2/6", 0.1, 0.5), new("Lvl. 8", 0.2, 0.5), new("36/68", 0.3, 0.5)];
        Assert.Equal(36, ShopAbgleich.XpStand(zeilen, 8));
        Assert.Null(ShopAbgleich.XpStand(zeilen, 7));
        Assert.Null(ShopAbgleich.XpStand(zeilen, 4));
        Assert.Equal(36, ShopAbgleich.RecognizeHud(zeilen, Store).Xp);
        var shop = new List<string>();
        var alle = new HudStand(8, 40, shop);
        var mit = alle with { Xp = 36 };
        Assert.Equal(alle, mit);
        Assert.True(mit.Gleicht(alle));
    }

    [Fact]
    public void AllCompsLoadWithBoardPhasesAndHolders()
    {
        var plan = JsonSerializer.Deserialize<Plan>(File.ReadAllText(Path.Combine(Ordner, "comps_alle.json")))!;
        Assert.True(plan.Usable);
        Assert.Equal(50, plan.Comps.Count);
        Assert.Equal(50, plan.Comps.Select(c => c.Name).Distinct().Count());
        Assert.All(plan.Comps, c =>
        {
            Assert.True(c.Board.Count is > 0 and <= 10, c.Name);
            Assert.True(c.Aufstellung is { Count: > 0 } a && a.Select(p => p.Bild).Order().SequenceEqual(c.Board.Select(u => u.Bild).Order()), c.Name);
            Assert.True(c.PivotZu >= 0 && c.PivotZu < plan.Comps.Count, c.Name);
            Assert.True(c.Items.Count >= 2 && c.ItemPlan is { Reihenfolge.Count: 5 }, c.Name);
            Assert.NotEmpty(c.Phasen);
            for (int i = 0; i < c.Phasen.Count; i++)
            {
                var p = c.Phasen[i];
                var wo = $"{c.Name} {p.Ab}";
                Assert.True(Runde.FromPhase(p.Ab) is not null, wo);
                Assert.True(p.Board.Count is > 0 and <= 10, wo);
                Assert.True(p.Aufstellung is { Count: > 0 } pa && pa.Count == p.Board.Count, wo);
                Assert.True(p.Halter is { Count: > 0 } h && h.All(k => k.Items.Count > 0 && p.Board.Any(u => u.Bild == k.Unit.Bild)), wo);
                Assert.Equal(p.Board.Count, c.CurrentLayout(i).Count);
                Assert.NotEmpty(c.ItemLines(i));
                Assert.NotEmpty(c.For(AppLanguage.En).Phasen[i].Ziel);
            }
            Assert.All(c.AllUnits(0), u => Assert.True(File.Exists(Path.Combine(Ordner, "img", u.Bild + ".webp")), u.Bild));
        });
    }

    private static EngineUrteil Rerollurteil(string runde, int level, int gold, string? comp = "set-19-draven-kaisa", int draven = 4)
    {
        var plan = Store.Plan.Comps.First(c => c.Quelle == comp).For(AppLanguage.De);
        var r = Runde.Parse(runde)!;
        var units = plan.CurrentLayout(plan.IndexForRound(r)).Take(level).Select(h => h.Bild).ToList();
        var traits = units.SelectMany(u => Store.Traits.BrettUnits.GetValueOrDefault(u) ?? []).GroupBy(t => t).ToDictionary(g => g.Key, g => g.Count());
        return Kern.Urteil(new EngineLage(level, 10, gold, 60, 0, units.ToDictionary(u => u, _ => .9), traits, new Dictionary<string, int> { ["draven"] = draven }, new Dictionary<string, int>(), [], [], null, r,
            ["olaf", "taric", "ekko", "kayle", "graves"]), comp, null, true);
    }

    [Fact]
    public void ARerollCompRollsEverythingAboveFiftyOnItsLevel()
    {
        var u = Rerollurteil("4-2", 7, 62);
        ausgabe.WriteLine($"LAGE {u.Zug} {u.Boden} {u.Kompass[0]}");
        Assert.Equal(("ROLLEN", 50), (u.Zug, u.Boden));
        Assert.Equal("SPAREN", Rerollurteil("4-2", 7, 52).Zug);
        Assert.Equal("SPAREN", Rerollurteil("4-2", 7, 62, draven: 9).Zug);
        Assert.NotEqual("ROLLEN", Rerollurteil("3-5", 7, 62).Zug);
    }
}
