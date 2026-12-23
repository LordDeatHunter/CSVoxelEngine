using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The furnaces built around a found part, through the real right-click: a finished cube of a structure's source block
/// stays bricks to a bare hand (which hears where the part is found) and to any other item, and becomes the structure
/// when its part is right-clicked into it, the part spent; breaking the structure hands the part back. A smeltery's
/// carburizer takes its own part the same way, once.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StationFittingWorldTests : IDisposable
{
    private SupportTestWorld? _world;

    public StationFittingWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.Dispose();

    // A finished cube of the structure's source block, aimed at from in front of its +Z face
    private Vector3 BuildShell(BlockType structure)
    {
        _world = new SupportTestWorld();
        var anchor = new Vector3(2, _world.Top + 1, 2);
        _world.Load(6, _world.Top + 3, 6);
        var size = structure.MultiblockSize;
        foreach (var (dx, dy, dz) in Multiblock.Offsets(size))
            _world.Set((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz, structure.MultiblockSourceId);
        var front = anchor + new Vector3(size * 0.5f, size * 0.5f, size);
        var eye = front + new Vector3(0f, 0f, 2.5f);
        _world.Player.Aim(eye, Vector3.Normalize(front - eye));
        return anchor;
    }

    private bool Use() => _world!.World.TryUseSelected(World.InteractionReach, _world.Player.Context, out _);

    private static void EmptyHand(Inventory inventory)
    {
        for (var i = 0; i < Inventory.SlotCount && inventory.HeldItem != null; i++)
            inventory.Select(i);
        Assert.Null(inventory.HeldItem);
    }

    public static TheoryData<string> Fitted => new(BlockType.Types.Values.Where(t => t.MultiblockFitting != null)
        .Select(t => t.Name));

    [Theory]
    [MemberData(nameof(Fitted))]
    public void AShellBecomesItsStructureOnlyAroundItsPartAndBreakingItGivesThePartBack(string name)
    {
        var structure = ContentRegistry.RequireBlock(name);
        var part = structure.MultiblockFitting!.ItemId;
        var anchor = BuildShell(structure);
        var inventory = _world!.Player.Inventory;
        var (x, y, z) = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);

        // A bare hand claims the click (for the part's hint) and builds nothing
        EmptyHand(inventory);
        Use();
        Assert.Equal(structure.MultiblockSourceId, _world.IdAt(x, y, z));

        // Another item builds nothing either
        var coal = ContentRegistry.RequireItem("coal").Id;
        Assert.True(inventory.Add(coal));
        Assert.True(inventory.PickBlock(coal));
        Use();
        Assert.Equal(structure.MultiblockSourceId, _world.IdAt(x, y, z));

        // The part builds it and is spent into it
        Assert.True(inventory.Add(part));
        Assert.True(inventory.PickBlock(part));
        Assert.True(Use());
        Assert.Equal(structure.Id, _world.IdAt(x, y, z));
        Assert.Equal(0, inventory.CountFor(part));

        // Breaking any cell takes it down and hands the part back
        var size = structure.MultiblockSize;
        Assert.True(_world.Break(x + size - 1, y, z + size - 1));
        Assert.Equal(structure.MultiblockSourceId, _world.IdAt(x, y, z));
        Assert.Equal(1, _world.World.Drops.Count(d => d.BlockId == part));
    }

    [Fact]
    public void ASmelteryTakesItsRetortOnceAndBreakingItGivesBothPartsBack()
    {
        var smeltery = BlockType.Types.Values.First(t => t.Kiln?.Carburize?.Fitting != null);
        var retort = smeltery.Kiln!.Carburize!.Fitting!.ItemId;
        var anchor = BuildShell(smeltery);
        var inventory = _world!.Player.Inventory;
        var crucible = smeltery.MultiblockFitting?.ItemId ?? 0;
        if (crucible != 0)
        {
            Assert.True(inventory.Add(crucible));
            Assert.True(inventory.PickBlock(crucible));
            Assert.True(Use());
        }
        var state = _world.World.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        Assert.NotNull(state);
        Assert.False(state!.Carburizer.Fitted);

        Assert.True(inventory.Add(retort, 2));
        Assert.True(inventory.PickBlock(retort));
        Assert.True(Use());
        Assert.True(state.Carburizer.Fitted);
        Assert.Equal(1, inventory.CountFor(retort));
        // A second is refused and stays in the pack
        Use();
        Assert.Equal(1, inventory.CountFor(retort));

        var size = smeltery.MultiblockSize;
        Assert.True(_world.Break((int)anchor.X + size - 1, (int)anchor.Y, (int)anchor.Z + size - 1));
        Assert.Equal(1, _world.World.Drops.Count(d => d.BlockId == retort));
        if (crucible != 0)
            Assert.Equal(1, _world.World.Drops.Count(d => d.BlockId == crucible));
    }
}
