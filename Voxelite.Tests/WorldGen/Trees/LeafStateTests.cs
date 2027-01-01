using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

public sealed class LeafStateTests
{
    [Fact]
    public void RoundTripsHydrationAndPersistence()
    {
        for (var hydration = 0; hydration <= LeafState.MaxHydration; hydration++)
        foreach (var persistent in new[] { false, true })
        {
            var s = LeafState.Encode(hydration, persistent);
            Assert.Equal(hydration, LeafState.Hydration(s));
            Assert.Equal(persistent, LeafState.IsPersistent(s));
        }
    }
}
