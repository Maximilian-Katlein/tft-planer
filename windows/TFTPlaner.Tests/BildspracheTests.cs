using Xunit;

namespace TFTPlaner.Tests;

public class BildspracheTests
{
    private static DataStore Store() => new(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), $"tft-{Guid.NewGuid():N}"));

    private static LiveRat Rat(DataStore s, string aktion, string schritt, string ablauf) =>
        LiveRat.Parse($$"""{"aktion":"{{aktion}}","schritt":"{{schritt}}","kaufen":["Jax"],"ablauf":{{ablauf}},"empfehlung":"Text.","level":6,"gold":40}""", s.Plan.Comps, null, s)!;

    [Theory]
    [InlineData("ROLLEN 20", "Rollen bis 20")]
    [InlineData("LEVEL 7 @4-1", "Level 7 auf 4-1")]
    [InlineData("SUCHEN Jax 3", "Jax ★★★ suchen")]
    [InlineData("SCOUTEN", "Gegner ansehen")]
    public void ReadsSteps(string roh, string text) => Assert.Equal(text, AblaufSchritt.Parse(roh, Store())!.Text(AppLanguage.De));

    [Theory]
    [InlineData("")]
    [InlineData("ROLLEN")]
    [InlineData("ROLLEN 400")]
    [InlineData("LEVEL 12")]
    [InlineData("3 20")]
    [InlineData("SUCHEN Niemand")]
    [InlineData("SUCHEN Jax 9")]
    [InlineData("LEVEL 7 @9-9")]
    public void DropsWhatItCannotDraw(string roh) => Assert.Null(AblaufSchritt.Parse(roh, Store()));

    [Fact]
    public void ShowsOnlyWhatIsStillOpen()
    {
        var s = Store();
        var r = Rat(s, "ROLLEN", "Rolle bis 20 Gold", """["KAUFEN Jax","ROLLEN 20","LEVEL 6","SPAREN 50","Unfug"]""");
        Assert.Equal([AblaufArt.Sparen], Bildsprache.Offen(r, null, s).Select(a => a.Art));
        Assert.Contains("Sparen bis 50. Text.", Bildsprache.Notiz(r, s));
        Assert.Empty(Bildsprache.Offen(Rat(s, "HALTEN", "Halte", "null"), null, s));
    }

    [Fact]
    public void StepsArriveBeforeTheText()
    {
        var r = LiveRat.ParsePartial("""{"aktion":"ROLLEN","schritt":"Rolle bis 20 Gold","kaufen":[],"ablauf":["SPAREN 50"],"empf""", null)!;
        Assert.Equal(["SPAREN 50"], r.Ablauf);
    }

    [Fact]
    public void ItemsBecomePicturesOnlyWhenNothingIsLost()
    {
        var s = Store();
        var z = Bildsprache.Items("Spear of Shojin auf Jax; Tear of the Goddess aufheben", s)!;
        Assert.Equal(2, z.Count);
        Assert.Equal(("da_spearofshojin", "Jax", 2, false), (z[0].Item, z[0].Unit!.Name, z[0].Teile.Count, z[0].Halten));
        Assert.True(z[1].Halten);
        Assert.Single(Bildsprache.Items("B.F. Sword + Tear of the Goddess: Spear of Shojin auf Jax.", s)!);
        var zwei = Assert.Single(Bildsprache.Items("2x Needlessly Large Rod für Rabadon's Deathcap auf Ahri aufheben", s)!);
        Assert.True(zwei.Halten && zwei.Teile.Count == 2);
        Assert.Empty(Assert.Single(Bildsprache.Items("Spear of Shojin für Yuumi aufheben", s)!).Teile);
        Assert.Null(Bildsprache.Items("Spear of Shojin nicht auf Jax", s));
        Assert.Null(Bildsprache.Items("Spear of Shojin auf Jax, wenn Vayne fehlt", s));
        Assert.Null(Bildsprache.Items("Item Remover auf Jax", s));
        Assert.Null(Bildsprache.Items("Alles gut.", s));
        Assert.Null(Bildsprache.Items(null, s));
    }
}
