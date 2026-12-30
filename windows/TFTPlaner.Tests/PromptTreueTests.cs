using Xunit;

namespace TFTPlaner.Tests;

public class PromptTreueTests
{
    [Theory]
    [InlineData(CoachStil.Normal, "21BBADF856F5AFDD45F6A3C6082114D5D22589DE1F1B5BCA84C99F83B503A9C3")]
    [InlineData(CoachStil.Sologesang, "DC446423CA749E0A10EA27F172B5C0EF6393CEE03F398578B097E4A98C8F0DBC")]
    public void OldCoachPromptsMatchTheMainBranchByteForByte(CoachStil stil, string summe)
    {
        var store = new DataStore(Path.Combine(AppContext.BaseDirectory, "Resources"), Path.Combine(Path.GetTempPath(), "tft-planer-test-" + Guid.NewGuid()));
        store.Waehle(CoachStil.Engine);
        store.Waehle(stil);

        Assert.Equal(summe, PromptSumme.Von(store, stil));
    }
}
