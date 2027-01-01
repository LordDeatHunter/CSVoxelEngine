using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Guide;

/// <summary>How things enter a player's Field Guide.</summary>
public sealed class DiscoveryTests
{
    public DiscoveryTests() => TestContent.EnsureLoaded();

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    [Fact]
    public void ASaveKeepsWhatWasDiscoveredAndDropsAKindThatIsGone()
    {
        var before = Inventory.Empty();
        before.Add(Stone);
        before.Remove(Stone, 1);
        before.Creatures.Add("deer");
        before.Creatures.Add("slime");
        var data = before.Export();
        data.Creatures!.Add("no_such_creature");

        var after = Inventory.Empty();
        after.Import(data);

        Assert.True(after.Knows(Stone));
        Assert.Equal(before.Creatures.Items, after.Creatures.Items);
    }
}
