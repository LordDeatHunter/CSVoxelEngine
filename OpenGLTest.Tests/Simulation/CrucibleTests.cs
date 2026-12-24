using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Crucibles;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The crucible: a vessel whose molten contents ride on its own item instance, the kiln slot it
/// stands in and the melting that slot drives. Every number here comes out of the content or out
/// of <see cref="KilnManager"/>'s own constants — the rules under test are relations (mass is
/// conserved, the pool only ever rises, a charge is refused when it would not fit), never the
/// particular milliliters the JSON happens to ship.
/// </summary>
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

    /// <summary>
    /// Contract between <see cref="KilnRenderer"/>'s bowl constants and the authored model at
    /// <c>assets/models/block/crucible.json</c>: the renderer lerps a molten surface between
    /// those levels and scales the quad to the bowl's inside, so the geometry has to actually
    /// stand where the constants say. Asserts containment and the two levels, never a quad set.
    /// </summary>
    [Fact]
    public void CrucibleIsAToolCategoryItemWithABakedBowl()
    {
        var crucible = Crucible;
        Assert.IsType<CrucibleItem>(crucible);
        Assert.True(crucible.CrucibleCapacityMl > 0);
        Assert.Equal(InventoryCategory.Tools, Inventory.CategoryOf(crucible.Id));

        var baked = crucible.BakedModel;
        Assert.NotNull(baked);
        var quads = baked!.Quads;
        Assert.NotEmpty(quads);

        var positions = quads.SelectMany(q => q.Positions).ToArray();
        Assert.All(positions, p =>
        {
            Assert.InRange(p.X, 0f, 1f);
            Assert.InRange(p.Y, 0f, 1f);
            Assert.InRange(p.Z, 0f, 1f);
        });

        // The rim is the top of the bowl, and the footprint is centered and OuterHalf wide
        Assert.Equal(KilnRenderer.CrucibleTopY, positions.Max(p => p.Y), precision: 4);
        Assert.Equal(0.5f - KilnRenderer.CrucibleOuterHalf, positions.Min(p => p.X), precision: 4);
        Assert.Equal(0.5f - KilnRenderer.CrucibleOuterHalf, positions.Min(p => p.Z), precision: 4);
        Assert.Equal(0.5f + KilnRenderer.CrucibleOuterHalf, positions.Max(p => p.X), precision: 4);
        Assert.Equal(0.5f + KilnRenderer.CrucibleOuterHalf, positions.Max(p => p.Z), precision: 4);

        // An entity mesh has no cell neighbors, so nothing may be culled away
        Assert.All(quads, q => Assert.Equal(-1, q.CullFace));

        // The floor the metal pools on covers at least the whole inside of the walls...
        var floors = quads
            .Where(q => q.Face == 4
                && q.Positions.All(p => MathF.Abs(p.Y - KilnRenderer.CrucibleFloorY) < 1e-4f))
            .ToArray();
        Assert.NotEmpty(floors);
        Assert.Contains(floors, q =>
            q.Positions.Min(p => p.X) <= KilnRenderer.CrucibleInnerMin + 1e-4f
            && q.Positions.Min(p => p.Z) <= KilnRenderer.CrucibleInnerMin + 1e-4f
            && q.Positions.Max(p => p.X) >= KilnRenderer.CrucibleInnerMax - 1e-4f
            && q.Positions.Max(p => p.Z) >= KilnRenderer.CrucibleInnerMax - 1e-4f);

        // ...and never spills past the bowl's own footprint
        Assert.All(floors, q => Assert.All(q.Positions, p =>
        {
            Assert.InRange(p.X, 0.5f - KilnRenderer.CrucibleOuterHalf - 1e-4f,
                0.5f + KilnRenderer.CrucibleOuterHalf + 1e-4f);
            Assert.InRange(p.Z, 0.5f - KilnRenderer.CrucibleOuterHalf - 1e-4f,
                0.5f + KilnRenderer.CrucibleOuterHalf + 1e-4f);
        }));
    }

    [Fact]
    public void AddingACrucibleToTheInventoryKeepsEachInstancesContents()
    {
        var inventory = TestInventory.Stocked();
        var id = Crucible.Id;
        var ore = MeltOf("crushed_copper");

        var first = CrucibleInventory.Add(inventory, id, new CrucibleComponent(Copper, ore.AmountMl, ore.AmountMl));
        var second = CrucibleInventory.Add(inventory, id, new CrucibleComponent(Copper, 0, ore.AmountMl));
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first!.InstanceId, second!.InstanceId);

        Assert.Equal(new CrucibleComponent(Copper, ore.AmountMl, ore.AmountMl),
            inventory.GetToolStack(first.InstanceId)!.Get<CrucibleComponent>());
        Assert.Equal(new CrucibleComponent(Copper, 0, ore.AmountMl),
            inventory.GetToolStack(second.InstanceId)!.Get<CrucibleComponent>());

        // A full tools pool leaves the vessel where it was
        var full = TestInventory.Stocked();
        var firestarter = ContentRegistry.RequireItem("firestarter").Id;
        while (full.ToolEntries().Count < Inventory.ToolCapacity)
            Assert.True(full.Add(firestarter));
        var before = full.ToolEntries().Count;
        Assert.Null(CrucibleInventory.Add(full, id, new CrucibleComponent(Copper, ore.AmountMl, 0)));
        Assert.Equal(before, full.ToolEntries().Count);
    }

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

    [Fact]
    public void MeltingNeedsFireAndPacesOneChunkPerMeltSeconds()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        var ore = MeltOf("crushed_copper");

        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        var state = kilns.StateAt(2, 2, 2)!;
        while (state.Contents.PendingMl < 2 * KilnManager.MeltChunkMl)
            Assert.True(kilns.TryInsertMelt(anchor, ore.InputId));
        var charged = state.Contents.TotalMl;

        // Cold: nothing melts however long it stands
        kilns.Update(10f * Kiln.Kiln!.MeltSeconds, manager, drops);
        Assert.Equal(0, state.Contents.MoltenMl);
        Assert.Equal(charged, state.Contents.PendingMl);
        Assert.Equal(0f, KilnManager.MeltProgress01(state));

        Assert.True(kilns.TryAddFuel(anchor, Coal));
        Assert.True(kilns.Ignite(anchor));

        kilns.Update(Kiln.Kiln!.MeltSeconds * 0.5f, manager, drops);
        Assert.Equal(0, state.Contents.MoltenMl);
        Assert.InRange(KilnManager.MeltProgress01(state), 0.45f, 0.55f);
        Assert.Equal(charged, state.Contents.TotalMl);

        kilns.Update(Kiln.Kiln!.MeltSeconds * 0.5f + 0.01f, manager, drops);
        Assert.Equal(KilnManager.MeltChunkMl, state.Contents.MoltenMl);
        Assert.Equal(charged, state.Contents.TotalMl);

        kilns.Update(Kiln.Kiln!.MeltSeconds, manager, drops);
        Assert.Equal(2 * KilnManager.MeltChunkMl, state.Contents.MoltenMl);
        Assert.Equal(charged, state.Contents.TotalMl);
    }

    /// <summary>
    /// Fire time a kiln running <paramref name="profile"/> takes to turn its first chunk molten,
    /// measured in fine steps.
    /// </summary>
    private static float SecondsToFirstChunk(KilnProfile profile)
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        var state = kilns.StateAt(2, 2, 2)!;
        state.Profile = profile;
        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        var ore = MeltOf("crushed_copper");
        while (state.Contents.PendingMl < 2 * KilnManager.MeltChunkMl)
            Assert.True(kilns.TryInsertMelt(anchor, ore.InputId));
        Assert.True(kilns.TryAddFuel(anchor, Coal));
        Assert.True(kilns.Ignite(anchor));

        const float dt = 0.005f;
        var seconds = 0f;
        while (state.Contents.MoltenMl == 0)
        {
            kilns.Update(dt, manager, drops);
            seconds += dt;
            Assert.True(seconds < Coal.FuelSeconds, "the first chunk never melted");
        }
        Assert.Equal(KilnManager.MeltChunkMl, state.Contents.MoltenMl);
        return seconds;
    }

    [Fact]
    public void AKilnTwiceAsFastMeltsAChunkInHalfTheTime()
    {
        var slow = SecondsToFirstChunk(KilnProfile.Create(KilnProfile.Default.FuelCap, 1f, false));
        var fast = SecondsToFirstChunk(KilnProfile.Create(KilnProfile.Default.FuelCap, 2f, false));
        Assert.InRange(fast, slow * 0.5f - 0.01f, slow * 0.5f + 0.01f);
    }

    [Fact]
    public void DisplayedMoltenMlRisesContinuouslyAcrossAMeltTickAndNeverDropsAtBurnOut()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        var ore = MeltOf("crushed_copper");

        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        var state = kilns.StateAt(2, 2, 2)!;
        while (state.Contents.PendingMl < 2 * KilnManager.MeltChunkMl)
            Assert.True(kilns.TryInsertMelt(anchor, ore.InputId));
        Assert.True(kilns.TryAddFuel(anchor, Coal));
        Assert.True(kilns.Ignite(anchor));

        // Stepping finely across a whole tick: the drawn pool only ever rises, and never by
        // more than the step is worth - i.e. the 100 ml bookkeeping is invisible
        var dt = Kiln.Kiln!.MeltSeconds / 20f;
        var previous = KilnManager.DisplayMoltenMl(state);
        var perStep = KilnManager.MeltChunkMl * dt / Kiln.Kiln!.MeltSeconds + 1e-3f;
        for (var i = 0; i < 25; i++)
        {
            kilns.Update(dt, manager, drops);
            var now = KilnManager.DisplayMoltenMl(state);
            Assert.True(now >= previous, $"step {i}: {now} < {previous}");
            Assert.True(now - previous <= perStep, $"step {i}: jumped {now - previous}");
            previous = now;
        }
        Assert.True(previous >= KilnManager.MeltChunkMl);

        // Burn-out mid-chunk must not take the drawn pool back down with the flame
        var (manager2, kilns2, drops2) = ConvertedKiln(anchor);
        Assert.True(kilns2.TryPlaceCrucible(anchor, Crucible.Id, default));
        var state2 = kilns2.StateAt(2, 2, 2)!;
        while (state2.Contents.PendingMl < 2 * KilnManager.MeltChunkMl)
            Assert.True(kilns2.TryInsertMelt(anchor, ore.InputId));
        Assert.True(kilns2.TryAddFuel(anchor, Coal));
        Assert.True(kilns2.Ignite(anchor));

        // Run the fire down to a sliver so it goes out in the middle of a chunk
        kilns2.Update(Kiln.Kiln!.MeltSeconds * 0.25f, manager2, drops2);
        Assert.True(state2.Lit);
        state2.BurnLeft = Kiln.Kiln!.MeltSeconds * 0.25f;
        var before = KilnManager.DisplayMoltenMl(state2);

        kilns2.Update(Kiln.Kiln!.MeltSeconds * 0.5f, manager2, drops2);
        Assert.False(state2.Lit);
        Assert.True(KilnManager.DisplayMoltenMl(state2) >= before);
        Assert.True(KilnManager.MeltProgress01(state2) > 0f);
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
    public void PendingChargeRemembersItsLastInputAcrossATakeAndPlace()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _) = ConvertedKiln(anchor);
        var ore = MeltOf("crushed_copper");
        var crushed = MeltOf("copper_ingot");

        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        var state = kilns.StateAt(2, 2, 2)!;

        Assert.True(kilns.TryInsertMelt(anchor, ore.InputId));
        Assert.Equal(ore.InputId, state.Contents.PendingInputId);

        // A second input of the same material: the hint follows the last thing put in
        Assert.True(kilns.TryInsertMelt(anchor, crushed.InputId));
        Assert.Equal(crushed.InputId, state.Contents.PendingInputId);
        Assert.Equal([Copper], state.Contents.Metals.Select(m => m.MaterialId));
        Assert.Equal(ore.AmountMl + crushed.AmountMl, state.Contents.PendingMl);

        Assert.True(kilns.TryTakeCrucible(anchor, out _, out var taken));
        Assert.Equal(crushed.InputId, taken.PendingInputId);

        var (_, otherKilns, _) = ConvertedKiln(anchor);
        Assert.True(otherKilns.TryPlaceCrucible(anchor, Crucible.Id, taken));
        Assert.Equal(crushed.InputId, otherKilns.StateAt(2, 2, 2)!.Contents.PendingInputId);

        // A component written the way every older caller writes it is unchanged by the new field
        Assert.Equal(BlockType.Air, default(CrucibleComponent).PendingInputId);
        Assert.Equal(new CrucibleComponent(Copper, 1, 2), new CrucibleComponent(Copper, 1, 2, 0));
    }

    /// <summary>
    /// Conservation between the two drawn quantities: whatever the melt is part-way through, the
    /// lump the render pass still shows plus the pool it shows add up to what is actually in the
    /// vessel, and the lump only ever shrinks. That is what lets the charge dissolve into the
    /// pool with no cut at either end.
    /// </summary>
    [Fact]
    public void DisplayedPendingAndMoltenAlwaysSumToTheChargeAndThePendingOnlyFalls()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        var ore = MeltOf("crushed_copper");

        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        var state = kilns.StateAt(2, 2, 2)!;
        while (state.Contents.PendingMl < 2 * KilnManager.MeltChunkMl)
            Assert.True(kilns.TryInsertMelt(anchor, ore.InputId));

        // Whole, the pile is one piece of the charged input per unit of it
        Assert.All(KilnManager.PendingPile(state), piece => Assert.Equal(ore.InputId, piece.ItemId));
        Assert.Equal(Math.Min(KilnRenderer.MaxPendingLumps, state.Contents.PendingMl / ore.AmountMl),
            KilnManager.PendingPile(state).Count);

        Assert.True(kilns.TryAddFuel(anchor, Coal));
        // Cold: every milliliter charged is still solid
        Assert.Equal((float)state.Contents.PendingMl, KilnManager.DisplayPendingMl(state));

        Assert.True(kilns.Ignite(anchor));

        var dt = Kiln.Kiln!.MeltSeconds / 20f;
        var previous = KilnManager.DisplayPendingMl(state);
        for (var i = 0; i < 25; i++)
        {
            kilns.Update(dt, manager, drops);
            var pending = KilnManager.DisplayPendingMl(state);
            Assert.Equal((float)state.Contents.TotalMl,
                KilnManager.DisplayMoltenMl(state) + pending, precision: 3);
            Assert.True(pending <= previous, $"step {i}: {pending} > {previous}");
            previous = pending;
        }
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

        Assert.Equal(1, drops.Drops.Count(d => d.BlockId == Crucible.Id));
        Assert.Equal(2, drops.Drops.Count(d => d.BlockId == Coal.Id));
        // The unmelted charge falls out as its pieces; the molten metal is lost
        var copperMl = drops.Drops.Sum(d =>
            ContentRegistry.MeltRecipeForInput(d.BlockId) is { } melt && melt.MaterialId == Copper ? melt.AmountMl : 0);
        Assert.Equal(ore.AmountMl, copperMl);
        Assert.Null(kilns.StateAt(2, 2, 2));
    }
}
