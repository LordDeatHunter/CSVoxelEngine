using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>The bandage's heal (<see cref="ItemUseAction.Heal"/> / <see cref="HealItem"/>).</summary>
public sealed class HealItemTests
{
    public HealItemTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AHurtPlayerIsHealedAndOneBandageIsSpent()
    {
        var world = new StubItemUseWorld { Health = 40 };
        var bandage = ContentRegistry.RequireItem("bandage");
        var result = bandage.OnUse(new ItemUseContext(world, 4f, 0), null);

        Assert.True(result.Applied);
        Assert.Equal(40 + PlayerConfig.BandageHealAmount, world.Health);
        Assert.Equal(1, world.Consumed);
    }

    [Fact]
    public void AFullPoolRefusesTheUseAndSpendsNothing()
    {
        var world = new StubItemUseWorld();
        var bandage = ContentRegistry.RequireItem("bandage");
        var result = bandage.OnUse(new ItemUseContext(world, 4f, 0), null);

        Assert.False(result.Applied);
        Assert.Equal(PlayerHealth.MaxHealth, world.Health);
        Assert.Equal(0, world.Consumed);
    }
}
