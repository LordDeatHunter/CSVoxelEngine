using VoxelEngine.Interaction;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

public sealed class MiningTests
{
    public MiningTests() => TestContent.EnsureLoaded();

    private static Item ItemOf(string name) => ContentRegistry.RequireItem(name);

    private static ushort BlockOf(string name) => ContentRegistry.RequireBlock(name).Id;

    [Fact]
    public void TheRightToolMinesAndTheWrongToolIsRefused()
    {
        var stone = BlockOf("stone");
        var log = BlockOf("oak_log");
        var pickaxe = ItemOf("primitive_pickaxe");
        var axe = ItemOf("primitive_axe");
        var flint = ItemOf("flint");

        Assert.True(Mining.CanMine(stone, pickaxe));
        Assert.Equal(Mining.BlockDamage(pickaxe), Mining.HitDamage(stone, pickaxe), precision: 5);

        Assert.False(Mining.CanMine(stone, axe));
        Assert.Equal(0f, Mining.HitDamage(stone, axe));
        Assert.False(Mining.CanMine(stone, flint));
        Assert.False(Mining.CanMine(stone, null));

        Assert.True(Mining.CanMine(log, axe));
        Assert.False(Mining.CanMine(log, pickaxe));
    }
}
