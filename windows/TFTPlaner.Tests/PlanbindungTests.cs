using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class PlanbindungTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    private static readonly IReadOnlyList<Comp> Comps = Store.Plan.Comps;
    private static int Nr(string name) => Comps.ToList().FindIndex(c => c.Name.Contains(name));
    private static readonly int Vayne = Nr("Vayne"), Qiyana = Nr("Qiyana");

    private static List<StartPassung> Start() =>
        StartPlaner.Passung(Comps, Comps[Vayne].Phasen[0].Board.Select(u => u.Bild).Append("vayne").Distinct().ToList(), [], [], [], Store.Strategie);

    [Fact]
    public void AGoodStartIsNotThrownAwayForOneOpinion()
    {
        var start = Start();
        Assert.True(Planbindung.Gebunden(Vayne, start));
        Assert.Equal(3, Planbindung.Noetig(Qiyana, Vayne, start, false, false));
        Assert.Equal(1, Planbindung.Noetig(Vayne, Qiyana, start, false, false));
        Assert.Equal(2, Planbindung.Noetig(Vayne, Qiyana, start, true, false));
        Assert.Equal(2, Planbindung.Noetig(Qiyana, Vayne, [], false, false));
        Assert.Equal(1, Planbindung.Noetig(Qiyana, Vayne, start, true, true));
        Assert.Contains("Bleib dabei", Planbindung.Zeile(Vayne, start, Comps, Store));
        Assert.Null(Planbindung.Zeile(Qiyana, start, Comps, Store));
        Assert.Null(Planbindung.Zeile(Vayne, [], Comps, Store));
    }

    [Fact]
    public void SeveralAnswersInOneRoundCountOnce()
    {
        var s = new PlanStimmen();
        s.Merke(1, "3-1");
        s.Merke(1, "3-1");
        Assert.Equal((1, 2, 1), (s.Mit(1, "3-1"), s.Mit(1, "3-2"), s.Mit(2, "3-2")));
        s.Merke(null, "3-2");
        Assert.Equal(1, s.Mit(1, "3-3"));
    }

    [Fact]
    public void AnUnconfirmedPivotKeepsThePlan()
    {
        var rat = LiveRat.Parse($$$"""{"aktion":"PIVOT","kaufen":["Qiyana"],"empfehlung":"Pivot to {{{Comps[Qiyana].Name}}} now.","pivot":{"empfohlen":true,"comp":null,"grund":"x"}}""", Comps, 1)!;
        var bleibt = Planbindung.Halte(rat, Vayne, Qiyana, Start(), Comps, Store, AppLanguage.De);
        Assert.Equal((LiveAktion.Halten, false, null), (bleibt.Aktion, bleibt.Pivot.Empfohlen, bleibt.PivotCompIndex));
        Assert.Empty(bleibt.Kaufen);
        Assert.StartsWith("Bleib bei", bleibt.Schritt);
        Assert.StartsWith("Du hast schon", bleibt.Empfehlung);
    }

    private static Traeger T(string unit, params string[] items) => new(unit, true, items, 0, 700, 500);

    private static List<WerkzeugTipp> Tipps(ItemLage lage, params string[] gekauft) =>
        ItemPlaner.Werkzeuge(lage, ItemPlaner.Rat(ItemTests.MitVayneAb41(Comps[Vayne]), 3, lage, Store), Comps[Vayne], gekauft.ToHashSet(), Store, AppLanguage.De);

    [Fact]
    public void RemoverAndReforgerAreUsedWithAReason()
    {
        const string remover = "da_consumable_itemremover", reforger = "da_reforger";
        var frueh = new ItemLage([T("varus", "da_guinsoosrageblade")], [remover, "da_component_recurvebow"]);
        Assert.StartsWith("Auf Varus, dann Guinsoo's Rageblade auf Vayne", Assert.Single(Tipps(frueh, "vayne")).Text);
        Assert.Empty(Tipps(frueh));
        Assert.Equal(reforger, Assert.Single(Tipps(new([T("vayne", "da_hextechgunblade")], [reforger]), "vayne")).Bild);
        Assert.Empty(Tipps(new([T("vayne", "da_guinsoosrageblade")], [reforger, remover]), "vayne"));
        var zeilen = string.Join("\n", ItemPlaner.Zeilen(frueh, ItemPlaner.Rat(Comps[Vayne], 3, frueh, Store), Store, Comps[Vayne]));
        Assert.Contains("Item-Bank: Recurve Bow.", zeilen);
        Assert.Contains("Werkzeuge auf der Item-Bank: Item Remover.", zeilen);
        Assert.Equal(5, Store.Items.Alle.Count(i => i.Art == "werkzeug"));
        Assert.Contains("17. Werkzeuge", ClaudeCoach.BuildSessionPrompt(Store.Plan, AppLanguage.De, null));
    }
}
