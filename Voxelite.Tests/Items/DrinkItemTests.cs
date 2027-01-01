using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>The drinks (<see cref="ItemUseAction.Drink"/> / <see cref="DrinkItem"/>): one is spent when it does something,
/// none when it is refused, and the <c>drink</c> object belongs to the action.</summary>
public sealed class DrinkItemTests
{
    public DrinkItemTests() => TestContent.EnsureLoaded();

    private static DrinkItem AnyDrink => ItemRegistry.All.OfType<DrinkItem>().First();

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 0)]
    [InlineData(false, false, 0)]
    public void ACupIsSpentOnlyWhenItIsDrunkAndNeverInCreative(bool drinks, bool creative, int spent)
    {
        var world = new StubItemUseWorld { Drinks = drinks, IsCreative = creative };
        Assert.Equal(drinks, AnyDrink.OnUse(new ItemUseContext(world, 4f, 0), null).Applied);
        Assert.Equal(spent, world.Consumed);
    }
}
