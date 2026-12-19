using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The firestarter's kiln branch: a fueled kiln is a target like a firepit pile, an unfueled one
/// is not a target at all, so striking it spends neither durability nor the use delay.
/// </summary>
public sealed class FirestarterKilnTests
{
    public FirestarterKilnTests() => TestContent.EnsureLoaded();

    private static Item Firestarter()
    {
        var spec = new ItemFactory.ItemSpec(
            ContentRegistry.RequireItem("firestarter").Id, "Firestarter", "t",
            ItemUseAction.IgniteCampfire,
            0, 0, ContentRegistry.RequireBlock("branch_pile").Id,
            1f, 10, 0.5f, 1, 1, 1, ItemAnimationMode.None, 8f,
            Vector3.Zero, Vector3.Zero, 1f, false, 0.5f, 300f, AttackPattern.Punch, 0.5f, 1f, null,
            "firestarter");
        return ItemFactory.Create("firestarter", spec);
    }

    private static StubItemUseWorld WorldAiming(Vector3 cell, ushort id)
    {
        var world = new StubItemUseWorld { RaycastHits = true, RaycastHit = cell, RaycastNormal = Vector3.UnitY };
        world.Cells[((int)cell.X, (int)cell.Y, (int)cell.Z)] = (id, 0);
        return world;
    }

    [Fact]
    public void FirestarterLightsAKilnThroughItsWorldHooks()
    {
        var item = Firestarter();
        var cell = new Vector3(4, 5, 6);

        var world = WorldAiming(cell, ContentRegistry.RequireBlock("mud_brick_kiln").Id);
        world.CanIgniteKilnResult = true;

        var result = item.OnUse(new ItemUseContext(world, 5f, 1), null);
        Assert.True(result.Applied);
        Assert.True(result.Punch);
        Assert.Single(world.ToolUsedDelays);
        Assert.Equal(1, world.DamageCalls);
        Assert.Equal(((int)cell.X, (int)cell.Y, (int)cell.Z), Assert.Single(world.IgnitedKilns));
    }

    [Fact]
    public void AStrikeThatDoesNotCatchStillSwingsAndSoundsAndFizzlesAtItsTarget()
    {
        var item = Firestarter();
        var cell = new Vector3(4, 5, 6);
        var world = WorldAiming(cell, ContentRegistry.RequireBlock("mud_brick_kiln").Id);
        world.CanIgniteKilnResult = true;

        // The roll misses: nothing lights, but the attempt was made, so it wears the tool, swings and is heard
        world.FixedRoll = 1f;
        var missed = item.OnUse(new ItemUseContext(world, 5f, 1), null);
        Assert.False(missed.Applied);
        Assert.True(missed.Sounds);
        Assert.True(missed.Punch);
        Assert.Empty(world.IgnitedKilns);
        Assert.Equal(((int)cell.X, (int)cell.Y, (int)cell.Z), Assert.Single(world.Fizzles));

        // The roll hits: the fire's own sound takes over, and nothing fizzles
        world.FixedRoll = 0f;
        var lit = item.OnUse(new ItemUseContext(world, 5f, 1), null);
        Assert.True(lit.Applied);
        Assert.True(lit.Sounds);
        Assert.Single(world.Fizzles);
    }

    [Fact]
    public void AConnectedClientsStrikeClaimsTheAttemptButLeavesTheSparkToTheServer()
    {
        var item = Firestarter();
        var cell = new Vector3(4, 5, 6);
        var world = WorldAiming(cell, ContentRegistry.RequireBlock("mud_brick_kiln").Id);
        world.CanIgniteKilnResult = true;
        world.DefersChance = true;
        // Even a roll that would light it locally lights nothing: only the server's roll decides
        world.FixedRoll = 0f;

        var result = item.OnUse(new ItemUseContext(world, 5f, 1), null);
        Assert.True(result.Applied);
        Assert.Single(world.ToolUsedDelays);
        Assert.Equal(1, world.DamageCalls);
        Assert.Empty(world.IgnitedKilns);

        // A miss is still the attempt the server replays
        world.FixedRoll = 1f;
        Assert.True(item.OnUse(new ItemUseContext(world, 5f, 1), null).Applied);
        Assert.Empty(world.IgnitedKilns);
    }

    [Fact]
    public void AStrikeThatFindsNoKilnCostsNothing()
    {
        var item = Firestarter();
        var cell = new Vector3(4, 5, 6);

        var world = WorldAiming(cell, ContentRegistry.RequireBlock("stone").Id);
        world.CanIgniteKilnResult = false;

        var result = item.OnUse(new ItemUseContext(world, 5f, 1), null);
        Assert.False(result.Applied);
        Assert.Empty(world.ToolUsedDelays);
        Assert.Equal(0, world.DamageCalls);
        Assert.Empty(world.IgnitedKilns);
    }

    [Fact]
    public void TheWindUpOnlyStartsOnSomethingTheStrikeCouldLight()
    {
        var item = Firestarter();
        var pile = BlockType.ById[ContentRegistry.RequireBlock("branch_pile").Id]!;
        var world = WorldAiming(new Vector3(4, 5, 6), pile.Id);
        var context = new ItemUseContext(world, 5f, 1);

        // An unfinished pile is no target: no wind-up, and a strike would cost nothing
        world.PileCount = pile.StackMax - 1;
        Assert.False(item.HasUseTarget(context));
        Assert.False(item.OnUse(context, null).Applied);
        Assert.Empty(world.ToolUsedDelays);

        // A finished one is, until the tool is still cooling down from the last strike
        world.PileCount = pile.StackMax;
        Assert.True(item.HasUseTarget(context));
        world.ToolReadyResult = false;
        Assert.False(item.HasUseTarget(context));
        Assert.Empty(world.ToolUsedDelays);

        // Plain stone never is
        world.ToolReadyResult = true;
        Assert.False(item.HasUseTarget(new ItemUseContext(WorldAiming(new Vector3(1, 1, 1),
            ContentRegistry.RequireBlock("stone").Id), 5f, 1)));
    }
}
