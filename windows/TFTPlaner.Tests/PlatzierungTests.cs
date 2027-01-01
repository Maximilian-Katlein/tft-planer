using System.IO;
using Xunit;

namespace TFTPlaner.Tests;

public sealed class PlatzierungTests
{
    private static readonly DataStore Store = new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid().ToString("N")));
    private static readonly Zuglehre Lehre = Store.Zuglehre;
    private static readonly HashSet<(int, int)> Frei = [];
    private static readonly Dictionary<string, (int Row, int Col)> OhnePlan = [];

    private static PlatzUnit U(string name, string rolle, bool carry = false, bool gargoyle = false, (int, int)? von = null) => new(name, rolle, carry, gargoyle, null, von);

    private static readonly Dictionary<string, (int Row, int Col)> Plan = new() { ["a"] = (0, 2), ["b"] = (0, 3), ["c"] = (3, 0), ["d"] = (3, 1) };
    private static PlatzUnit[] Vier((int, int)? a = null, (int, int)? b = null, (int, int)? c = null, (int, int)? d = null) => [U("a", "tank", von: a), U("b", "tank", von: b), U("c", "schuss", true, von: c), U("d", "schuss", von: d)];

    [Fact]
    public void ABoardFromThePlanIsSetUpLikeThePlan() => Assert.Contains(Platzierung.Ordne(Vier(), Frei, Plan, 2, Lehre), new List<IReadOnlyList<(int Row, int Col)>> { new[] { (0, 2), (0, 3), (3, 0), (3, 1) }, new[] { (0, 4), (0, 3), (3, 6), (3, 5) } }, new Gleich());

    private sealed class Gleich : IEqualityComparer<IReadOnlyList<(int Row, int Col)>>
    {
        public bool Equals(IReadOnlyList<(int Row, int Col)>? a, IReadOnlyList<(int Row, int Col)>? b) => a!.SequenceEqual(b!);
        public int GetHashCode(IReadOnlyList<(int Row, int Col)> a) => a.Count;
    }

    [Fact]
    public void TheMirroredPlanIsJustAsGood()
    {
        var steht = Vier((0, 4), (0, 3), (3, 6), (3, 5));
        Assert.Equal([(0, 4), (0, 3), (3, 6), (3, 5)], Platzierung.Ordne(steht, Frei, Plan, 2, Lehre));
        Assert.Equal((3, 6), Platzierung.Ordne(Vier((0, 4), (0, 3), null, (3, 5)), Frei, Plan, 2, Lehre)[2]);
    }

    [Fact]
    public void OnlyTheMostUsefulMovesAreMade()
    {
        var steht = new (int, int)[] { (3, 2), (3, 3), (0, 0), (0, 1) };
        var neu = Platzierung.Ordne(Vier(steht[0], steht[1], steht[2], steht[3]), Frei, Plan, 2, Lehre);
        Assert.Equal(2, neu.Zip(steht).Count(p => p.First != p.Second));
        Assert.Equal(steht, Platzierung.Ordne(Vier(steht[0], steht[1], steht[2], steht[3]), Frei, Plan, 0, Lehre));
    }

    [Fact]
    public void TanksCoverTheCarryAndNobodySharesAHex()
    {
        PlatzUnit[] units = [U("x", "schuss", true), U("t", "tank"), U("s", "tank"), U("y", "magie"), U("z", "nahad")];
        var orte = Platzierung.Ordne(units, new HashSet<(int, int)> { (0, 3) }, OhnePlan, 2, Lehre);
        Assert.Equal(5, orte.Distinct().Count());
        Assert.DoesNotContain((0, 3), orte);
        Assert.True(orte[0].Row >= 2 && orte[1].Row == 0 && orte[2].Row == 0);
        Assert.True(Math.Abs(Platzierung.Mitte(orte[1]) - Platzierung.Mitte(orte[2])) <= 2);
    }

    [Fact]
    public void TheGargoyleHolderStandsAloneInFront()
    {
        var orte = Platzierung.Ordne([U("a", "tank", gargoyle: true), U("b", "tank"), U("c", "schuss", true), U("d", "schuss")], Frei, Plan, 3, Lehre);
        Assert.Equal(0, orte[0].Row);
        Assert.All(orte.Skip(1), o => Assert.True(o.Row > 0));
    }

    [Fact]
    public void GuideBoardsKeepFrontAndBack()
    {
        int richtig = 0, alle = 0;
        foreach (var comp in Store.AlleComps!.Comps.Where(c => c.Aufstellung is { Count: >= 7 }))
        {
            var layout = comp.Aufstellung!.GroupBy(h => h.Bild).ToDictionary(g => g.Key, g => (g.First().Row, g.First().Col));
            var units = layout.Keys.Select(b => new PlatzUnit(b, BrettPlaner.Rolle(b, Store), comp.Aufstellung!.First(h => h.Bild == b).Rolle == "carry", false, Lehre.Feld(b, "ohne"), null)).ToList();
            var orte = Platzierung.Ordne(units, Frei, layout, 0, Lehre);
            richtig += units.Where((u, i) => orte[i].Row >= 2 == layout[u.Unit].Item1 >= 2).Count();
            alle += units.Count;
        }
        Assert.True(richtig >= .97 * alle, $"{richtig} von {alle}");
    }
}
