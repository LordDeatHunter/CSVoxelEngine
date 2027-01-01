using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The crucible: a vessel whose molten contents ride on its own item instance, the kiln slot it stands in and
/// the melting that slot drives.</summary>
public sealed class CrucibleTests
{
    public CrucibleTests() => TestContent.EnsureLoaded();

    private static BlockType Kiln => ContentRegistry.RequireBlock("mud_brick_kiln");
    private static Item Crucible => ContentRegistry.RequireItem("crucible");
    private static Item Coal => ContentRegistry.RequireItem("coal");
    private static byte Copper => ContentRegistry.MoltenMaterialByName("copper")!.Id;

    private static (ChunkManager Manager, KilnManager Kilns, DropManager Drops) ConvertedKiln(
        Vector3 anchor, int facing = 0)
    {
        var (manager, _) = MeshTestWorld.WalledArea();
        Multiblock.Convert(manager, anchor, facing, Kiln, new HashSet<Vector3>());
        var kilns = new KilnManager();
        kilns.Ensure(anchor, facing, Kiln.Id);
        return (manager, kilns, new DropManager());
    }

    private static MeltRecipe MeltOf(string itemName) =>
        ContentRegistry.MeltRecipeForInput(ContentRegistry.RequireItem(itemName).Id)!;

