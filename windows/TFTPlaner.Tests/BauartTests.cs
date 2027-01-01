using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class BauartTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    private static readonly Engine Kern = Engine.Lade(Path.Combine(AppContext.BaseDirectory, "Resources"))!;

    private static readonly IReadOnlyList<Comp> Alle = Store.AlleComps!.Comps;

    private static int Nummer(string quelle) => Enumerable.Range(0, Alle.Count).First(i => Alle[i].Quelle == quelle);

    [Fact]
    public void TwoBuiltApItemsBlockAdComps()
    {
        string[] ap = ["da_jeweledgauntlet", "da_rabadonsdeathcap"];
        foreach (var (c, i) in Alle.Select((c, i) => (c, i)))
        {
            int art = Bauart.Art(c, Store.Traits.Rollen);
            bool neben = c.Items.Any(k => Store.Traits.Rollen.GetValueOrDefault(k.Unit.Bild) is "magie" or "nahap");
            if (art < 0) Assert.Equal(neben ? 1 : 2, Bauart.Gegen(ap, c, Store.Traits.Rollen));
            else Assert.Equal(0, Bauart.Gegen(ap, c, Store.Traits.Rollen));
        }
        Assert.Contains(Alle, c => Bauart.Art(c, Store.Traits.Rollen) < 0);
        Assert.Contains(Alle, c => Bauart.Art(c, Store.Traits.Rollen) > 0);
    }

    [Fact]
    public void TankAndSharedItemsNeverBlockAComp()
    {
        string[] neutral = ["da_gargoylestoneplate", "da_warmogsarmor", "da_spearofshojin", "da_guinsoosrageblade", "da_handofjustice", "da_bluebuff", "da_strikersflail"];
        Assert.All(Alle, c => Assert.Equal(0, Bauart.Gegen(neutral, c, Store.Traits.Rollen)));
    }

    [Fact]
    public void MatchingItemsOutweighWrongOnes()
    {
        var ad = Alle.First(c => Bauart.Art(c, Store.Traits.Rollen) < 0 && !c.Items.Any(k => Store.Traits.Rollen.GetValueOrDefault(k.Unit.Bild) is "magie" or "nahap"));
        Assert.Equal(2, Bauart.Gegen(["da_voidstaff", "da_voidstaff"], ad, Store.Traits.Rollen));
        Assert.Equal(1, Bauart.Gegen(["da_voidstaff", "da_voidstaff", "da_infinityedge"], ad, Store.Traits.Rollen));
        Assert.Equal(0, Bauart.Gegen(["da_voidstaff", "da_infinityedge"], ad, Store.Traits.Rollen));
    }

    [Fact]
    public void BuiltItemsAreCountedOnceAcrossBothReaders()
    {
        var stand = new EigenerStand(new Runde(3, 2), [new LeserFigur("ahri", 2, ["da_voidstaff", "da_rabadonsdeathcap"], 3, 0, 1)], [new BankFigur("zoe", 1, ["da_voidstaff"], 1, 1)], null);
        Assert.Equal(["da_rabadonsdeathcap", "da_voidstaff", "da_voidstaff"], Bauart.Gebaut(["da_voidstaff"], stand, Store.Items));
    }

    [Fact]
    public void TheEngineDoesNotTurnToAdWithTwoApItems()
    {
        string[] ap = ["da_jeweledgauntlet", "da_rabadonsdeathcap"], ad = ["da_infinityedge", "da_lastwhisper"];
        int geprueft = 0;
        foreach (var stage in new[] { 2, 3, 4 })
            foreach (var c in Alle.Where(c => c.Quelle is not null))
                foreach (var (items, art) in new[] { (ap, 1), (ad, -1) })
                {
                    if (Bauart.Art(c, Store.Traits.Rollen) != art) continue;
                    var brett = c.CurrentLayout(1).Select(p => p.Bild).Distinct().Where(b => (Store.UnitOderStart(b)?.Kosten ?? 0) > 0).ToDictionary(b => b, _ => 1.0);
                    var runde = new Runde(stage, 5);
                    var lage = new EngineLage(4 + stage - 1, 0, 30, 70, 0, brett, new Dictionary<string, int>(), new Dictionary<string, int>(), new Dictionary<string, int>(), [], items.ToList(), (int?)brett.Count, runde, [null, null, null, null, null], new Dictionary<string, int>());
                    var bonus = new Dictionary<string, double>();
                    Bauart.Wende(bonus, items, Alle, c.Quelle, runde, Store.Traits.Rollen);
                    var erste = Kern.Kompass(lage, bonus, Kern.Auswahl(c.Quelle))[0].Comp;
                    Assert.True(Bauart.Gegen(items, Alle[Nummer(erste)], Store.Traits.Rollen) < Bauart.Genug, $"{c.Quelle} {stage}: {erste}");
                    geprueft++;
                }
        Assert.True(geprueft > 50);
    }

    [Fact]
    public void AnAiPivotAgainstBuiltItemsIsStopped()
    {
        var comps = Alle;
        int ahri = Enumerable.Range(0, comps.Count).First(i => Bauart.Art(comps[i], Store.Traits.Rollen) > 0);
        string[] ap = ["da_jeweledgauntlet", "da_rabadonsdeathcap", "da_voidstaff", "da_voidstaff"];
        int ad = Bauart.Gesperrt(ap, comps, ahri, Store.Traits.Rollen)[0];
        var rat = LiveRat.Parse($$$"""{"aktion":"PIVOT","empfehlung":"x","pivot":{"empfohlen":true,"comp":"{{{comps[ad].Name}}}","grund":""}}""", comps, ahri)!;
        var neu = Bauart.OhneWiderspruch(rat, ap, comps, ahri, Store, AppLanguage.De);
        Assert.False(neu.Pivot.Empfohlen);
        Assert.Null(neu.PivotCompIndex);
        Assert.Contains("Jeweled Gauntlet", neu.Empfehlung);
        Assert.Same(rat, Bauart.OhneWiderspruch(rat, [], comps, ahri, Store, AppLanguage.De));
    }
}
