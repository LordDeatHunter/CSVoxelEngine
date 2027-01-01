using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The crouched click that takes a station's inputs back out (<see cref="VoxelEngine.Interaction.Stations.StationTakeOut"/>)
/// gives back exactly what went in: nothing lost to a full inventory, nothing doubled by work half done.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StationTakeOutTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly int _y;

    public StationTakeOutTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _y = _world.Top + 1;
        _world.Load(8, _y + 2, 6);
    }

    public void Dispose() => _world.Dispose();

    private World World => _world.World;
    private Inventory Inventory => _world.Player.Inventory;

    private bool Click(Vector3 at, bool crouched)
    {
        var player = _world.Player;
        player.Aim(player.Context.Eye, Vector3.Normalize(at - player.Context.Eye));
        player.Context.RemoteSneaking = crouched;
        return World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AHalfWovenLoomGivesItsYarnBackOnceAndWhatDoesNotFitDrops(bool full)
    {
        var recipe = ContentRegistry.HandStationRecipes(HandStationKind.Weave).First();
        var needed = recipe.Ingredients[0].Count;
        var at = new Vector3(8.5f, _y + 0.05f, 6.5f);
        _world.Set(8, _y, 6, ContentRegistry.RequireBlock("loom").Id);
        Inventory.Add(recipe.InputId, needed);
        Assert.True(Inventory.PickBlock(recipe.InputId));
        Assert.True(Click(at, crouched: false));
        Assert.True(Click(at, crouched: false));
        World.Stations.Querns.Update(QuernManager.FullRotationSeconds, _world.Manager, World.DropSpawner, World.Stations.Power);
        Assert.Equal(1, World.Stations.Querns.StateAt(8, _y, 6)!.Turns);
        if (full) Inventory.AddUpTo(ContentRegistry.RequireItem("coal").Id, int.MaxValue);

        Assert.True(Click(at, crouched: true));
        var held = Inventory.CountFor(recipe.InputId);
        Assert.Equal(full ? 0 : needed, held);
        Assert.Equal(needed, held + World.Drops.CountOf(recipe.InputId));

        // The next crouched click finds nothing to take (yarn in hand goes back on), and the loom starts over
        Click(at, crouched: true);
        var loom = World.Stations.Querns.StateAt(8, _y, 6)!;
        Assert.Equal(needed, Inventory.CountFor(recipe.InputId) + World.Drops.CountOf(recipe.InputId) + loom.Count);
        Assert.Equal(0, loom.Turns);
        Assert.Equal(0, World.Drops.CountOf(recipe.ResultId));
    }

    [Fact]
    public void AFurnaceGivesBackItsFuelAndUnmeltedMetalAndKeepsWhatHasMelted()
    {
        var type = BlockType.Types.Values.First(t => t.Kiln is { IsVessel: true });
        var anchor = new Vector3(2, _y, 2);
        var size = type.CubeSize();
        foreach (var (dx, dy, dz) in CubeCells.Offsets(size))
            _world.Set(2 + dx, _y + dy, 2 + dz, type.CubeSource());
        Assert.True(World.Edits.TryConvertMultiblock(anchor + new Vector3(1, 1, size - 1), Vector3.UnitZ, type, -Vector3.UnitZ));
        var copper = ContentRegistry.RequireItem("copper_ingot").Id;
        var fuel = ContentRegistry.RequireItem("coal");
        var melt = ContentRegistry.MeltRecipeForInput(copper)!;
        var state = World.Stations.Kilns.StateAt(2, _y, 2)!;
        for (var i = 0; i < 3; i++) Assert.True(World.Stations.Kilns.TryInsertMelt(anchor, copper));
        for (var i = 0; i < 2; i++) Assert.True(World.Stations.Kilns.TryAddFuel(anchor, fuel));
        // Part of the first ingot has melted
        const int melted = 10;
        state.Contents = state.Contents.With(melt.MaterialId, melted, -melted);

        var front = anchor + new Vector3(1.5f, 1.5f, size);
        _world.Player.Aim(front + new Vector3(0f, 0f, 2.5f), -Vector3.UnitZ);
        Assert.True(Click(front, crouched: true));

        Assert.Equal((2, 2), (Inventory.CountFor(copper), Inventory.CountFor(fuel.Id)));
        Assert.Equal(0, state.Fuel);
        Assert.Equal(melted, state.Contents.MoltenOf(melt.MaterialId));
        Assert.Equal(melt.AmountMl - melted, state.Contents.PendingOf(melt.MaterialId));
        Assert.Equal(0, World.Drops.CountOf(copper) + World.Drops.CountOf(fuel.Id));
    }
}
