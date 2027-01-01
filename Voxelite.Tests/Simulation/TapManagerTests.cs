using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Tapping;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Rules of tapping a rubber tree (<see cref="TapHoles"/>, <see cref="TapManager"/>, <see
/// cref="LiquidVessels"/>).</summary>
public sealed class TapManagerTests
{
    private const int X = 4, Z = 4, Bottom = 1, Top = 30;
    private const float Reach = 6f;

    public TapManagerTests() => TestContent.EnsureLoaded();

    private static BlockType Rubber => ContentRegistry.RequireBlock("rubber_log");
    private static TapHoleProfile Hole => Rubber.TapHole!;
    private static byte Latex => Hole.MaterialId;

    // A straight trunk of the given thickness code, each cell grown up from the one under it
    private static ChunkManager Trunk(int thickness)
    {
        var chunks = new ChunkManager(null!);
        for (var y = Bottom; y <= Top; y++)
            StampedTree.WriteCell(chunks, (X, y, Z), Rubber.Id,
                WoodState.Encode(thickness, y == Bottom ? WoodState.ParentRoot : 5, false));
        // Load the cells around the trunk so a side's neighbor reads as air, not unloaded
        StampedTree.WriteCell(chunks, (X + 1, Bottom, Z + 1), 0, 0);
        return chunks;
    }

    private static int Mature => Hole.MinThickness + 2;

    // The first cell of the trunk with a hole, and its side
    private static (int Y, int Face) FirstHole(ChunkManager chunks)
    {
        for (var y = Bottom + 1; y <= Top; y++)
            if (TapHoles.FaceAt(chunks, X, y, Z) is var face and >= 0)
                return (y, face);
        throw new InvalidOperationException("the trunk carries no hole");
    }

    // A player standing out from the hole's side, aiming straight at it, the extractor in hand and the container in the
    // offhand
    private static PlayerContext Tapper(ChunkManager chunks, int y, int face, Inventory inventory)
    {
        var point = TapHoles.HolePoint(X, y, Z, face, chunks.GetStateGlobal(X, y, Z));
        var eye = point + Chunk.CubeFaces[face].normal * 1.5f;
        return new PlayerContext(inventory) { Eye = eye, Forward = Vector3.Normalize(point - eye), UseHeld = true };
    }

    // An inventory with the sap extractor in hand and a vessel of the item in the offhand
    private static (Inventory Inventory, ItemStack Stack) Container(string item, CrucibleComponent contents = default)
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(ContentRegistry.RequireItem("sap_extractor").Id));
        var id = ContentRegistry.RequireItem(item).Id;
        var stack = ItemRegistry.TryGet(id)!.CrucibleCapacityMl > 0
            ? CrucibleInventory.Add(inventory, id, contents)!
            : AddTool(inventory, id);
        Assert.True(inventory.EquipTool(Inventory.OffhandIndex, stack.InstanceId));
        Assert.Equal(ItemUseAction.TapSap, inventory.MainHandItem?.UseAction);
        return (inventory, stack);
    }

    private static ItemStack AddTool(Inventory inventory, ushort id)
    {
        Assert.True(inventory.AddLifted(new ItemStack(0, id)));
        return inventory.GetToolStack(inventory.ToolEntries().Where(r => r.ItemId == id).Max(r => r.InstanceId))!;
    }

    private static int Held(ItemStack stack) =>
        stack.Item.CrucibleCapacityMl > 0 ? stack.Get<CrucibleComponent>().MoltenOf(Latex) : 0;

    [Fact]
    public void AHeldTapMovesLatexFromTheHoleIntoTheOffhandWithoutLosingAny()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, stack) = Container("crucible");
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);

        for (var i = 0; i < 40; i++) taps.Update(0.1f, chunks, player, Reach);
        var moved = Held(stack);
        Assert.True(moved > 0, "nothing flowed");
        // What the hole lost is exactly what the vessel gained, give or take the refill over the same time
        var refill = Hole.RefillMlPerSecond * 4f;
        Assert.InRange(Hole.CapacityMl - taps.LeftMl(X, y, Z, Hole), moved - refill - 0.01f, moved + 0.01f);
        Assert.Equal((X, y, Z, face), taps.FlowingHoleOf(null));

        // Letting go stops it and keeps what flowed
        player.UseHeld = false;
        taps.Update(1f, chunks, player, Reach);
        Assert.Equal(moved, Held(stack));
        Assert.Null(taps.FlowingHoleOf(null));
    }

    [Fact]
    public void TheSavesAndTheSnapshotKeepWhatEachHoleHasLeft()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, stack) = Container("crucible");
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);
        for (var i = 0; i < 20; i++) taps.Update(0.1f, chunks, player, Reach);
        var left = taps.LeftMl(X, y, Z, Hole);

        var restored = new TapManager();
        Assert.Equal(0, restored.Restore(taps.Capture()));
        Assert.Equal(left, restored.LeftMl(X, y, Z, Hole));

        using var writer = new PacketWriter(NetMessage.StationState);
        taps.WriteNet(writer);
        var mirror = new TapManager();
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        mirror.ReadNet(reader);
        Assert.Equal(left, mirror.LeftMl(X, y, Z, Hole));
        // The mirror fills on between snapshots, never past full
        mirror.Animate(Hole.RefillSeconds * 2f, chunks);
        Assert.Equal(Hole.CapacityMl, mirror.LeftMl(X, y, Z, Hole));
    }
}
