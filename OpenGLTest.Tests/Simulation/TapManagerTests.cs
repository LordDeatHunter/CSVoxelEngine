using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tapping;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Rules of tapping a rubber tree (<see cref="TapHoles"/>, <see cref="TapManager"/>, <see cref="LiquidVessels"/>): holes
/// sit only on mature trunk wood, the same on every read and never where a branch leaves; a held tap moves latex from
/// the hole into the offhand container without losing or making a drop; a full or foreign container takes nothing; a
/// hole fills back up to full and never past it; a hole whose wood is gone is forgotten; the saves and the snapshot keep
/// what each hole has left; an empty bucket turns into its latex form and back; and latex cast in its mold gives the
/// mold's result for the latex it took.
/// </summary>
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
    public void HolesSitOnlyOnMatureTrunkWoodAndReadTheSameEveryTime()
    {
        var young = Trunk(Hole.MinThickness - 1);
        for (var y = Bottom + 1; y <= Top; y++)
        {
            Assert.Equal(-1, TapHoles.FaceAt(young, X, y, Z));
            Assert.Equal(TapSpot.TooYoung, TapHoles.Classify(young, X, y, Z, 0));
        }

        var mature = Trunk(Mature);
        var again = Trunk(Mature);
        var holes = 0;
        for (var y = Bottom + 1; y <= Top; y++)
        {
            var face = TapHoles.FaceAt(mature, X, y, Z);
            Assert.Equal(face, TapHoles.FaceAt(again, X, y, Z));
            if (face < 0) continue;
            holes++;
            Assert.Equal(TapSpot.Hole, TapHoles.Classify(mature, X, y, Z, face));
            Assert.Equal(TapSpot.NotAHole, TapHoles.Classify(mature, X, y, Z, face ^ 1));
        }
        Assert.InRange(holes, 1, Top - Bottom - 1);

        // A root cell is never a trunk cell, and a non-rubber log never has holes
        Assert.Equal(-1, TapHoles.FaceAt(mature, X, Bottom, Z));
        Assert.Equal(TapSpot.NotAHole, TapHoles.Classify(mature, X + 1, Bottom, Z + 1, 0));
    }

    [Fact]
    public void ABranchLeavingFromTheHolesSideTakesTheHoleOff()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var n = Chunk.CubeFaces[face].normal;
        // A branch cell beside the hole, grown out of the trunk (its parent points back into the trunk cell)
        StampedTree.WriteCell(chunks, (X + (int)n.X, y, Z + (int)n.Z), Rubber.Id, WoodState.Encode(3, face ^ 1, false));
        Assert.Equal(-1, TapHoles.FaceAt(chunks, X, y, Z));
    }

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
    public void ATapRunsDryAndLooksAwayWithoutLosingWhatFlowed()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, stack) = Container("crucible");
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);

        // Looking away pauses: no latex moves while the aim is off the hole
        var aim = player.Forward;
        player.Forward = Vector3.UnitY;
        taps.Update(2f, chunks, player, Reach);
        Assert.Equal(0, Held(stack));
        player.Forward = aim;

        // Long enough to drain the whole hole: it runs dry, and the vessel holds no more than the hole had
        for (var i = 0; i < 400 && (i == 0 || taps.FlowingHoleOf(null) != null); i++)
            taps.Update(0.1f, chunks, player, Reach);
        Assert.True(taps.IsDry(X, y, Z, Hole));
        // The vessel holds what the hole had plus what refilled meanwhile, never more
        Assert.True(Held(stack) >= Hole.CapacityMl - 1, "the hole emptied into nowhere");
        Assert.True(Held(stack) <= Hole.CapacityMl + Hole.RefillMlPerSecond * 20f + 1, "latex appeared from nowhere");
        Assert.Null(taps.FlowingHoleOf(null));

        // A drained hole stays dry while the first trickle comes back: a tap starts again only once it holds some latex
        taps.Update(TappingConfig.DryBelowMl / 2f / Hole.RefillMlPerSecond, chunks, player, Reach);
        Assert.True(taps.LeftMl(X, y, Z, Hole) >= 1f);
        Assert.True(taps.IsDry(X, y, Z, Hole));
    }

    [Fact]
    public void AFullOrForeignContainerTakesNoLatex()
    {
        var crucible = ContentRegistry.RequireItem("crucible");
        var copper = ContentRegistry.MoltenMaterialByName("copper")!.Id;
        Assert.Equal(VesselVerdict.NoContainer, LiquidVessels.Judge(null, null, Latex, out _, out _));
        Assert.Equal(VesselVerdict.HoldsOther, LiquidVessels.Judge(crucible,
            Container("crucible", new CrucibleComponent(copper, 100, 0)).Stack, Latex, out _, out var held));
        Assert.Contains(ContentRegistry.MoltenMaterialById(copper)!.MetalName, held);
        Assert.Equal(VesselVerdict.Full, LiquidVessels.Judge(crucible,
            Container("crucible", new CrucibleComponent(Latex, crucible.CrucibleCapacityMl, 0)).Stack, Latex, out _, out _));
        var water = ContentRegistry.RequireItem("water_bucket");
        Assert.Equal(VesselVerdict.HoldsOther, LiquidVessels.Judge(water, null, Latex, out _, out _));
        // A vessel that is not heatproof never takes molten metal
        var latexBucket = ContentRegistry.RequireItem("latex_bucket");
        Assert.Equal(VesselVerdict.NotHeatproof, LiquidVessels.Judge(latexBucket, null, copper, out _, out _));

        // A tap into a full vessel moves nothing and leaves the hole full
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, full) = Container("crucible", new CrucibleComponent(Latex, crucible.CrucibleCapacityMl, 0));
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);
        taps.Update(2f, chunks, player, Reach);
        Assert.Equal(Hole.CapacityMl, taps.LeftMl(X, y, Z, Hole));
        Assert.Equal(crucible.CrucibleCapacityMl, Held(full));
    }

    [Fact]
    public void AnEmptyBucketBecomesItsLatexFormAndTurnsBackOncePouredOut()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, bucket) = Container("iron_bucket");
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);
        taps.Update(2f, chunks, player, Reach);

        var filled = inventory.GetToolStack(bucket.InstanceId)!;
        Assert.Equal(VesselVerdict.Takes, LiquidVessels.Judge(filled.Item, filled, Latex, out _, out _));
        Assert.True(filled.Item.CrucibleCapacityMl > 0, "the bucket never turned into a vessel of latex");
        Assert.True(filled.Get<CrucibleComponent>().MoltenOf(Latex) > 0);
        // A bucket of latex never stands in a fire as a crucible
        Assert.False(LiquidVessels.MayStandAsCrucible(filled.Item.Id, filled.Get<CrucibleComponent>()));

        filled.Set(default(CrucibleComponent));
        LiquidVessels.SettleEmpty(inventory, filled);
        Assert.Equal(ContentRegistry.RequireItem("iron_bucket").Id, inventory.GetToolStack(bucket.InstanceId)!.Item.Id);
    }

    [Fact]
    public void ADrainedHoleFillsBackToFullAndNeverPast()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, stack) = Container("crucible");
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);
        for (var i = 0; i < 30; i++) taps.Update(0.1f, chunks, player, Reach);
        player.UseHeld = false;

        var previous = taps.LeftMl(X, y, Z, Hole);
        Assert.True(previous < Hole.CapacityMl);
        var step = Hole.RefillSeconds / 10f;
        for (var i = 0; i < 30; i++)
        {
            taps.Update(step, chunks, player, Reach);
            var left = taps.LeftMl(X, y, Z, Hole);
            Assert.InRange(left, previous, Hole.CapacityMl);
            previous = left;
        }
        Assert.Equal(Hole.CapacityMl, previous);
        Assert.False(taps.HasAny);
    }

    [Fact]
    public void AHoleWhoseWoodIsGoneIsForgotten()
    {
        var chunks = Trunk(Mature);
        var (y, face) = FirstHole(chunks);
        var (inventory, stack) = Container("crucible");
        var player = Tapper(chunks, y, face, inventory);
        var taps = new TapManager();
        taps.Start(player, (X, y, Z), face, null);
        for (var i = 0; i < 10; i++) taps.Update(0.1f, chunks, player, Reach);
        Assert.True(taps.HasAny);

        // Felled: the cell is air, the tap ends and the hole's state goes with it
        StampedTree.WriteCell(chunks, (X, y, Z), 0, 0);
        taps.Update(0.1f, chunks, player, Reach);
        Assert.False(taps.HasAny);
        Assert.Null(taps.FlowingHoleOf(null));
        // A new tree growing into the cell starts with a full hole
        StampedTree.WriteCell(chunks, (X, y, Z), Rubber.Id, WoodState.Encode(Mature, 5, false));
        Assert.Equal(Hole.CapacityMl, taps.LeftMl(X, y, Z, Hole));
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

    [Fact]
    public void LatexCastInItsMoldGivesTheResultForTheLatexItTook()
    {
        var mold = ContentRegistry.RequireBlock("fired_mold_ingot").Id;
        var recipe = ContentRegistry.CastRecipeFor(mold, Latex);
        Assert.NotNull(recipe);
        var chunks = new ChunkManager(null!);
        StampedTree.WriteCell(chunks, (0, 0, 0), mold, 0);
        var (inventory, stack) = Container("crucible", new CrucibleComponent(Latex, recipe!.AmountMl * 2, 0));
        Assert.True(inventory.EquipTool(inventory.SelectedIndex, stack.InstanceId));
        var casting = new CastingManager();
        var drops = new DropManager();
        var pourer = new PlayerContext(inventory) { Eye = new Vector3(0.5f, 1f, 0.5f), Forward = -Vector3.UnitY, UseHeld = true };

        Assert.True(casting.TryStartPour(Vector3.Zero, mold, stack));
        casting.Update(recipe.AmountMl / CastingManager.PourMlPerSecond + 1f, chunks, drops, pourer, 10f);
        Assert.Equal(recipe.AmountMl, stack.Get<CrucibleComponent>().MoltenOf(Latex));
        casting.Update(recipe.CoolSeconds + 0.01f, chunks, drops, pourer, 10f);
        Assert.Equal(Enumerable.Repeat(recipe.ResultId, recipe.ResultCount), casting.Collect(Vector3.Zero));

        // Latex is no metal: no melt recipe makes it, so no furnace ever melts anything into it
        Assert.DoesNotContain(ContentRegistry.MeltRecipes, r => r.MaterialId == Latex);
    }
}
