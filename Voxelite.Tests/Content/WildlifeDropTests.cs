using Xunit;

namespace Voxelite.Tests.Content;

/// <summary>What hunting the wild animals pays.</summary>
public sealed class WildlifeDropTests
{
    public WildlifeDropTests() => TestContent.EnsureLoaded();
    [Fact]
    public void AStackSavedUnderAnItemsFormerNameStillResolves()
    {
        // The crow's feather became the shared feather: a save that names the old item gets today's
        Assert.True(Voxelite.Saves.SaveNames.TryResolve("item/feather", out var feather));
        Assert.True(Voxelite.Saves.SaveNames.TryResolve("item/crow_feather", out var former));
        Assert.Equal(feather, former);
        Assert.False(Voxelite.Saves.SaveNames.TryResolve("item/no_such_item_ever", out _));
    }
}
