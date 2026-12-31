using Xunit;

namespace TFTPlaner.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class Rechenzeit
{
    public const string Name = "Rechenzeit";
}
