using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Saves;

public sealed class WorldSeedParserTests
{
    [Fact]
    public void TextSeedIsStableAndCaseSensitive()
    {
        var calls = 0;
        int Random()
        {
            calls++;
            return 0;
        }

        var first = WorldSeedParser.Parse("pumpkin", Random);
        var second = WorldSeedParser.Parse("pumpkin", Random);
        var upper = WorldSeedParser.Parse("Pumpkin", Random);

        Assert.Equal(first, second);
        Assert.NotEqual(first, upper);
        Assert.Equal(0, calls);
    }
}