    [Fact]
    public void PlaceAndTakeRoundTripKeepsContentsAndGatesInsertsByRoomAndMaterial()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _) = ConvertedKiln(anchor);

        var capacity = Crucible.CrucibleCapacityMl;
        var ingot = MeltOf("copper_ingot");
        var ore = MeltOf("crushed_copper");
        var branch = ContentRegistry.RequireItem("branch").Id;

        // No crucible, nothing to charge
        Assert.False(kilns.TryInsertMelt(anchor, ingot.InputId));

        // One milliliter short of room for another ingot
        var start = new CrucibleComponent(Copper, capacity - ingot.AmountMl + 1, 0);
        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, start));
        Assert.False(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));

        Assert.False(kilns.TryInsertMelt(anchor, ingot.InputId));
        // The smaller ore charge fits exactly when it is small enough to
        Assert.Equal(ore.AmountMl <= ingot.AmountMl - 1, kilns.TryInsertMelt(anchor, ore.InputId));
        Assert.False(kilns.TryInsertMelt(anchor, branch));

        var expectedPending = kilns.StateAt(2, 2, 2)!.Contents.PendingMl;
        Assert.True(kilns.TryTakeCrucible(anchor, out var takenId, out var taken));
        Assert.Equal(Crucible.Id, takenId);
        Assert.Equal([Copper], taken.Metals.Select(m => m.MaterialId));
        Assert.Equal(start.MoltenMl, taken.MoltenMl);
        Assert.Equal(expectedPending, taken.PendingMl);

        Assert.False(kilns.TryTakeCrucible(anchor, out _, out _));
        Assert.False(kilns.TryInsertMelt(anchor, branch));
    }

    [Fact]
    public void CanAcceptRefusesAForeignMaterialAndOverflow()
    {
        const int unit = 100;
        const int capacity = 4 * unit;
        var a = new MeltRecipe("a", 1, 1, unit);
        var b = new MeltRecipe("b", 2, 2, unit);

        Assert.True(KilnManager.CanAccept(default, a, capacity, canAlloy: false));
        // A vessel already holding material 1 refuses material 2
        Assert.False(KilnManager.CanAccept(new CrucibleComponent(1, unit, 0), b, capacity, canAlloy: false));
        // Pending counts toward the capacity just like molten does
        Assert.False(KilnManager.CanAccept(new CrucibleComponent(1, capacity - unit, unit), a, capacity, canAlloy: false));
        Assert.True(KilnManager.CanAccept(new CrucibleComponent(1, capacity - unit, 0), a, capacity, canAlloy: false));
        // A vessel emptied of material 1 forgets it and takes anything
        Assert.True(KilnManager.CanAccept(new CrucibleComponent(1, 0, 0), b, capacity, canAlloy: false));
    }

    /// <summary>
    /// The vessel remembers what was last charged into it, because the render pass has to draw
    /// <em>something</em> for the solid charge and the aggregate (material, molten, pending) does
    /// not say which item it came from. The rule is that the hint rides inside the component, so
    /// it survives a take and a place into another kiln exactly like the milliliters do — and
    /// that a component written without it is still the component it always was.
    /// </summary>
    /// <summary>
    /// A vessel leaving the hearth keeps only its molten metal: the unmelted charge comes back as the pieces it was
    /// charged as, never worth more metal than was pending and short of it by less than one piece.
    /// </summary>
    [Fact]
    public void TakingTheCrucibleOutHandsBackTheUnmeltedChargeAsPieces()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        var ore = MeltOf("crushed_copper");
        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        var state = kilns.StateAt(2, 2, 2)!;
        while (state.Contents.PendingMl < 3 * KilnManager.MeltChunkMl)
            Assert.True(kilns.TryInsertMelt(anchor, ore.InputId));
        Assert.True(kilns.TryAddFuel(anchor, Coal));
        Assert.True(kilns.Ignite(anchor));
        kilns.Update(Kiln.Kiln!.MeltSeconds + 0.01f, manager, drops);
        Assert.True(kilns.TryTakeCrucible(anchor, out _, out var taken));
        Assert.True(taken.MoltenMl > 0 && taken.PendingMl > 0);

        var pieces = new List<ushort>();
        var kept = CrucibleCharge.TakeUnmelted(taken, pieces);
        Assert.Equal(0, kept.PendingMl);
        Assert.Equal(taken.MoltenMl, kept.MoltenMl);
        Assert.NotEmpty(pieces);
        var returned = pieces.Sum(p => ContentRegistry.MeltRecipeForInput(p)!.AmountMl);
        Assert.All(pieces, p => Assert.Equal(Copper, ContentRegistry.MeltRecipeForInput(p)!.MaterialId));
        Assert.InRange(taken.PendingMl - returned, 0, ore.AmountMl - 1);
    }

    [Fact]
    public void AToolChargedInComesBackOutAsScrapAndNeverAsATool()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _) = ConvertedKiln(anchor);
        var tool = MeltOf("copper_pickaxe");
        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        Assert.True(kilns.TryInsertMelt(anchor, tool.InputId));
        Assert.Equal(tool.AmountMl, kilns.StateAt(2, 2, 2)!.Contents.PendingMl);

        Assert.True(kilns.TryTakeCrucible(anchor, out _, out var taken));
        var pieces = new List<ushort>();
        CrucibleCharge.TakeUnmelted(taken, pieces);

        Assert.DoesNotContain(tool.InputId, pieces);
        Assert.Equal(tool.AmountMl, pieces.Sum(p => ContentRegistry.MeltRecipeForInput(p)!.AmountMl));
    }

    [Fact]
    public void BreakingTheKilnDropsTheCrucibleFuelAndUnmeltedChargeButNotTheMoltenMetal()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, drops) = ConvertedKiln(anchor);
        var ore = MeltOf("crushed_copper");

        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id,
            new CrucibleComponent(Copper, ore.AmountMl, ore.AmountMl)));
        Assert.True(kilns.TryAddFuel(anchor, Coal));
        Assert.True(kilns.TryAddFuel(anchor, Coal));

        var mined = anchor + new Vector3(1, 0, 1);
        kilns.NotifyBlockRemoved(anchor, mined, drops);

        Assert.Equal(1, drops.Drops.CountOf(Crucible.Id));
        Assert.Equal(2, drops.Drops.CountOf(Coal.Id));
        // The unmelted charge falls out as its pieces; the molten metal is lost
        var copperMl = drops.Drops.Sum(d =>
            ContentRegistry.MeltRecipeForInput(d.BlockId) is { } melt && melt.MaterialId == Copper ? melt.AmountMl : 0);
        Assert.Equal(ore.AmountMl, copperMl);
        Assert.Null(kilns.StateAt(2, 2, 2));
    }
}
